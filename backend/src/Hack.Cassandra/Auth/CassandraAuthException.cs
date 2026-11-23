namespace Hack.Cassandra.Auth
{
    public sealed class CassandraAuthException(int status, int? retryAfterMs, string message)
    : Exception(message)
    {
        public int Status { get; } = status;
        public int? RetryAfterMs { get; } = retryAfterMs;
    }
}
