using CrustaIA.Core;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms;
using Microsoft.ML.Vision;

namespace CrustaIA.Trainer;

/// <summary>Linha lida pelo ML.NET: caminho da foto e espécie.</summary>
public sealed class LinhaImagem
{
    public string ImagePath { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
}

/// <summary>Linha de previsão no conjunto de teste.</summary>
public sealed class LinhaPrevisao
{
    public string ImagePath { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string PredictedLabelValue { get; set; } = string.Empty;
    public float[] Score { get; set; } = [];
}

public sealed record OpcoesTreino(
    ImageClassificationTrainer.Architecture Arquitetura,
    int Epocas,
    int TamanhoLote,
    float TaxaAprendizado,
    string PastaTrabalho,
    int Semente);

public sealed record ResultadoTreino(
    ITransformer Modelo,
    DataViewSchema EsquemaEntrada,
    IReadOnlyList<string> Especies,
    List<LinhaPrevisao> PrevisoesTeste);

/// <summary>
/// Transfer learning: aproveita uma CNN já treinada em milhões de imagens
/// (ResNet, MobileNet ou Inception) e treina só a camada final para as espécies
/// de crustáceos. É o que torna viável treinar com centenas de fotos, e não milhões.
/// </summary>
public static class Treinamento
{
    public static ResultadoTreino Executar(
        MLContext ml,
        IEnumerable<ImagemRotulada> treino,
        IEnumerable<ImagemRotulada> validacao,
        IEnumerable<ImagemRotulada> teste,
        OpcoesTreino op)
    {
        IDataView ParaDataView(IEnumerable<ImagemRotulada> imagens) =>
            ml.Data.LoadFromEnumerable(imagens.Select(i => new LinhaImagem { ImagePath = i.ImagePath, Label = i.Label }).ToList());

        var treinoDv = ml.Data.ShuffleRows(ParaDataView(treino), seed: op.Semente);
        var validacaoDv = ParaDataView(validacao);
        var testeDv = ParaDataView(teste);

        // 1) Pré-processamento: espécie (texto) -> número; caminho -> bytes da imagem
        var preprocessamento = ml.Transforms.Conversion
            .MapValueToKey(
                outputColumnName: "LabelAsKey",
                inputColumnName: nameof(LinhaImagem.Label),
                keyOrdinality: ValueToKeyMappingEstimator.KeyOrdinality.ByValue)
            .Append(ml.Transforms.LoadRawImageBytes(
                outputColumnName: "Image",
                imageFolder: null,
                inputColumnName: nameof(LinhaImagem.ImagePath)));

        var preprocessador = preprocessamento.Fit(treinoDv);
        var prepTreino = preprocessador.Transform(treinoDv);
        var prepValidacao = preprocessador.Transform(validacaoDv);
        var prepTeste = preprocessador.Transform(testeDv);

        // Ordem das espécies = ordem do vetor Score que o modelo devolve
        VBuffer<ReadOnlyMemory<char>> chaves = default;
        prepTreino.Schema["LabelAsKey"].GetKeyValues(ref chaves);
        var especies = chaves.DenseValues().Select(m => m.ToString()).ToList();

        // 2) CNN com transfer learning
        var opcoesCnn = new ImageClassificationTrainer.Options
        {
            FeatureColumnName = "Image",
            LabelColumnName = "LabelAsKey",
            ValidationSet = prepValidacao,
            Arch = op.Arquitetura,
            Epoch = op.Epocas,
            BatchSize = op.TamanhoLote,
            LearningRate = op.TaxaAprendizado,
            WorkspacePath = op.PastaTrabalho,
            MetricsCallback = m => Console.WriteLine($"  {m}"),
            // Early stopping (padrão do ML.NET): para quando a acurácia de validação estaciona
        };

        var pipeline = ml.MulticlassClassification.Trainers.ImageClassification(opcoesCnn)
            .Append(ml.Transforms.Conversion.MapKeyToValue(
                outputColumnName: "PredictedLabelValue",
                inputColumnName: "PredictedLabel"));

        var modelo = pipeline.Fit(prepTreino);

        // 3) Previsões no conjunto de teste (nunca visto no treino)
        var previsoes = ml.Data
            .CreateEnumerable<LinhaPrevisao>(modelo.Transform(prepTeste), reuseRowObject: false)
            .ToList();

        ConferirOrdemDasEspecies(previsoes, especies);

        return new ResultadoTreino(modelo, prepTreino.Schema, especies, previsoes);
    }

    /// <summary>
    /// Garante que rotulos.json está na mesma ordem do vetor Score:
    /// a espécie de maior probabilidade tem que ser a espécie prevista.
    /// </summary>
    private static void ConferirOrdemDasEspecies(List<LinhaPrevisao> previsoes, IReadOnlyList<string> especies)
    {
        foreach (var p in previsoes)
        {
            var melhor = Ranking.TopK(p.Score, especies, 1)[0].Especie;
            if (melhor != p.PredictedLabelValue)
                throw new InvalidOperationException(
                    $"Ordem das espécies inconsistente: Score aponta '{melhor}', modelo previu '{p.PredictedLabelValue}'.");
        }
    }
}
