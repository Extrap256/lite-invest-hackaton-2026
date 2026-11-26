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
        private readonly ConcurrentDictionary<(string ConnectionId, string SecurityId), (IAsyncDisposable Book, IAsyncDisposable Tick)> _leases = new();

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

            if (registry.Contains(connectionId, key))
            {
                await SendStatusAsync(connectionId, key, pipeline.AggregateState(key), null);
                return;
            }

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

            _leases[(connectionId, key)] = (bookLease, tickLease);
            registry.Add(connectionId, key);
            await hub.Groups.AddToGroupAsync(connectionId, key);
            logger.LogInformation("Подписка {Connection} → {Security}", connectionId, key);
            await SendStatusAsync(connectionId, key, pipeline.AggregateState(key), null);
        }

        public async Task UnsubscribeAsync(string connectionId, string securityId)
        {
            var key = securityId?.Trim().ToUpperInvariant() ?? "";
            if (registry.Remove(connectionId, key))
                await ReleaseAsync(connectionId, key);
        }

        public async Task DisconnectAsync(string connectionId)
        {
            foreach (var key in registry.RemoveConnection(connectionId))
                await ReleaseAsync(connectionId, key);
        }

        private async Task ReleaseAsync(string connectionId, string key)
        {
            await hub.Groups.RemoveFromGroupAsync(connectionId, key);
            if (_leases.TryRemove((connectionId, key), out var leases))
            {
                await leases.Book.DisposeAsync();
                await leases.Tick.DisposeAsync();
            }
            logger.LogInformation("Отписка {Connection} → {Security}", connectionId, key);
        }

        private Task SendStatusAsync(string connectionId, string securityId, UpstreamState state, string? message) =>
            hub.Clients.Client(connectionId).SendAsync(MarketEvents.Status, new StatusDto(securityId, state, message));
    }
}
