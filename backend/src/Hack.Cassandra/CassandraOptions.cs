namespace Hack.Cassandra
{
    public sealed class CassandraOptions
    {
        public const string SectionName = "Cassandra";

        public string BaseUrl { get; set; } = "https://api-cassandra.lite-invest.com";
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";
    }
}
