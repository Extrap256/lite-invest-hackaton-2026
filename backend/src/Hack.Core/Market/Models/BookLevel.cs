namespace Hack.Core.Market.Models
{
    // Price — целые минимальные единицы (×10^decimals);
    public readonly record struct BookLevel(long Price, double Volume);
}
