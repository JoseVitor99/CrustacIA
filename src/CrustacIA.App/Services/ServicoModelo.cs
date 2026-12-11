using System.Text;
using CrustacIA.Core;

namespace CrustacIA.App.Services;

/// <summary>
/// Carrega e roda o modelo no próprio celular, sem internet:
/// MobileNetV2 (ONNX, dentro do app) + classificador.json.
/// O classificador em uso é, nesta ordem: o treinado/importado no celular,
/// ou o que veio dentro do app (se ele foi compilado depois de um treino no PC).
/// </summary>
public sealed class ServicoModelo
{
    private const string ArquivoBase = "mobilenetv2-features.onnx";
    private const string ArquivoClassificador = "classificador.json";

    private readonly IFileSystem _arquivos;
    private readonly SemaphoreSlim _trava = new(1, 1);
    private ExtratorCaracteristicas? _extrator;
    private bool _carregou;

    public ServicoModelo(IFileSystem arquivos) => _arquivos = arquivos;

    public Identificador? Identificador { get; private set; }
    public ClassificadorLinear? Classificador => Identificador?.Classificador;

    /// <summary>Mensagem do último carregamento quando não há modelo utilizável.</summary>
    public string? Problema { get; private set; }

    /// <summary>true quando o modelo em uso foi treinado ou importado no próprio celular.</summary>
    public bool UsandoModeloDoAparelho { get; private set; }

    public string CaminhoModeloDoAparelho => Path.Combine(_arquivos.AppDataDirectory, ArquivoClassificador);
    public bool ExisteModeloDoAparelho => File.Exists(CaminhoModeloDoAparelho);

    /// <summary>Carrega na primeira chamada; depois só devolve o estado atual.</summary>
    public async Task GarantirCarregadoAsync()
    {
        if (!_carregou)
            await CarregarAsync();
    }

    /// <summary>A CNN base, carregada uma única vez (é usada para identificar e para treinar).</summary>
    public async Task<ExtratorCaracteristicas> ObterExtratorAsync()
    {
        await _trava.WaitAsync();
        try
        {
            return await ObterExtratorSemTravaAsync();
        }
        finally
        {
            _trava.Release();
        }
    }

    private async Task<ExtratorCaracteristicas> ObterExtratorSemTravaAsync() =>
        _extrator ??= await Task.Run(async () => new ExtratorCaracteristicas(await LerDoPacoteAsync(ArquivoBase)));

    /// <summary>Carrega (ou recarrega) o classificador. Devolve uma mensagem se não houver modelo utilizável.</summary>
    public async Task<string?> CarregarAsync()
    {
        await _trava.WaitAsync();
        try
        {
            _carregou = true;
            var extrator = await ObterExtratorSemTravaAsync();

            ClassificadorLinear? classificador = null;
            UsandoModeloDoAparelho = false;
            if (ExisteModeloDoAparelho)
            {
                classificador = ClassificadorLinear.DeJson(await File.ReadAllTextAsync(CaminhoModeloDoAparelho));
                UsandoModeloDoAparelho = true;
            }
            else if (await TentarLerDoPacoteAsync(ArquivoClassificador) is { } doPacote)
            {
                classificador = ClassificadorLinear.DeJson(Encoding.UTF8.GetString(doPacote));
            }

            if (classificador is null)
                return Definir(null, "Ainda não há modelo de espécies. Cadastre fotos na aba \"Banco de fotos\" e treine na aba \"Treinar\".");
            if (classificador.Dimensao != extrator.Dimensao)
                return Definir(null, "O classificador foi treinado com outro modelo base e não é compatível.");

            return Definir(new Identificador(extrator, classificador), null);
        }
        catch (FormatException e)
        {
            return Definir(null, e.Message);
        }
        finally
        {
            _trava.Release();
        }
    }

    private string? Definir(Identificador? identificador, string? problema)
    {
        Identificador = identificador;
        Problema = problema;
        return problema;
    }

    /// <summary>Passa a usar um classificador recém-treinado no celular.</summary>
    public async Task<string?> UsarModeloAsync(ClassificadorLinear classificador)
    {
        await File.WriteAllTextAsync(CaminhoModeloDoAparelho, classificador.ParaJson());
        return await CarregarAsync();
    }

    /// <summary>Confere e passa a usar um classificador.json escolhido pelo usuário. Lança FormatException se for inválido.</summary>
    public async Task<string?> ImportarAsync(Stream arquivo)
    {
        using var leitor = new StreamReader(arquivo, Encoding.UTF8);
        var json = await leitor.ReadToEndAsync();
        ClassificadorLinear.DeJson(json); // valida antes de substituir
        await File.WriteAllTextAsync(CaminhoModeloDoAparelho, json);
        return await CarregarAsync();
    }

    /// <summary>Apaga o modelo treinado/importado no celular e volta ao que veio no app (se houver).</summary>
    public async Task<string?> RemoverModeloDoAparelhoAsync()
    {
        if (ExisteModeloDoAparelho)
            File.Delete(CaminhoModeloDoAparelho);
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
