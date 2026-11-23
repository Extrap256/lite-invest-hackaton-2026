using Hack.Core.Market.Models;

namespace Hack.Core.Indicators
{
    /// <summary>
    /// OFI (Cont–Kukanov-Stoikov) по изменениям лучших цен/объёмов + агрессивные сделки из tick
    /// Окно скользящее по времени приёма
    /// reset (снимок после реконнекта) вклада не даёт и окно не чистит
    /// </summary>
    public sealed class OfiCalculator(TimeSpan window)
    {
        private readonly record struct TimedValue(DateTimeOffset Time, double Value);
        private readonly Queue<TimedValue> _ofi = new();
        private readonly Queue<TimedValue> _buys = new();
        private readonly Queue<TimedValue> _sells = new();
        private bool _hasPrev;
        private decimal _prevBidPrice, _prevAskPrice;
        private double _prevBidVol, _prevAskVol;

        public int WindowSeconds { get; } = (int)window.TotalSeconds;
        public double CurrentImbalance { get; private set; }
        public double WindowSum { get; private set; }
        public double BuyVolume { get; private set; }
        public double SellVolume { get; private set; }

        public double OnBook(OrderBookView view)
        {
            Prune(view.Timestamp);

            var bidPrice = view.BestBid ?? 0m;               // сентинел пустой стороны
            var bidVol = view.BestBid is null ? 0 : view.Bids[0].Volume;
            var askPrice = view.BestAsk ?? decimal.MaxValue;
            var askVol = view.BestAsk is null ? 0 : view.Asks[0].Volume;

            double e = 0;
            if (_hasPrev && !view.Reset)
            {
                if (bidPrice >= _prevBidPrice)
                    e += bidVol;
                if (bidPrice <= _prevBidPrice)
                    e -= _prevBidVol;
                if (askPrice <= _prevAskPrice)
                    e -= askVol;
                if (askPrice >= _prevAskPrice)
                    e += _prevAskVol;
            }

            _hasPrev = true;
            _prevBidPrice = bidPrice; _prevBidVol = bidVol;
            _prevAskPrice = askPrice; _prevAskVol = askVol;
            CurrentImbalance = e;

            if (e != 0)
            {
                _ofi.Enqueue(new TimedValue(view.Timestamp, e));
                WindowSum += e;
            }
            return e;
        }

        public void OnTrades(TickBatch batch)
        {
            if (batch.IsHistory)
                return; // переигрывание последних сделок после коннекта — не live-поток
            Prune(batch.ReceivedAt);
            foreach (var trade in batch.Trades)
            {
                if (trade.IsBuy)
                {
                    _buys.Enqueue(new TimedValue(batch.ReceivedAt, trade.Volume));
                    BuyVolume += trade.Volume;
                }
                else
                {
                    _sells.Enqueue(new TimedValue(batch.ReceivedAt, trade.Volume));
                    SellVolume += trade.Volume;
                }
            }
        }

        public void Prune(DateTimeOffset now)
        {
            var cutoff = now - window;
            while (_ofi.TryPeek(out var x) && x.Time <= cutoff)
                WindowSum -= _ofi.Dequeue().Value;

            while (_buys.TryPeek(out var x) && x.Time <= cutoff)
                BuyVolume -= _buys.Dequeue().Value;

            while (_sells.TryPeek(out var x) && x.Time <= cutoff)
                SellVolume -= _sells.Dequeue().Value;
        }

        public double SumSince(DateTimeOffset fromExclusive, DateTimeOffset toInclusive) =>
            _ofi.Where(x => x.Time > fromExclusive && x.Time <= toInclusive).Sum(x => x.Value);
    }
}
