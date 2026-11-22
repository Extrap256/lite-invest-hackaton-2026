using System;
using System.Collections.Generic;
using System.Text;
using Hack.Core.Prices;

namespace Hack.Core.Tests
{
    public class PriceNormalizerTests
    {
        [Theory]
        [InlineData(30852, 2, 308.52)]   // SBER
        [InlineData(8512, 3, 8.512)]     // VTBR
        [InlineData(95000, 0, 95000)]    // фьючерс
        public void Converts_raw_to_rubles(long raw, int decimals, double expected)
            => Assert.Equal((decimal)expected, PriceNormalizer.ToPrice(raw, decimals));
    }
}
