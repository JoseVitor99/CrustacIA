using System.Diagnostics;
using System.Globalization;
using System.Text;
using CrustaIA.Core;
using CrustaIA.Trainer;
using SixLabors.ImageSharp;

Console.OutputEncoding = Encoding.UTF8;
var ci = CultureInfo.InvariantCulture;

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
Directory.CreateDirectory(cfg.Saida);
var relogio = Stopwatch.StartNew();

// ---------- 1. Dataset ----------
Console.WriteLine($"[1/5] Lendo dataset em {cfg.Dados}");
var imagens = Dataset.Carregar(cfg.Dados);
if (imagens.Count == 0)
{
    Console.Error.WriteLine("Nenhuma imagem encontrada. Crie uma subpasta por espécie com as fotos dentro (veja o README).");
    return 1;
}
foreach (var g in imagens.GroupBy(i => i.Label))
    Console.WriteLine($"  {g.Key}: {g.Count()} imagens");

// ---------- 2. CNN: características de todas as fotos ----------
Console.WriteLine($"[2/5] Extraindo características com a MobileNetV2 ({Path.GetFileName(cfg.Base)})");
using var extrator = ExtratorCaracteristicas.DeArquivo(cfg.Base);
var caracteristicas = new Dictionary<string, float[]>();
var validas = new List<ImagemRotulada>();
for (int i = 0; i < imagens.Count; i++)
{
    var img = imagens[i];
    try
    {
        using var foto = await Imagem.CarregarAsync(img.ImagePath);
        caracteristicas[img.ImagePath] = extrator.Extrair(Imagem.ParaTensor(foto));
        validas.Add(img);
    }
    catch (Exception e) when (e is ImageFormatException or IOException)
    {
        Console.WriteLine($"  AVISO: arquivo ignorado (não é imagem válida): {img.ImagePath}");
    }
    if ((i + 1) % 50 == 0 || i + 1 == imagens.Count)
        Console.WriteLine($"  {i + 1}/{imagens.Count}");
}

// ---------- 3. Divisão estratificada + data augmentation ----------
Console.WriteLine("[3/5] Dividindo em treino (70%), validação (15%) e teste (15%)");
var divisao = Dataset.DividirEstratificado(validas, 0.15, 0.15, cfg.Semente);
foreach (var d in divisao.EspeciesDescartadas)
    Console.WriteLine($"  AVISO: espécie ignorada por ter poucas imagens (mínimo 5): {d}");

var especies = divisao.Treino.Select(i => i.Label).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
if (especies.Count < 2)
{
    Console.Error.WriteLine("São necessárias pelo menos 2 espécies com 5 ou mais imagens válidas cada.");
    return 1;
}
Console.WriteLine($"  treino={divisao.Treino.Count}  validação={divisao.Validacao.Count}  teste={divisao.Teste.Count}");

await File.WriteAllLinesAsync(Path.Combine(cfg.Saida, "divisao.csv"),
    new[] { "conjunto;especie;arquivo" }
        .Concat(divisao.Treino.Select(i => $"treino;{i.Label};{i.ImagePath}"))
        .Concat(divisao.Validacao.Select(i => $"validacao;{i.Label};{i.ImagePath}"))
        .Concat(divisao.Teste.Select(i => $"teste;{i.Label};{i.ImagePath}")));

Amostra ParaAmostra(ImagemRotulada i) => new(caracteristicas[i.ImagePath], especies.IndexOf(i.Label));
var treino = divisao.Treino.Select(ParaAmostra).ToList();

Console.WriteLine($"  Data augmentation: {cfg.Aumento} variações por foto, balancear={cfg.Balancear}");
var rng = new Random(cfg.Semente);
var grupos = divisao.Treino.GroupBy(i => i.Label).ToList();
int maior = grupos.Max(g => g.Count());
foreach (var grupo in grupos)
{
    var originais = grupo.ToList();
    int alvo = (cfg.Balancear ? maior : originais.Count) * (1 + cfg.Aumento);
    int gerar = Math.Max(0, alvo - originais.Count);
    for (int n = 0; n < gerar; n++)
    {
        using var foto = await Imagem.CarregarAsync(originais[n % originais.Count].ImagePath);
        using var variacao = Aumento.Variar(foto, rng);
        treino.Add(new Amostra(extrator.Extrair(Imagem.ParaTensor(variacao)), especies.IndexOf(grupo.Key)));
    }
    Console.WriteLine($"  {grupo.Key}: {originais.Count} originais + {gerar} variações");
}

// ---------- 4. Treino da camada final ----------
Console.WriteLine($"[4/5] Treinando a camada final ({treino.Count} exemplos, {especies.Count} espécies)");
var resultado = TreinoClassificador.Treinar(
    especies,
    treino,
    divisao.Validacao.Select(ParaAmostra).ToList(),
    new OpcoesTreino(EpocasMaximas: cfg.Epocas, L2: cfg.L2, Semente: cfg.Semente),
    msg => Console.WriteLine($"  {msg}"));
Console.WriteLine($"  melhor época: {resultado.MelhorEpoca} (acurácia na validação {resultado.AcuraciaValidacao.ToString("P1", ci)})");

// ---------- 5. Avaliação no teste ----------
Console.WriteLine("[5/5] Avaliando no conjunto de teste (fotos nunca vistas no treino)");
var modelo = resultado.Modelo;
modelo.LimiarConfianca = cfg.Limiar;

var previsoes = divisao.Teste.Select(i =>
{
    var p = modelo.Probabilidades(caracteristicas[i.ImagePath]);
    var melhor = Ranking.TopK(p, especies, 1)[0];
    return (Imagem: i, Previsto: melhor.Especie, Confianca: melhor.Confianca);
}).ToList();

var metricas = RelatorioMetricas.Calcular(especies, previsoes.Select(p => (p.Imagem.Label, p.Previsto)));
modelo.Teste = metricas.Resumo();

var arquivoModelo = Path.Combine(cfg.Saida, "classificador.json");
modelo.Salvar(arquivoModelo);
var relatorio = metricas.FormatarTexto();
await File.WriteAllTextAsync(Path.Combine(cfg.Saida, "relatorio.txt"), relatorio);
await File.WriteAllTextAsync(Path.Combine(cfg.Saida, "metricas.json"), metricas.ParaJson());
await File.WriteAllLinesAsync(Path.Combine(cfg.Saida, "erros_teste.csv"),
    new[] { "arquivo;especie_real;especie_prevista;confianca" }.Concat(
        previsoes.Where(p => p.Imagem.Label != p.Previsto)
                 .Select(p => $"{p.Imagem.ImagePath};{p.Imagem.Label};{p.Previsto};{p.Confianca.ToString("0.000", ci)}")));

Console.WriteLine();
Console.WriteLine(relatorio);
Console.WriteLine($"Pronto em {relogio.Elapsed.TotalMinutes:0.0} min.");
Console.WriteLine($"Modelo salvo em {Path.GetFullPath(arquivoModelo)}");
Console.WriteLine("Recompile o CrustaIA.App para incluir o modelo no aplicativo, ou importe esse arquivo pelo próprio app.");
return 0;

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
        Uso: dotnet run --project src/CrustaIA.Trainer -c Release -- [opções]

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
