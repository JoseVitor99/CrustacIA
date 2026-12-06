using CrustaIA.App.Services;

namespace CrustaIA.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddSingleton(Preferences.Default);
        builder.Services.AddSingleton(MediaPicker.Default);
        builder.Services.AddSingleton<CrustaApiClient>();
        builder.Services.AddTransient<MainPage>();

        return builder.Build();
    }
}
