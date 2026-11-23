using System.Threading.Channels;
using Hack.Cassandra.Auth;
using Hack.Core.Market;
using Hack.Core.Market.Models;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Hack.Cassandra.Hubs
{
    public sealed class UpstreamHubManager(
    CassandraSession session,
    IOptions<CassandraOptions> options,
    ILogger<UpstreamHubManager> logger) : BackgroundService
    {
        private readonly record struct Key(HubKind Hub, string SecurityId);

        private sealed class Entry
        {
            public required UpstreamConnection Connection;
            public int RefCount;
            public DateTimeOffset? ZeroSince;
        }

        private readonly Dictionary<Key, Entry> _entries = [];
        private readonly object _gate = new();
        private readonly Channel<UpstreamMessage> _channel =
            Channel.CreateUnbounded<UpstreamMessage>(new UnboundedChannelOptions { SingleReader = true });
        private readonly CassandraOptions _options = options.Value;

        /// <summary>Подписчики обязаны не блокировать: обработка — в своём буфере (см. 1.6).</summary>
        public event Action<UpstreamMessage>? MessageReceived;

        public int ActiveConnections { get { lock (_gate) return _entries.Count; } }

        public IReadOnlyList<string> ActiveKeys
        {
            get { lock (_gate) return _entries.Select(kv => $"{kv.Key.Hub}:{kv.Key.SecurityId} refs={kv.Value.RefCount}").ToList(); }
        }

        public IAsyncDisposable Acquire(HubKind hub, string securityId)
        {
            var key = new Key(hub, securityId.Trim().ToUpperInvariant());
            lock (_gate)
            {
                if (!_entries.TryGetValue(key, out var entry))
                {
                    if (_entries.Count >= _options.MaxUpstreamConnections)
                        throw new InvalidOperationException($"Достигнут лимит upstream-соединений ({_options.MaxUpstreamConnections})");

                    var conn = new UpstreamConnection(hub, key.SecurityId, BuildUrl(hub, key.SecurityId),
                        session, _channel.Writer, TimeSpan.FromSeconds(_options.HubSilenceSeconds), logger);
                    entry = new Entry { Connection = conn };
                    _entries[key] = entry;
                }
                entry.RefCount++;
                entry.ZeroSince = null;
                return new Lease(this, key, entry);
            }
        }

        private Uri BuildUrl(HubKind hub, string securityId)
        {
            var path = hub == HubKind.OrderBook ? "/hubs/orderBook" : "/hubs/tick"; // orderBook — с заглавной B, как у терминала
            return new Uri(new Uri(_options.BaseUrl), $"{path}?securityId={Uri.EscapeDataString(securityId)}&scale=1");
        }

        private void Release(Key key, Entry entry)
        {
            lock (_gate)
            {
                if (!_entries.TryGetValue(key, out var current) || !ReferenceEquals(current, entry)) return;
                if (--entry.RefCount <= 0)
                {
                    entry.RefCount = 0;
                    entry.ZeroSince = DateTimeOffset.UtcNow; // закроем после grace-паузы, если никто не вернётся
                }
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var dispatch = DispatchAsync(stoppingToken);
            try
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    await CleanupAsync();
                }
            }
            catch (OperationCanceledException) { }
            finally
            {
                _channel.Writer.TryComplete();
                try { await dispatch; } catch (OperationCanceledException) { }
                List<UpstreamConnection> all;
                lock (_gate) { all = _entries.Values.Select(e => e.Connection).ToList(); _entries.Clear(); }
                foreach (var c in all) await c.DisposeAsync();
            }
        }

        private async Task DispatchAsync(CancellationToken ct)
        {
            await foreach (var msg in _channel.Reader.ReadAllAsync(ct))
            {
                if (MessageReceived is not { } handlers) continue;
                foreach (Action<UpstreamMessage> h in handlers.GetInvocationList())
                    try { h(msg); }
                    catch (Exception ex) { logger.LogWarning(ex, "Подписчик MessageReceived упал"); }
            }
        }

        private async Task CleanupAsync()
        {
            List<(Key Key, UpstreamConnection Conn)> toDispose = [];
            lock (_gate)
            {
                var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(_options.SubscriptionGraceSeconds);
                foreach (var (key, entry) in _entries)
                    if (entry.RefCount == 0 && entry.ZeroSince <= cutoff)
                        toDispose.Add((key, entry.Connection));
                foreach (var (key, _) in toDispose) _entries.Remove(key);
            }
            foreach (var (key, conn) in toDispose)
            {
                logger.LogInformation("Upstream {Hub}/{Security}: закрыто после простоя", key.Hub, key.SecurityId);
                await conn.DisposeAsync();
            }
        }

        private sealed class Lease(UpstreamHubManager owner, Key key, Entry entry) : IAsyncDisposable
        {
            private int _disposed;
            public ValueTask DisposeAsync()
            {
                if (Interlocked.Exchange(ref _disposed, 1) == 0) owner.Release(key, entry);
                return ValueTask.CompletedTask;
            }
        }
    }
}
