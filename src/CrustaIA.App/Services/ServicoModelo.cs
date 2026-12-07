using System.Text;
using CrustaIA.Core;

namespace CrustaIA.App.Services;

/// <summary>
/// Carrega e roda o modelo no próprio celular, sem internet:
/// MobileNetV2 (ONNX, dentro do app) + classificador.json (dentro do app ou importado).
/// </summary>
public sealed class ServicoModelo
{
    private const string ArquivoBase = "mobilenetv2-features.onnx";
    private const string ArquivoClassificador = "classificador.json";

    private readonly IFileSystem _arquivos;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private ExtratorCaracteristicas? _extrator;

    public ServicoModelo(IFileSystem arquivos) => _arquivos = arquivos;

    public Identificador? Identificador { get; private set; }
    public ClassificadorLinear? Classificador => Identificador?.Classificador;

    /// <summary>true quando o modelo em uso foi importado pelo usuário (e não o que veio no app).</summary>
    public bool UsandoImportado { get; private set; }

    private string CaminhoImportado => Path.Combine(_arquivos.AppDataDirectory, ArquivoClassificador);
    public bool ExisteImportado => File.Exists(CaminhoImportado);

    /// <summary>Carrega (ou recarrega) o modelo. Devolve uma mensagem se não houver modelo utilizável.</summary>
    public async Task<string?> CarregarAsync()
    {
        await _trava.WaitAsync();
        try
        {
            // A CNN base é pesada (~9 MB): carrega uma vez só, fora da thread da tela
            _extrator ??= await Task.Run(async () => new ExtratorCaracteristicas(await LerDoPacoteAsync(ArquivoBase)));

            ClassificadorLinear? classificador = null;
            UsandoImportado = false;
            if (ExisteImportado)
            {
                classificador = ClassificadorLinear.DeJson(await File.ReadAllTextAsync(CaminhoImportado));
                UsandoImportado = true;
            }
            else if (await TentarLerDoPacoteAsync(ArquivoClassificador) is { } doPacote)
            {
                classificador = ClassificadorLinear.DeJson(Encoding.UTF8.GetString(doPacote));
            }

            if (classificador is null)
            {
                Identificador = null;
                return "Nenhum modelo de espécies no app. Treine com o CrustaIA.Trainer e recompile, ou importe o classificador.json abaixo.";
            }
            if (classificador.Dimensao != _extrator.Dimensao)
            {
                Identificador = null;
                return "O classificador foi treinado com outro modelo base e não é compatível.";
            }

            Identificador = new Identificador(_extrator, classificador);
            return null;
        }
        catch (FormatException e)
        {
            Identificador = null;
            return e.Message;
        }
        finally
        {
            _trava.Release();
        }
    }

    /// <summary>Confere e salva um classificador.json escolhido pelo usuário. Lança FormatException se for inválido.</summary>
    public async Task<string?> ImportarAsync(Stream arquivo)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8);
        var json = await leitor.ReadToEndAsync();
        ClassificadorLinear.DeJson(json); // valida antes de substituir
        await File.WriteAllTextAsync(CaminhoImportado, json);
        return await CarregarAsync();
    }

    public async Task<string?> RemoverImportadoAsync()
    {
        if (ExisteImportado)
            File.Delete(CaminhoImportado);
        return await CarregarAsync();
    }

    public Task<List<Candidato>> IdentificarAsync(byte[] foto)
    {
        var identificador = Identificador ?? throw new InvalidOperationException("Modelo não carregado.");
        return Task.Run(() => identificador.IdentificarAsync(new MemoryStream(foto), k: 3));
    }

    /// <summary>O classificador só vem no app se já tiver sido treinado antes de compilar.</summary>
    private async Task<byte[]?> TentarLerDoPacoteAsync(string nome)
    {
        try
        {
            return await LerDoPacoteAsync(nome);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return null; // arquivo não incluído no pacote
        }
    }

    private async Task<byte[]> LerDoPacoteAsync(string nome)
    {
        await using var entrada = await _arquivos.OpenAppPackageFileAsync(nome);
        using var memoria = new MemoryStream();
        await entrada.CopyToAsync(memoria);
        return memoria.ToArray();
    }
}
