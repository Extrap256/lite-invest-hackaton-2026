namespace Hack.Core.Market.Models
{
    /// <summary>
    /// Нормализованное полное состояние стакана под контракт v0.2 (цены — рубли)
    /// </summary>
    public sealed record OrderBookView(
    string SecurityId,
    DateTimeOffset Timestamp,
    bool Reset,
    bool IsSnapshot,
    IReadOnlyList<PriceLevel> Bids,   // по убыванию цены, только v > 0
    IReadOnlyList<PriceLevel> Asks,   // по возрастанию цены, только v > 0
    decimal? BestBid,
    decimal? BestAsk);
}
