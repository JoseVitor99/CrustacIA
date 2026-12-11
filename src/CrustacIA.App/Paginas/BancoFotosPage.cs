using CrustacIA.App.Services;

namespace CrustacIA.App.Paginas;

/// <summary>
/// Aba "Banco de fotos": lista as espécies cadastradas no celular.
/// Tocar numa espécie abre as fotos dela.
/// </summary>
public sealed class BancoFotosPage : ContentPage
{
    private readonly ServicoBanco _banco;
    private readonly IMediaPicker _camera;
    private readonly IFilePicker _seletor;
    private readonly IShare _compartilhar;
    private readonly IFileSystem _arquivos;

    private readonly Label _resumo = Estilo.TextoSuave();
    private readonly CollectionView _lista;
    private readonly ActivityIndicator _ocupado = new() { IsVisible = false, IsRunning = false };

    public BancoFotosPage(ServicoBanco banco, IMediaPicker camera, IFilePicker seletor, IShare compartilhar, IFileSystem arquivos)
    {
        _banco = banco;
        _camera = camera;
        _seletor = seletor;
        _compartilhar = compartilhar;
        _arquivos = arquivos;

        Title = "Banco de fotos";
        BackgroundColor = Estilo.Fundo;

        _lista = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemsLayout = new LinearItemsLayout(ItemsLayoutOrientation.Vertical) { ItemSpacing = 10 },
            ItemTemplate = new DataTemplate(CriarItem),
            EmptyView = new Label
            {
                Text = "Nenhuma espécie ainda.\nToque em \"+ Nova espécie\" para começar.",
                HorizontalTextAlignment = TextAlignment.Center,
                TextColor = Estilo.Suave,
                Margin = new Thickness(20, 40),
            },
        };
        _lista.SelectionChanged += AoEscolherEspecie;

        var topo = new VerticalStackLayout
        {
            Spacing = 10,
            Padding = new Thickness(16, 16, 16, 6),
            Children =
            {
                _resumo,
                Estilo.BotaoPrincipal("+ Nova espécie", AoNovaEspecie),
            },
        };

        var botoes = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
        };
        botoes.Add(Estilo.BotaoSecundario("Exportar .zip", AoExportar), 0);
        botoes.Add(Estilo.BotaoSecundario("Importar .zip", AoImportar), 1);

        var rodape = new VerticalStackLayout
        {
            Spacing = 8,
            Padding = new Thickness(16, 6, 16, 16),
            Children = { _ocupado, botoes },
        };

        var layout = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(GridLength.Star),
                new RowDefinition(GridLength.Auto),
            },
        };
        layout.Add(topo, 0, 0);
        _lista.Margin = new Thickness(16, 0);
        layout.Add(_lista, 0, 1);
        layout.Add(rodape, 0, 2);
        Content = layout;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Recarregar();
    }

    private void Recarregar()
    {
        var especies = _banco.ListarEspecies();
        _lista.ItemsSource = especies;
        int fotos = especies.Sum(e => e.Quantidade);
        int prontas = especies.Count(e => e.Quantidade >= ResumoEspecie.MinimoParaTreinar);
        _resumo.Text = $"{especies.Count} espécies · {fotos} fotos · {prontas} prontas para treinar (5+ fotos)";
    }

    private static View CriarItem()
    {
        var capa = new Image { WidthRequest = 64, HeightRequest = 64, Aspect = Aspect.AspectFill };
        capa.SetBinding(Image.SourceProperty, nameof(ResumoEspecie.CapaImagem));

        var nome = new Label { FontSize = 17, FontAttributes = FontAttributes.Italic | FontAttributes.Bold, TextColor = Estilo.Texto };
        nome.SetBinding(Label.TextProperty, nameof(ResumoEspecie.Exibicao));

        var descricao = new Label { FontSize = 13, TextColor = Estilo.Suave };
        descricao.SetBinding(Label.TextProperty, nameof(ResumoEspecie.Descricao));

        var linha = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 12,
        };
        linha.Add(new Border
        {
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
            BackgroundColor = Estilo.Fundo,
            WidthRequest = 64,
            HeightRequest = 64,
            Content = capa,
        }, 0);
        linha.Add(new VerticalStackLayout
        {
            VerticalOptions = LayoutOptions.Center,
            Spacing = 2,
            Children = { nome, descricao },
        }, 1);

        var cartao = Estilo.Cartao(linha);
        cartao.Padding = new Thickness(10);
        return cartao;
    }

    private async void AoEscolherEspecie(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not ResumoEspecie especie)
            return;
        _lista.SelectedItem = null;
        await Navigation.PushAsync(new EspeciePage(_banco, _camera, _seletor, especie.Nome));
    }

    private async void AoNovaEspecie(object? sender, EventArgs e)
    {
        var nome = await DisplayPromptAsync("Nova espécie", "Nome científico (ex.: Ucides cordatus):",
            "Criar", "Cancelar", placeholder: "Gênero espécie", maxLength: 80, keyboard: Keyboard.Text);
        if (string.IsNullOrWhiteSpace(nome))
            return;
        try
        {
            var criada = _banco.CriarEspecie(nome);
            Recarregar();
            await Navigation.PushAsync(new EspeciePage(_banco, _camera, _seletor, criada));
        }
        catch (ArgumentException ex)
        {
            await DisplayAlertAsync("Nome inválido", ex.Message, "OK");
        }
    }

    private async void AoExportar(object? sender, EventArgs e)
    {
        if (_banco.TotalFotos() == 0)
        {
            await DisplayAlertAsync("Banco vazio", "Ainda não há fotos para exportar.", "OK");
            return;
        }
        Ocupado(true);
        try
        {
            var arquivo = await Task.Run(() => _banco.ExportarZip(_arquivos.CacheDirectory));
            await _compartilhar.RequestAsync(new ShareFileRequest
            {
                Title = "Fotos do CrustacIA",
                File = new ShareFile(arquivo),
            });
        }
        finally
        {
            Ocupado(false);
        }
    }

    private async void AoImportar(object? sender, EventArgs e)
    {
        var arquivo = await _seletor.PickAsync(new PickOptions { PickerTitle = "Escolha o .zip com as pastas das espécies" });
        if (arquivo is null)
            return;

        Ocupado(true);
        try
        {
            await using var stream = await arquivo.OpenReadAsync();
            var (fotos, ignoradas) = await Task.Run(() => _banco.ImportarZipAsync(stream));
            Recarregar();
            await DisplayAlertAsync("Importação concluída",
                $"{fotos} fotos importadas." + (ignoradas > 0 ? $" {ignoradas} arquivos ignorados." : string.Empty), "OK");
        }
        catch (InvalidDataException)
        {
            await DisplayAlertAsync("Arquivo inválido", "Escolha um arquivo .zip com uma pasta por espécie.", "OK");
        }
        finally
        {
            Ocupado(false);
        }
    }

    private void Ocupado(bool ocupado) => _ocupado.IsVisible = _ocupado.IsRunning = ocupado;
}
