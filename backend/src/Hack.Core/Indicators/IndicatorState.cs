using Hack.Core.Indicators.Models;
using Hack.Core.Market.Models;

namespace Hack.Core.Indicators
{
    /// <summary>
    /// Индикаторы одного инструмента: live + история 1 точка/сек
    /// Таймер сэмплера — в конвейере 1.6
    /// </summary>
    public sealed class IndicatorState(string securityId, TimeSpan window, int historyCapacity = 86_400)
    {
        private readonly Lock _gate = new();
        private readonly OfiCalculator _ofi = new(window);
        private readonly RingBuffer<OfiPoint> _ofiHistory = new(historyCapacity);
        private readonly RingBuffer<PressurePoint> _pressureHistory = new(historyCapacity);
        private PressureValue _pressure = new(0, 0, 0.5);
        private DateTimeOffset _lastSample;
        private DateTimeOffset _lastPointSecond;
        private bool _hasBook;

        public string SecurityId { get; } = securityId;

        public OfiSnapshot OnBook(OrderBookView view)
        {
            lock (_gate)
            {
                _ofi.OnBook(view);
                _pressure = PressureCalculator.Compute(view);
                if (!_hasBook)
                {
                    _hasBook = true;
                    _lastSample = view.Timestamp;
                }
                return OfiLocked(view.Timestamp, view.Reset);
            }
        }

        public void OnTrades(TickBatch batch)
        {
            lock (_gate) _ofi.OnTrades(batch);
        }

        /// <summary>
        /// upstreamLive=false (обрыв) дает дырка в истории
        /// окно при этом продолжает истекать
        /// </summary>
        public void Sample(DateTimeOffset now, bool upstreamLive)
        {
            lock (_gate)
            {
                _ofi.Prune(now);
                var second = Truncate(now);
                if (_hasBook && upstreamLive && second != _lastPointSecond)
                {
                    var value = _ofi.SumSince(_lastSample, now);
                    _ofiHistory.Add(new OfiPoint(second, value, _ofi.WindowSum));
                    _pressureHistory.Add(new PressurePoint(second, _pressure.Ratio));
                    _lastPointSecond = second;
                }
                _lastSample = now;
            }
        }

        public OfiSnapshot GetOfi(DateTimeOffset now, bool reset = false)
        {
            lock (_gate)
            {
                _ofi.Prune(now);
                return OfiLocked(now, reset);
            }
        }

        public PressureSnapshot GetPressure(DateTimeOffset now, bool reset = false)
        {
            lock (_gate)
                return new PressureSnapshot(SecurityId, now, reset,
                    _pressure.BidVolume, _pressure.AskVolume, _pressure.Ratio, _pressureHistory.Last(60));
        }

        public IReadOnlyList<OfiPoint> GetOfiHistory(DateTimeOffset from)
        {
            lock (_gate)
                return _ofiHistory.ToList().Where(p => p.Timestamp >= from).ToList();
        }

        public IReadOnlyList<PressurePoint> GetPressureHistory(DateTimeOffset from)
        {
            lock (_gate)
                return _pressureHistory.ToList().Where(p => p.Timestamp >= from).ToList();
        }

        private OfiSnapshot OfiLocked(DateTimeOffset now, bool reset) =>
            new(SecurityId, now, reset, _ofi.CurrentImbalance, _ofi.WindowSum, _ofi.WindowSeconds,
                _ofi.BuyVolume, _ofi.SellVolume);

        private static DateTimeOffset Truncate(DateTimeOffset t) =>
            new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Offset);
    }
}
