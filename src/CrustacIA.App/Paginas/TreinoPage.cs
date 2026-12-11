using System.Globalization;
using CrustacIA.App.Services;
using CrustacIA.Core;

namespace CrustacIA.App.Paginas;

/// <summary>
/// Aba "Treinar": treina o modelo no próprio celular com o banco de fotos,
/// mostra as métricas e permite compartilhar/importar o modelo.
/// </summary>
public sealed class TreinoPage : ContentPage
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly ServicoTreino _treino;
    private readonly ServicoBanco _banco;
    private readonly ServicoModelo _modelo;
    private readonly IFilePicker _seletor;
    private readonly IShare _compartilhar;
    private readonly IDeviceDisplay _tela;

    // banco
    private readonly Label _resumoBanco = new() { FontSize = 15 };
    private readonly VerticalStackLayout _avisosBanco = new() { Spacing = 6 };

    // treino
    private readonly Switch _variacoes = new() { IsToggled = true };
    private readonly Button _botaoTreinar;
    private readonly Button _botaoCancelar;
    private readonly ProgressBar _barra = new() { IsVisible = false };
    private readonly Label _etapa = Estilo.TextoSuave(tamanho: 13);
    private CancellationTokenSource? _cancelar;

    // resultado
    private readonly VerticalStackLayout _resultado = new() { Spacing = 10 };
    private readonly Border _cartaoResultado;

    // modelo
    private readonly Label _resumoModelo = new() { FontSize = 15 };
    private readonly Label _detalhesModelo = Estilo.TextoSuave(tamanho: 13);
    private readonly Button _botaoVoltarOriginal;

    public TreinoPage(ServicoTreino treino, ServicoBanco banco, ServicoModelo modelo,
        IFilePicker seletor, IShare compartilhar, IDeviceDisplay tela)
    {
        _treino = treino;
        _banco = banco;
        _modelo = modelo;
        _seletor = seletor;
        _compartilhar = compartilhar;
        _tela = tela;

        Title = "Treinar";
        BackgroundColor = Estilo.Fundo;

        _botaoTreinar = Estilo.BotaoPrincipal("Treinar modelo", AoTreinar);
        _botaoCancelar = Estilo.BotaoSecundario("Cancelar treino", (_, _) => _cancelar?.Cancel());
        _botaoCancelar.IsVisible = false;
        _botaoVoltarOriginal = Estilo.BotaoSecundario("Apagar modelo do celular", AoVoltarOriginal);

        var linhaVariacoes = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
        };
        linhaVariacoes.Add(new VerticalStackLayout
        {
            Children =
            {
                new Label { Text = "Gerar variações das fotos", FontSize = 15, TextColor = Estilo.Texto },
                Estilo.TextoSuave("Data augmentation: costuma melhorar o modelo, mas deixa o treino mais lento.", 12),
            },
        }, 0);
        linhaVariacoes.Add(_variacoes, 1);

        _cartaoResultado = Estilo.Cartao(_resultado);
        _cartaoResultado.IsVisible = false;

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Spacing = 14,
                Padding = new Thickness(16, 16, 16, 32),
                Children =
                {
                    Estilo.Cartao(new VerticalStackLayout
                    {
                        Spacing = 8,
                        Children = { Estilo.Rotulo("Banco de fotos"), _resumoBanco, _avisosBanco },
                    }),
                    Estilo.Cartao(new VerticalStackLayout
                    {
                        Spacing = 10,
                        Children =
                        {
                            Estilo.Rotulo("Treino no celular"),
                            linhaVariacoes,
                            _botaoTreinar,
                            _barra,
                            _etapa,
                            _botaoCancelar,
                            Estilo.TextoSuave("Tudo roda no aparelho, sem internet. Deixe o app aberto durante o treino.", 12),
                        },
                    }),
                    _cartaoResultado,
                    Estilo.Cartao(new VerticalStackLayout
                    {
                        Spacing = 8,
                        Children =
                        {
                            Estilo.Rotulo("Modelo em uso"),
                            _resumoModelo,
                            _detalhesModelo,
                            Estilo.BotaoSecundario("Compartilhar modelo (classificador.json)", AoCompartilharModelo),
                            Estilo.BotaoSecundario("Compartilhar relatório do treino", AoCompartilharRelatorio),
                            Estilo.BotaoSecundario("Importar modelo (classificador.json)", AoImportarModelo),
                            _botaoVoltarOriginal,
                        },
                    }),
                },
            },
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        AtualizarBanco();
        await _modelo.GarantirCarregadoAsync();
        AtualizarModelo();
        if (!_cartaoResultado.IsVisible && _treino.MetricasAnteriores() is { } anteriores)
            MostrarMetricas(anteriores, titulo: "Resultado do último treino");
    }

    // ---------- Banco ----------

    private void AtualizarBanco()
    {
        var especies = _banco.ListarEspecies();
        var prontas = especies.Where(e => e.Quantidade >= ResumoEspecie.MinimoParaTreinar).ToList();
        _resumoBanco.Text = $"{especies.Count} espécies · {especies.Sum(e => e.Quantidade)} fotos · {prontas.Count} prontas para treinar";

        _avisosBanco.Children.Clear();
        foreach (var e in especies.Where(e => e.Quantidade < ResumoEspecie.MinimoParaTreinar))
            _avisosBanco.Children.Add(Estilo.TextoSuave($"• {e.Exibicao}: {e.Quantidade} foto(s), fica de fora (mínimo 5)", 13));
        if (prontas.Count < 2)
            _avisosBanco.Children.Add(Estilo.Aviso("Para treinar, cadastre pelo menos 2 espécies com 5 fotos ou mais na aba \"Banco de fotos\"."));

        _botaoTreinar.IsEnabled = prontas.Count >= 2 && !_treino.Treinando;
    }

    // ---------- Treino ----------

    private async void AoTreinar(object? sender, EventArgs e)
    {
        _cancelar = new CancellationTokenSource();
        DefinirTreinando(true);
        var progresso = new Progress<ProgressoTreino>(p =>
        {
            _barra.Progress = p.Geral;
            _etapa.Text = p.Descricao;
        });

        try
        {
            var opcoes = new OpcoesPipeline(Aumento: _variacoes.IsToggled ? 2 : 0);
            var resultado = await _treino.TreinarAsync(opcoes, progresso, _cancelar.Token);

            MostrarMetricas(resultado.Metricas, "Resultado do treino", resultado.Avisos, resultado.Duracao);
            AtualizarModelo();
            await DisplayAlertAsync("Treino concluído",
                $"Acurácia no teste: {resultado.Metricas.Acuracia.ToString("P1", PtBr)}. " +
                "O novo modelo já está em uso na aba Identificar.", "OK");
        }
        catch (OperationCanceledException)
        {
            _etapa.Text = "Treino cancelado. O modelo anterior continua em uso.";
        }
        catch (ErroTreino ex)
        {
            await DisplayAlertAsync("Não foi possível treinar", ex.Message, "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Erro no treino", ex.Message, "OK");
        }
        finally
        {
            DefinirTreinando(false);
            AtualizarBanco();
        }
    }

    private void DefinirTreinando(bool treinando)
    {
        _tela.KeepScreenOn = treinando; // não deixa a tela apagar no meio do treino
        _barra.IsVisible = treinando;
        _barra.Progress = 0;
        _botaoCancelar.IsVisible = treinando;
        _botaoTreinar.IsEnabled = !treinando;
        _variacoes.IsEnabled = !treinando;
        if (treinando)
            _etapa.Text = "Preparando…";
        else if (_etapa.Text?.StartsWith("Treino cancelado", StringComparison.Ordinal) != true)
            _etapa.Text = string.Empty;
    }

    // ---------- Resultado ----------

    private void MostrarMetricas(RelatorioMetricas m, string titulo,
        IReadOnlyList<string>? avisos = null, TimeSpan? duracao = null)
    {
        _resultado.Children.Clear();
        _resultado.Children.Add(Estilo.Rotulo(titulo));

        var geral = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) },
            ColumnSpacing = 10,
            RowSpacing = 10,
        };
        geral.Add(Numero("Acurácia", m.Acuracia), 0, 0);
        geral.Add(Numero("F1-score (macro)", m.F1Macro), 1, 0);
        geral.Add(Numero("Precisão (macro)", m.PrecisaoMacro), 0, 1);
        geral.Add(Numero("Recall (macro)", m.RecallMacro), 1, 1);
        _resultado.Children.Add(geral);
        _resultado.Children.Add(Estilo.TextoSuave(
            $"Avaliado em {m.Total} fotos de teste, nunca vistas no treino." +
            (duracao is { } d ? $" Duração: {d:mm\\:ss}." : string.Empty), 12));

        if (m.Total < 10 * m.Especies.Count)
            _resultado.Children.Add(Estilo.Aviso(
                "Poucas fotos de teste: as métricas podem variar bastante. Mais fotos por espécie deixam o resultado mais confiável."));

        // Por espécie
        _resultado.Children.Add(Estilo.Rotulo("Por espécie"));
        var tabela = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 10,
            RowSpacing = 4,
        };
        tabela.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        tabela.Add(Celula("Espécie", negrito: true), 0, 0);
        tabela.Add(Celula("Prec.", negrito: true), 1, 0);
        tabela.Add(Celula("Recall", negrito: true), 2, 0);
        tabela.Add(Celula("F1", negrito: true), 3, 0);
        for (int i = 0; i < m.PorClasse.Count; i++)
        {
            var c = m.PorClasse[i];
            tabela.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            tabela.Add(Celula($"[{i}] {c.Especie.Replace('_', ' ')}", italico: true), 0, i + 1);
            tabela.Add(Celula(c.Precisao.ToString("P0", PtBr)), 1, i + 1);
            tabela.Add(Celula(c.Recall.ToString("P0", PtBr)), 2, i + 1);
            tabela.Add(Celula(c.F1.ToString("P0", PtBr)), 3, i + 1);
        }
        _resultado.Children.Add(tabela);

        // Matriz de confusão
        _resultado.Children.Add(Estilo.Rotulo("Matriz de confusão"));
        _resultado.Children.Add(Estilo.TextoSuave("Linha = espécie real, coluna = espécie prevista. A diagonal são os acertos.", 12));
        int n = m.Especies.Count;
        var matriz = new Grid { ColumnSpacing = 2, RowSpacing = 2 };
        for (int i = 0; i <= n; i++)
        {
            matriz.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(40)));
            matriz.RowDefinitions.Add(new RowDefinition(new GridLength(32)));
        }
        for (int i = 0; i < n; i++)
        {
            matriz.Add(Celula($"[{i}]", negrito: true, centro: true), i + 1, 0);
            matriz.Add(Celula($"[{i}]", negrito: true, centro: true), 0, i + 1);
            for (int j = 0; j < n; j++)
            {
                int valor = m.MatrizConfusao[i][j];
                matriz.Add(new Border
                {
                    StrokeThickness = 0,
                    BackgroundColor = i == j ? Estilo.FundoOk : (valor > 0 ? Estilo.FundoAviso : Colors.Transparent),
                    Content = Celula(valor.ToString(PtBr), centro: true),
                }, j + 1, i + 1);
            }
        }
        _resultado.Children.Add(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = matriz });

        foreach (var aviso in avisos ?? [])
            _resultado.Children.Add(Estilo.TextoSuave("• " + aviso, 12));

        _cartaoResultado.IsVisible = true;
    }

    private static View Numero(string rotulo, double valor) => new VerticalStackLayout
    {
        Children =
        {
            new Label { Text = valor.ToString("P1", PtBr), FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Estilo.Mare },
            Estilo.TextoSuave(rotulo, 12),
        },
    };

    private static Label Celula(string texto, bool negrito = false, bool italico = false, bool centro = false) => new()
    {
        Text = texto,
        FontSize = 13,
        TextColor = Estilo.Texto,
        FontAttributes = (negrito ? FontAttributes.Bold : FontAttributes.None) | (italico ? FontAttributes.Italic : FontAttributes.None),
        HorizontalTextAlignment = centro ? TextAlignment.Center : TextAlignment.Start,
        VerticalTextAlignment = TextAlignment.Center,
    };

    // ---------- Modelo ----------

    private void AtualizarModelo()
    {
        _botaoVoltarOriginal.IsVisible = _modelo.ExisteModeloDoAparelho;
        if (_modelo.Classificador is not { } c)
        {
            _resumoModelo.Text = "Nenhum modelo de espécies";
            _detalhesModelo.Text = _modelo.Problema ?? string.Empty;
            return;
        }

        var resumo = $"{c.Especies.Count} espécies · treinado em {c.CriadoEm.ToString("dd/MM/yyyy HH:mm", PtBr)}";
        if (c.Teste is { } t)
            resumo += $" · acurácia no teste {t.Acuracia.ToString("P1", PtBr)}";
        _resumoModelo.Text = resumo;
        _detalhesModelo.Text = (_modelo.UsandoModeloDoAparelho
            ? "Treinado ou importado neste celular."
            : "Modelo que veio instalado no app.") +
            " Espécies: " + string.Join(", ", c.Especies.Select(s => s.Replace('_', ' '))) + ".";
    }

    private async void AoCompartilharModelo(object? sender, EventArgs e)
    {
        if (_modelo.Classificador is not { } c)
        {
            await DisplayAlertAsync("Sem modelo", "Treine um modelo primeiro.", "OK");
            return;
        }
        // grava o modelo em uso (pode ser o que veio no app) para compartilhar
        var arquivo = Path.Combine(_treino.PastaUltimoTreino, "classificador.json");
        Directory.CreateDirectory(_treino.PastaUltimoTreino);
        await File.WriteAllTextAsync(arquivo, c.ParaJson());
        await _compartilhar.RequestAsync(new ShareFileRequest { Title = "Modelo do CrustacIA", File = new ShareFile(arquivo) });
    }

    private async void AoCompartilharRelatorio(object? sender, EventArgs e)
    {
        if (!File.Exists(_treino.ArquivoRelatorio))
        {
            await DisplayAlertAsync("Sem relatório", "O relatório aparece depois do primeiro treino feito no celular.", "OK");
            return;
        }
        await _compartilhar.RequestAsync(new ShareFileRequest
        {
            Title = "Relatório de treino do CrustacIA",
            File = new ShareFile(_treino.ArquivoRelatorio),
        });
    }

    private async void AoImportarModelo(object? sender, EventArgs e)
    {
        try
        {
            var arquivo = await _seletor.PickAsync(new PickOptions { PickerTitle = "Escolha um classificador.json" });
            if (arquivo is null)
                return;
            await using var stream = await arquivo.OpenReadAsync();
            var problema = await _modelo.ImportarAsync(stream);
            AtualizarModelo();
            if (problema is not null)
                await DisplayAlertAsync("Modelo importado com problema", problema, "OK");
            else
                await DisplayAlertAsync("Modelo importado", $"{_modelo.Classificador!.Especies.Count} espécies. Já está em uso.", "OK");
        }
        catch (FormatException ex)
        {
            await DisplayAlertAsync("Arquivo inválido", ex.Message, "OK");
        }
    }

    private async void AoVoltarOriginal(object? sender, EventArgs e)
    {
        bool confirmar = await DisplayAlertAsync("Apagar modelo do celular",
            "O modelo treinado/importado neste celular será apagado (as fotos continuam). " +
            "O app volta a usar o modelo que veio instalado, se houver. Continuar?", "Apagar", "Cancelar");
        if (!confirmar)
            return;
        await _modelo.RemoverModeloDoAparelhoAsync();
        AtualizarModelo();
    }
}
