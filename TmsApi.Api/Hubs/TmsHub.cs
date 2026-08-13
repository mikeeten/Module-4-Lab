using Microsoft.AspNetCore.SignalR;
using TmsApi.Application.Hubs;

namespace TmsApi.Api.Hubs
{
    public class TmsHub : Hub<ITmsHubClient>
    {
        // No methods needed — broadcasts are done via Clients.All
    }
}
