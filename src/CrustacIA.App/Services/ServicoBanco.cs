using System.IO.Compression;
using System.Text.RegularExpressions;
using CrustacIA.Core;
using ImageFormatException = SixLabors.ImageSharp.ImageFormatException;

namespace CrustacIA.App.Services;

/// <summary>Uma espécie do banco de fotos.</summary>
public sealed record ResumoEspecie(string Nome, int Quantidade, string? Capa)
{
    public const int MinimoParaTreinar = 5;

    public string Exibicao => Nome.Replace('_', ' ');

    public string Descricao => Quantidade switch
    {
        0 => "nenhuma foto",
        1 => "1 foto" + Falta,
        _ => $"{Quantidade} fotos" + Falta,
    };

    private string Falta => Quantidade < MinimoParaTreinar
        ? $" · faltam {MinimoParaTreinar - Quantidade} para entrar no treino"
        : string.Empty;

    public ImageSource? CapaImagem => Capa is null ? null : ImageSource.FromFile(Capa);
}

/// <summary>Uma foto do banco, para exibir na grade.</summary>
public sealed record FotoBanco(string Caminho)
{
    public ImageSource Imagem => ImageSource.FromFile(Caminho);
}

/// <summary>
/// Banco de fotos dentro do celular: uma pasta por espécie, igual ao dados/ do computador.
/// As fotos são guardadas padronizadas (até 1024 px, JPEG) para economizar espaço.
/// </summary>
public sealed partial class ServicoBanco
{
    private static readonly HashSet<string> Extensoes =
        new(StringComparer.OrdinalIgnoreCase) { ".jpg", ".jpeg", ".png", ".webp", ".bmp" };

    private readonly IFileSystem _arquivos;

    public ServicoBanco(IFileSystem arquivos) => _arquivos = arquivos;

    public string Pasta
    {
        get
        {
            var pasta = Path.Combine(_arquivos.AppDataDirectory, "dados");
            Directory.CreateDirectory(pasta);
            return pasta;
        }
    }

    /// <summary>Evita recalcular a CNN para fotos que já foram analisadas em treinos anteriores.</summary>
    public ICacheCaracteristicas Cache { get; } = new CacheEmArquivo();

    // ---------- Espécies ----------

    public List<ResumoEspecie> ListarEspecies() =>
        Directory.GetDirectories(Pasta)
            .Where(d => !Path.GetFileName(d).StartsWith('.') && !Path.GetFileName(d).StartsWith('_'))
            .Select(d =>
            {
                var fotos = FotosDaPasta(d);
                return new ResumoEspecie(Path.GetFileName(d), fotos.Count, fotos.FirstOrDefault());
            })
            .OrderBy(e => e.Nome, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

    /// <summary>Limpa o nome digitado: tira espaços extras e caracteres que não podem ir em nome de pasta.</summary>
    public static string NormalizarNome(string? nome)
    {
        var limpo = EspacosRepetidos().Replace(nome ?? string.Empty, " ").Trim();
        foreach (var c in Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']))
            limpo = limpo.Replace(c.ToString(), string.Empty);
        limpo = limpo.Trim().TrimStart('.', '_').Trim();
        if (limpo.Length == 0)
            throw new ArgumentException("Digite um nome para a espécie.");
        return limpo.Length > 80 ? limpo[..80].Trim() : limpo;
    }

    public string CriarEspecie(string nome)
    {
        var n = NormalizarNome(nome);
        if (Existe(n))
            throw new ArgumentException($"Já existe a espécie \"{n}\".");
        Directory.CreateDirectory(Path.Combine(Pasta, n));
        return n;
    }

    public string RenomearEspecie(string atual, string novo)
    {
        var n = NormalizarNome(novo);
        if (n == atual)
            return n;
        if (!string.Equals(n, atual, StringComparison.OrdinalIgnoreCase) && Existe(n))
            throw new ArgumentException($"Já existe a espécie \"{n}\".");

        var origem = Path.Combine(Pasta, atual);
        var destino = Path.Combine(Pasta, n);
        if (string.Equals(n, atual, StringComparison.OrdinalIgnoreCase))
        {
            // só mudou maiúscula/minúscula: renomeia em dois passos
            var temporario = Path.Combine(Pasta, "_renomeando_" + Guid.NewGuid().ToString("N"));
            Directory.Move(origem, temporario);
            origem = temporario;
        }
        Directory.Move(origem, destino);
        return n;
    }

    public void ExcluirEspecie(string nome)
    {
        var pasta = Path.Combine(Pasta, nome);
        if (Directory.Exists(pasta))
            Directory.Delete(pasta, recursive: true);
    }

    private bool Existe(string nome) =>
        Directory.GetDirectories(Pasta).Any(d => string.Equals(Path.GetFileName(d), nome, StringComparison.OrdinalIgnoreCase));

    // ---------- Fotos ----------

    public List<FotoBanco> Fotos(string especie) =>
        FotosDaPasta(Path.Combine(Pasta, especie)).Select(f => new FotoBanco(f)).ToList();

    public int TotalFotos() => ListarEspecies().Sum(e => e.Quantidade);

    /// <summary>Guarda a foto na espécie. Lança ImageFormatException se não for imagem.</summary>
    public async Task<string> AdicionarFotoAsync(string especie, Stream foto, CancellationToken ct = default)
    {
        var destino = Path.Combine(Pasta, especie, $"{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid().ToString("N")[..8]}.jpg");
        await Imagem.SalvarPadronizadaAsync(foto, destino, ct);
        return destino;
    }

    public void ExcluirFoto(string caminho)
    {
        File.Delete(caminho);
        var cache = CacheEmArquivo.CaminhoCache(caminho);
        if (File.Exists(cache))
            File.Delete(cache);
    }

    private static List<string> FotosDaPasta(string pasta) =>
        Directory.Exists(pasta)
            ? Directory.GetFiles(pasta)
                .Where(f => Extensoes.Contains(Path.GetExtension(f)))
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal) // mais recentes primeiro
                .ToList()
            : [];

    // ---------- Backup / troca com o computador (.zip) ----------

    /// <summary>
    /// Gera um .zip com uma pasta por espécie, no mesmo formato da pasta dados/ do treinador do PC.
    /// </summary>
    public string ExportarZip(string pastaDestino)
    {
        Directory.CreateDirectory(pastaDestino);
        var arquivo = Path.Combine(pastaDestino, $"crustacia-fotos-{DateTime.Now:yyyyMMdd-HHmm}.zip");
        if (File.Exists(arquivo))
            File.Delete(arquivo);

        using var zip = ZipFile.Open(arquivo, ZipArchiveMode.Create);
        foreach (var especie in ListarEspecies())
            foreach (var foto in FotosDaPasta(Path.Combine(Pasta, especie.Nome)))
                zip.CreateEntryFromFile(foto, $"{especie.Nome}/{Path.GetFileName(foto)}", CompressionLevel.NoCompression);
        return arquivo;
    }

    /// <summary>
    /// Importa um .zip com pastas de espécies (do celular ou do dados/ do PC), somando ao banco atual.
    /// </summary>
    public async Task<(int Fotos, int Ignoradas)> ImportarZipAsync(
        Stream arquivoZip, IProgress<int>? progresso = null, CancellationToken ct = default)
    {
        int fotos = 0, ignoradas = 0;
        using var zip = new ZipArchive(arquivoZip, ZipArchiveMode.Read);
        foreach (var entrada in zip.Entries)
        {
            ct.ThrowIfCancellationRequested();
            var partes = entrada.FullName.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (partes.Length < 2 || partes.Any(p => p == "__MACOSX") || partes[^1].StartsWith("._")
                || !Extensoes.Contains(Path.GetExtension(partes[^1])))
                continue; // pastas, arquivos de sistema e o que não é foto

            string especie;
            try
            {
                especie = NormalizarNome(partes[^2]);
            }
            catch (ArgumentException)
            {
                ignoradas++;
                continue;
            }

            try
            {
                await using var conteudo = entrada.Open();
                await AdicionarFotoAsync(especie, conteudo, ct);
                fotos++;
                progresso?.Report(fotos);
            }
            catch (ImageFormatException)
            {
                ignoradas++;
            }
        }
        return (fotos, ignoradas);
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex EspacosRepetidos();
}
