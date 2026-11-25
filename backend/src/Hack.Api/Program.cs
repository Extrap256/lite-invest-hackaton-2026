using Hack.Api.Hubs;
using Hack.Api.Models;
using Hack.Api.Services;
using Hack.Cassandra;
using Hack.Cassandra.Auth;
using Hack.Core.Indicators;
using Hack.Core.Indicators.Models;
using Hack.Core.Market;
using Hack.Core.Market.Models;
using Hack.Core.Securities;
using Microsoft.AspNetCore.SignalR.Client;
using System.Text.Json;
using System.Text.Json.Serialization;

DotNetEnv.Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR().AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));

builder.Services.AddOpenApi();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins("http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

builder.Services.AddCassandra(builder.Configuration);
builder.Services.AddSingleton<OrderBookStore>();
builder.Services.AddSingleton(new IndicatorStore(TimeSpan.FromSeconds(60), historyCapacity: 24 * 60 * 60));
builder.Services.AddSingleton<SubscriptionRegistry>();
builder.Services.AddSingleton<MarketPipeline>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<MarketPipeline>());
builder.Services.AddSingleton<SubscriptionService>();

var app = builder.Build();
app.UseCors();
app.MapOpenApi(); // документация REST: /openapi/v1.json

app.MapGet("/api/health", (CassandraSession session, ISecurityCatalog catalog) =>
    Results.Ok(new { status = "ok", cassandraAuth = session.IsAuthenticated, securities = catalog.IsReady }))
    .Produces<HealthDto>(StatusCodes.Status200OK);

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
})
    .Produces<SecurityDto[]>(StatusCodes.Status200OK)
    .Produces<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable);

// История индикаторов — контракт v0.2 §2
app.MapGet("/api/history/ofi", async (string securityId, int? minutes, IndicatorStore indicators, ISecurityCatalog catalog, CancellationToken ct) =>
{
var key = securityId?.Trim().ToUpperInvariant() ?? "";
var min = minutes ?? 30;
    if (key.Length == 0 || min is < 1 or > 1440)
        return Results.BadRequest(new { error = "bad_request", message = "securityId обязателен; minutes — от 1 до 1440" });

    try { await catalog.EnsureReadyAsync(ct); }
catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.Json(new { error = "security_directory_unavailable", message = "Справочник инструментов временно недоступен" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
        

if (!catalog.TryGet(key, out _))
    return Results.BadRequest(new { error = "unknown_security", message = "Инструмент не найден в справочнике" });

var from = DateTimeOffset.UtcNow.AddMinutes(-min);
IReadOnlyList<OfiPoint> points = indicators.TryGet(key, out var state) ? state.GetOfiHistory(from) : [];
return Results.Ok(new { securityId = key, windowSeconds = indicators.WindowSeconds, points });
})
    .Produces<OfiHistoryDto>(StatusCodes.Status200OK)
    .Produces<ApiErrorDto>(StatusCodes.Status400BadRequest)
    .Produces<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable);

app.MapGet("/api/history/pressure", async (string securityId, int? minutes, IndicatorStore indicators, ISecurityCatalog catalog, CancellationToken ct) =>
{
    var key = securityId?.Trim().ToUpperInvariant() ?? "";
    var min = minutes ?? 30;
    if (key.Length == 0 || min is < 1 or > 1440)
        return Results.BadRequest(new { error = "bad_request", message = "securityId обязателен; minutes — от 1 до 1440" });

    try { await catalog.EnsureReadyAsync(ct); }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.Json(new { error = "security_directory_unavailable", message = "Справочник инструментов временно недоступен" },
            statusCode: StatusCodes.Status503ServiceUnavailable);

    }

    if (!catalog.TryGet(key, out _))
        return Results.BadRequest(new { error = "unknown_security", message = "Инструмент не найден в справочнике" });

    var from = DateTimeOffset.UtcNow.AddMinutes(-min);
    IReadOnlyList<PressurePoint> points = indicators.TryGet(key, out var state) ? state.GetPressureHistory(from) : [];
    return Results.Ok(new { securityId = key, points });
    })
    .Produces<PressureHistoryDto>(StatusCodes.Status200OK)
    .Produces<ApiErrorDto>(StatusCodes.Status400BadRequest)
    .Produces<ApiErrorDto>(StatusCodes.Status503ServiceUnavailable);

// ВРЕМЕННО до подключения фронта: бек сам подключается к своему /hubs/market как клиент
// и показывает всё, что приходит по контракту. Удалить перед сдачей.
app.MapGet("/api/debug/session", async (string securityId, int? seconds, CancellationToken ct) =>
{
    var conn = new HubConnectionBuilder()
        .WithUrl("http://localhost:5000/hubs/market") // порт из команды запуска
        .Build();

    var orderBook = 0; var ofi = 0; var pressure = 0;
    var statuses = new List<StatusDto>();
    OrderBookView? lastBook = null; OfiSnapshot? lastOfi = null; PressureSnapshot? lastPressure = null;

    conn.On<OrderBookView>(MarketEvents.OrderBook, v => { Interlocked.Increment(ref orderBook); lastBook = v; });
    conn.On<OfiSnapshot>(MarketEvents.Ofi, v => { Interlocked.Increment(ref ofi); lastOfi = v; });
    conn.On<PressureSnapshot>(MarketEvents.Pressure, v => { Interlocked.Increment(ref pressure); lastPressure = v; });
    conn.On<StatusDto>(MarketEvents.Status, s => { lock (statuses) statuses.Add(s); });

    await conn.StartAsync(ct);
    await conn.InvokeAsync("Subscribe", securityId, ct);
    await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds ?? 15, 1, 60)), ct);
    await conn.InvokeAsync("Unsubscribe", securityId, ct);
    await conn.DisposeAsync();

    List<StatusDto> statusesCopy;
    lock (statuses) statusesCopy = [.. statuses];
    return Results.Ok(new { securityId, orderBook, ofi, pressure, statuses = statusesCopy, lastBook, lastOfi, lastPressure });
});

app.MapHub<MarketHub>("/hubs/market");
app.Run();
