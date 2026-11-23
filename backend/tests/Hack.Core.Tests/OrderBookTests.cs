using System;
using System.Collections.Generic;
using System.Text;
using Hack.Core.Market;
using Hack.Core.Market.Models;
using Hack.Core.Securities;
using Hack.Core.Securities.models;

namespace Hack.Core.Tests
{
    public class OrderBookTests
    {
        private static OrderBookFrame Frame(long i, bool snapshot, (long P, double V)[] bids, (long P, double V)[] asks) =>
            new("SBER@TQBR", i, snapshot, DateTimeOffset.UtcNow,
                [.. bids.Select(b => new BookLevel(b.P, b.V))],
                [.. asks.Select(a => new BookLevel(a.P, a.V))],
                null, null);

        private static OrderBook NewBook() => new("SBER@TQBR", 2);

        [Fact]
        public void Snapshot_normalizes_sorts_and_sets_best()
        {
            var book = NewBook();
            Assert.True(book.Apply(Frame(10, true, [(30849, 800), (30850, 1250)], [(30853, 2100), (30852, 900)])));

            var view = book.CreateView();
            Assert.True(view.Reset);
            Assert.True(view.IsSnapshot);
            Assert.Equal([308.50m, 308.49m], view.Bids.Select(l => l.Price));
            Assert.Equal([308.52m, 308.53m], view.Asks.Select(l => l.Price));
            Assert.Equal(308.50m, view.BestBid);
            Assert.Equal(308.52m, view.BestAsk);
        }

        [Fact]
        public void Delta_updates_adds_and_hides_zero_volume()
        {
            var book = NewBook();
            book.Apply(Frame(10, true, [(30850, 1250), (30849, 800)], [(30852, 900)]));
            book.CreateView();

            Assert.True(book.Apply(Frame(11, false, [(30850, 0), (30848, 500)], [(30852, 1500)])));
            var view = book.CreateView();
            Assert.False(view.Reset);
            Assert.Equal([308.49m, 308.48m], view.Bids.Select(l => l.Price)); // 30850 обнулился
            Assert.Equal(308.49m, view.BestBid);
            Assert.Equal(1500, view.Asks[0].Volume);
        }

        [Fact]
        public void Stale_and_duplicate_deltas_ignored()
        {
            var book = NewBook();
            book.Apply(Frame(10, true, [(30850, 1250)], []));
            Assert.True(book.Apply(Frame(12, false, [(30850, 100)], [])));
            Assert.False(book.Apply(Frame(11, false, [(30850, 999)], [])));
            Assert.False(book.Apply(Frame(12, false, [(30850, 999)], [])));
            Assert.Equal(100, book.CreateView().Bids[0].Volume);
        }

        [Fact]
        public void Delta_without_snapshot_ignored()
        {
            var book = NewBook();
            Assert.False(book.Apply(Frame(5, false, [(30850, 100)], [])));
            Assert.False(book.HasSnapshot);
        }

        [Fact]
        public void Reconnect_snapshot_replaces_book_and_resets_sequence()
        {
            var book = NewBook();
            book.Apply(Frame(10, true, [(30850, 1250), (30849, 800)], []));
            book.CreateView();

            book.Apply(Frame(3, true, [(30900, 700)], [])); // счётчик сервера мог сброситься
            var view = book.CreateView();
            Assert.True(view.Reset);
            Assert.Equal([309.00m], view.Bids.Select(l => l.Price));
            Assert.True(book.Apply(Frame(4, false, [(30900, 600)], [])));
        }

        [Fact]
        public void Empty_sides_give_null_best()
        {
            var book = NewBook();
            book.Apply(Frame(1, true, [], []));
            var view = book.CreateView();
            Assert.Empty(view.Bids);
            Assert.Null(view.BestBid);
            Assert.Null(view.BestAsk);
        }

        [Fact]
        public void Different_decimals_normalized()
        {
            var book = new OrderBook("VTBR@TQBR", 3);
            book.Apply(new OrderBookFrame("VTBR@TQBR", 1, true, DateTimeOffset.UtcNow,
                [new BookLevel(8512, 10)], [], null, null));
            Assert.Equal(8.512m, book.CreateView().BestBid);
        }
    }
}
