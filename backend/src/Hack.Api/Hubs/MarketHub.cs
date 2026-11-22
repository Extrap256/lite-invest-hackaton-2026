using Microsoft.AspNetCore.SignalR;

namespace Hack.Api.Hubs
{
    public class MarketHub : Hub
    {
        public Task Subscribe(string securityId) => Task.CompletedTask;   // TODO: upstream-подписка
        public Task Unsubscribe(string securityId) => Task.CompletedTask;
    }
}
