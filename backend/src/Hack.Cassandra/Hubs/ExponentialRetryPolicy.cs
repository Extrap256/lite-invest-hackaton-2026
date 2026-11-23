using Microsoft.AspNetCore.SignalR.Client;

namespace Hack.Cassandra.Hubs
{
    public sealed class ExponentialRetryPolicy : IRetryPolicy
    {
        public static TimeSpan Delay(long attempt) => TimeSpan.FromSeconds(Math.Min(Math.Pow(2, attempt), 15));

        public TimeSpan? NextRetryDelay(RetryContext retryContext) => Delay(retryContext.PreviousRetryCount);
    }
}
