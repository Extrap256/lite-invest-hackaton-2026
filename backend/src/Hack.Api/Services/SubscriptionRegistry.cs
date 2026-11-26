using System.Collections.Concurrent;

namespace Hack.Api.Services
{
    /// <summary>
    /// Кто из фронт-клиентов на какую бумагу подписан
    /// </summary>
    public sealed class SubscriptionRegistry
    {
        private readonly object _gate = new();
        private readonly Dictionary<string, HashSet<string>> _byConnection = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _counts = new(StringComparer.OrdinalIgnoreCase);

        public bool Add(string connectionId, string securityId)
        {
            lock (_gate)
            {
                if (!_byConnection.TryGetValue(connectionId, out var set))
                    _byConnection[connectionId] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (!set.Add(securityId)) return false;
                _counts[securityId] = _counts.GetValueOrDefault(securityId) + 1;
                return true;
            }
        }

        public bool Remove(string connectionId, string securityId)
        {
            lock (_gate)
            {
                if (!_byConnection.TryGetValue(connectionId, out var set) || !set.Remove(securityId)) return false;
                if (set.Count == 0) _byConnection.Remove(connectionId);
                Dec(securityId);
                return true;
            }
        }

        public IReadOnlyList<string> RemoveConnection(string connectionId)
        {
            lock (_gate)
            {
                if (!_byConnection.TryGetValue(connectionId, out var set)) return [];
                _byConnection.Remove(connectionId);
                var keys = set.ToList();
                foreach (var key in keys) Dec(key);
                return keys;
            }
        }

        public bool Contains(string connectionId, string securityId)
        {
            lock (_gate) return _byConnection.TryGetValue(connectionId, out var set) && set.Contains(securityId);
        }

        public bool HasSubscribers(string securityId)
        {
            lock (_gate) return _counts.GetValueOrDefault(securityId) > 0;
        }

        private void Dec(string securityId)
        {
            if (_counts.TryGetValue(securityId, out var n))
            {
                if (n <= 1) _counts.Remove(securityId);
                else _counts[securityId] = n - 1;
            }
        }
    }
}
