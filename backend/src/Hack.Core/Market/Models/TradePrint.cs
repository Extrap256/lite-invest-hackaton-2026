namespace Hack.Core.Market.Models
{
    public readonly record struct TradePrint(long Price, double Volume, DateTimeOffset Time, bool IsBuy);
}
