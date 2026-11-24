namespace Hack.Api.Models
{
    public sealed record HealthDto(string Status, bool CassandraAuth, bool Securities);
}
