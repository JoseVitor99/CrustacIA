using System.Globalization;
using CrustaIA.App.Services;

namespace CrustaIA.App;

public partial class MainPage : ContentPage
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly CrustaApiClient _api;
    private readonly IMediaPicker _camera;

    private byte[]? _foto;
    private string _nomeFoto = "foto.jpg";
    private string? _tipoFoto;
    private bool _servidorOk;
    private bool _ocupado;

    public MainPage(CrustaApiClient api, IMediaPicker camera)
    {
        InitializeComponent();
        _api = api;
        _camera = camera;
        ServidorEntrada.Text = _api.UrlServidor;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await VerificarServidorAsync();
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
            _nomeFoto = string.IsNullOrWhiteSpace(arquivo.FileName) ? "foto.jpg" : arquivo.FileName;
            _tipoFoto = arquivo.ContentType;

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

    // ---------- Identificação ----------

    private async void OnIdentificar(object? sender, EventArgs e)
    {
        if (_foto is null || _ocupado)
            return;

        DefinirOcupado(true);
        ErroTexto.IsVisible = false;
        try
        {
            var resposta = await _api.IdentificarAsync(_foto, _nomeFoto, _tipoFoto);
            MostrarResultado(resposta);
        }
        catch (ErroApi erro)
        {
            MostrarErro(erro.Message);
        }
        finally
        {
            DefinirOcupado(false);
        }
    }

    private void MostrarResultado(RespostaIdentificacao r)
    {
        EspecieTexto.Text = NomeCientifico(r.Especie);
        ConfiancaTexto.Text = $"{Porcentagem(r.Confianca)} de confiança";
        Aviso.IsVisible = !r.ConfiancaSuficiente;

        ListaCandidatos.Children.Clear();
        for (int i = 0; i < r.Candidatos.Count; i++)
            ListaCandidatos.Children.Add(CriarLinhaCandidato(r.Candidatos[i], destaque: i == 0));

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

    // ---------- Servidor ----------

    private async void OnSalvarServidor(object? sender, EventArgs e)
    {
        _api.UrlServidor = ServidorEntrada.Text ?? string.Empty;
        ServidorEntrada.Text = _api.UrlServidor;
        ServidorEntrada.Unfocus();
        await VerificarServidorAsync();
    }

    private async Task VerificarServidorAsync()
    {
        if (string.IsNullOrWhiteSpace(_api.UrlServidor))
        {
            DefinirStatus("configure o servidor abaixo", ok: false);
            return;
        }

        DefinirStatus("verificando servidor…", ok: true);
        try
        {
            var status = await _api.StatusAsync();
            if (status.ModeloCarregado)
                DefinirStatus($"modelo carregado · {status.Especies.Count} espécies", ok: true);
            else
                DefinirStatus("servidor sem modelo treinado", ok: false);
        }
        catch (ErroApi)
        {
            DefinirStatus("servidor não encontrado", ok: false);
        }
    }

    // ---------- Auxiliares ----------

    private void DefinirStatus(string texto, bool ok)
    {
        _servidorOk = ok && texto.StartsWith("modelo", StringComparison.Ordinal);
        bool escuro = Application.Current?.RequestedTheme == AppTheme.Dark;
        StatusTexto.Text = $"● {texto}";
        StatusTexto.TextColor = ok
            ? Color.FromArgb(escuro ? "#5FB3AD" : "#0F5E63")
            : Color.FromArgb(escuro ? "#E88A73" : "#C8553D");
        StatusFundo.BackgroundColor = ok
            ? Color.FromArgb(escuro ? "#1F3A3B" : "#D7EBE9")
            : Color.FromArgb(escuro ? "#3A2520" : "#F8E1DA");
        AtualizarBotao();
    }

    private void DefinirOcupado(bool ocupado)
    {
        _ocupado = ocupado;
        Carregando.IsVisible = Carregando.IsRunning = ocupado;
        BotaoIdentificar.Text = ocupado ? "Analisando…" : "Identificar espécie";
        AtualizarBotao();
    }

    private void AtualizarBotao() =>
        BotaoIdentificar.IsEnabled = _foto is not null && _servidorOk && !_ocupado;

    private void MostrarErro(string mensagem)
    {
        ErroTexto.Text = mensagem;
        ErroTexto.IsVisible = true;
    }

    private static string NomeCientifico(string especie) => especie.Replace('_', ' ');

    private static string Porcentagem(float valor) => valor.ToString("P1", PtBr);
}
