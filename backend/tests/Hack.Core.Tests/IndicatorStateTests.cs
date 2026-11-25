using Hack.Core.Indicators;
using Hack.Core.Market.Models;

namespace Hack.Core.Tests
{
    public class IndicatorStateTests
    {
        private static readonly DateTimeOffset T0 = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

        private static OrderBookView View(double sec, decimal? bid, double bv, decimal? ask, double av, bool reset = false) =>
            new("SBER@TQBR", T0.AddSeconds(sec), reset, reset,
                bid is null ? [] : [new PriceLevel(bid.Value, bv)],
                ask is null ? [] : [new PriceLevel(ask.Value, av)],
                bid, ask);

        [Fact]
        public void Default_capacity_keeps_24_hours()
        {
            var state = new IndicatorState("SBER@TQBR", TimeSpan.FromSeconds(60));
            state.OnBook(View(0, 308.50m, 100, 308.52m, 100));
            for (var s = 1; s <= 86_401; s++) state.Sample(T0.AddSeconds(s), true);

            var h = state.GetOfiHistory(T0);
            Assert.Equal(86_400, h.Count);
            Assert.Equal(T0.AddSeconds(2), h[0].Timestamp);      // первая секунда вытеснена
            Assert.Equal(T0.AddSeconds(86_401), h[^1].Timestamp);
        }

        [Fact]
        public void Sampler_writes_one_point_per_second()
        {
            var state = new IndicatorState("SBER@TQBR", TimeSpan.FromSeconds(60));
            state.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            state.OnBook(View(0.4, 308.50m, 150, 308.52m, 200)); // +50

            state.Sample(T0.AddSeconds(1), true);
            state.Sample(T0.AddSeconds(1.5), true); // та же секунда — пропуск

            var h = state.GetOfiHistory(T0);
            Assert.Single(h);
            Assert.Equal(T0.AddSeconds(1), h[0].Timestamp);
            Assert.Equal(50, h[0].Value);
            Assert.Equal(50, h[0].WindowSum);
        }

        [Fact]
        public void Outage_makes_gap_and_history_survives_reconnect()
        {
            var state = new IndicatorState("SBER@TQBR", TimeSpan.FromSeconds(60));
            state.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            state.Sample(T0.AddSeconds(1), true);
            state.Sample(T0.AddSeconds(2), false); // обрыв
            state.Sample(T0.AddSeconds(3), false);
            state.OnBook(View(3.5, 308.60m, 500, 308.62m, 500, reset: true));
            state.Sample(T0.AddSeconds(4), true);

            var h = state.GetOfiHistory(T0);
            Assert.Equal([T0.AddSeconds(1), T0.AddSeconds(4)], h.Select(p => p.Timestamp));
        }

        [Fact]
        public void Pressure_ratio_and_empty_book()
        {
            var state = new IndicatorState("SBER@TQBR", TimeSpan.FromSeconds(60));
            state.OnBook(View(0, 308.50m, 300, 308.52m, 100));
            var p = state.GetPressure(T0);
            Assert.Equal(0.75, p.Ratio);
            Assert.Equal(300, p.BidVolume);
            Assert.Equal(100, p.AskVolume);

            state.OnBook(View(1, null, 0, null, 0, reset: true));
            Assert.Equal(0.5, state.GetPressure(T0).Ratio);
        }

        [Fact]
        public void Ring_buffer_evicts_oldest_keeps_order()
        {
            var state = new IndicatorState("SBER@TQBR", TimeSpan.FromSeconds(60), historyCapacity: 3);
            state.OnBook(View(0, 308.50m, 100, 308.52m, 100));
            for (var s = 1; s <= 5; s++) state.Sample(T0.AddSeconds(s), true);

            var h = state.GetOfiHistory(T0);
            Assert.Equal(3, h.Count);
            Assert.Equal(T0.AddSeconds(3), h[0].Timestamp);
            Assert.Equal(T0.AddSeconds(5), h[2].Timestamp);
            Assert.Equal(3, state.GetPressure(T0).History.Count);
        }

        [Fact]
        public void History_filtered_by_from()
        {
            var state = new IndicatorState("SBER@TQBR", TimeSpan.FromSeconds(60));
            state.OnBook(View(0, 308.50m, 100, 308.52m, 100));
            for (var s = 1; s <= 5; s++) state.Sample(T0.AddSeconds(s), true);
            Assert.Equal(2, state.GetOfiHistory(T0.AddSeconds(4)).Count);
        }
    }
}
