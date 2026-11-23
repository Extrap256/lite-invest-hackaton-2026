using Hack.Core.Securities;
using Hack.Core.Securities.models;

namespace Hack.Core.Tests
{
    public class SecuritySearchTests
    {
        private static readonly SecurityInfo Sber = new("SBER@TQBR", "ПАО Сбербанк", "Сбербанк", "RU0009029540", 0, 1, 2, 0.01m, 0.01m);
        private static readonly SecurityInfo Sberp = new("SBERP@TQBR", "ПАО Сбербанк (прив.)", "Сбербанк-п", "RU0009029557", 0, 1, 2, 0.01m, 0.01m);
        private static readonly SecurityInfo Mix = new("5551932", "MIX-12.26 (MXZ6)", "MXZ6", "MIX-12.26", 1, 1, 0, 1m, 1m);
        private static readonly SecurityInfo[] All = [Mix, Sberp, Sber];

        [Fact]
        public void Ticker_search_orders_exact_id_first()
        {
            var result = SecuritySearch.Search(All, "SBER");
            Assert.Equal(["SBER@TQBR", "SBERP@TQBR"], result.Select(s => s.Id));
        }

        [Fact]
        public void Finds_future_by_numeric_id()
            => Assert.Equal("5551932", Assert.Single(SecuritySearch.Search(All, "5551932")).Id);

        [Fact]
        public void Finds_future_by_contract_name()
            => Assert.Equal("5551932", Assert.Single(SecuritySearch.Search(All, "MIX-12")).Id);

        [Fact]
        public void Empty_query_returns_limited_list()
            => Assert.Equal(2, SecuritySearch.Search(All, null, limit: 2).Count);

        [Fact]
        public void No_match_returns_empty()
            => Assert.Empty(SecuritySearch.Search(All, "NOPE"));
    }
}
