namespace Hack.Api.Models
{
    public sealed record OfiHistoryDto(string SecurityId, int WindowSeconds, IReadOnlyList<OfiPointDto> Points);
}
