using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace CrustaIA.Core;

/// <summary>
/// Padronização das fotos. É usada no treino E no app, para que a CNN veja as
/// imagens sempre do mesmo jeito: rotação do celular corrigida (EXIF), lado maior
/// com no máximo 1024 px e formato JPEG (aceita PNG, WebP, BMP, TIFF...).
/// Lança ImageFormatException se o arquivo não for uma imagem válida.
/// </summary>
public static class Imagem
{
    public const int LadoMaximo = 1024;

    public static async Task<byte[]> NormalizarAsync(Stream entrada, CancellationToken ct = default)
    {
        using var img = await Image.LoadAsync(entrada, ct);
        Padronizar(img);
        using var saida = new MemoryStream();
        await img.SaveAsJpegAsync(saida, ct);
        return saida.ToArray();
    }

    public static async Task NormalizarArquivoAsync(string origem, string destino, CancellationToken ct = default)
    {
        using var img = await Image.LoadAsync(origem, ct);
        Padronizar(img);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        await img.SaveAsJpegAsync(destino, ct);
    }

    private static void Padronizar(Image img) =>
        img.Mutate(x => x
            .AutoOrient()
            .Resize(new ResizeOptions { Size = new Size(LadoMaximo, LadoMaximo), Mode = ResizeMode.Max }));
}
