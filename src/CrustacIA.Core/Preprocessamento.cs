namespace CrustacIA.Core;

/// <summary>
/// Converte pixels RGB no tensor que a MobileNetV2 espera:
/// formato [1, 3, altura, largura] (canais separados), valores em 0..1
/// normalizados com a média e o desvio do ImageNet.
/// </summary>
public static class Preprocessamento
{
    public static readonly float[] Media = [0.485f, 0.456f, 0.406f];
    public static readonly float[] Desvio = [0.229f, 0.224f, 0.225f];

    /// <param name="rgb">Pixels intercalados R,G,B,R,G,B... linha por linha (largura × altura × 3 bytes).</param>
    public static float[] Normalizar(ReadOnlySpan<byte> rgb, int largura, int altura)
    {
        int pixels = largura * altura;
        if (rgb.Length != pixels * 3)
            throw new ArgumentException($"Esperava {pixels * 3} bytes RGB, recebi {rgb.Length}.");

        var tensor = new float[3 * pixels];
        for (int i = 0; i < pixels; i++)
        {
            for (int c = 0; c < 3; c++)
                tensor[c * pixels + i] = (rgb[i * 3 + c] / 255f - Media[c]) / Desvio[c];
        }
        return tensor;
    }
}
