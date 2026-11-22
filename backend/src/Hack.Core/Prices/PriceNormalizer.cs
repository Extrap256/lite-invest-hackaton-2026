namespace Hack.Core.Prices
{
    public static class PriceNormalizer
    {
        public static decimal ToPrice(long raw, int decimals)
        {
            var scale = 1m;
            for (var i = 0; i < decimals; i++) scale *= 10m;
            return raw / scale;
        }
    }
}
