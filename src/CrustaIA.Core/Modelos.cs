namespace CrustaIA.Core;

/// <summary>
/// Entrada do modelo na hora da previsão: os bytes da imagem.
/// O nome "Image" precisa bater com a coluna usada no treino.
/// </summary>
public sealed class ModelInput
{
    public byte[] Image { get; set; } = [];

    /// <summary>Não é usado na previsão; existe só para o esquema bater com o do treino.</summary>
    public string Label { get; set; } = string.Empty;
}

/// <summary>Saída do modelo: espécie prevista e a probabilidade de cada espécie.</summary>
public sealed class ModelOutput
{
    public string PredictedLabelValue { get; set; } = string.Empty;

    /// <summary>Probabilidades na mesma ordem de rotulos.json.</summary>
    public float[] Score { get; set; } = [];
}

/// <summary>
/// Uma imagem do dataset e a espécie à qual ela pertence.
/// <paramref name="Original"/> guarda o arquivo de origem quando ImagePath é uma cópia preparada.
/// </summary>
public sealed record ImagemRotulada(string ImagePath, string Label, string? Original = null)
{
    public string ArquivoOriginal => Original ?? ImagePath;
}

/// <summary>Uma espécie candidata com sua confiança (0 a 1).</summary>
public sealed record Candidato(string Especie, float Confianca);
