using System.Text.Json;
using Hack.Core.Securities.models;

namespace Hack.Cassandra.Securities
{
    public static class SecurityCatalogParser
    {
        public static SecurityPage ParsePage(string json)
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.False)
                throw new InvalidOperationException($"data:false: {GetString(root, "message") ?? "отказ сервера"}");

            var rows = FindArray(root);
            if (rows.ValueKind != JsonValueKind.Array)
                return new SecurityPage(0, []);

            var items = new List<SecurityInfo>();
            var raw = 0;
            foreach (var row in rows.EnumerateArray())
            {
                raw++;
                if (row.ValueKind != JsonValueKind.Object)
                    continue;

                var id = GetString(row, "securityId");
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                var decimals = GetInt(row, "decimals");
                if (decimals is not (>= 0 and <= 8))  // без decimals нормализация невозможна
                    continue;

                // Просроченные фьючерсы не показываем (2100-01-01 — вечный, остаётся).
                var exp = GetString(row, "dateExpiration");
                if (exp is not null && DateTime.TryParse(exp, out var expDate) &&
                    expDate.Date < DateTime.UtcNow.AddHours(3).Date) continue;

                var shortName = GetString(row, "shortName") ?? id;
                var fullName = GetString(row, "fullName");
                var isin = GetString(row, "isin");
                var board = GetInt(row, "board") ?? 0;
                var lot = GetInt(row, "lot") ?? 1;
                var priceStep = GetDecimal(row, "priceStep") ?? 0m;
                var priceStepCost = GetDecimal(row, "priceStepCost") ?? 0m;

                // У фьючерса isin — имя контракта (MIX-12.26), shortName — биржевой тикер (MXZ6).
                var name = board == 1 && !string.IsNullOrWhiteSpace(isin)
                    ? $"{isin} ({shortName})"
                    : string.IsNullOrWhiteSpace(fullName) ? shortName : fullName!;

                items.Add(new SecurityInfo(id, name, shortName, isin, board, lot, decimals.Value, priceStep, priceStepCost));
            }
            return new SecurityPage(raw, items);
        }

        private static JsonElement FindArray(JsonElement root)
        {
            if (root.ValueKind == JsonValueKind.Array)
                return root;
            if (root.ValueKind != JsonValueKind.Object)
                return default;
            foreach (var name in (string[])["data", "items", "securities", "result"])
                if (root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array)
                    return v;
            foreach (var prop in root.EnumerateObject())
                if (prop.Value.ValueKind == JsonValueKind.Array)
                    return prop.Value;
            return default;
        }

        private static string? GetString(JsonElement o, string n) =>
            o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

        private static int? GetInt(JsonElement o, string n) =>
            o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : null;

        private static decimal? GetDecimal(JsonElement o, string n) =>
            o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDecimal(out var d) ? d : null;
    }
}
