namespace Hack.Core.Market.Models
{
    public sealed record TickBatch(
        string SecurityId,
        bool IsHistory,
        DateTimeOffset ReceivedAt,
        IReadOnlyList<TradePrint> Trades) : UpstreamMessage(SecurityId);
}
