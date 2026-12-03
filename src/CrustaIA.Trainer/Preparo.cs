using CrustaIA.Core;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace CrustaIA.Trainer;

public static class Preparo
{
    /// <summary>
    /// Converte cada foto para o mesmo padrão usado pelo app (ver <see cref="Imagem"/>).
    /// Arquivos corrompidos são pulados com aviso.
    /// </summary>
    public static async Task<List<ImagemRotulada>> NormalizarAsync(
        IReadOnlyList<ImagemRotulada> imagens, string pastaSaida)
    {
        var resultado = new List<ImagemRotulada>(imagens.Count);
        for (int i = 0; i < imagens.Count; i++)
        {
            var img = imagens[i];
            var destino = Path.Combine(pastaSaida, img.Label,
                $"{i:D5}_{Path.GetFileNameWithoutExtension(img.ImagePath)}.jpg");
            try
            {
                await Imagem.NormalizarArquivoAsync(img.ImagePath, destino);
                resultado.Add(new ImagemRotulada(destino, img.Label, img.ArquivoOriginal));
            }
            catch (ImageFormatException)
            {
                Console.WriteLine($"  AVISO: arquivo ignorado (não é imagem válida): {img.ImagePath}");
            }
        }
        return resultado;
    }

    /// <summary>
    /// Data augmentation: gera variações das fotos de TREINO (espelhamento, rotação,
    /// recorte, brilho e contraste). Com <paramref name="balancear"/>, as espécies com
    /// menos fotos recebem mais variações até todas chegarem ao mesmo total.
    /// Validação e teste nunca são aumentados, para não inflar as métricas.
    /// </summary>
    public static async Task<List<ImagemRotulada>> AumentarAsync(
        IReadOnlyList<ImagemRotulada> treino,
        string pastaSaida,
        int variacoesPorImagem,
        bool balancear,
        int semente)
    {
        var rng = new Random(semente);
        var grupos = treino.GroupBy(i => i.Label).ToList();
        int maiorEspecie = grupos.Max(g => g.Count());
        var geradas = new List<ImagemRotulada>();

        foreach (var grupo in grupos)
        {
            var originais = grupo.ToList();
            int alvoTotal = balancear
                ? maiorEspecie * (1 + variacoesPorImagem)
                : originais.Count * (1 + variacoesPorImagem);
            int aGerar = Math.Max(0, alvoTotal - originais.Count);

            for (int n = 0; n < aGerar; n++)
            {
                var origem = originais[n % originais.Count];
                var destino = Path.Combine(pastaSaida, grupo.Key,
                    $"{Path.GetFileNameWithoutExtension(origem.ImagePath)}_aug{n}.jpg");
                Directory.CreateDirectory(Path.GetDirectoryName(destino)!);

                using var img = await Image.LoadAsync(origem.ImagePath);
                Transformar(img, rng);
                await img.SaveAsJpegAsync(destino);
                geradas.Add(new ImagemRotulada(destino, grupo.Key, origem.ArquivoOriginal));
            }

            Console.WriteLine($"  {grupo.Key}: {originais.Count} originais + {aGerar} aumentadas");
        }

        return geradas;
    }

    private static void Transformar(Image img, Random rng)
    {
        float angulo = (float)(rng.NextDouble() * 30 - 15);      // -15° a +15°
        float brilho = (float)(0.8 + rng.NextDouble() * 0.4);      // 80% a 120%
        float contraste = (float)(0.8 + rng.NextDouble() * 0.4);
        double escala = 0.85 + rng.NextDouble() * 0.15;            // recorte mantém 85% a 100%
        bool espelhar = rng.Next(2) == 0;

        int w = Math.Max(1, (int)(img.Width * escala));
        int h = Math.Max(1, (int)(img.Height * escala));
        int ox = rng.Next(0, img.Width - w + 1);
        int oy = rng.Next(0, img.Height - h + 1);

        img.Mutate(x =>
        {
            x.Crop(new Rectangle(ox, oy, w, h));
            if (espelhar)
                x.Flip(FlipMode.Horizontal);
            x.Rotate(angulo).Brightness(brilho).Contrast(contraste);
        });
    }
}
