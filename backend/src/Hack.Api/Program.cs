using Hack.Api.Hubs;
using Hack.Cassandra;
using Hack.Cassandra.Auth;
using Hack.Core.Securities;

DotNetEnv.Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins("http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddCassandra(builder.Configuration);

var app = builder.Build();
app.UseCors();

app.MapGet("/api/health", (CassandraSession session, ISecurityCatalog catalog) =>
    Results.Ok(new { status = "ok", cassandraAuth = session.IsAuthenticated, securities = catalog.IsReady }));

app.MapGet("/api/securities", async (string? query, ISecurityCatalog catalog, CancellationToken ct) =>
{
    try
    {
        await catalog.EnsureReadyAsync(ct);
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.Json(
            new { error = "security_directory_unavailable", message = "Справочник инструментов временно недоступен" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    return Results.Ok(catalog.Search(query, 50)
        .Select(s => new { id = s.Id, name = s.Name, board = s.Board, decimals = s.Decimals }));
});

app.MapHub<MarketHub>("/hubs/market");
app.Run();
