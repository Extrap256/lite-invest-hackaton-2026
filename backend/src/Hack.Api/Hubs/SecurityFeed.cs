using Hack.Core.Market.Models;

namespace Hack.Api.Hubs
{
    /// <summary>
    /// Кэш последнего состояния бумаги для рассылки ~10 Гц
    /// Потоки: конвейер + таймер рассылки
    /// </summary>
    public sealed class SecurityFeed(string securityId)
    {
        private readonly object _gate = new();
        private OrderBookView? _view;
        private bool _viewDirty;
        private bool _reset;
        private DateTimeOffset _lastSentAt = DateTimeOffset.MinValue;

        public string SecurityId { get; } = securityId;

        public void Update(OrderBookView view)
        {
            lock (_gate)
            {
                _view = view;
                _viewDirty = true;
                _reset |= view.Reset;
            }
        }

        /// <summary>
        /// Грязное состояние или устаревшее (>1 с) — чтобы распад окна был виден и в тишине
        /// </summary>
        public (OrderBookView View, bool ViewDirty, bool Reset)? TryTake(DateTimeOffset now)
        {
            lock (_gate)
            {
                if (_view is null || (!_viewDirty && now - _lastSentAt < TimeSpan.FromSeconds(1))) return null;
                var result = (_view, _viewDirty, _reset);
                _viewDirty = false;
                _reset = false;
                _lastSentAt = now;
                return result;
            }
        }
    }
}
