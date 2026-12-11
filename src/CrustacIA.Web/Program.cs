using CrustacIA.Core;
using CrustacIA.Web;
using SixLabors.ImageSharp;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<OpcoesModelo>(builder.Configuration.GetSection("Modelo"));
builder.Services.AddSingleton<ServicoIdentificacao>();

var app = builder.Build();

// Carrega o modelo já na inicialização (e mostra no log se faltou treinar)
app.Services.GetRequiredService<ServicoIdentificacao>();

app.UseDefaultFiles();
app.UseStaticFiles();

const long TamanhoMaximo = 15 * 1024 * 1024; // 15 MB

app.MapGet("/api/status", (ServicoIdentificacao s) => Results.Ok(new
{
    modeloCarregado = s.Disponivel,
    especies = s.Identificador?.Classificador.Especies ?? new List<string>(),
    erro = s.Erro,
}));

app.MapPost("/api/identificar", async (IFormFile? foto, ServicoIdentificacao servico, CancellationToken ct) =>
{
    if (servico.Identificador is not { } identificador)
        return Results.Problem(servico.Erro, statusCode: StatusCodes.Status503ServiceUnavailable,
            title: "Modelo não carregado");

    if (foto is null || foto.Length == 0)
        return Results.BadRequest(new { erro = "Envie uma foto no campo 'foto'." });
    if (foto.Length > TamanhoMaximo)
        return Results.BadRequest(new { erro = "Foto maior que 15 MB." });

    List<Candidato> candidatos;
    try
    {
        await using var stream = foto.OpenReadStream();
        candidatos = await identificador.IdentificarAsync(stream, k: 3, ct);
    }
    catch (ImageFormatException)
    {
        return Results.BadRequest(new { erro = "Arquivo não reconhecido como imagem. Use JPG ou PNG." });
    }

    var melhor = candidatos[0];
    return Results.Ok(new RespostaIdentificacao(
        Especie: melhor.Especie,
        Confianca: melhor.Confianca,
        ConfiancaSuficiente: melhor.Confianca >= identificador.Classificador.LimiarConfianca,
        Candidatos: candidatos));
})
.DisableAntiforgery();

app.Run();

internal sealed record RespostaIdentificacao(
    string Especie, float Confianca, bool ConfiancaSuficiente, List<Candidato> Candidatos);
