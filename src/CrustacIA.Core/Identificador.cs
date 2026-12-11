using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace CrustacIA.Core;

/// <summary>
/// Junta as duas partes do modelo: CNN (características) + camada final (espécie).
/// É o que o app do celular e o app web usam para identificar uma foto.
/// </summary>
public sealed class Identificador(ExtratorCaracteristicas extrator, ClassificadorLinear classificador)
{
    public ClassificadorLinear Classificador { get; } = classificador;

    public List<Candidato> Identificar(Image<Rgb24> foto, int k = 3)
    {
        var caracteristicas = extrator.Extrair(Imagem.ParaTensor(foto));
        var probabilidades = Classificador.Probabilidades(caracteristicas);
        return Ranking.TopK(probabilidades, Classificador.Especies, k);
    }

    /// <summary>Lê a foto (JPG, PNG, WebP...) e identifica. Lança ImageFormatException se não for imagem.</summary>
    public async Task<List<Candidato>> IdentificarAsync(Stream foto, int k = 3, CancellationToken ct = default)
    {
        using var img = await Imagem.CarregarAsync(foto, ct);
        return Identificar(img, k);
    }
}
