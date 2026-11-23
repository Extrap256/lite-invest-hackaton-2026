using Hack.Core.Market;
using Hack.Core.Securities;
using Hack.Core.Securities.models;

namespace Hack.Core.Tests
{
    public class OrderBookStoreTests
    {
        private sealed class FakeCatalog(params SecurityInfo[] items) : ISecurityCatalog
        {
            private readonly Dictionary<string, SecurityInfo> _map =
                items.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);

            public bool IsReady => true;
            public bool TryGet(string securityId, out SecurityInfo security) => _map.TryGetValue(securityId, out security);
            public IReadOnlyList<SecurityInfo> Search(string? query, int limit = 50) => [.. _map.Values];
            public Task EnsureReadyAsync(CancellationToken ct = default) => Task.CompletedTask;
        }

        [Fact]
        public void Creates_book_with_catalog_decimals_and_reuses_it()
        {
            var store = new OrderBookStore(new FakeCatalog(
                new SecurityInfo("SBER@TQBR", "Сбер", "SBER", null, 0, 1, 2, 0.01m, 0.01m)));
            var book = store.GetOrCreate("sber@tqbr");
            Assert.NotNull(book);
            Assert.Equal(2, book!.Decimals);
            Assert.Same(book, store.GetOrCreate("SBER@TQBR"));
        }

        [Fact]
        public void Unknown_security_returns_null()
            => Assert.Null(new OrderBookStore(new FakeCatalog()).GetOrCreate("NOPE@TQBR"));
    }
}
