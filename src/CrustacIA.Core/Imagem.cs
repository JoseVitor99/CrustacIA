using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace CrustacIA.Core;

/// <summary>
/// Leitura de fotos e conversão para a entrada da CNN. É o MESMO código no
/// treinador, no app web e no aplicativo do celular, para a rede ver as imagens
/// sempre do mesmo jeito.
/// </summary>
public static class Imagem
{
    /// <summary>Tamanho de entrada da MobileNetV2.</summary>
    public const int Lado = 224;

    /// <summary>Lado maior das fotos guardadas no banco de fotos.</summary>
    public const int LadoArmazenamento = 1024;

    // Decodifica direto em tamanho reduzido: fotos de 12+ MP do celular ficam bem mais leves
    private static readonly DecoderOptions Decodificacao = new() { TargetSize = new Size(640, 640) };
    private static readonly DecoderOptions DecodificacaoArmazenamento =
        new() { TargetSize = new Size(LadoArmazenamento, LadoArmazenamento) };

    /// <summary>
    /// Abre a foto e corrige a rotação do celular (EXIF).
    /// Lança ImageFormatException se não for uma imagem válida.
    /// </summary>
    public static async Task<Image<Rgb24>> CarregarAsync(Stream entrada, CancellationToken ct = default)
    {
        var img = await Image.LoadAsync<Rgb24>(Decodificacao, entrada, ct);
        img.Mutate(x => x.AutoOrient());
        return img;
    }

    public static async Task<Image<Rgb24>> CarregarAsync(string caminho, CancellationToken ct = default)
    {
        await using var arquivo = File.OpenRead(caminho);
        return await CarregarAsync(arquivo, ct);
    }

    /// <summary>
    /// Guarda uma foto no banco de fotos: rotação corrigida, lado maior com até
    /// 1024 px, em JPEG. Economiza espaço no celular sem perder o que a CNN usa.
    /// Lança ImageFormatException se não for uma imagem válida.
    /// </summary>
    public static async Task SalvarPadronizadaAsync(Stream entrada, string destino, CancellationToken ct = default)
    {
        using var img = await Image.LoadAsync<Rgb24>(DecodificacaoArmazenamento, entrada, ct);
        img.Mutate(x => x.AutoOrient());
        if (img.Width > LadoArmazenamento || img.Height > LadoArmazenamento)
            img.Mutate(x => x.Resize(new ResizeOptions
            {
                Size = new Size(LadoArmazenamento, LadoArmazenamento),
                Mode = ResizeMode.Max,
            }));

        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        await img.SaveAsJpegAsync(destino, ct);
    }

    /// <summary>
    /// Recorta o centro (mantendo a proporção), reduz para 224×224 e normaliza.
    /// </summary>
    public static float[] ParaTensor(Image<Rgb24> img)
    {
        using var reduzida = img.Clone(x => x.Resize(new ResizeOptions
        {
            Size = new Size(Lado, Lado),
            Mode = ResizeMode.Crop,
            Sampler = KnownResamplers.Triangle, // bilinear
        }));

        var rgb = new byte[Lado * Lado * 3];
        reduzida.CopyPixelDataTo(rgb);
        return Preprocessamento.Normalizar(rgb, Lado, Lado);
    }
}
