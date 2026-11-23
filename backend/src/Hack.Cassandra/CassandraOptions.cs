namespace Hack.Cassandra
{
    public sealed class CassandraOptions
    {
        public const string SectionName = "Cassandra";

        public string BaseUrl { get; set; } = "https://api-cassandra.lite-invest.com";
        public string Email { get; set; } = "";
        public string Password { get; set; } = "";

        public int HubSilenceSeconds { get; set; } = 120; // watchdog: молчание данных при живых пингах
        public int MaxUpstreamConnections { get; set; } = 10; // лимит из рекомендаций API
        public int SubscriptionGraceSeconds { get; set; } = 30; // пауза перед закрытием осиротевшего соединения
    }
}
