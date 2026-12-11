using CrustacIA.Core;

namespace CrustacIA.App.Services;

/// <summary>
/// Treina o modelo no próprio celular com as fotos do banco, usando exatamente
/// o mesmo pipeline do treinador do computador.
/// </summary>
public sealed class ServicoTreino
{
    private readonly ServicoBanco _banco;
    private readonly ServicoModelo _modelo;
    private readonly IFileSystem _arquivos;

    public ServicoTreino(ServicoBanco banco, ServicoModelo modelo, IFileSystem arquivos)
    {
        _banco = banco;
        _modelo = modelo;
        _arquivos = arquivos;
    }

    public bool Treinando { get; private set; }

    /// <summary>Relatórios do último treino feito no celular.</summary>
    public string PastaUltimoTreino => Path.Combine(_arquivos.AppDataDirectory, "ultimo-treino");
    public string ArquivoRelatorio => Path.Combine(PastaUltimoTreino, "relatorio.txt");
    public string ArquivoClassificador => Path.Combine(PastaUltimoTreino, "classificador.json");

    /// <summary>
    /// Treina, salva os relatórios e passa a usar o novo modelo.
    /// Lança ErroTreino (mensagem para o usuário) ou OperationCanceledException.
    /// </summary>
    public async Task<ResultadoPipeline> TreinarAsync(
        OpcoesPipeline opcoes, IProgress<ProgressoTreino>? progresso, CancellationToken ct)
    {
        if (Treinando)
            throw new ErroTreino("Já existe um treino em andamento.");
        Treinando = true;
        try
        {
            var extrator = await _modelo.ObterExtratorAsync();
            var imagens = Dataset.Carregar(_banco.Pasta);

            // Fora da thread da tela, para o app continuar respondendo
            var resultado = await Task.Run(
                () => PipelineTreino.ExecutarAsync(imagens, extrator, opcoes, _banco.Cache, progresso, log: null, ct), ct);

            resultado.SalvarArquivos(PastaUltimoTreino);
            await _modelo.UsarModeloAsync(resultado.Modelo);
            return resultado;
        }
        finally
        {
            Treinando = false;
        }
    }

    /// <summary>Métricas do último treino no celular, se houver.</summary>
    public RelatorioMetricas? MetricasAnteriores()
    {
        var arquivo = Path.Combine(PastaUltimoTreino, "metricas.json");
        return File.Exists(arquivo) ? RelatorioMetricas.DeJson(File.ReadAllText(arquivo)) : null;
    }
}
