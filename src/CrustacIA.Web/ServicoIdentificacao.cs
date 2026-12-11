using CrustacIA.Core;
using Microsoft.Extensions.Options;

namespace CrustacIA.Web;

public sealed class OpcoesModelo
{
    /// <summary>CNN base (MobileNetV2 em ONNX).</summary>
    public string Base { get; set; } = "../../modelo-base/mobilenetv2-features.onnx";

    /// <summary>Camada final gerada pelo CrustacIA.Trainer.</summary>
    public string Classificador { get; set; } = "../../modelo/classificador.json";
}

/// <summary>Carrega o modelo uma vez e identifica as fotos enviadas.</summary>
public sealed class ServicoIdentificacao : IDisposable
{
    private readonly ExtratorCaracteristicas? _extrator;

    public Identificador? Identificador { get; }
    public string? Erro { get; }
    public bool Disponivel => Identificador is not null;

    public ServicoIdentificacao(IOptions<OpcoesModelo> opcoes, IWebHostEnvironment env, ILogger<ServicoIdentificacao> log)
    {
        string Caminho(string p) => Path.GetFullPath(Path.Combine(env.ContentRootPath, p));
        var arquivoBase = Caminho(opcoes.Value.Base);
        var arquivoClassificador = Caminho(opcoes.Value.Classificador);

        try
        {
            if (!File.Exists(arquivoBase))
                throw new FileNotFoundException($"Modelo base não encontrado em {arquivoBase}.");
            if (!File.Exists(arquivoClassificador))
                throw new FileNotFoundException(
                    $"Classificador não encontrado em {arquivoClassificador}. Rode o CrustacIA.Trainer primeiro (veja o README).");

            var classificador = ClassificadorLinear.Carregar(arquivoClassificador);
            _extrator = ExtratorCaracteristicas.DeArquivo(arquivoBase);
            Identificador = new Identificador(_extrator, classificador);
            log.LogInformation("Modelo carregado: {N} espécies", classificador.Especies.Count);
        }
        catch (Exception e) when (e is FileNotFoundException or FormatException)
        {
            Erro = e.Message;
            log.LogWarning("{Erro}", Erro);
        }
    }

    public void Dispose() => _extrator?.Dispose();
}
