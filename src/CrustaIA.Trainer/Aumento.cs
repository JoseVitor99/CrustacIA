using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace CrustaIA.Trainer;

/// <summary>
/// Data augmentation: cria variações de uma foto de TREINO (recorte, espelhamento,
/// rotação, brilho e contraste), simulando fotos tiradas de jeitos diferentes em campo.
/// </summary>
public static class Aumento
{
    public static Image<Rgb24> Variar(Image<Rgb24> original, Random rng)
    {
        float angulo = (float)(rng.NextDouble() * 30 - 15);   // -15° a +15°
        float brilho = (float)(0.8 + rng.NextDouble() * 0.4);   // 80% a 120%
        float contraste = (float)(0.8 + rng.NextDouble() * 0.4);
        double escala = 0.8 + rng.NextDouble() * 0.2;           // recorte mantém 80% a 100%
        bool espelhar = rng.Next(2) == 0;

        int w = Math.Max(1, (int)(original.Width * escala));
        int h = Math.Max(1, (int)(original.Height * escala));
        int x0 = rng.Next(0, original.Width - w + 1);
        int y0 = rng.Next(0, original.Height - h + 1);

        return original.Clone(x =>
        {
            x.Crop(new Rectangle(x0, y0, w, h));
            if (espelhar)
                x.Flip(FlipMode.Horizontal);
            x.Rotate(angulo).Brightness(brilho).Contrast(contraste);
        });
    }
}
