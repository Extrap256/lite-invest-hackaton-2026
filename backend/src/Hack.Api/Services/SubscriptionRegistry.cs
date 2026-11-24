using System.Collections.Concurrent;

namespace Hack.Api.Services
{
    /// <summary>
    /// Кто из фронт-клиентов на какую бумагу подписан
    /// </summary>
    public sealed class SubscriptionRegistry
    {
        private readonly ConcurrentDictionary<string, string> _connectionToSecurity = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, int> _counts = new(StringComparer.OrdinalIgnoreCase);

        public void Add(string connectionId, string securityId)
        {
            _connectionToSecurity[connectionId] = securityId;
            _counts.AddOrUpdate(securityId, 1, (_, n) => n + 1);
        }

        public string? Remove(string connectionId)
        {
            if (!_connectionToSecurity.TryRemove(connectionId, out var key))
                return null;
            _counts.AddOrUpdate(key, 0, (_, n) => Math.Max(0, n - 1));
            return key;
        }

        public string? Get(string connectionId) => _connectionToSecurity.GetValueOrDefault(connectionId);

        public bool HasSubscribers(string securityId) => _counts.TryGetValue(securityId, out var n) && n > 0;
    }
}
