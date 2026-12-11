using CrustacIA.App.Paginas;
using CrustacIA.App.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrustacIA.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        // recursos do aparelho
        builder.Services.AddSingleton(FileSystem.Current);
        builder.Services.AddSingleton(MediaPicker.Default);
        builder.Services.AddSingleton(FilePicker.Default);
        builder.Services.AddSingleton(Share.Default);
        builder.Services.AddSingleton(DeviceDisplay.Current);

        // modelo, banco de fotos e treino (tudo no celular)
        builder.Services.AddSingleton<ServicoModelo>();
        builder.Services.AddSingleton<ServicoBanco>();
        builder.Services.AddSingleton<ServicoTreino>();

        // telas (uma instância por aba)
        builder.Services.AddSingleton<MainPage>();
        builder.Services.AddSingleton<BancoFotosPage>();
        builder.Services.AddSingleton<TreinoPage>();

        return builder.Build();
    }
}
