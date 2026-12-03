using CrustaIA.Core;
using CrustaIA.Web;
using Microsoft.Extensions.Options;
using SixLabors.ImageSharp;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<OpcoesModelo>(builder.Configuration.GetSection("Modelo"));
builder.Services.AddSingleton<ClassificadorCrustaceos>();

var app = builder.Build();

// Carrega o modelo já na inicialização (e mostra no log se faltou treinar)
app.Services.GetRequiredService<ClassificadorCrustaceos>();

app.UseDefaultFiles();
app.UseStaticFiles();

const long TamanhoMaximo = 15 * 1024 * 1024; // 15 MB

app.MapGet("/api/status", (ClassificadorCrustaceos c) => Results.Ok(new
{
    modeloCarregado = c.Disponivel,
    especies = c.Especies,
    erro = c.Erro,
}));

app.MapPost("/api/identificar", async (
    IFormFile? foto,
    ClassificadorCrustaceos classificador,
    IOptions<OpcoesModelo> opcoes,
    CancellationToken ct) =>
{
    if (!classificador.Disponivel)
        return Results.Problem(classificador.Erro, statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Modelo não carregado");

    if (foto is null || foto.Length == 0)
        return Results.BadRequest(new { erro = "Envie uma foto no campo 'foto'." });
    if (foto.Length > TamanhoMaximo)
        return Results.BadRequest(new { erro = "Foto maior que 15 MB." });

    byte[] jpeg;
    try
    {
        await using var stream = foto.OpenReadStream();
        jpeg = await Imagem.NormalizarAsync(stream, ct);
    }
    catch (ImageFormatException)
    {
        return Results.BadRequest(new { erro = "Arquivo não reconhecido como imagem. Use JPG ou PNG." });
    }

    var candidatos = classificador.Identificar(jpeg, k: 3);
    var melhor = candidatos[0];

    return Results.Ok(new RespostaIdentificacao(
        Especie: melhor.Especie,
        Confianca: melhor.Confianca,
        ConfiancaSuficiente: melhor.Confianca >= opcoes.Value.LimiarConfianca,
        Candidatos: candidatos));
})
.DisableAntiforgery();

app.Run();

internal sealed record RespostaIdentificacao(
    string Especie, float Confianca, bool ConfiancaSuficiente, List<Candidato> Candidatos);
