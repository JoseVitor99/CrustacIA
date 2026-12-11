using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace CrustacIA.Core;

/// <summary>
/// A CNN: MobileNetV2 pré-treinada no ImageNet, sem a última camada.
/// Recebe a foto (tensor 1×3×224×224) e devolve 1280 números que descrevem
/// formas, texturas e cores. É a parte "profunda" do modelo; a decisão da
/// espécie fica com o <see cref="ClassificadorLinear"/>.
/// Pode ser usada por várias threads ao mesmo tempo.
/// </summary>
public sealed class ExtratorCaracteristicas : IDisposable
{
    private readonly InferenceSession _sessao;
    private readonly string _entrada;

    public int Dimensao { get; }

    public ExtratorCaracteristicas(byte[] modeloOnnx)
    {
        _sessao = new InferenceSession(modeloOnnx);
        _entrada = _sessao.InputMetadata.Keys.First();

        // Descobre o tamanho do vetor rodando uma imagem vazia
        Dimensao = Extrair(new float[3 * Imagem.Lado * Imagem.Lado]).Length;
    }

    public static ExtratorCaracteristicas DeArquivo(string caminho) => new(File.ReadAllBytes(caminho));

    public float[] Extrair(float[] tensor)
    {
        var entrada = new DenseTensor<float>(tensor, new[] { 1, 3, Imagem.Lado, Imagem.Lado });
        using var resultado = _sessao.Run(new[] { NamedOnnxValue.CreateFromTensor(_entrada, entrada) });
        return resultado.First().AsEnumerable<float>().ToArray();
    }

    public void Dispose() => _sessao.Dispose();
}
