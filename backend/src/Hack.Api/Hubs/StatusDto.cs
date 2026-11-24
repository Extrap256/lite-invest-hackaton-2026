using Hack.Core.Market;

namespace Hack.Api.Hubs
{
    /// <summary>
    /// Статус для фронта по контракту v0.2
    /// </summary>
    public sealed record StatusDto(string SecurityId, UpstreamState State, string? Message);
}
