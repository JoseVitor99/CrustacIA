namespace CrustacIA.Core;

/// <summary>Uma imagem já convertida em características, com o índice da espécie.</summary>
public sealed record Amostra(float[] Caracteristicas, int Especie);

public sealed record OpcoesTreino(
    int EpocasMaximas = 300,
    int Paciencia = 25,
    float TaxaAprendizado = 0.001f,
    float L2 = 0.001f,
    int TamanhoLote = 32,
    int Semente = 42);

public sealed record ResultadoTreino(
    ClassificadorLinear Modelo,
    int MelhorEpoca,
    double PerdaValidacao,
    double AcuraciaValidacao);

/// <summary>
/// Treina a camada final (regressão softmax com regularização L2) usando o
/// otimizador Adam em mini-lotes. Para quando a perda na validação deixa de
/// cair por <see cref="OpcoesTreino.Paciencia"/> épocas (early stopping) e
/// devolve os pesos da melhor época. Implementação própria, sem bibliotecas.
/// </summary>
public static class TreinoClassificador
{
    public static ResultadoTreino Treinar(
        IReadOnlyList<string> especies,
        IReadOnlyList<Amostra> treino,
        IReadOnlyList<Amostra> validacao,
        OpcoesTreino op,
        Action<string>? log = null,
        Action<int>? epocaConcluida = null,
        CancellationToken ct = default)
    {
        if (treino.Count == 0) throw new ArgumentException("Conjunto de treino vazio.");
        if (validacao.Count == 0) throw new ArgumentException("Conjunto de validação vazio.");

        int C = especies.Count;
        int D = treino[0].Caracteristicas.Length;

        // ---- padronização (z-score) com estatísticas do TREINO ----
        var media = new float[D];
        var desvio = new float[D];
        foreach (var a in treino)
            for (int d = 0; d < D; d++) media[d] += a.Caracteristicas[d];
        for (int d = 0; d < D; d++) media[d] /= treino.Count;
        foreach (var a in treino)
            for (int d = 0; d < D; d++)
            {
                float dif = a.Caracteristicas[d] - media[d];
                desvio[d] += dif * dif;
            }
        for (int d = 0; d < D; d++)
        {
            desvio[d] = MathF.Sqrt(desvio[d] / treino.Count);
            if (desvio[d] < 1e-6f) desvio[d] = 1f; // característica constante
        }

        float[] Padronizar(float[] x)
        {
            var r = new float[D];
            for (int d = 0; d < D; d++) r[d] = (x[d] - media[d]) / desvio[d];
            return r;
        }
        var Xt = treino.Select(a => Padronizar(a.Caracteristicas)).ToArray();
        var Yt = treino.Select(a => a.Especie).ToArray();
        var Xv = validacao.Select(a => Padronizar(a.Caracteristicas)).ToArray();
        var Yv = validacao.Select(a => a.Especie).ToArray();

        // ---- parâmetros e estado do Adam ----
        var W = new float[C * D];
        var b = new float[C];
        var mW = new float[C * D]; var vW = new float[C * D];
        var mb = new float[C]; var vb = new float[C];
        const float beta1 = 0.9f, beta2 = 0.999f, eps = 1e-8f;
        int passo = 0;

        var melhorW = (float[])W.Clone();
        var melhorB = (float[])b.Clone();
        double melhorPerda = double.PositiveInfinity, melhorAcc = 0;
        int melhorEpoca = 0, semMelhora = 0;

        var rng = new Random(op.Semente);
        var ordem = Enumerable.Range(0, Xt.Length).ToArray();
        var gW = new float[C * D];
        var gb = new float[C];
        var p = new float[C];

        for (int epoca = 1; epoca <= op.EpocasMaximas; epoca++)
        {
            ct.ThrowIfCancellationRequested();
            rng.Shuffle(ordem);

            for (int inicio = 0; inicio < ordem.Length; inicio += op.TamanhoLote)
            {
                int fim = Math.Min(inicio + op.TamanhoLote, ordem.Length);
                int n = fim - inicio;
                Array.Clear(gW);
                Array.Clear(gb);

                for (int k = inicio; k < fim; k++)
                {
                    var x = Xt[ordem[k]];
                    Logits(W, b, x, p, C, D);
                    ClassificadorLinear.Softmax(p);
                    p[Yt[ordem[k]]] -= 1f; // gradiente da entropia cruzada: p - y
                    for (int c = 0; c < C; c++)
                    {
                        float g = p[c];
                        if (g == 0) continue;
                        gb[c] += g;
                        int off = c * D;
                        for (int d = 0; d < D; d++) gW[off + d] += g * x[d];
                    }
                }

                passo++;
                float corr1 = 1 - MathF.Pow(beta1, passo);
                float corr2 = 1 - MathF.Pow(beta2, passo);
                for (int i = 0; i < W.Length; i++)
                {
                    float g = gW[i] / n + op.L2 * W[i];
                    mW[i] = beta1 * mW[i] + (1 - beta1) * g;
                    vW[i] = beta2 * vW[i] + (1 - beta2) * g * g;
                    W[i] -= op.TaxaAprendizado * (mW[i] / corr1) / (MathF.Sqrt(vW[i] / corr2) + eps);
                }
                for (int c = 0; c < C; c++)
                {
                    float g = gb[c] / n;
                    mb[c] = beta1 * mb[c] + (1 - beta1) * g;
                    vb[c] = beta2 * vb[c] + (1 - beta2) * g * g;
                    b[c] -= op.TaxaAprendizado * (mb[c] / corr1) / (MathF.Sqrt(vb[c] / corr2) + eps);
                }
            }

            // ---- validação ----
            var (perda, acc) = Avaliar(W, b, Xv, Yv, C, D);
            if (perda < melhorPerda - 1e-4)
            {
                melhorPerda = perda; melhorAcc = acc; melhorEpoca = epoca; semMelhora = 0;
                Array.Copy(W, melhorW, W.Length);
                Array.Copy(b, melhorB, b.Length);
            }
            else
            {
                semMelhora++;
            }

            epocaConcluida?.Invoke(epoca);
            if (epoca == 1 || epoca % 10 == 0)
                log?.Invoke($"época {epoca,3}: perda validação {perda:0.0000}, acurácia validação {acc:P1}");
            if (semMelhora >= op.Paciencia)
            {
                log?.Invoke($"parou na época {epoca} (sem melhora há {op.Paciencia} épocas)");
                break;
            }
        }

        var pesos = Enumerable.Range(0, C).Select(c => melhorW.AsSpan(c * D, D).ToArray()).ToArray();
        var modelo = new ClassificadorLinear
        {
            Especies = especies.ToList(),
            Dimensao = D,
            Media = media,
            Desvio = desvio,
            Pesos = pesos,
            Vies = melhorB,
        };
        return new ResultadoTreino(modelo, melhorEpoca, melhorPerda, melhorAcc);
    }

    private static void Logits(float[] W, float[] b, float[] x, float[] z, int C, int D)
    {
        for (int c = 0; c < C; c++)
        {
            float s = b[c];
            int off = c * D;
            for (int d = 0; d < D; d++) s += W[off + d] * x[d];
            z[c] = s;
        }
    }

    private static (double Perda, double Acuracia) Avaliar(float[] W, float[] b, float[][] X, int[] Y, int C, int D)
    {
        var z = new float[C];
        double perda = 0;
        int acertos = 0;
        for (int i = 0; i < X.Length; i++)
        {
            Logits(W, b, X[i], z, C, D);
            ClassificadorLinear.Softmax(z);
            perda -= Math.Log(Math.Max(z[Y[i]], 1e-12f));
            int previsto = 0;
            for (int c = 1; c < C; c++) if (z[c] > z[previsto]) previsto = c;
            if (previsto == Y[i]) acertos++;
        }
        return (perda / X.Length, (double)acertos / X.Length);
    }
}
