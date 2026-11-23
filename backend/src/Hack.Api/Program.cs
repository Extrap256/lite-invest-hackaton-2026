using Hack.Api.Hubs;
using Hack.Cassandra;
using Hack.Cassandra.Auth;
using Hack.Cassandra.Hubs;
using Hack.Core.Indicators;
using Hack.Core.Market;
using Hack.Core.Market.Models;
using Hack.Core.Securities;

DotNetEnv.Env.TraversePath().Load();

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins("http://localhost:5173")
    .AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddCassandra(builder.Configuration);

builder.Services.AddSingleton<OrderBookStore>();

builder.Services.AddSingleton(new IndicatorStore(TimeSpan.FromSeconds(60)));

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

// ВРЕМЕННО до 1.6: upstream + стакан + индикаторы вживую.
app.MapGet("/api/debug/upstream", async (string securityId, int? seconds, UpstreamHubManager upstream,
    OrderBookStore books, IndicatorStore indicators, CancellationToken ct) =>
{
    var collected = new List<UpstreamMessage>();
    void Capture(UpstreamMessage m)
    {
        if (string.Equals(m.SecurityId, securityId, StringComparison.OrdinalIgnoreCase))
            lock (collected) collected.Add(m);
    }

    await using var bookLease = upstream.Acquire(HubKind.OrderBook, securityId);
    await using var tickLease = upstream.Acquire(HubKind.Tick, securityId);
    upstream.MessageReceived += Capture;
    try { await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds ?? 15, 1, 60)), ct); }
    finally { upstream.MessageReceived -= Capture; }

    foreach (var msg in collected)
    {
        switch (msg)
        {
            case OrderBookFrame frame:
                var book = books.GetOrCreate(frame.SecurityId);
                if (book is not null && book.Apply(frame))
                    indicators.GetOrCreate(frame.SecurityId).OnBook(book.CreateView());
                break;
            case TickBatch batch:
                indicators.GetOrCreate(batch.SecurityId).OnTrades(batch);
                break;
        }
    }

    var now = DateTimeOffset.UtcNow;
    indicators.TryGet(securityId, out var state);
    state?.Sample(now, upstreamLive: true);

    return Results.Ok(new
    {
        securityId,
        active = upstream.ActiveKeys,
        orderBookFrames = collected.OfType<OrderBookFrame>().Count(),
        tickBatches = collected.OfType<TickBatch>().Count(),
        book = books.GetOrCreate(securityId)?.CreateView(),
        ofi = state?.GetOfi(now),
        pressure = state?.GetPressure(now),
        ofiHistory = state?.GetOfiHistory(now.AddMinutes(-5)),
        messages = collected.TakeLast(5)
    });
});

app.MapHub<MarketHub>("/hubs/market");
app.Run();
