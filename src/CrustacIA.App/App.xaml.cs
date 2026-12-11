namespace CrustacIA.App;

public partial class App : Application
{
    private readonly IServiceProvider _servicos;

    public App(IServiceProvider servicos)
    {
        InitializeComponent();
        _servicos = servicos;
    }

    // .NET 10: a janela principal é criada aqui (substitui o antigo MainPage)
    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new AppShell(_servicos));
}
