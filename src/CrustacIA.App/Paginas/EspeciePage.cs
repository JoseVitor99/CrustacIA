using CrustacIA.App.Services;

namespace CrustacIA.App.Paginas;

/// <summary>Fotos de uma espécie: tirar em sequência, trazer da galeria, excluir, renomear.</summary>
public sealed class EspeciePage : ContentPage
{
    private readonly ServicoBanco _banco;
    private readonly IMediaPicker _camera;
    private readonly IFilePicker _seletor;
    private string _especie;

    private readonly Label _resumo = Estilo.TextoSuave();
    private readonly Label _status = Estilo.TextoSuave(tamanho: 13);
    private readonly CollectionView _grade;

    public EspeciePage(ServicoBanco banco, IMediaPicker camera, IFilePicker seletor, string especie)
    {
        _banco = banco;
        _camera = camera;
        _seletor = seletor;
        _especie = especie;

        BackgroundColor = Estilo.Fundo;
        ToolbarItems.Add(new ToolbarItem("Renomear", null, AoRenomear, ToolbarItemOrder.Secondary));
        ToolbarItems.Add(new ToolbarItem("Excluir espécie", null, AoExcluirEspecie, ToolbarItemOrder.Secondary));

        _grade = new CollectionView
        {
            SelectionMode = SelectionMode.Single,
            ItemsLayout = new GridItemsLayout(3, ItemsLayoutOrientation.Vertical)
            {
                HorizontalItemSpacing = 4,
                VerticalItemSpacing = 4,
            },
            ItemTemplate = new DataTemplate(() =>
            {
                var img = new Image { Aspect = Aspect.AspectFill, HeightRequest = 115 };
                img.SetBinding(Image.SourceProperty, nameof(FotoBanco.Imagem));
                return img;
            }),
            EmptyView = new Label
            {
                Text = "Nenhuma foto ainda.\nUse os botões acima para adicionar.",
                HorizontalTextAlignment = TextAlignment.Center,
                TextColor = Estilo.Suave,
                Margin = new Thickness(20, 40),
            },
            Margin = new Thickness(12, 0),
        };
        _grade.SelectionChanged += AoTocarFoto;

        var botoes = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) },
            ColumnSpacing = 10,
        };
        botoes.Add(Estilo.BotaoPrincipal("📷 Tirar fotos", AoTirarFotos), 0);
        botoes.Add(Estilo.BotaoSecundario("🖼️ Da galeria", AoEscolherDaGaleria), 1);

        var topo = new VerticalStackLayout
        {
            Spacing = 10,
            Padding = new Thickness(16, 12, 16, 10),
            Children =
            {
                _resumo,
                botoes,
                _status,
                Estilo.TextoSuave("Dica: fotografe o animal centralizado, com fundo e vista parecidos. Toque numa foto para excluí-la.", 12),
            },
        };

        var layout = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
        };
        layout.Add(topo, 0, 0);
        layout.Add(_grade, 0, 1);
        Content = layout;

        Recarregar();
    }

    private void Recarregar()
    {
        Title = _especie.Replace('_', ' ');
        var fotos = _banco.Fotos(_especie);
        _grade.ItemsSource = fotos;
        int faltam = ResumoEspecie.MinimoParaTreinar - fotos.Count;
        _resumo.Text = faltam > 0
            ? $"{fotos.Count} fotos · adicione mais {faltam} para esta espécie entrar no treino"
            : $"{fotos.Count} fotos · pronta para o treino (quanto mais, melhor)";
    }

    // ---------- Adicionar ----------

    private async void AoTirarFotos(object? sender, EventArgs e)
    {
        if (!_camera.IsCaptureSupported)
        {
            await DisplayAlertAsync("Câmera", "Este aparelho não tem câmera disponível. Use a galeria.", "OK");
            return;
        }

        int salvas = 0;
        try
        {
            while (true)
            {
                var foto = await _camera.CapturePhotoAsync();
                if (foto is null)
                    break; // cancelou a câmera

                await using (var stream = await foto.OpenReadAsync())
                    await _banco.AdicionarFotoAsync(_especie, stream);
                salvas++;
                Recarregar();
                _status.Text = $"{salvas} foto(s) salva(s) agora.";

                if (!await DisplayAlertAsync("Foto salva", "Tirar outra foto desta espécie?", "Tirar outra", "Concluir"))
                    break;
            }
        }
        catch (PermissionException)
        {
            await DisplayAlertAsync("Permissão negada", "Libere o acesso à câmera nas configurações do Android.", "OK");
        }
        catch (SixLabors.ImageSharp.ImageFormatException)
        {
            await DisplayAlertAsync("Erro", "Não foi possível ler a foto tirada.", "OK");
        }
    }

    private async void AoEscolherDaGaleria(object? sender, EventArgs e)
    {
        IEnumerable<FileResult?>? escolhidas;
        try
        {
            escolhidas = await _seletor.PickMultipleAsync(new PickOptions
            {
                PickerTitle = "Escolha as fotos",
                FileTypes = FilePickerFileType.Images,
            });
        }
        catch (PermissionException)
        {
            await DisplayAlertAsync("Permissão negada", "Libere o acesso às fotos nas configurações do Android.", "OK");
            return;
        }
        var lista = escolhidas?.OfType<FileResult>().ToList() ?? [];
        if (lista.Count == 0)
            return;

        int salvas = 0, falhas = 0;
        foreach (var arquivo in lista)
        {
            _status.Text = $"Adicionando {salvas + falhas + 1} de {lista.Count}…";
            try
            {
                await using var stream = await arquivo.OpenReadAsync();
                await Task.Run(() => _banco.AdicionarFotoAsync(_especie, stream));
                salvas++;
            }
            catch (SixLabors.ImageSharp.ImageFormatException)
            {
                falhas++;
            }
        }
        Recarregar();
        _status.Text = $"{salvas} foto(s) adicionada(s)" + (falhas > 0 ? $", {falhas} ignorada(s) (não eram imagens)." : ".");
    }

    // ---------- Excluir / renomear ----------

    private async void AoTocarFoto(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not FotoBanco foto)
            return;
        _grade.SelectedItem = null;

        var acao = await DisplayActionSheetAsync("Foto", "Cancelar", "Excluir foto");
        if (acao == "Excluir foto")
        {
            _banco.ExcluirFoto(foto.Caminho);
            Recarregar();
        }
    }

    private async void AoRenomear()
    {
        var novo = await DisplayPromptAsync("Renomear espécie", "Novo nome científico:", "Salvar", "Cancelar",
            maxLength: 80, initialValue: _especie.Replace('_', ' '));
        if (string.IsNullOrWhiteSpace(novo))
            return;
        try
        {
            _especie = _banco.RenomearEspecie(_especie, novo);
            Recarregar();
            await DisplayAlertAsync("Renomeada", "Treine o modelo de novo para o novo nome aparecer nas identificações.", "OK");
        }
        catch (ArgumentException ex)
        {
            await DisplayAlertAsync("Nome inválido", ex.Message, "OK");
        }
    }

    private async void AoExcluirEspecie()
    {
        int n = _banco.Fotos(_especie).Count;
        bool confirmar = await DisplayAlertAsync("Excluir espécie",
            $"Apagar \"{_especie.Replace('_', ' ')}\" e suas {n} fotos do celular? Isso não pode ser desfeito.",
            "Excluir", "Cancelar");
        if (!confirmar)
            return;
        _banco.ExcluirEspecie(_especie);
        await Navigation.PopAsync();
    }
}
