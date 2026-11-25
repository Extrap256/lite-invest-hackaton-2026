using System.Diagnostics.CodeAnalysis;

namespace Hack.Core.Indicators
{
    /// <summary>
    /// Состояния по инструментам
    /// При отписке НЕ удаляем — история и окно живут дальше
    /// </summary>
    public sealed class IndicatorStore(TimeSpan window, int historyCapacity = 86_400)
    {
        private readonly Dictionary<string, IndicatorState> _states = new(StringComparer.OrdinalIgnoreCase);
        private readonly Lock _gate = new();

        public int WindowSeconds { get; } = (int)window.TotalSeconds;
        public IndicatorState GetOrCreate(string securityId)
        {
            lock (_gate)
            {
                if (_states.TryGetValue(securityId, out var state)) return state;
                state = new IndicatorState(securityId, window, historyCapacity);
                _states[securityId] = state;
                return state;
            }
        }

        public bool TryGet(string securityId, [MaybeNullWhen(false)] out IndicatorState state)
        {
            lock (_gate) return _states.TryGetValue(securityId, out state);
        }
    }
}
