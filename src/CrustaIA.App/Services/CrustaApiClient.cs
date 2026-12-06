using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace CrustaIA.App.Services;

public sealed record StatusServidor(bool ModeloCarregado, List<string> Especies, string? Erro);

public sealed record Candidato(string Especie, float Confianca);

public sealed record RespostaIdentificacao(
    string Especie, float Confianca, bool ConfiancaSuficiente, List<Candidato> Candidatos);

/// <summary>Erro com mensagem pronta para mostrar ao usuário.</summary>
public sealed class ErroApi(string mensagem) : Exception(mensagem);

/// <summary>
/// Conversa com o CrustaIA.Web (a API que roda a CNN).
/// O endereço do servidor fica salvo no celular.
/// </summary>
public sealed class CrustaApiClient
{
    private const string ChaveServidor = "servidor_url";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60) };
    private readonly IPreferences _preferencias;

    public CrustaApiClient(IPreferences preferencias) => _preferencias = preferencias;

    public string UrlServidor
    {
        get => _preferencias.Get(ChaveServidor, string.Empty);
        set => _preferencias.Set(ChaveServidor, NormalizarUrl(value));
    }

    /// <summary>Aceita "192.168.0.15:5000" e completa para "http://192.168.0.15:5000".</summary>
    public static string NormalizarUrl(string? url)
    {
        url = (url ?? string.Empty).Trim().TrimEnd('/');
        if (url.Length > 0 && !url.Contains("://", StringComparison.Ordinal))
            url = "http://" + url;
        return url;
    }

    public async Task<StatusServidor> StatusAsync(CancellationToken ct = default)
    {
        using var resposta = await EnviarAsync(() => _http.GetAsync(Endereco("/api/status"), ct));
        return await LerAsync<StatusServidor>(resposta, ct);
    }

    public async Task<RespostaIdentificacao> IdentificarAsync(
        byte[] foto, string nomeArquivo, string? tipoConteudo, CancellationToken ct = default)
    {
        using var formulario = new MultipartFormDataContent();
        var imagem = new ByteArrayContent(foto);
        imagem.Headers.ContentType = new MediaTypeHeaderValue(
            string.IsNullOrWhiteSpace(tipoConteudo) ? "image/jpeg" : tipoConteudo);
        formulario.Add(imagem, "foto", nomeArquivo);

        using var resposta = await EnviarAsync(() => _http.PostAsync(Endereco("/api/identificar"), formulario, ct));
        return await LerAsync<RespostaIdentificacao>(resposta, ct);
    }

    private Uri Endereco(string caminho)
    {
        if (string.IsNullOrWhiteSpace(UrlServidor))
            throw new ErroApi("Configure o endereço do servidor no fim da tela.");
        if (!Uri.TryCreate(UrlServidor + caminho, UriKind.Absolute, out var uri))
            throw new ErroApi($"Endereço do servidor inválido: {UrlServidor}");
        return uri;
    }

    private static async Task<HttpResponseMessage> EnviarAsync(Func<Task<HttpResponseMessage>> requisicao)
    {
        try
        {
            return await requisicao();
        }
        catch (TaskCanceledException)
        {
            throw new ErroApi("O servidor demorou demais para responder.");
        }
        catch (HttpRequestException)
        {
            throw new ErroApi("Não foi possível conectar ao servidor. Confira o endereço e se o celular está na mesma rede Wi-Fi.");
        }
    }

    private static async Task<T> LerAsync<T>(HttpResponseMessage resposta, CancellationToken ct)
    {
        if (resposta.IsSuccessStatusCode)
            return await resposta.Content.ReadFromJsonAsync<T>(Json, ct)
                   ?? throw new ErroApi("Resposta vazia do servidor.");

        // A API devolve { "erro": "..." } ou ProblemDetails { "title", "detail" }
        var mensagem = $"Erro {(int)resposta.StatusCode} no servidor.";
        try
        {
            using var doc = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync(ct));
            var raiz = doc.RootElement;
            if (raiz.TryGetProperty("erro", out var erro) && erro.ValueKind == JsonValueKind.String)
                mensagem = erro.GetString()!;
            else if (raiz.TryGetProperty("detail", out var detalhe) && detalhe.ValueKind == JsonValueKind.String)
                mensagem = detalhe.GetString()!;
        }
        catch (JsonException)
        {
            // corpo não era JSON: fica a mensagem genérica
        }
        throw new ErroApi(mensagem);
    }
}
