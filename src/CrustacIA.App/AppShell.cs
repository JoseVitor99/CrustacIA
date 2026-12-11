using CrustacIA.App.Paginas;
using Microsoft.Extensions.DependencyInjection;

namespace CrustacIA.App;

/// <summary>Navegação em abas: Identificar · Banco de fotos · Treinar.</summary>
public sealed class AppShell : Shell
{
    public AppShell(IServiceProvider servicos)
    {
        bool escuro = Application.Current?.RequestedTheme == AppTheme.Dark;
        var mare = Color.FromArgb(escuro ? "#5FB3AD" : "#0F5E63");

        // barra superior (telas Banco de fotos / Treinar / espécie)
        Shell.SetBackgroundColor(this, Color.FromArgb("#0F5E63"));
        Shell.SetForegroundColor(this, Colors.White);
        Shell.SetTitleColor(this, Colors.White);

        // abas
        Shell.SetTabBarBackgroundColor(this, Color.FromArgb(escuro ? "#1A2427" : "#FFFFFF"));
        Shell.SetTabBarForegroundColor(this, mare);
        Shell.SetTabBarTitleColor(this, mare);
        Shell.SetTabBarUnselectedColor(this, Color.FromArgb(escuro ? "#9AAEB0" : "#5F6F72"));

        Items.Add(new TabBar
        {
            Items =
            {
                Aba<MainPage>(servicos, "Identificar", "aba_identificar.png", "identificar"),
                Aba<BancoFotosPage>(servicos, "Banco de fotos", "aba_banco.png", "banco"),
                Aba<TreinoPage>(servicos, "Treinar", "aba_treinar.png", "treinar"),
            },
        });
    }

    private static ShellContent Aba<TPagina>(IServiceProvider servicos, string titulo, string icone, string rota)
        where TPagina : Page => new()
    {
        Title = titulo,
        Icon = icone,
        Route = rota,
        ContentTemplate = new DataTemplate(() => servicos.GetRequiredService<TPagina>()),
    };
}
