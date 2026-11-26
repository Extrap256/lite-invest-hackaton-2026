using Hack.Api.Services;
using Xunit;

namespace Hack.Core.Tests;

public class SubscriptionRegistryTests
{
    [Fact]
    public void Multiple_securities_per_connection()
    {
        var r = new SubscriptionRegistry();
        Assert.True(r.Add("c1", "SBER@TQBR"));
        Assert.True(r.Add("c1", "VTBR@TQBR"));
        Assert.False(r.Add("c1", "SBER@TQBR")); // идемпотентно
        Assert.True(r.HasSubscribers("SBER@TQBR"));
        Assert.True(r.HasSubscribers("VTBR@TQBR"));

        Assert.True(r.Remove("c1", "SBER@TQBR"));
        Assert.False(r.HasSubscribers("SBER@TQBR"));
        Assert.True(r.HasSubscribers("VTBR@TQBR"));

        Assert.Equal(["VTBR@TQBR"], r.RemoveConnection("c1"));
        Assert.False(r.HasSubscribers("VTBR@TQBR"));
    }

    [Fact]
    public void Shared_security_counts_across_connections()
    {
        var r = new SubscriptionRegistry();
        r.Add("c1", "SBER@TQBR");
        r.Add("c2", "SBER@TQBR");
        r.Remove("c1", "SBER@TQBR");
        Assert.True(r.HasSubscribers("SBER@TQBR"));
        r.RemoveConnection("c2");
        Assert.False(r.HasSubscribers("SBER@TQBR"));
    }
}