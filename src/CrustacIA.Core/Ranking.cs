namespace CrustacIA.Core;

public static class Ranking
{
    /// <summary>
    /// Ordena as probabilidades do modelo e devolve as <paramref name="k"/> espécies
    /// mais prováveis. <paramref name="especies"/> deve estar na mesma ordem do vetor Score.
    /// </summary>
    public static List<Candidato> TopK(float[] scores, IReadOnlyList<string> especies, int k = 3)
    {
        if (scores.Length != especies.Count)
            throw new ArgumentException(
                $"O modelo devolveu {scores.Length} probabilidades, mas há {especies.Count} espécies em rotulos.json.");

        return scores
            .Select((s, i) => new Candidato(especies[i], s))
            .OrderByDescending(c => c.Confianca)
            .Take(Math.Max(1, k))
            .ToList();
    }
}
