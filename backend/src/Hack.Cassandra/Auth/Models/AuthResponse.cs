namespace Hack.Cassandra.Auth.Models
{
    internal sealed record AuthResponse(string AccessToken, string RefreshToken, int ExpireMinute);
}
