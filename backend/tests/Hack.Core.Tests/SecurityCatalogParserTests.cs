using Hack.Cassandra.Securities;

namespace Hack.Core.Tests
{
    public class SecurityCatalogParserTests
    {
        private const string Sber = """
        {"securityId":"SBER@TQBR","board":0,"lot":1,"decimals":2,"priceStep":0.01,
         "priceStepCost":0.01,"shortName":"Сбербанк","fullName":"ПАО Сбербанк","isin":"RU0009029540"}
        """;

        [Fact]
        public void Parses_raw_array()
        {
            var page = SecurityCatalogParser.ParsePage($"[{Sber}]");
            var s = Assert.Single(page.Items);
            Assert.Equal("SBER@TQBR", s.Id);
            Assert.Equal(2, s.Decimals);
            Assert.Equal(0.01m, s.PriceStep);
        }

        [Fact]
        public void Parses_data_envelope()
        {
            var page = SecurityCatalogParser.ParsePage($$"""{"data":[{{Sber}}],"message":null}""");
            Assert.Single(page.Items);
        }

        [Fact]
        public void Futures_numeric_id_and_contract_name()
        {
            const string row = """
            {"securityId":"5551932","board":1,"lot":1,"decimals":0,"priceStep":1,
             "shortName":"MXZ6","fullName":"Фьючерс на индекс","isin":"MIX-12.26"}
            """;
            var s = Assert.Single(SecurityCatalogParser.ParsePage($"[{row}]").Items);
            Assert.Equal("5551932", s.Id);
            Assert.Equal(0, s.Decimals);
            Assert.Equal("MIX-12.26 (MXZ6)", s.Name);
        }

        [Fact]
        public void Skips_rows_without_decimals_but_counts_raw()
        {
            var page = SecurityCatalogParser.ParsePage($$"""[{{Sber}},{"securityId":"BAD@TQBR"}]""");
            Assert.Equal(2, page.RawCount);
            Assert.Single(page.Items);
        }

        [Fact]
        public void Throws_on_data_false()
        {
            Assert.Throws<InvalidOperationException>(
                () => SecurityCatalogParser.ParsePage("""{"data":false,"message":"отказ"}"""));
        }
    }
}
