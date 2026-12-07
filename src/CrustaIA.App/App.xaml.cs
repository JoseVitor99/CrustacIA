namespace CrustaIA.App;

public partial class App : Application
{
    public App(IServiceProvider servicos)
    {
        InitializeComponent();
        // criado depois do InitializeComponent para os estilos do App.xaml já estarem disponíveis
        MainPage = new AppShell(servicos);
    }
}
