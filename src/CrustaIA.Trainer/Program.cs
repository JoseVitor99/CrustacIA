using System.Globalization;
using System.Text;
using System.Text.Json;
using CrustaIA.Core;
using CrustaIA.Trainer;
using Microsoft.ML;
using Microsoft.ML.Vision;

Console.OutputEncoding = Encoding.UTF8;

// ---------- Argumentos ----------
var cfg = Argumentos.Ler(args);
if (cfg is null)
{
    Argumentos.MostrarAjuda();
    return 1;
}

var json = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
Directory.CreateDirectory(cfg.Saida);

// ---------- 1. Dataset ----------
Console.WriteLine($"[1/5] Lendo dataset em {cfg.Dados}");
var imagens = Dataset.Carregar(cfg.Dados);
if (imagens.Count == 0)
{
    Console.Error.WriteLine("Nenhuma imagem encontrada. Organize uma subpasta por espécie (veja o README).");
    return 1;
}
foreach (var g in imagens.GroupBy(i => i.Label))
    Console.WriteLine($"  {g.Key}: {g.Count()} imagens");

// ---------- 2. Padronização (mesmo tratamento que o app aplica às fotos) ----------
Console.WriteLine("[2/5] Padronizando fotos (rotação EXIF, até 1024 px, JPEG)");
var pastaImagens = Path.Combine(cfg.Saida, "_imagens");
if (Directory.Exists(pastaImagens))
    Directory.Delete(pastaImagens, recursive: true);
var padronizadas = await Preparo.NormalizarAsync(imagens, Path.Combine(pastaImagens, "padronizadas"));

// ---------- 3. Divisão estratificada + data augmentation (só treino) ----------
Console.WriteLine("[3/5] Dividindo em treino (70%), validação (15%) e teste (15%)");
var divisao = Dataset.DividirEstratificado(padronizadas, 0.15, 0.15, cfg.Semente);
foreach (var d in divisao.EspeciesDescartadas)
    Console.WriteLine($"  AVISO: espécie ignorada por ter poucas imagens (mínimo 5): {d}");
if (divisao.Treino.Select(i => i.Label).Distinct().Count() < 2)
{
    Console.Error.WriteLine("São necessárias pelo menos 2 espécies com 5+ imagens válidas cada.");
    return 1;
}
Console.WriteLine($"  treino={divisao.Treino.Count}  validação={divisao.Validacao.Count}  teste={divisao.Teste.Count}");

// Registro de qual foto caiu em qual conjunto (reprodutibilidade na dissertação)
await File.WriteAllLinesAsync(Path.Combine(cfg.Saida, "divisao.csv"),
    new[] { "conjunto;especie;arquivo" }
        .Concat(divisao.Treino.Select(i => $"treino;{i.Label};{i.ArquivoOriginal}"))
        .Concat(divisao.Validacao.Select(i => $"validacao;{i.Label};{i.ArquivoOriginal}"))
        .Concat(divisao.Teste.Select(i => $"teste;{i.Label};{i.ArquivoOriginal}")));

Console.WriteLine($"  Data augmentation: {cfg.Aumento} variações por foto, balancear={cfg.Balancear}");
var aumentadas = cfg.Aumento > 0 || cfg.Balancear
    ? await Preparo.AumentarAsync(divisao.Treino, Path.Combine(pastaImagens, "treino_aumentado"),
        cfg.Aumento, cfg.Balancear, cfg.Semente)
    : new List<ImagemRotulada>();
var treinoFinal = divisao.Treino.Concat(aumentadas).ToList();
Console.WriteLine($"  treino final: {treinoFinal.Count} imagens");

// ---------- 4. Treino da CNN ----------
Console.WriteLine($"[4/5] Treinando CNN ({cfg.Arquitetura}) — na primeira vez o modelo pré-treinado é baixado");
var ml = new MLContext(seed: cfg.Semente);

var resultado = Treinamento.Executar(ml, treinoFinal, divisao.Validacao, divisao.Teste,
    new OpcoesTreino(cfg.Arquitetura, cfg.Epocas, cfg.Lote, cfg.Taxa,
        Path.Combine(cfg.Saida, "_workspace"), cfg.Semente));

ml.Model.Save(resultado.Modelo, resultado.EsquemaEntrada, Path.Combine(cfg.Saida, "modelo.zip"));
await File.WriteAllTextAsync(Path.Combine(cfg.Saida, "rotulos.json"),
    JsonSerializer.Serialize(resultado.Especies, json));

// ---------- 5. Avaliação no teste ----------
Console.WriteLine("[5/5] Avaliando no conjunto de teste");
var metricas = RelatorioMetricas.Calcular(resultado.Especies,
    resultado.PrevisoesTeste.Select(p => (p.Label, p.PredictedLabelValue)));

var relatorio = metricas.FormatarTexto();
Console.WriteLine();
Console.WriteLine(relatorio);
await File.WriteAllTextAsync(Path.Combine(cfg.Saida, "relatorio.txt"), relatorio);
await File.WriteAllTextAsync(Path.Combine(cfg.Saida, "metricas.json"), JsonSerializer.Serialize(metricas, json));

// Erros para revisão pelo taxonomista (com o caminho da foto original)
var ci = CultureInfo.InvariantCulture;
var original = divisao.Teste.ToDictionary(i => i.ImagePath, i => i.ArquivoOriginal);
await File.WriteAllLinesAsync(Path.Combine(cfg.Saida, "erros_teste.csv"),
    new[] { "arquivo;especie_real;especie_prevista;confianca" }.Concat(
        resultado.PrevisoesTeste
            .Where(p => p.Label != p.PredictedLabelValue)
            .Select(p => $"{original.GetValueOrDefault(p.ImagePath, p.ImagePath)};{p.Label};{p.PredictedLabelValue};{p.Score.Max().ToString("0.000", ci)}")));

Console.WriteLine($"Pronto. Modelo e relatórios salvos em {Path.GetFullPath(cfg.Saida)}");
return 0;

// ---------- Leitura de argumentos ----------
internal sealed record Argumentos(
    string Dados, string Saida, ImageClassificationTrainer.Architecture Arquitetura,
    int Epocas, int Lote, float Taxa, int Aumento, bool Balancear, int Semente)
{
    public static Argumentos? Ler(string[] a)
    {
        string? dados = null;
        string saida = "modelo";
        var arq = ImageClassificationTrainer.Architecture.ResnetV250;
        int epocas = 100, lote = 10, aumento = 3, semente = 42;
        float taxa = 0.01f;
        bool balancear = true;

        try
        {
            for (int i = 0; i < a.Length; i++)
            {
                switch (a[i])
                {
                    case "--dados": dados = a[++i]; break;
                    case "--saida": saida = a[++i]; break;
                    case "--epocas": epocas = int.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--lote": lote = int.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--taxa": taxa = float.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--aumento": aumento = int.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--semente": semente = int.Parse(a[++i], CultureInfo.InvariantCulture); break;
                    case "--sem-balancear": balancear = false; break;
                    case "--arquitetura":
                        arq = a[++i].ToLowerInvariant() switch
                        {
                            "resnet50" => ImageClassificationTrainer.Architecture.ResnetV250,
                            "resnet101" => ImageClassificationTrainer.Architecture.ResnetV2101,
                            "mobilenet" => ImageClassificationTrainer.Architecture.MobilenetV2,
                            "inception" => ImageClassificationTrainer.Architecture.InceptionV3,
                            var x => throw new ArgumentException($"Arquitetura desconhecida: {x}"),
                        };
                        break;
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

        return dados is null ? null : new Argumentos(dados, saida, arq, epocas, lote, taxa, aumento, balancear, semente);
    }

    public static void MostrarAjuda() => Console.WriteLine("""
        Uso: dotnet run --project src/CrustaIA.Trainer -- --dados <pasta> [opções]

          --dados <pasta>        Pasta com uma subpasta por espécie (obrigatório)
          --saida <pasta>        Onde salvar o modelo e relatórios (padrão: modelo)
          --arquitetura <nome>   resnet50 (padrão) | resnet101 | mobilenet | inception
          --epocas <n>           Máximo de épocas (padrão: 100; para antes se estabilizar)
          --lote <n>             Tamanho do lote (padrão: 10)
          --taxa <x>             Taxa de aprendizado (padrão: 0.01)
          --aumento <n>          Variações geradas por foto de treino (padrão: 3; 0 desliga)
          --sem-balancear        Não equilibra espécies com poucas fotos
          --semente <n>          Semente aleatória para reprodutibilidade (padrão: 42)
        """);
}
