using System.Text.Json;

namespace Hack.Cassandra
{
    internal static class CassandraJson
    {
        public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    }
}
