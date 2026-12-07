using CrustaIA.App.Services;

namespace CrustaIA.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddSingleton(FileSystem.Current);
        builder.Services.AddSingleton(MediaPicker.Default);
        builder.Services.AddSingleton(FilePicker.Default);
        builder.Services.AddSingleton<ServicoModelo>();
        builder.Services.AddTransient<MainPage>();

        return builder.Build();
    }
}
