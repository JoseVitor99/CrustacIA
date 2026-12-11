using System.Globalization;
using CrustacIA.App.Services;
using CrustacIA.Core;

namespace CrustacIA.App;

public partial class MainPage : ContentPage
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly ServicoModelo _modelo;
    private readonly ServicoBanco _banco;
    private readonly IMediaPicker _camera;

    private byte[]? _foto;
    private string? _especiePrevista;
    private bool _ocupado;

    public MainPage(ServicoModelo modelo, ServicoBanco banco, IMediaPicker camera)
    {
        InitializeComponent();
        _modelo = modelo;
        _banco = banco;
        _camera = camera;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Carrega na primeira vez; nas outras só reflete o estado atual
        // (o modelo pode ter sido trocado na aba Treinar)
        await _modelo.GarantirCarregadoAsync();
        AtualizarModelo(_modelo.Problema);
    }

    // ---------- Foto ----------

    private async void OnTirarFoto(object? sender, EventArgs e)
    {
        if (!_camera.IsCaptureSupported)
        {
            await DisplayAlertAsync("Câmera", "Este aparelho não tem câmera disponível. Use a galeria.", "OK");
            return;
        }
        await ObterFotoAsync(() => _camera.CapturePhotoAsync());
    }

    private async void OnEscolherDaGaleria(object? sender, EventArgs e) =>
        await ObterFotoAsync(() => _camera.PickPhotoAsync());

    private async Task ObterFotoAsync(Func<Task<FileResult?>> obter)
    {
        try
        {
            var arquivo = await obter();
            if (arquivo is null)
                return; // usuário cancelou

            await using var stream = await arquivo.OpenReadAsync();
            using var memoria = new MemoryStream();
            await stream.CopyToAsync(memoria);
            _foto = memoria.ToArray();

            var bytes = _foto;
            Previa.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
            Previa.IsVisible = true;
            PreviaVazia.IsVisible = false;
            CartaoResultado.IsVisible = false;
            ErroTexto.IsVisible = false;
            AtualizarBotao();
        }
        catch (PermissionException)
        {
            await DisplayAlertAsync("Permissão negada",
                "Libere o acesso à câmera/fotos nas configurações do Android para usar o CrustacIA.", "OK");
        }
        catch (FeatureNotSupportedException)
        {
            await DisplayAlertAsync("Indisponível", "Este recurso não é suportado neste aparelho.", "OK");
        }
    }

    // ---------- Identificação (roda no celular, sem internet) ----------

    private async void OnIdentificar(object? sender, EventArgs e)
    {
        if (_foto is null || _ocupado || _modelo.Classificador is not { } classificador)
            return;

        DefinirOcupado(true);
        ErroTexto.IsVisible = false;
        try
        {
            var candidatos = await _modelo.IdentificarAsync(_foto);
            _especiePrevista = candidatos[0].Especie;
            MostrarResultado(candidatos, classificador.LimiarConfianca);
        }
        catch (SixLabors.ImageSharp.ImageFormatException)
        {
            MostrarErro("Não foi possível ler essa imagem. Tente outra foto (JPG ou PNG).");
        }
        catch (Exception ex)
        {
            MostrarErro($"Erro ao identificar: {ex.Message}");
        }
        finally
        {
            DefinirOcupado(false);
        }
    }

    private void MostrarResultado(List<Candidato> candidatos, float limiar)
    {
        var melhor = candidatos[0];
        EspecieTexto.Text = NomeCientifico(melhor.Especie);
        ConfiancaTexto.Text = $"{Porcentagem(melhor.Confianca)} de confiança";
        Aviso.IsVisible = melhor.Confianca < limiar;

        ListaCandidatos.Children.Clear();
        for (int i = 0; i < candidatos.Count; i++)
            ListaCandidatos.Children.Add(CriarLinhaCandidato(candidatos[i], destaque: i == 0));

        CartaoResultado.IsVisible = true;
        _ = Rolagem.ScrollToAsync(CartaoResultado, ScrollToPosition.Start, animated: true);
    }

    private static View CriarLinhaCandidato(Candidato c, bool destaque)
    {
        var corBarra = destaque
            ? (Color)Application.Current!.Resources[Application.Current.RequestedTheme == AppTheme.Dark ? "MareEscuro" : "Mare"]
            : Colors.Gray.WithAlpha(0.5f);

        var linha = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(GridLength.Auto),
            },
        };
        linha.Add(new Label { Text = NomeCientifico(c.Especie), FontAttributes = FontAttributes.Italic, FontSize = 15 }, 0);
        linha.Add(new Label { Text = Porcentagem(c.Confianca), FontSize = 15 }, 1);

        return new VerticalStackLayout
        {
            Spacing = 4,
            Children =
            {
                linha,
                new ProgressBar { Progress = Math.Clamp(c.Confianca, 0, 1), ProgressColor = corBarra },
            },
        };
    }

    // ---------- Banco de fotos ----------

    private async void OnSalvarNoBanco(object? sender, EventArgs e)
    {
        if (_foto is null)
            return;

        const string NovaEspecie = "+ Nova espécie…";
        var especies = _banco.ListarEspecies().Select(x => x.Nome).ToList();
        // a espécie prevista aparece primeiro
        if (_especiePrevista is not null && especies.Remove(_especiePrevista))
            especies.Insert(0, _especiePrevista);

        var opcoes = especies.Select(NomeCientifico).Append(NovaEspecie).ToArray();
        var escolha = await DisplayActionSheetAsync("Salvar a foto em qual espécie?", "Cancelar", null, opcoes);
        if (escolha is null || escolha == "Cancelar")
            return;

        try
        {
            string especie;
            if (escolha == NovaEspecie)
            {
                var nome = await DisplayPromptAsync("Nova espécie", "Nome científico (ex.: Ucides cordatus):",
                    "Criar", "Cancelar", placeholder: "Gênero espécie", maxLength: 80);
                if (string.IsNullOrWhiteSpace(nome))
                    return;
                especie = _banco.CriarEspecie(nome);
            }
            else
            {
                especie = especies[Array.IndexOf(opcoes, escolha)];
            }

            await _banco.AdicionarFotoAsync(especie, new MemoryStream(_foto));
            await DisplayAlertAsync("Foto salva",
                $"Salva em {NomeCientifico(especie)}. Treine de novo (aba Treinar) para o modelo aprender com ela.", "OK");
        }
        catch (ArgumentException ex)
        {
            await DisplayAlertAsync("Nome inválido", ex.Message, "OK");
        }
        catch (SixLabors.ImageSharp.ImageFormatException)
        {
            await DisplayAlertAsync("Erro", "Não foi possível ler essa imagem.", "OK");
        }
    }

    // ---------- Modelo ----------

    private void AtualizarModelo(string? problema)
    {
        if (_modelo.Classificador is not { } c)
        {
            DefinirStatus("sem modelo · treine na aba Treinar", ok: false);
            ModeloResumo.Text = "Nenhum modelo carregado";
            ModeloDetalhes.Text = problema ?? string.Empty;
            AtualizarBotao();
            return;
        }

        DefinirStatus($"pronto · offline · {c.Especies.Count} espécies", ok: true);

        var resumo = $"{c.Especies.Count} espécies · treinado em {c.CriadoEm.ToString("dd/MM/yyyy", PtBr)}";
        if (c.Teste is { } t)
            resumo += $" · acurácia no teste {Porcentagem((float)t.Acuracia)} ({t.Imagens} fotos)";
        ModeloResumo.Text = resumo;

        ModeloDetalhes.Text =
            (_modelo.UsandoModeloDoAparelho ? "Treinado ou importado neste celular. " : "Modelo que veio instalado no app. ") +
            "Espécies: " + string.Join(", ", c.Especies.Select(NomeCientifico)) + ".";
        AtualizarBotao();
    }

    // ---------- Auxiliares ----------

    private void DefinirStatus(string texto, bool ok)
    {
        bool escuro = Application.Current?.RequestedTheme == AppTheme.Dark;
        StatusTexto.Text = $"● {texto}";
        StatusTexto.TextColor = ok
            ? Color.FromArgb(escuro ? "#5FB3AD" : "#0F5E63")
            : Color.FromArgb(escuro ? "#E88A73" : "#C8553D");
        StatusFundo.BackgroundColor = ok
            ? Color.FromArgb(escuro ? "#1F3A3B" : "#D7EBE9")
            : Color.FromArgb(escuro ? "#3A2520" : "#F8E1DA");
    }

    private void DefinirOcupado(bool ocupado)
    {
        _ocupado = ocupado;
        Carregando.IsVisible = Carregando.IsRunning = ocupado;
        BotaoIdentificar.Text = ocupado ? "Analisando…" : "Identificar espécie";
        AtualizarBotao();
    }

    private void AtualizarBotao() =>
        BotaoIdentificar.IsEnabled = _foto is not null && _modelo.Identificador is not null && !_ocupado;

    private void MostrarErro(string mensagem)
    {
        ErroTexto.Text = mensagem;
        ErroTexto.IsVisible = true;
    }

    private static string NomeCientifico(string especie) => especie.Replace('_', ' ');

    private static string Porcentagem(float valor) => valor.ToString("P1", PtBr);
}
