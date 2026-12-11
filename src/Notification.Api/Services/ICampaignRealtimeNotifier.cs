using Notification.Core.Realtime;

namespace Notification.Api.Services;

public interface ICampaignRealtimeNotifier
{
    Task PublishCampaignChangedAsync(
        CampaignRealtimeEvent eventData,
        CancellationToken cancellationToken);

    Task PublishDeliveryChangedAsync(
        DeliveryRealtimeEvent eventData,
        CancellationToken cancellationToken);
}
