using Microsoft.AspNetCore.SignalR;
using Notification.Core.Realtime;

namespace Notification.Api.Hubs;

public sealed class NotificationHub : Hub
{
    public Task JoinCampaign(int campaignId)
    {
        return Groups.AddToGroupAsync(Context.ConnectionId, $"campaign-{campaignId}");
    }

    public Task LeaveCampaign(int campaignId)
    {
        return Groups.RemoveFromGroupAsync(Context.ConnectionId, $"campaign-{campaignId}");
    }

    public Task ReportCampaignStatus(CampaignRealtimeEvent eventData)
    {
        return Clients.All.SendAsync("CampaignChanged", eventData);
    }

    public async Task ReportDeliveryStatus(DeliveryRealtimeEvent eventData)
    {
        await Clients.All.SendAsync("DeliveryChanged", eventData);
        await Clients.Group($"campaign-{eventData.CampaignId}")
            .SendAsync("DeliveryChanged", eventData);
    }
}
