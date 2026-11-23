namespace Hack.Core.Indicators.Models
{
    public sealed record PressureSnapshot(
        string SecurityId,
        DateTimeOffset Timestamp,
        bool Reset,
        double BidVolume,
        double AskVolume,
        double Ratio,
        IReadOnlyList<PressurePoint> History);
}
