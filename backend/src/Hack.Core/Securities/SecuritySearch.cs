using Hack.Core.Securities.models;

namespace Hack.Core.Securities
{
    public static class SecuritySearch
    {
        public static IReadOnlyList<SecurityInfo> Search(IEnumerable<SecurityInfo> source, string? query, int limit = 50)
        {
            if (string.IsNullOrWhiteSpace(query))
                return source.OrderBy(s => s.Board).ThenBy(s => s.Id, StringComparer.Ordinal).Take(limit).ToList();

            var q = query.Trim();
            return source
                .Select(s => (Security: s, Rank: Rank(s, q)))
                .Where(x => x.Rank >= 0)
                .OrderBy(x => x.Rank)
                .ThenBy(x => x.Security.Board)
                .ThenBy(x => x.Security.Id, StringComparer.Ordinal)
                .Take(limit)
                .Select(x => x.Security)
                .ToList();
        }

        // 0 — точное совпадение, 1 — префикс, 2 — вхождение; Id ловит числовые id фьючерсов.
        private static int Rank(SecurityInfo s, string q)
        {
            if (Eq(s.Id, q) || Eq(s.ShortName, q) || Eq(s.Isin, q))
                return 0;
            if (Starts(s.Id, q) || Starts(s.ShortName, q) || Starts(s.Isin, q))
                return 1;
            if (Has(s.Id, q) || Has(s.ShortName, q) || Has(s.Isin, q) || Has(s.Name, q))
                return 2;
            return -1;
        }

        private static bool Eq(string? a, string b) => a?.Equals(b, StringComparison.OrdinalIgnoreCase) == true;
        private static bool Starts(string? a, string b) => a?.StartsWith(b, StringComparison.OrdinalIgnoreCase) == true;
        private static bool Has(string? a, string b) => a?.Contains(b, StringComparison.OrdinalIgnoreCase) == true;
    }
}
