namespace Hack.Core.Indicators
{
    /// <summary>
    /// Кольцевой буфер: старые точки вытесняются, порядок старый заменяется новым. Не потокобезопасен (lock снаружи)
    /// </summary>
    public sealed class RingBuffer<T>(int capacity)
    {
        private readonly T[] _items = new T[capacity];
        private int _next;
        private int _count;

        public int Count => _count;

        public void Add(T item)
        {
            _items[_next] = item;
            _next = (_next + 1) % capacity;
            if (_count < capacity)
                _count++;
        }

        public IReadOnlyList<T> ToList() => Last(_count);

        public IReadOnlyList<T> Last(int count)
        {
            count = Math.Min(count, _count);
            var result = new List<T>(count);
            var start = (_next - count + capacity) % capacity;
            for (var i = 0; i < count; i++)
                result.Add(_items[(start + i) % capacity]);
            return result;
        }
    }
}
