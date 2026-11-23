using Hack.Cassandra.Hubs;

namespace Hack.Core.Tests
{
    public class ExponentialRetryPolicyTests
    {
        [Fact]
        public void Doubles_and_caps_at_15s()
        {
            Assert.Equal(TimeSpan.FromSeconds(1), ExponentialRetryPolicy.Delay(0));
            Assert.Equal(TimeSpan.FromSeconds(8), ExponentialRetryPolicy.Delay(3));
            Assert.Equal(TimeSpan.FromSeconds(15), ExponentialRetryPolicy.Delay(4));
            Assert.Equal(TimeSpan.FromSeconds(15), ExponentialRetryPolicy.Delay(20));
        }
    }
}
