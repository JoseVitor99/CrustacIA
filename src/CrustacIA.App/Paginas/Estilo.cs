namespace CrustacIA.App.Paginas;

/// <summary>Cores e componentes comuns das telas feitas em C# (mesma paleta do App.xaml).</summary>
internal static class Estilo
{
    public static bool Escuro => Application.Current?.RequestedTheme == AppTheme.Dark;

    public static Color Fundo => Color.FromArgb(Escuro ? "#11191B" : "#F4F1EA");
    public static Color Texto => Color.FromArgb(Escuro ? "#E7EEEC" : "#1D2A2E");
    public static Color Suave => Color.FromArgb(Escuro ? "#9AAEB0" : "#5F6F72");
    public static Color Mare => Color.FromArgb(Escuro ? "#5FB3AD" : "#0F5E63");
    public static Color Coral => Color.FromArgb(Escuro ? "#E88A73" : "#C8553D");
    public static Color FundoAviso => Color.FromArgb(Escuro ? "#3A2520" : "#F8E1DA");
    public static Color FundoOk => Color.FromArgb(Escuro ? "#1F3A3B" : "#D7EBE9");

    private static T Recurso<T>(string chave) => (T)Application.Current!.Resources[chave];

    public static Border Cartao(View conteudo) => new() { Style = Recurso<Style>("Cartao"), Content = conteudo };

    public static Label Rotulo(string texto) => new() { Text = texto, Style = Recurso<Style>("Rotulo") };

    public static Label TextoSuave(string texto = "", double tamanho = 14) =>
        new() { Text = texto, FontSize = tamanho, TextColor = Suave };

    public static Button BotaoPrincipal(string texto, EventHandler aoClicar)
    {
        var b = new Button { Text = texto, Style = Recurso<Style>("BotaoPrincipal") };
        b.Clicked += aoClicar;
        return b;
    }

    public static Button BotaoSecundario(string texto, EventHandler aoClicar)
    {
        var b = new Button { Text = texto, Style = Recurso<Style>("BotaoSecundario") };
        b.Clicked += aoClicar;
        return b;
    }

    public static Border Aviso(string texto) => new()
    {
        Padding = new Thickness(12, 10),
        StrokeThickness = 0,
        BackgroundColor = FundoAviso,
        StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
        Content = new Label { Text = texto, FontSize = 14, TextColor = Coral },
    };
}
