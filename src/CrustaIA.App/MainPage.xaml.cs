using System.Globalization;
using CrustaIA.App.Services;
using CrustaIA.Core;

namespace CrustaIA.App;

public partial class MainPage : ContentPage
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly ServicoModelo _modelo;
    private readonly IMediaPicker _camera;
    private readonly IFilePicker _seletorArquivos;

    private byte[]? _foto;
    private bool _ocupado;
    private bool _carregou;

    public MainPage(ServicoModelo modelo, IMediaPicker camera, IFilePicker seletorArquivos)
    {
        InitializeComponent();
        _modelo = modelo;
        _camera = camera;
        _seletorArquivos = seletorArquivos;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_carregou)
            return; // voltar da câmera também dispara OnAppearing
        _carregou = true;
        AtualizarModelo(await _modelo.CarregarAsync());
    }

    // ---------- Foto ----------

    private async void OnTirarFoto(object? sender, EventArgs e)
    {
        if (!_camera.IsCaptureSupported)
        {
            await DisplayAlert("Câmera", "Este aparelho não tem câmera disponível. Use a galeria.", "OK");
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
            await DisplayAlert("Permissão negada",
                "Libere o acesso à câmera/fotos nas configurações do Android para usar o CrustaIA.", "OK");
        }
        catch (FeatureNotSupportedException)
        {
            await DisplayAlert("Indisponível", "Este recurso não é suportado neste aparelho.", "OK");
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

    // ---------- Modelo ----------

    private async void OnImportarModelo(object? sender, EventArgs e)
    {
        try
        {
            var arquivo = await _seletorArquivos.PickAsync(new PickOptions
            {
                PickerTitle = "Escolha o classificador.json gerado pelo CrustaIA.Trainer",
            });
            if (arquivo is null)
                return;

            await using var stream = await arquivo.OpenReadAsync();
            var mensagem = await _modelo.ImportarAsync(stream);
            AtualizarModelo(mensagem);
            if (mensagem is null)
                await DisplayAlert("Modelo importado",
                    $"Pronto: {_modelo.Classificador!.Especies.Count} espécies.", "OK");
        }
        catch (FormatException ex)
        {
            await DisplayAlert("Arquivo inválido", ex.Message, "OK");
        }
    }

    private async void OnRemoverImportado(object? sender, EventArgs e)
    {
        bool confirmar = await DisplayAlert("Remover modelo importado",
            "O app volta a usar o modelo que veio instalado. Continuar?", "Sim", "Cancelar");
        if (confirmar)
            AtualizarModelo(await _modelo.RemoverImportadoAsync());
    }

    private void AtualizarModelo(string? problema)
    {
        BotaoRemoverImportado.IsVisible = _modelo.ExisteImportado;

        if (_modelo.Classificador is not { } c)
        {
            DefinirStatus("sem modelo de espécies", ok: false);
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
            (_modelo.UsandoImportado ? "Modelo importado. " : "Modelo incluído no app. ") +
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
