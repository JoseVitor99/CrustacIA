using System.Globalization;
using System.Text;
using SixLabors.ImageSharp;

namespace CrustacIA.Core;

public sealed record OpcoesPipeline(
    int Aumento = 3,
    bool Balancear = true,
    int Semente = 42,
    int EpocasMaximas = 300,
    float L2 = 0.001f,
    float Limiar = 0.6f,
    double FracaoValidacao = 0.15,
    double FracaoTeste = 0.15);

public enum EtapaTreino { LendoFotos, GerandoVariacoes, Treinando, Avaliando }

public sealed record ProgressoTreino(EtapaTreino Etapa, int Atual, int Total)
{
    public string Descricao => Etapa switch
    {
        EtapaTreino.LendoFotos => $"Analisando fotos ({Atual} de {Total})",
        EtapaTreino.GerandoVariacoes => $"Gerando variações ({Atual} de {Total})",
        EtapaTreino.Treinando => $"Treinando a camada final (época {Atual})",
        _ => "Avaliando no conjunto de teste",
    };

    /// <summary>Progresso geral aproximado, de 0 a 1.</summary>
    public double Geral
    {
        get
        {
            double parcial = Total == 0 ? 0 : Math.Clamp((double)Atual / Total, 0, 1);
            return Etapa switch
            {
                EtapaTreino.LendoFotos => 0.40 * parcial,
                EtapaTreino.GerandoVariacoes => 0.40 + 0.45 * parcial,
                EtapaTreino.Treinando => 0.85 + 0.13 * parcial,
                _ => 0.98,
            };
        }
    }
}

/// <summary>
/// Guarda as características de cada foto para não recalcular a CNN a cada treino.
/// </summary>
public interface ICacheCaracteristicas
{
    float[]? Obter(string caminhoImagem);
    void Guardar(string caminhoImagem, float[] caracteristicas);
}

/// <summary>Cache em arquivo: "foto.jpg" ganha um "foto.jpg.feat" ao lado.</summary>
public sealed class CacheEmArquivo : ICacheCaracteristicas
{
    public static string CaminhoCache(string caminhoImagem) => caminhoImagem + ".feat";

    public float[]? Obter(string caminhoImagem)
    {
        var arquivo = CaminhoCache(caminhoImagem);
        if (!File.Exists(arquivo) || File.GetLastWriteTimeUtc(arquivo) < File.GetLastWriteTimeUtc(caminhoImagem))
            return null;
        var bytes = File.ReadAllBytes(arquivo);
        if (bytes.Length == 0 || bytes.Length % 4 != 0)
            return null;
        var valores = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, valores, 0, bytes.Length);
        return valores;
    }

    public void Guardar(string caminhoImagem, float[] caracteristicas)
    {
        var bytes = new byte[caracteristicas.Length * 4];
        Buffer.BlockCopy(caracteristicas, 0, bytes, 0, bytes.Length);
        File.WriteAllBytes(CaminhoCache(caminhoImagem), bytes);
    }
}

/// <summary>Problema que impede o treino, com mensagem pronta para o usuário.</summary>
public sealed class ErroTreino(string mensagem) : Exception(mensagem);

public sealed record PrevisaoTeste(ImagemRotulada Imagem, string Previsto, float Confianca);

public sealed record ResultadoPipeline(
    ClassificadorLinear Modelo,
    RelatorioMetricas Metricas,
    Divisao Divisao,
    List<PrevisaoTeste> Previsoes,
    List<string> Avisos,
    int MelhorEpoca,
    double AcuraciaValidacao,
    int ExemplosTreino,
    TimeSpan Duracao)
{
    /// <summary>
    /// Grava classificador.json, relatorio.txt, metricas.json, erros_teste.csv e divisao.csv.
    /// </summary>
    public void SalvarArquivos(string pasta)
    {
        Directory.CreateDirectory(pasta);
        var ci = CultureInfo.InvariantCulture;

        Modelo.Salvar(Path.Combine(pasta, "classificador.json"));
        File.WriteAllText(Path.Combine(pasta, "relatorio.txt"), Relatorio());
        File.WriteAllText(Path.Combine(pasta, "metricas.json"), Metricas.ParaJson());

        File.WriteAllLines(Path.Combine(pasta, "erros_teste.csv"),
            new[] { "arquivo;especie_real;especie_prevista;confianca" }.Concat(
                Previsoes.Where(p => p.Imagem.Label != p.Previsto)
                         .Select(p => $"{p.Imagem.ImagePath};{p.Imagem.Label};{p.Previsto};{p.Confianca.ToString("0.000", ci)}")));

        File.WriteAllLines(Path.Combine(pasta, "divisao.csv"),
            new[] { "conjunto;especie;arquivo" }
                .Concat(Divisao.Treino.Select(i => $"treino;{i.Label};{i.ImagePath}"))
                .Concat(Divisao.Validacao.Select(i => $"validacao;{i.Label};{i.ImagePath}"))
                .Concat(Divisao.Teste.Select(i => $"teste;{i.Label};{i.ImagePath}")));
    }

    public string Relatorio()
    {
        var sb = new StringBuilder();
        sb.AppendLine("CrustacIA - relatório de treino");
        sb.AppendLine($"Data: {Modelo.CriadoEm:dd/MM/yyyy HH:mm}");
        sb.AppendLine($"Modelo base: {Modelo.ModeloBase}");
        sb.AppendLine($"Espécies: {Modelo.Especies.Count}");
        sb.AppendLine($"Fotos: treino={Divisao.Treino.Count} (+ variações = {ExemplosTreino} exemplos), " +
                      $"validação={Divisao.Validacao.Count}, teste={Divisao.Teste.Count}");
        sb.AppendLine($"Melhor época: {MelhorEpoca} (acurácia na validação {AcuraciaValidacao.ToString("P1", CultureInfo.InvariantCulture)})");
        sb.AppendLine($"Duração: {Duracao:mm\\:ss}");
        foreach (var aviso in Avisos)
            sb.AppendLine($"AVISO: {aviso}");
        sb.AppendLine();
        sb.Append(Metricas.FormatarTexto());
        return sb.ToString();
    }
}

/// <summary>
/// Todo o treino, do início ao fim. É o MESMO código no treinador do computador
/// e no aplicativo do celular:
/// fotos → características (CNN) → divisão estratificada → variações (só treino)
/// → camada final → avaliação no teste.
/// </summary>
public static class PipelineTreino
{
    public static async Task<ResultadoPipeline> ExecutarAsync(
        IReadOnlyList<ImagemRotulada> imagens,
        ExtratorCaracteristicas extrator,
        OpcoesPipeline op,
        ICacheCaracteristicas? cache = null,
        IProgress<ProgressoTreino>? progresso = null,
        Action<string>? log = null,
        CancellationToken ct = default)
    {
        var inicio = DateTime.UtcNow;
        var avisos = new List<string>();
        void Avisar(string texto)
        {
            avisos.Add(texto);
            log?.Invoke($"AVISO: {texto}");
        }

        if (imagens.Count == 0)
            throw new ErroTreino("Nenhuma foto encontrada. Adicione fotos de pelo menos 2 espécies.");

        // ---------- 1. Características de cada foto (CNN) ----------
        var caracteristicas = new Dictionary<string, float[]>();
        var validas = new List<ImagemRotulada>();
        for (int i = 0; i < imagens.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var img = imagens[i];
            var f = cache?.Obter(img.ImagePath);
            if (f is null || f.Length != extrator.Dimensao)
            {
                try
                {
                    using var foto = await Imagem.CarregarAsync(img.ImagePath, ct);
                    f = extrator.Extrair(Imagem.ParaTensor(foto));
                    cache?.Guardar(img.ImagePath, f);
                }
                catch (Exception e) when (e is ImageFormatException or IOException)
                {
                    Avisar($"Foto ignorada (não é uma imagem válida): {img.ImagePath}");
                    continue;
                }
            }
            caracteristicas[img.ImagePath] = f;
            validas.Add(img);
            progresso?.Report(new ProgressoTreino(EtapaTreino.LendoFotos, i + 1, imagens.Count));
        }

        // ---------- 2. Divisão estratificada ----------
        var divisao = Dataset.DividirEstratificado(validas, op.FracaoValidacao, op.FracaoTeste, op.Semente);
        foreach (var d in divisao.EspeciesDescartadas)
            Avisar($"Espécie ignorada por ter menos de 5 fotos: {d}");

        var especies = divisao.Treino.Select(i => i.Label).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        if (especies.Count < 2)
            throw new ErroTreino("São necessárias pelo menos 2 espécies com 5 ou mais fotos cada.");
        log?.Invoke($"treino={divisao.Treino.Count}  validação={divisao.Validacao.Count}  teste={divisao.Teste.Count}");

        Amostra ParaAmostra(ImagemRotulada i) => new(caracteristicas[i.ImagePath], especies.IndexOf(i.Label));
        var treino = divisao.Treino.Select(ParaAmostra).ToList();

        // ---------- 3. Data augmentation (só treino) ----------
        var rng = new Random(op.Semente);
        var grupos = divisao.Treino.GroupBy(i => i.Label).ToList();
        int maior = grupos.Max(g => g.Count());
        var plano = new List<ImagemRotulada>();
        foreach (var grupo in grupos)
        {
            var originais = grupo.ToList();
            int alvo = (op.Balancear ? maior : originais.Count) * (1 + Math.Max(0, op.Aumento));
            int gerar = Math.Max(0, alvo - originais.Count);
            for (int n = 0; n < gerar; n++)
                plano.Add(originais[n % originais.Count]);
            log?.Invoke($"{grupo.Key}: {originais.Count} fotos + {gerar} variações");
        }

        for (int n = 0; n < plano.Count; n++)
        {
            ct.ThrowIfCancellationRequested();
            using var foto = await Imagem.CarregarAsync(plano[n].ImagePath, ct);
            using var variacao = Aumento.Variar(foto, rng);
            treino.Add(new Amostra(extrator.Extrair(Imagem.ParaTensor(variacao)), especies.IndexOf(plano[n].Label)));
            progresso?.Report(new ProgressoTreino(EtapaTreino.GerandoVariacoes, n + 1, plano.Count));
        }

        // ---------- 4. Camada final ----------
        progresso?.Report(new ProgressoTreino(EtapaTreino.Treinando, 0, op.EpocasMaximas));
        var resultado = TreinoClassificador.Treinar(
            especies,
            treino,
            divisao.Validacao.Select(ParaAmostra).ToList(),
            new OpcoesTreino(EpocasMaximas: op.EpocasMaximas, L2: op.L2, Semente: op.Semente),
            log,
            epoca => progresso?.Report(new ProgressoTreino(EtapaTreino.Treinando, epoca, op.EpocasMaximas)),
            ct);

        // ---------- 5. Avaliação no teste ----------
        progresso?.Report(new ProgressoTreino(EtapaTreino.Avaliando, 0, 1));
        var modelo = resultado.Modelo;
        modelo.LimiarConfianca = op.Limiar;

        var previsoes = divisao.Teste.Select(i =>
        {
            var p = modelo.Probabilidades(caracteristicas[i.ImagePath]);
            var melhor = Ranking.TopK(p, especies, 1)[0];
            return new PrevisaoTeste(i, melhor.Especie, melhor.Confianca);
        }).ToList();

        var metricas = RelatorioMetricas.Calcular(especies, previsoes.Select(p => (p.Imagem.Label, p.Previsto)));
        modelo.Teste = metricas.Resumo();

        return new ResultadoPipeline(
            modelo, metricas, divisao, previsoes, avisos,
            resultado.MelhorEpoca, resultado.AcuraciaValidacao, treino.Count,
            DateTime.UtcNow - inicio);
    }
}
