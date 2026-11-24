using System.Collections.Concurrent;
using Hack.Api.Hubs;
using Hack.Cassandra.Hubs;
using Hack.Core.Indicators;
using Hack.Core.Market;
using Hack.Core.Market.Models;
using Microsoft.AspNetCore.SignalR;

namespace Hack.Api.Services
{
    /// <summary>
    /// Кадры upstream дают стакан, который дает индикаторы
    /// рассылка ~10 Гц
    /// сэмплер истории 1 точка/сек
    /// </summary>
    public sealed class MarketPipeline(
    UpstreamHubManager upstream,
    OrderBookStore books,
    IndicatorStore indicators,
    SubscriptionRegistry registry,
    IHubContext<MarketHub> hub,
    ILogger<MarketPipeline> logger) : BackgroundService
    {
        private readonly ConcurrentDictionary<string, SecurityFeed> _feeds = new(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<(string SecurityId, HubKind Hub), UpstreamState> _hubStates = new();

        /// <summary>
        /// Худшее состояние двух хабов;
        /// неизвестное — считается переподключением
        /// </summary>
        public UpstreamState AggregateState(string securityId)
        {
            var book = _hubStates.TryGetValue((securityId, HubKind.OrderBook), out var b) ? b : UpstreamState.Reconnecting;
            var tick = _hubStates.TryGetValue((securityId, HubKind.Tick), out var t) ? t : UpstreamState.Reconnecting;
            return (UpstreamState)Math.Max((int)book, (int)tick);
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            upstream.MessageReceived += OnMessage;
            try { await BroadcastLoopAsync(stoppingToken); }
            catch (OperationCanceledException) { }
            finally { upstream.MessageReceived -= OnMessage; }
        }

        private void OnMessage(UpstreamMessage msg)
        {
            switch (msg)
            {
                case OrderBookFrame frame:
                    {
                        var book = books.GetOrCreate(frame.SecurityId);
                        if (book is null || !book.Apply(frame))
                            return; // unknown id или устаревшая дельта
                        var view = book.CreateView();
                        indicators.GetOrCreate(frame.SecurityId).OnBook(view);
                        _feeds.GetOrAdd(frame.SecurityId, id => new SecurityFeed(id)).Update(view);
                        break;
                    }
                case TickBatch batch:
                    indicators.GetOrCreate(batch.SecurityId).OnTrades(batch);
                    break;
                case UpstreamStatus status:
                    OnStatus(status);
                    break;
            }
        }

        private void OnStatus(UpstreamStatus status)
        {
            var before = AggregateState(status.SecurityId);
            _hubStates[(status.SecurityId, status.Hub)] = status.State;
            var after = AggregateState(status.SecurityId);
            if (before == after)
                return;

            _ = hub.Clients.Group(status.SecurityId)
                .SendAsync(MarketEvents.Status, new StatusDto(status.SecurityId, after, status.Message));
        }

        private async Task BroadcastLoopAsync(CancellationToken ct)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
            var lastSampleSecond = DateTimeOffset.MinValue;

            while (await timer.WaitForNextTickAsync(ct))
            {
                var now = DateTimeOffset.UtcNow;

                // Сэмплер истории: одна точка в секунду; при обрыве (не live) — дырка.
                var second = Truncate(now);
                if (second > lastSampleSecond)
                {
                    lastSampleSecond = second;
                    foreach (var (id, _) in _feeds)
                        indicators.GetOrCreate(id).Sample(now, BookLive(id));
                }

                foreach (var (id, feed) in _feeds)
                {
                    if (!registry.HasSubscribers(id))
                        continue;
                    var taken = feed.TryTake(now);
                    if (taken is null)
                        continue;

                    try
                    {
                        var (view, viewDirty, reset) = taken.Value;
                        if (viewDirty)
                            await hub.Clients.Group(id).SendAsync(MarketEvents.OrderBook,
                                view with { Reset = reset, IsSnapshot = reset }, ct);
                        await hub.Clients.Group(id).SendAsync(MarketEvents.Ofi,
                            indicators.GetOrCreate(id).GetOfi(now, reset), ct);
                        await hub.Clients.Group(id).SendAsync(MarketEvents.Pressure,
                            indicators.GetOrCreate(id).GetPressure(now, reset), ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogWarning(ex, "Рассылка {Security} не удалась", id);
                    }
                }
            }
        }

        private bool BookLive(string securityId) =>
            _hubStates.TryGetValue((securityId, HubKind.OrderBook), out var s) && s == UpstreamState.Live;

        private static DateTimeOffset Truncate(DateTimeOffset t) =>
            new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Offset);
    }
}
