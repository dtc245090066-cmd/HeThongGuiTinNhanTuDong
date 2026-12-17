using Microsoft.AspNetCore.Mvc;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Notification.Api.DTOs;
using Notification.Api.Services;
using Notification.Grpc.Contracts;
using GrpcStatusCode = global::Grpc.Core.StatusCode;

namespace Notification.Api.Controllers;

[ApiController]
[Route("api/campaigns")]
public class CampaignsController(
    ICampaignService dichVuChienDich,
    CampaignQuery.CampaignQueryClient grpcCampaignQuery) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType<CampaignDetailResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CampaignDetailResponse>> TaoChienDich(
        [FromBody] CreateCampaignRequest yeuCau,
        CancellationToken tokenHuy)
    {
        var chienDich = await dichVuChienDich.TaoChienDichAsync(yeuCau, tokenHuy);

        return CreatedAtAction(
            nameof(LayChiTietChienDich),
            new { id = chienDich.Ma },
            chienDich);
    }

    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CampaignResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<IReadOnlyList<CampaignResponse>>> LayDanhSachChienDich(
        CancellationToken tokenHuy)
    {
        try
        {
            var reply = await grpcCampaignQuery.GetCampaignsAsync(
                new Empty(),
                cancellationToken: tokenHuy);
            var chienDichs = reply.Campaigns.Select(chienDich => new CampaignResponse
            {
                Ma = chienDich.Ma,
                TenChienDich = chienDich.TenChienDich,
                TieuDe = chienDich.TieuDe,
                TrangThai = chienDich.TrangThai,
                NgayTao = chienDich.NgayTao.ToDateTimeOffset(),
                SoLuongNguoiNhan = chienDich.SoLuongNguoiNhan
            }).ToArray();

            return Ok(chienDichs);
        }
        catch (RpcException exception) when (exception.StatusCode == GrpcStatusCode.Unavailable)
        {
            return GrpcServiceUnavailable();
        }
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType<CampaignDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<CampaignDetailResponse>> LayChiTietChienDich(
        int id,
        CancellationToken tokenHuy)
    {
        try
        {
            var chienDich = await grpcCampaignQuery.GetCampaignAsync(
                new CampaignIdRequest { Id = id },
                cancellationToken: tokenHuy);
            var response = new CampaignDetailResponse
            {
                Ma = chienDich.Ma,
                TenChienDich = chienDich.TenChienDich,
                TieuDe = chienDich.TieuDe,
                NoiDung = chienDich.NoiDung,
                TrangThai = chienDich.TrangThai,
                NgayTao = chienDich.NgayTao.ToDateTimeOffset(),
                NgayBatDau = chienDich.NgayBatDau is not null
                    ? chienDich.NgayBatDau.ToDateTimeOffset()
                    : null,
                NgayHoanThanh = chienDich.NgayHoanThanh is not null
                    ? chienDich.NgayHoanThanh.ToDateTimeOffset()
                    : null,
                SoLuongNguoiNhan = chienDich.SoLuongNguoiNhan,
                NguoiNhans = chienDich.NguoiNhans.Select(nguoiNhan => new RecipientResponse
                {
                    Ma = nguoiNhan.Ma,
                    HoTen = nguoiNhan.HoTen,
                    DiaChiEmail = nguoiNhan.DiaChiEmail,
                    NgayTao = nguoiNhan.NgayTao.ToDateTimeOffset()
                }).ToList()
            };

            return Ok(response);
        }
        catch (RpcException exception) when (exception.StatusCode == GrpcStatusCode.NotFound)
        {
            return NotFound(new ProblemDetails
            {
                Status = StatusCodes.Status404NotFound,
                Title = "Khong tim thay chien dich",
                Detail = $"Khong co chien dich voi ma {id}."
            });
        }
        catch (RpcException exception) when (exception.StatusCode == GrpcStatusCode.Unavailable)
        {
            return GrpcServiceUnavailable();
        }
    }

    [HttpPost("{id:int}/start")]
    [ProducesResponseType<StartCampaignResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<StartCampaignResponse>(StatusCodes.Status503ServiceUnavailable)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StartCampaignResponse>> BatDauChienDich(
        int id,
        CancellationToken tokenHuy)
    {
        var ketQua = await dichVuChienDich.BatDauChienDichAsync(id, tokenHuy);

        switch (ketQua.Failure)
        {
            case CampaignStartFailure.None:
                return Accepted(ketQua.Response);
            case CampaignStartFailure.NotFound:
                return NotFound(TaoLoi(404, "Khong tim thay chien dich", ketQua.Response.ThongBao));
            case CampaignStartFailure.NoRecipients:
                return BadRequest(TaoLoi(400, "Chien dich chua co nguoi nhan", ketQua.Response.ThongBao));
            case CampaignStartFailure.AlreadyStarted:
                return Conflict(TaoLoi(409, "Khong the bat dau chien dich", ketQua.Response.ThongBao));
            case CampaignStartFailure.QueueUnavailable:
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ketQua.Response);
            default:
                throw new InvalidOperationException("Trang thai ket qua bat dau chien dich khong hop le.");
        }
    }

    private static ProblemDetails TaoLoi(int maTrangThai, string tieuDe, string chiTiet)
    {
        return new ProblemDetails
        {
            Status = maTrangThai,
            Title = tieuDe,
            Detail = chiTiet
        };
    }

    private ObjectResult GrpcServiceUnavailable()
    {
        return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,
            Title = "Dich vu chien dich tam thoi khong kha dung",
            Detail = "Khong the ket noi toi dich vu gRPC noi bo."
        });
    }
}
