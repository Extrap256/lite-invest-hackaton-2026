using Hack.Core.Market.Models;
using Hack.Core.Prices;

namespace Hack.Core.Market
{
    /// <summary>
    /// Снимок заменяет книгу, дельты обновляют объём по цене (уровни живут между кадрами)
    /// v=0 храним как есть (семантика сервера не документирована), в выдаче фильтруем
    /// i: дельты со старым/повторным номером игнорируем; пропуски не считаем ошибкой
    /// </summary>
    public sealed class OrderBook(string securityId, int decimals)
    {
        private readonly Dictionary<long, double> _bids = [];
        private readonly Dictionary<long, double> _asks = [];
        private bool _pendingReset;

        public string SecurityId { get; } = securityId;
        public int Decimals { get; } = decimals;
        public long LastSequence { get; private set; } = -1;
        public DateTimeOffset LastUpdate { get; private set; }
        public bool HasSnapshot { get; private set; }

        public bool Apply(OrderBookFrame frame)
        {
            if (!string.Equals(frame.SecurityId, SecurityId, StringComparison.OrdinalIgnoreCase))
                return false;

            if (frame.IsSnapshot)
            {
                _bids.Clear();
                _asks.Clear();
                SetLevels(_bids, frame.Bids);
                SetLevels(_asks, frame.Asks);
                HasSnapshot = true;
                _pendingReset = true;
            }
            else
            {
                if (!HasSnapshot || frame.Sequence <= LastSequence)
                    return false;
                SetLevels(_bids, frame.Bids);
                SetLevels(_asks, frame.Asks);
            }

            LastSequence = frame.Sequence;
            LastUpdate = frame.ReceivedAt; // время приёма, уже UTC
            return
                true;
        }

        /// <summary>
        /// Reset/IsSnapshot потребляются один раз — вызывать должен один потребитель (конвейер 1.6)
        /// </summary>
        public OrderBookView CreateView()
        {
            var bids = Side(_bids, descending: true);
            var asks = Side(_asks, descending: false);
            var reset = _pendingReset;
            _pendingReset = false;

            return new OrderBookView(SecurityId, LastUpdate, reset, reset, bids, asks,
                bids.Count > 0 ? bids[0].Price : null,
                asks.Count > 0 ? asks[0].Price : null);
        }

        private List<PriceLevel> Side(Dictionary<long, double> side, bool descending)
        {
            var query = side.Where(kv => kv.Value > 0);
            var ordered = descending ? query.OrderByDescending(kv => kv.Key) : query.OrderBy(kv => kv.Key);
            return ordered.Select(kv => new PriceLevel(PriceNormalizer.ToPrice(kv.Key, Decimals), kv.Value)).ToList();
        }

        private static void SetLevels(Dictionary<long, double> side, IReadOnlyList<BookLevel> levels)
        {
            foreach (var level in levels)
                side[level.Price] = level.Volume;
        }
    }
}
