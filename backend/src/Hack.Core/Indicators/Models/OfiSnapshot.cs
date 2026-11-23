namespace Hack.Core.Indicators.Models
{
    /// <summary>
    /// Live-состояние OFI под контракт v0.2
    /// windowSum — только вклад стакана
    /// buy/sell — агрессивные тики отдельно
    /// </summary>
    public sealed record OfiSnapshot(
        string SecurityId,
        DateTimeOffset Timestamp,
        bool Reset,
        double CurrentImbalance,
        double WindowSum,
        int WindowSeconds,
        double BuyVolume,
        double SellVolume);
}
