using Hack.Core.Securities;

namespace Hack.Core.Market
{
    public sealed class OrderBookStore(ISecurityCatalog catalog)
    {
        private readonly Dictionary<string, OrderBook> _books = new(StringComparer.OrdinalIgnoreCase);
        private readonly Lock _gate = new();

        public OrderBook? GetOrCreate(string securityId)
        {
            lock (_gate)
            {
                if (_books.TryGetValue(securityId, out var book))
                    return book;
                if (!catalog.TryGet(securityId, out var info))
                    return null;
                book = new OrderBook(info.Id, info.Decimals);
                _books[securityId] = book;
                return book;
            }
        }

        public void Remove(string securityId)
        {
            lock (_gate)
                _books.Remove(securityId);
        }
    }
}
