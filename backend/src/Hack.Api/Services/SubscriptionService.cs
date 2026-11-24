using System.Collections.Concurrent;
using Hack.Api.Hubs;
using Hack.Cassandra.Hubs;
using Hack.Core.Market;
using Hack.Core.Securities;
using Microsoft.AspNetCore.SignalR;

namespace Hack.Api.Services
{
    /// <summary>
    /// Подписки фронт-клиентов: бронь на оба хаба, группы, статусы
    /// Одна бумага на соединение
    /// </summary>
    public sealed class SubscriptionService(
    UpstreamHubManager upstream,
    ISecurityCatalog catalog,
    MarketPipeline pipeline,
    SubscriptionRegistry registry,
    IHubContext<MarketHub> hub,
    ILogger<SubscriptionService> logger)
    {
        private readonly ConcurrentDictionary<string, (IAsyncDisposable Book, IAsyncDisposable Tick)> _leases = new(StringComparer.Ordinal);

        public async Task SubscribeAsync(string connectionId, string securityId)
        {
            var key = securityId?.Trim().ToUpperInvariant() ?? "";
            if (key.Length == 0)
            {
                await SendStatusAsync(connectionId, key, UpstreamState.Error, "Не указан securityId");
                return;
            }

            try { await catalog.EnsureReadyAsync(); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await SendStatusAsync(connectionId, key, UpstreamState.Error, "Справочник инструментов недоступен");
                return;
            }

            if (!catalog.TryGet(key, out _))
            {
                await SendStatusAsync(connectionId, key, UpstreamState.Error, "Инструмент не найден в справочнике");
                return;
            }

            if (registry.Get(connectionId) == key)
            {
                await SendStatusAsync(connectionId, key, pipeline.AggregateState(key), null);
                return;
            }

            await RemoveAsync(connectionId); // смена бумаги или перезаявка

            var bookLease = upstream.Acquire(HubKind.OrderBook, key);
            IAsyncDisposable tickLease;
            try
            {
                tickLease = upstream.Acquire(HubKind.Tick, key);
            }
            catch (InvalidOperationException ex) // лимит upstream-соединений
            {
                await bookLease.DisposeAsync();
                await SendStatusAsync(connectionId, key, UpstreamState.Error, ex.Message);
                return;
            }

            _leases[connectionId] = (bookLease, tickLease);
            registry.Add(connectionId, key);
            await hub.Groups.AddToGroupAsync(connectionId, key);
            logger.LogInformation("Подписка → {Security}", key);
            await SendStatusAsync(connectionId, key, pipeline.AggregateState(key), null);
        }

        public async Task UnsubscribeAsync(string connectionId, string securityId)
        {
            var key = securityId?.Trim().ToUpperInvariant() ?? "";
            if (registry.Get(connectionId) == key)
                await RemoveAsync(connectionId);
        }

        public Task DisconnectAsync(string connectionId) => RemoveAsync(connectionId);

        private async Task RemoveAsync(string connectionId)
        {
            var key = registry.Remove(connectionId);
            if (key is null)
                return;
            await hub.Groups.RemoveFromGroupAsync(connectionId, key);
            if (_leases.TryRemove(connectionId, out var leases))
            {
                await leases.Book.DisposeAsync();
                await leases.Tick.DisposeAsync();
            }
            logger.LogInformation("Отписка → {Security}", key);
        }

        private Task SendStatusAsync(string connectionId, string securityId, UpstreamState state, string? message) =>
            hub.Clients.Client(connectionId).SendAsync(MarketEvents.Status, new StatusDto(securityId, state, message));
    }
}
