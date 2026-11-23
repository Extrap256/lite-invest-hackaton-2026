namespace Hack.Core.Market.Models
{
    public sealed record UpstreamStatus(
        string SecurityId,
        HubKind Hub,
        UpstreamState State,
        string? Message) : UpstreamMessage(SecurityId);
}
