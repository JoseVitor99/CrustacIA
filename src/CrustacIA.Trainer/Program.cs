using System.Diagnostics;
using System.Globalization;
using System.Text;
using CrustacIA.Core;

Console.OutputEncoding = Encoding.UTF8;

var cfg = Argumentos.Ler(args);
if (cfg is null)
{
    Argumentos.MostrarAjuda();
    return 1;
}
if (!File.Exists(cfg.Base))
{
    Console.Error.WriteLine($"Modelo base não encontrado: {cfg.Base}");
    return 1;
}
var relogio = Stopwatch.StartNew();

Console.WriteLine($"Lendo fotos em {cfg.Dados}");
var imagens = Dataset.Carregar(cfg.Dados);
foreach (var g in imagens.GroupBy(i => i.Label))
    Console.WriteLine($"  {g.Key}: {g.Count()} fotos");

using var extrator = ExtratorCaracteristicas.DeArquivo(cfg.Base);
var etapaAnterior = (EtapaTreino?)null;
var progresso = new ProgressoConsole(p =>
{
    if (p.Etapa != etapaAnterior)
    {
        Console.WriteLine($"[{(int)p.Etapa + 1}/4] {p.Etapa switch
        {
            EtapaTreino.LendoFotos => "Extraindo características com a MobileNetV2",
            EtapaTreino.GerandoVariacoes => "Gerando variações (data augmentation)",
            EtapaTreino.Treinando => "Treinando a camada final",
            _ => "Avaliando no conjunto de teste (fotos nunca vistas no treino)",
        }}");
        etapaAnterior = p.Etapa;
    }
    if (p.Etapa is EtapaTreino.LendoFotos or EtapaTreino.GerandoVariacoes && (p.Atual % 50 == 0 || p.Atual == p.Total))
        Console.WriteLine($"  {p.Atual}/{p.Total}");
});

ResultadoPipeline resultado;
try
{
    resultado = await PipelineTreino.ExecutarAsync(
        imagens, extrator,
        new OpcoesPipeline(cfg.Aumento, cfg.Balancear, cfg.Semente, cfg.Epocas, cfg.L2, cfg.Limiar),
        cache: null, progresso, msg => Console.WriteLine($"  {msg}"));
}
catch (ErroTreino e)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}

resultado.SalvarArquivos(cfg.Saida);
Console.WriteLine();
Console.WriteLine(resultado.Relatorio());
Console.WriteLine($"Pronto em {relogio.Elapsed.TotalMinutes:0.0} min.");
Console.WriteLine($"Modelo salvo em {Path.GetFullPath(Path.Combine(cfg.Saida, "classificador.json"))}");
Console.WriteLine("Recompile o CrustacIA.App para incluir o modelo no aplicativo, ou importe esse arquivo pelo próprio app.");
return 0;

/// <summary>IProgress síncrono (o Progress&lt;T&gt; padrão entrega fora de ordem no console).</summary>
internal sealed class ProgressoConsole(Action<ProgressoTreino> acao) : IProgress<ProgressoTreino>
{
    public void Report(ProgressoTreino valor) => acao(valor);
}

// ---------- Argumentos ----------
internal sealed record Argumentos(
    string Dados, string Saida, string Base, int Aumento, bool Balancear,
    int Semente, int Epocas, float L2, float Limiar)
{
    public static Argumentos? Ler(string[] a)
    {
        var raiz = RaizRepositorio();
        string dados = Path.Combine(raiz, "dados");
        string saida = Path.Combine(raiz, "modelo");
        string @base = Path.Combine(raiz, "modelo-base", "mobilenetv2-features.onnx");
        int aumento = 3, semente = 42, epocas = 300;
        float l2 = 0.001f, limiar = 0.6f;
        bool balancear = true;

        try
        {
            for (int i = 0; i < a.Length; i++)
            {
                switch (a[i])
                {
                    case "--dados": dados = a[++i]; break;
                    case "--saida": saida = a[++i]; break;
                    case "--base": @base = a[++i]; break;
                    case "--aumento": aumento = int.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--semente": semente = int.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--epocas": epocas = int.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--l2": l2 = float.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--limiar": limiar = float.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--sem-balancear": balancear = false; break;
                    case "-h" or "--ajuda": return null;
                    default: throw new ArgumentException($"Opção desconhecida: {a[i]}");
                }
            }
        }
        catch (Exception e) when (e is ArgumentException or FormatException or IndexOutOfRangeException)
        {
            Console.Error.WriteLine(e is IndexOutOfRangeException ? "Faltou o valor de uma opção." : e.Message);
            return null;
        }

        if (!Directory.Exists(dados))
        {
            Console.Error.WriteLine($"Pasta de fotos não encontrada: {Path.GetFullPath(dados)}");
            return null;
        }
        return new Argumentos(dados, saida, @base, aumento, balancear, semente, epocas, l2, limiar);
    }

    /// <summary>Pasta do repositório (a que contém modelo-base/), procurando a partir daqui para cima.</summary>
    private static string RaizRepositorio()
    {
        foreach (var inicio in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(inicio); dir is not null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "modelo-base")))
                    return dir.FullName;
        }
        return Directory.GetCurrentDirectory();
    }

    public static void MostrarAjuda() => Console.WriteLine("""
        Uso: dotnet run --project src/CrustacIA.Trainer -c Release -- [opções]

          --dados <pasta>     Fotos, uma subpasta por espécie (padrão: dados/ na raiz do projeto)
          --saida <pasta>     Onde salvar classificador.json e relatórios (padrão: modelo/)
          --base <arquivo>    CNN base em ONNX (padrão: modelo-base/mobilenetv2-features.onnx)
          --aumento <n>       Variações geradas por foto de treino (padrão: 3; 0 desliga)
          --sem-balancear     Não equilibra espécies com poucas fotos
          --epocas <n>        Máximo de épocas (padrão: 300; para antes se estabilizar)
          --l2 <x>            Regularização L2 (padrão: 0.001)
          --limiar <x>        Confiança mínima antes do aviso no app (padrão: 0.6)
          --semente <n>       Semente aleatória para reprodutibilidade (padrão: 42)
        """);
}
