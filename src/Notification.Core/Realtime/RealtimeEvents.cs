namespace Notification.Core.Realtime;

public sealed record CampaignRealtimeEvent(
    int CampaignId,
    string CampaignName,
    string Status,
    DateTimeOffset OccurredAt);

public sealed record DeliveryRealtimeEvent(
    int DeliveryId,
    int CampaignId,
    int RecipientId,
    string Status,
    int RetryCount,
    string? Error,
    DateTimeOffset OccurredAt);
