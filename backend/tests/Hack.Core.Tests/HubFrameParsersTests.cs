using System.Text.Json;
using Hack.Cassandra.Hubs;

namespace Hack.Core.Tests
{
    public class HubFrameParsersTests
    {
        private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
        private static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement;

        [Fact]
        public void Side_taken_from_s_not_type()
        {
            var batch = HubFrameParsers.ParseTicks(Json("""
        [{"p":28553,"v":3,"s":0,"type":1},{"p":28549,"v":35,"s":1,"type":1}]
        """), "SBER@TQBR", false, Now);
            Assert.NotNull(batch);
            Assert.True(batch!.Trades[0].IsBuy);   // s=0 → buy, несмотря на type=1
            Assert.False(batch.Trades[1].IsBuy);
        }
        [Fact]
        public void Parses_snapshot_and_keeps_zero_volume()
        {
            var frame = HubFrameParsers.ParseOrderBook(Json("""
            {"i":10,"s":"SBER@TQBR","b":[{"p":30850,"l":{"v":1250}},{"p":30849,"l":{"v":0}}],"a":[{"p":30852,"l":{"v":900}}],"bb":30850,"ba":30852}
            """), "SBER@TQBR", true, Now);
            Assert.NotNull(frame);
            Assert.True(frame!.IsSnapshot);
            Assert.Equal(10, frame.Sequence);
            Assert.Equal(0, frame.Bids[1].Volume);
            Assert.Equal(30850, frame.BestBid);
        }

        [Fact]
        public void Drops_foreign_security_and_missing_sequence()
        {
            Assert.Null(HubFrameParsers.ParseOrderBook(Json("""{"i":1,"s":"GAZP@TQBR","a":[],"b":[]}"""), "SBER@TQBR", false, Now));
            Assert.Null(HubFrameParsers.ParseOrderBook(Json("""{"s":"SBER@TQBR","a":[],"b":[]}"""), "SBER@TQBR", false, Now));
        }

        [Fact]
        public void Null_sides_are_empty_not_error()
        {
            var frame = HubFrameParsers.ParseOrderBook(Json("""{"i":1,"s":"SBER@TQBR","a":null,"b":null}"""), "SBER@TQBR", true, Now);
            Assert.NotNull(frame);
            Assert.Empty(frame!.Asks);
            Assert.Empty(frame.Bids);
        }

        [Fact]
        public void Ticks_correct_moscow_time_and_side()
        {
            // 10:00 «как UTC» (на деле МСК) → 07:00Z
            var ms = new DateTimeOffset(2026, 11, 23, 10, 0, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();
            var batch = HubFrameParsers.ParseTicks(Json($$"""
            [{"p":30852,"v":5,"t":{{ms}},"s":0,"type":1},{"p":30850,"v":3,"t":{{ms}},"s":1,"type":1}]
            """), "SBER@TQBR", false, Now);
            Assert.NotNull(batch);
            Assert.Equal(new DateTimeOffset(2026, 11, 23, 7, 0, 0, TimeSpan.Zero), batch!.Trades[0].Time);
            Assert.True(batch.Trades[0].IsBuy);
            Assert.False(batch.Trades[1].IsBuy);
        }

        [Fact]
        public void Empty_tick_batch_is_null()
            => Assert.Null(HubFrameParsers.ParseTicks(Json("[]"), "SBER@TQBR", true, Now));
    }


}
