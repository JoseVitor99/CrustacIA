using System.Text.Json;
using CrustaIA.Core;
using Microsoft.Extensions.Options;
using Microsoft.ML;

namespace CrustaIA.Web;

public sealed class OpcoesModelo
{
    /// <summary>Pasta com modelo.zip e rotulos.json gerados pelo CrustaIA.Trainer.</summary>
    public string Pasta { get; set; } = "../../modelo";

    /// <summary>Abaixo disso, a resposta vem marcada como "confirmar com especialista".</summary>
    public float LimiarConfianca { get; set; } = 0.6f;
}

/// <summary>
/// Carrega a CNN treinada uma vez e responde às identificações.
/// PredictionEngine não é thread-safe, por isso o lock.
/// </summary>
public sealed class ClassificadorCrustaceos : IDisposable
{
    private readonly PredictionEngine<ModelInput, ModelOutput>? _motor;
    private readonly object _trava = new();

    public IReadOnlyList<string> Especies { get; } = [];
    public string? Erro { get; }
    public bool Disponivel => _motor is not null;

    public ClassificadorCrustaceos(IOptions<OpcoesModelo> opcoes, IWebHostEnvironment env, ILogger<ClassificadorCrustaceos> log)
    {
        var pasta = Path.GetFullPath(Path.Combine(env.ContentRootPath, opcoes.Value.Pasta));
        var arquivoModelo = Path.Combine(pasta, "modelo.zip");
        var arquivoRotulos = Path.Combine(pasta, "rotulos.json");

        if (!File.Exists(arquivoModelo) || !File.Exists(arquivoRotulos))
        {
            Erro = $"Modelo não encontrado em {pasta}. Rode o CrustaIA.Trainer primeiro (veja o README).";
            log.LogWarning("{Erro}", Erro);
            return;
        }

        try
        {
            var ml = new MLContext();
            var modelo = ml.Model.Load(arquivoModelo, out _);
            _motor = ml.Model.CreatePredictionEngine<ModelInput, ModelOutput>(modelo);
            Especies = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(arquivoRotulos)) ?? [];
            log.LogInformation("Modelo carregado de {Pasta} com {N} espécies", pasta, Especies.Count);
        }
        catch (Exception e)
        {
            Erro = $"Falha ao carregar o modelo: {e.Message}";
            log.LogError(e, "Falha ao carregar o modelo");
            _motor = null;
        }
    }

    public List<Candidato> Identificar(byte[] jpeg, int k = 3)
    {
        if (_motor is null)
            throw new InvalidOperationException(Erro);

        ModelOutput saida;
        lock (_trava)
            saida = _motor.Predict(new ModelInput { Image = jpeg });

        return Ranking.TopK(saida.Score, Especies, k);
    }

    public void Dispose() => _motor?.Dispose();
}
