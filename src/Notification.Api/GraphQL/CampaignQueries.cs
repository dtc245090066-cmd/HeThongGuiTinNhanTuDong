using Notification.Api.DTOs;
using Notification.Api.Services;

namespace Notification.Api.GraphQL;

public sealed class CampaignQueries
{
    public Task<IReadOnlyList<CampaignResponse>> GetCampaignsAsync(
        [Service] ICampaignService campaignService,
        CancellationToken cancellationToken) =>
        campaignService.LayDanhSachChienDichAsync(cancellationToken);

    public Task<CampaignDetailResponse?> GetCampaignAsync(
        int id,
        [Service] ICampaignService campaignService,
        CancellationToken cancellationToken) =>
        campaignService.LayChiTietChienDichAsync(id, cancellationToken);
}
