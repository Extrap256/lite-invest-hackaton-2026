using System.Text.Json;
using Hack.Core.Market.Models;

namespace Hack.Cassandra.Hubs
{
    public static class HubFrameParsers
    {
        // Cassandra пишет московские часы как UTC — переводим в настоящий UTC.
        private static readonly TimeSpan MoscowShift = TimeSpan.FromHours(3);

        public static OrderBookFrame? ParseOrderBook(JsonElement root, string securityId, bool isSnapshot, DateTimeOffset receivedAt)
        {
            if (root.ValueKind != JsonValueKind.Object)
                return null;
            if (!root.TryGetProperty("s", out var s) || s.ValueKind != JsonValueKind.String)
                return null;
            if (!string.Equals(s.GetString(), securityId, StringComparison.OrdinalIgnoreCase))
                return null;
            if (!root.TryGetProperty("i", out var i) || !i.TryGetInt64(out var seq))
                return null;

            var bids = ParseLevels(root, "b");
            var asks = ParseLevels(root, "a");
            if (bids is null || asks is null)
                return null;

            return new OrderBookFrame(securityId, seq, isSnapshot, receivedAt, bids, asks, ReadRounded(root, "bb"), ReadRounded(root, "ba"));
        }

        private static List<BookLevel>? ParseLevels(JsonElement root, string name)
        {
            // a/b = null (неторгуемая сторона) — пустой список, не ошибка кадра.
            if (!root.TryGetProperty(name, out var arr) || arr.ValueKind == JsonValueKind.Null)
                return [];
            if (arr.ValueKind != JsonValueKind.Array)
                return null;

            var levels = new List<BookLevel>();
            foreach (var el in arr.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object)
                    continue;
                if (!el.TryGetProperty("p", out var p) || p.ValueKind != JsonValueKind.Number)
                    continue;
                var v = el.TryGetProperty("l", out var l)
                    && l.ValueKind == JsonValueKind.Object
                    && l.TryGetProperty("v", out var vv)
                    && vv.ValueKind == JsonValueKind.Number
                    ? vv.GetDouble()
                    : 0;
                levels.Add(new BookLevel((long)Math.Round(p.GetDouble()), v)); // веб тоже округляет p
            }
            return levels;
        }

        public static TickBatch? ParseTicks(JsonElement root, string securityId, bool isHistory, DateTimeOffset receivedAt)
        {
            if (root.ValueKind != JsonValueKind.Array)
                return null;
            var trades = new List<TradePrint>();
            foreach (var el in root.EnumerateArray())
            {
                if (el.ValueKind != JsonValueKind.Object)
                    continue;
                if (!el.TryGetProperty("p", out var p) || p.ValueKind != JsonValueKind.Number)
                    continue;
                if (!el.TryGetProperty("v", out var v) || v.ValueKind != JsonValueKind.Number || v.GetDouble() <= 0)
                    continue;

                var time = el.TryGetProperty("t", out var t) && t.TryGetInt64(out var ms)
                    ? DateTimeOffset.FromUnixTimeMilliseconds(ms) - MoscowShift
                    : receivedAt; // веб при отсутствии t подставляет время приема

                // Наблюдение 25.11: type — константа 1 (не сторона!), сторона в s: 0 — buy, 1 — sell.
                // Подтверждено сверкой с лучшими ценами: s=0 у аска, s=1 у бида. Fallback — type (как веб)
                var isBuy = el.TryGetProperty("s", out var sVal) && sVal.ValueKind == JsonValueKind.Number && sVal.TryGetInt32(out var sideVal)
                    ? sideVal == 0
                    : !el.TryGetProperty("type", out var type) || !type.TryGetInt32(out var side) || side == 0;
                trades.Add(new TradePrint((long)Math.Round(p.GetDouble()), v.GetDouble(), time, isBuy));
            }

            return trades.Count == 0 ? null : new TickBatch(securityId, isHistory, receivedAt, trades);
        }

        private static long? ReadRounded(JsonElement root, string name) =>
            root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? (long)Math.Round(v.GetDouble()) : null;
    }
}
