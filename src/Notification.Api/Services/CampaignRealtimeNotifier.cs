using Microsoft.AspNetCore.SignalR;
using Notification.Api.Hubs;
using Notification.Core.Realtime;

namespace Notification.Api.Services;

public sealed class CampaignRealtimeNotifier(IHubContext<NotificationHub> hubContext)
    : ICampaignRealtimeNotifier
{
    public Task PublishCampaignChangedAsync(
        CampaignRealtimeEvent eventData,
        CancellationToken cancellationToken)
    {
        return hubContext.Clients.All.SendAsync(
            "CampaignChanged",
            eventData,
            cancellationToken);
    }

    public async Task PublishDeliveryChangedAsync(
        DeliveryRealtimeEvent eventData,
        CancellationToken cancellationToken)
    {
        await hubContext.Clients.All.SendAsync(
            "DeliveryChanged",
            eventData,
            cancellationToken);

        await hubContext.Clients
            .Group($"campaign-{eventData.CampaignId}")
            .SendAsync(
                "DeliveryChanged",
                eventData,
                cancellationToken);
    }
}
