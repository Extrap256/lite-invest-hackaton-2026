namespace Hack.Core.Indicators.Models
{
    public readonly record struct OfiPoint(DateTimeOffset Timestamp, double Value, double WindowSum);
}
