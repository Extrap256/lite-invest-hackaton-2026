using Hack.Api.Hubs;
using Hack.Core.Market.Models;

namespace Hack.Core.Tests
{
    public class SecurityFeedTests
    {
        private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

        private static OrderBookView View(bool reset) =>
            new("SBER@TQBR", Now, reset, reset, [], [], null, null);

        [Fact]
        public void Empty_feed_returns_null()
            => Assert.Null(new SecurityFeed("SBER@TQBR").TryTake(Now));

        [Fact]
        public void Reset_is_ored_across_batch_and_consumed_once()
        {
            var feed = new SecurityFeed("SBER@TQBR");
            feed.Update(View(reset: true));
            feed.Update(View(reset: false));

            var take = feed.TryTake(Now);
            Assert.NotNull(take);
            Assert.True(take!.Value.Reset);
            Assert.True(take.Value.ViewDirty);

            Assert.Null(feed.TryTake(Now)); // потреблено, ещё не устарело
        }

        [Fact]
        public void Stale_feed_resends_every_second_without_dirty()
        {
            var feed = new SecurityFeed("SBER@TQBR");
            feed.Update(View(reset: false));
            Assert.NotNull(feed.TryTake(Now));
            Assert.Null(feed.TryTake(Now.AddMilliseconds(500)));
            var resend = feed.TryTake(Now.AddSeconds(1.5));
            Assert.NotNull(resend);
            Assert.False(resend!.Value.ViewDirty);
        }
    }
}
