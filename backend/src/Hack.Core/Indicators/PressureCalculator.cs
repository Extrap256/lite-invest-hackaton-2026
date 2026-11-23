using Hack.Core.Indicators.Models;
using Hack.Core.Market.Models;

namespace Hack.Core.Indicators
{
    public static class PressureCalculator
    {
        public static PressureValue Compute(OrderBookView view)
        {
            double bid = 0, ask = 0;
            foreach (var level in view.Bids)
                bid += level.Volume;
            foreach (var level in view.Asks)
                ask += level.Volume;
            var total = bid + ask;
            return new PressureValue(bid, ask, total > 0 ? bid / total : 0.5); // пустой стакан — нейтраль
        }
    }
}
