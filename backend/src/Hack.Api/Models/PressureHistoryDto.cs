namespace Hack.Api.Models
{
    public sealed record PressureHistoryDto(string SecurityId, IReadOnlyList<PressurePointDto> Points);
}
