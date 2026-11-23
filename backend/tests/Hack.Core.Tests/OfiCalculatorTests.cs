using Hack.Core.Indicators;
using Hack.Core.Market.Models;

namespace Hack.Core.Tests
{
    public class OfiCalculatorTests
    {
        private static readonly DateTimeOffset T0 = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);

        private static OrderBookView View(double sec, decimal? bid, double bv, decimal? ask, double av, bool reset = false) =>
            new("SBER@TQBR", T0.AddSeconds(sec), reset, reset,
                bid is null ? [] : [new PriceLevel(bid.Value, bv)],
                ask is null ? [] : [new PriceLevel(ask.Value, av)],
                bid, ask);

        [Fact]
        public void First_frame_gives_no_contribution()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            Assert.Equal(0, ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200)));
        }

        [Fact]
        public void Same_prices_volume_delta()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            Assert.Equal(70, ofi.OnBook(View(1, 308.50m, 150, 308.52m, 180))); // +150 −100 −180 +200
            Assert.Equal(70, ofi.WindowSum);
        }

        [Fact]
        public void Bid_price_up_adds_new_queue_only()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            Assert.Equal(50, ofi.OnBook(View(1, 308.51m, 50, 308.52m, 200)));
        }

        [Fact]
        public void Bid_price_down_removes_old_queue()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            Assert.Equal(-100, ofi.OnBook(View(1, 308.49m, 50, 308.52m, 200)));
        }

        [Fact]
        public void Ask_price_down_subtracts_new_queue()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            Assert.Equal(-150, ofi.OnBook(View(1, 308.50m, 100, 308.51m, 150)));
        }

        [Fact]
        public void Ask_price_up_adds_old_queue()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            Assert.Equal(200, ofi.OnBook(View(1, 308.50m, 100, 308.53m, 150)));
        }

        [Fact]
        public void Window_expires_by_time()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            ofi.OnBook(View(1, 308.50m, 150, 308.52m, 200));  // +50
            ofi.OnBook(View(30, 308.50m, 180, 308.52m, 200)); // +30
            ofi.Prune(T0.AddSeconds(61));
            Assert.Equal(30, ofi.WindowSum);
        }

        [Fact]
        public void Reset_skips_contribution_but_keeps_window()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            ofi.OnBook(View(1, 308.50m, 150, 308.52m, 200)); // +50
            Assert.Equal(0, ofi.OnBook(View(2, 308.60m, 500, 308.62m, 500, reset: true)));
            Assert.Equal(50, ofi.WindowSum);
            Assert.Equal(0, ofi.OnBook(View(3, 308.60m, 500, 308.62m, 500))); // база = снимок
        }

        [Fact]
        public void Empty_bid_side_removes_and_restores_liquidity()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnBook(View(0, 308.50m, 100, 308.52m, 200));
            Assert.Equal(-100, ofi.OnBook(View(1, null, 0, 308.52m, 200)));
            Assert.Equal(80, ofi.OnBook(View(2, 308.49m, 80, 308.52m, 200)));
        }

        [Fact]
        public void Trades_accumulate_history_batch_ignored_and_expiry()
        {
            var ofi = new OfiCalculator(TimeSpan.FromSeconds(60));
            ofi.OnTrades(new TickBatch("SBER@TQBR", true, T0, [new TradePrint(30850, 999, T0, true)]));
            Assert.Equal(0, ofi.BuyVolume);

            ofi.OnTrades(new TickBatch("SBER@TQBR", false, T0.AddSeconds(1),
                [new TradePrint(30852, 5, T0, true), new TradePrint(30850, 3, T0, false)]));
            Assert.Equal(5, ofi.BuyVolume);
            Assert.Equal(3, ofi.SellVolume);

            ofi.Prune(T0.AddSeconds(62));
            Assert.Equal(0, ofi.BuyVolume);
            Assert.Equal(0, ofi.SellVolume);
        }
    }
}
