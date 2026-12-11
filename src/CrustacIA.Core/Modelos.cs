namespace CrustacIA.Core;

/// <summary>
/// Uma imagem do dataset e a espécie à qual ela pertence.
/// </summary>
public sealed record ImagemRotulada(string ImagePath, string Label);

/// <summary>Uma espécie candidata com sua confiança (0 a 1).</summary>
public sealed record Candidato(string Especie, float Confianca);
