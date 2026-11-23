namespace Hack.Cassandra.Auth.Models
{
    public sealed record TokenPair(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);
}
