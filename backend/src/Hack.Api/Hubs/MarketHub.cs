using Hack.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace Hack.Api.Hubs
{
    public sealed class MarketHub(SubscriptionService subscriptions) : Hub
    {
        public Task Subscribe(string securityId) => subscriptions.SubscribeAsync(Context.ConnectionId, securityId);

        public Task Unsubscribe(string securityId) => subscriptions.UnsubscribeAsync(Context.ConnectionId, securityId);

        public override Task OnDisconnectedAsync(Exception? exception) =>
            subscriptions.DisconnectAsync(Context.ConnectionId);
    }
}
