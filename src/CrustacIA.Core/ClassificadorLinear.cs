using System.Text.Json;
using System.Text.Json.Serialization;

namespace CrustacIA.Core;

/// <summary>Resumo das métricas no conjunto de teste, gravado junto com o modelo.</summary>
public sealed record ResumoMetricas(int Imagens, double Acuracia, double F1Macro);

/// <summary>
/// Camada final da CNN, treinada com as suas espécies (regressão logística
/// multinomial / softmax sobre as 1280 características da MobileNetV2).
/// Fica num arquivo classificador.json pequeno, que vai dentro do aplicativo.
/// </summary>
public sealed class ClassificadorLinear
{
    public const string FormatoAtual = "crustacia-classificador-v1";

    /// <summary>Formato idêntico, gravado antes de o app se chamar CrustacIA: continua aceito.</summary>
    private const string FormatoAntigo = "crustaia-classificador-v1";

    public string Formato { get; init; } = FormatoAtual;
    public string ModeloBase { get; init; } = "mobilenetv2-12 (ONNX Model Zoo, ImageNet), 1280 características";
    public required List<string> Especies { get; init; }
    public required int Dimensao { get; init; }

    /// <summary>Média e desvio de cada característica no treino (padronização z-score).</summary>
    public required float[] Media { get; init; }
    public required float[] Desvio { get; init; }

    /// <summary>Pesos [espécie][característica] e viés [espécie].</summary>
    public required float[][] Pesos { get; init; }
    public required float[] Vies { get; init; }

    /// <summary>Abaixo disso o app avisa para confirmar com especialista.</summary>
    public float LimiarConfianca { get; set; } = 0.6f;

    public DateTime CriadoEm { get; init; } = DateTime.Now;
    public ResumoMetricas? Teste { get; set; }

    /// <summary>Probabilidade de cada espécie (mesma ordem de <see cref="Especies"/>), somando 1.</summary>
    public float[] Probabilidades(ReadOnlySpan<float> caracteristicas)
    {
        if (caracteristicas.Length != Dimensao)
            throw new ArgumentException(
                $"O classificador espera {Dimensao} características e recebeu {caracteristicas.Length}. " +
                "Ele foi treinado com outro modelo base?");

        var x = new float[Dimensao];
        for (int d = 0; d < Dimensao; d++)
            x[d] = (caracteristicas[d] - Media[d]) / Desvio[d];

        var z = new float[Especies.Count];
        for (int c = 0; c < z.Length; c++)
        {
            double soma = Vies[c];
            var w = Pesos[c];
            for (int d = 0; d < Dimensao; d++)
                soma += w[d] * x[d];
            z[c] = (float)soma;
        }
        Softmax(z);
        return z;
    }

    internal static void Softmax(Span<float> z)
    {
        float max = float.NegativeInfinity;
        foreach (var v in z) max = Math.Max(max, v);
        double total = 0;
        for (int i = 0; i < z.Length; i++)
        {
            z[i] = MathF.Exp(z[i] - max);
            total += z[i];
        }
        for (int i = 0; i < z.Length; i++)
            z[i] = (float)(z[i] / total);
    }

    // ---------- JSON ----------

    public string ParaJson() => JsonSerializer.Serialize(this, CoreJson.Default.ClassificadorLinear);

    public void Salvar(string caminho) => File.WriteAllText(caminho, ParaJson());

    /// <summary>Lê e confere o arquivo. Lança FormatException com mensagem legível se estiver errado.</summary>
    public static ClassificadorLinear DeJson(string json)
    {
        ClassificadorLinear? c;
        try
        {
            c = JsonSerializer.Deserialize(json, CoreJson.Default.ClassificadorLinear);
        }
        catch (JsonException e)
        {
            throw new FormatException("O arquivo não é um classificador do CrustacIA válido.", e);
        }

        if (c is null || (c.Formato != FormatoAtual && c.Formato != FormatoAntigo))
            throw new FormatException("O arquivo não é um classificador do CrustacIA (formato desconhecido).");

        int n = c.Especies.Count;
        bool consistente = n >= 2
            && c.Media.Length == c.Dimensao && c.Desvio.Length == c.Dimensao
            && c.Pesos.Length == n && c.Vies.Length == n
            && c.Pesos.All(p => p.Length == c.Dimensao)
            && c.Desvio.All(v => v > 0);
        if (!consistente)
            throw new FormatException("O classificador está incompleto ou corrompido.");
        return c;
    }

    public static ClassificadorLinear Carregar(string caminho) => DeJson(File.ReadAllText(caminho));
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false)]
[JsonSerializable(typeof(ClassificadorLinear))]
[JsonSerializable(typeof(RelatorioMetricas))]
internal sealed partial class CoreJson : JsonSerializerContext;
