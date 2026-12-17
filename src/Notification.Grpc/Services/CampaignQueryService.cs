using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Notification.Grpc.Contracts;
using Notification.Infrastructure.Data;

namespace Notification.Grpc.Services;

public sealed class CampaignQueryService(ApplicationDbContext db)
    : CampaignQuery.CampaignQueryBase
{
    public override async Task<CampaignListReply> GetCampaigns(
        Empty request,
        ServerCallContext context)
    {
        var campaigns = await db.Campaigns
            .AsNoTracking()
            .OrderByDescending(campaign => campaign.NgayTao)
            .ThenByDescending(campaign => campaign.Ma)
            .Select(campaign => new
            {
                campaign.Ma,
                campaign.TenChienDich,
                campaign.TieuDe,
                TrangThai = campaign.TrangThai.ToString(),
                campaign.NgayTao,
                SoLuongNguoiNhan = campaign.Recipients.Count
            })
            .ToListAsync(context.CancellationToken);

        var reply = new CampaignListReply();
        reply.Campaigns.AddRange(campaigns.Select(campaign => new CampaignSummary
        {
            Ma = campaign.Ma,
            TenChienDich = campaign.TenChienDich,
            TieuDe = campaign.TieuDe,
            TrangThai = campaign.TrangThai,
            NgayTao = Timestamp.FromDateTimeOffset(campaign.NgayTao),
            SoLuongNguoiNhan = campaign.SoLuongNguoiNhan
        }));

        return reply;
    }

    public override async Task<CampaignDetailReply> GetCampaign(
        CampaignIdRequest request,
        ServerCallContext context)
    {
        var campaign = await db.Campaigns
            .AsNoTracking()
            .Include(item => item.Recipients)
            .SingleOrDefaultAsync(
                item => item.Ma == request.Id,
                context.CancellationToken);

        if (campaign is null)
        {
            throw new RpcException(new Status(
                StatusCode.NotFound,
                $"Campaign '{request.Id}' was not found."));
        }

        var reply = new CampaignDetailReply
        {
            Ma = campaign.Ma,
            TenChienDich = campaign.TenChienDich,
            TieuDe = campaign.TieuDe,
            NoiDung = campaign.NoiDung,
            TrangThai = campaign.TrangThai.ToString(),
            NgayTao = Timestamp.FromDateTimeOffset(campaign.NgayTao),
            SoLuongNguoiNhan = campaign.Recipients.Count
        };

        if (campaign.NgayBatDau is { } ngayBatDau)
        {
            reply.NgayBatDau = Timestamp.FromDateTimeOffset(ngayBatDau);
        }

        if (campaign.NgayHoanThanh is { } ngayHoanThanh)
        {
            reply.NgayHoanThanh = Timestamp.FromDateTimeOffset(ngayHoanThanh);
        }

        reply.NguoiNhans.AddRange(campaign.Recipients.Select(nguoiNhan => new CampaignRecipient
        {
            Ma = nguoiNhan.Ma,
            HoTen = nguoiNhan.HoTen,
            DiaChiEmail = nguoiNhan.DiaChiEmail,
            NgayTao = Timestamp.FromDateTimeOffset(nguoiNhan.NgayTao)
        }));

        return reply;
    }
}
