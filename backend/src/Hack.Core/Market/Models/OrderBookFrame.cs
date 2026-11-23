namespace Hack.Core.Market.Models
{
    public sealed record OrderBookFrame(
        string SecurityId,
        long Sequence,
        bool IsSnapshot,
        DateTimeOffset ReceivedAt,
        IReadOnlyList<BookLevel> Bids,
        IReadOnlyList<BookLevel> Asks,
        long? BestBid,
        long? BestAsk) : UpstreamMessage(SecurityId);
}
