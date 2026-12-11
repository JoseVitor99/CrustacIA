using System.Globalization;
using System.Text;

namespace CrustacIA.Core;

public sealed record MetricaClasse(
    string Especie, int Suporte, double Precisao, double Recall, double F1);

/// <summary>
/// Métricas do plano de trabalho: acurácia, precisão, recall (= sensibilidade),
/// F1-score e matriz de confusão. Calculadas aqui para não depender de detalhes
/// da API do ML.NET e para dar exatamente as fórmulas usadas na dissertação.
/// </summary>
public sealed class RelatorioMetricas
{
    public required IReadOnlyList<string> Especies { get; init; }
    public required int Total { get; init; }
    public required double Acuracia { get; init; }
    public required double PrecisaoMacro { get; init; }
    public required double RecallMacro { get; init; }
    public required double F1Macro { get; init; }
    public required IReadOnlyList<MetricaClasse> PorClasse { get; init; }

    /// <summary>Linha = espécie real, coluna = espécie prevista.</summary>
    public required int[][] MatrizConfusao { get; init; }

    public static RelatorioMetricas Calcular(
        IReadOnlyList<string> especies,
        IEnumerable<(string Real, string Previsto)> pares)
    {
        var indice = especies.Select((e, i) => (e, i)).ToDictionary(t => t.e, t => t.i);
        int n = especies.Count;
        var matriz = Enumerable.Range(0, n).Select(_ => new int[n]).ToArray();

        int total = 0;
        foreach (var (real, previsto) in pares)
        {
            if (!indice.TryGetValue(real, out var r))
                throw new ArgumentException($"Espécie real desconhecida: {real}");
            if (!indice.TryGetValue(previsto, out var p))
                throw new ArgumentException($"Espécie prevista desconhecida: {previsto}");
            matriz[r][p]++;
            total++;
        }

        var porClasse = new List<MetricaClasse>(n);
        int acertos = 0;
        for (int i = 0; i < n; i++)
        {
            int vp = matriz[i][i];
            int suporte = matriz[i].Sum();                 // tudo que era da espécie i
            int previstosI = matriz.Sum(linha => linha[i]); // tudo que o modelo chamou de i
            acertos += vp;

            double precisao = previstosI == 0 ? 0 : (double)vp / previstosI;
            double recall = suporte == 0 ? 0 : (double)vp / suporte;
            double f1 = precisao + recall == 0 ? 0 : 2 * precisao * recall / (precisao + recall);
            porClasse.Add(new MetricaClasse(especies[i], suporte, precisao, recall, f1));
        }

        // Média macro só sobre espécies presentes no conjunto avaliado
        var presentes = porClasse.Where(c => c.Suporte > 0).ToList();
        double Media(Func<MetricaClasse, double> f) => presentes.Count == 0 ? 0 : presentes.Average(f);

        return new RelatorioMetricas
        {
            Especies = especies,
            Total = total,
            Acuracia = total == 0 ? 0 : (double)acertos / total,
            PrecisaoMacro = Media(c => c.Precisao),
            RecallMacro = Media(c => c.Recall),
            F1Macro = Media(c => c.F1),
            PorClasse = porClasse,
            MatrizConfusao = matriz,
        };
    }

    public string ParaJson() =>
        System.Text.Json.JsonSerializer.Serialize(this, CoreJson.Default.RelatorioMetricas);

    public ResumoMetricas Resumo() => new(Total, Acuracia, F1Macro);

    /// <summary>Lê um metricas.json salvo por <see cref="ParaJson"/>.</summary>
    public static RelatorioMetricas? DeJson(string json)
    {
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize(json, CoreJson.Default.RelatorioMetricas);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public string FormatarTexto()
    {
        var ci = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"Imagens avaliadas: {Total}");
        sb.AppendLine($"Acurácia:         {Acuracia.ToString("P2", ci)}");
        sb.AppendLine($"Precisão (macro): {PrecisaoMacro.ToString("P2", ci)}");
        sb.AppendLine($"Recall (macro):   {RecallMacro.ToString("P2", ci)}   (recall = sensibilidade)");
        sb.AppendLine($"F1-score (macro): {F1Macro.ToString("P2", ci)}");
        sb.AppendLine();

        int largura = Math.Max(8, Especies.Max(e => e.Length));
        sb.AppendLine($"{"Espécie".PadRight(largura)}  Suporte  Precisão  Recall    F1");
        foreach (var c in PorClasse)
            sb.AppendLine(string.Format(ci, "{0}  {1,7}  {2,8:P1}  {3,6:P1}  {4,6:P1}",
                c.Especie.PadRight(largura), c.Suporte, c.Precisao, c.Recall, c.F1));
        sb.AppendLine();

        sb.AppendLine("Matriz de confusão (linha = real, coluna = prevista):");
        var abrev = Especies.Select((_, i) => $"[{i}]").ToList();
        sb.AppendLine($"{"".PadRight(largura + 6)}{string.Join("", abrev.Select(a => a.PadLeft(6)))}");
        for (int i = 0; i < Especies.Count; i++)
            sb.AppendLine($"{$"[{i}]".PadRight(5)} {Especies[i].PadRight(largura)}" +
                          string.Join("", MatrizConfusao[i].Select(v => v.ToString(ci).PadLeft(6))));
        return sb.ToString();
    }
}
