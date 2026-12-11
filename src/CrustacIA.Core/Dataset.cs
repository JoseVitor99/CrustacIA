namespace CrustacIA.Core;

/// <summary>
/// Lê o dataset organizado em pastas: cada subpasta é uma espécie.
///
///   dados/
///     Ucides_cordatus/       foto1.jpg, foto2.jpg ...
///     Macrobrachium_amazonicum/ ...
/// </summary>
public static class Dataset
{
    private static readonly HashSet<string> Extensoes =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".bmp", ".webp", ".tif", ".tiff" };

    public static List<ImagemRotulada> Carregar(string pasta)
    {
        if (!Directory.Exists(pasta))
            throw new DirectoryNotFoundException($"Pasta do dataset não encontrada: {pasta}");

        var imagens = new List<ImagemRotulada>();
        foreach (var pastaEspecie in Directory.GetDirectories(pasta).OrderBy(p => p, StringComparer.Ordinal))
        {
            var especie = Path.GetFileName(pastaEspecie);
            if (especie.StartsWith('_') || especie.StartsWith('.'))
                continue; // ignora pastas auxiliares, como _aumentadas

            imagens.AddRange(
                Directory.EnumerateFiles(pastaEspecie, "*", SearchOption.AllDirectories)
                    .Where(f => Extensoes.Contains(Path.GetExtension(f)))
                    .OrderBy(f => f, StringComparer.Ordinal)
                    .Select(f => new ImagemRotulada(Path.GetFullPath(f), especie)));
        }
        return imagens;
    }

    /// <summary>
    /// Divide em treino/validação/teste de forma estratificada: cada espécie
    /// aparece nos três conjuntos na mesma proporção. Espécies com menos de
    /// <paramref name="minimoPorEspecie"/> imagens são descartadas (com aviso).
    /// </summary>
    public static Divisao DividirEstratificado(
        IReadOnlyList<ImagemRotulada> imagens,
        double fracaoValidacao = 0.15,
        double fracaoTeste = 0.15,
        int semente = 42,
        int minimoPorEspecie = 5)
    {
        var rng = new Random(semente);
        var treino = new List<ImagemRotulada>();
        var validacao = new List<ImagemRotulada>();
        var teste = new List<ImagemRotulada>();
        var descartadas = new List<string>();

        foreach (var grupo in imagens.GroupBy(i => i.Label).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var lista = grupo.OrderBy(_ => rng.Next()).ToList();
            if (lista.Count < minimoPorEspecie)
            {
                descartadas.Add($"{grupo.Key} ({lista.Count} imagens)");
                continue;
            }

            int nTeste = Math.Max(1, (int)Math.Round(lista.Count * fracaoTeste));
            int nVal = Math.Max(1, (int)Math.Round(lista.Count * fracaoValidacao));

            teste.AddRange(lista.Take(nTeste));
            validacao.AddRange(lista.Skip(nTeste).Take(nVal));
            treino.AddRange(lista.Skip(nTeste + nVal));
        }

        return new Divisao(treino, validacao, teste, descartadas);
    }
}

public sealed record Divisao(
    List<ImagemRotulada> Treino,
    List<ImagemRotulada> Validacao,
    List<ImagemRotulada> Teste,
    List<string> EspeciesDescartadas);
