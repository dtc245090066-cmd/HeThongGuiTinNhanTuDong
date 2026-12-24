using System.Text.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Notification.Core.Enums;
using Notification.Core.Realtime;
using Notification.Infrastructure.Data;
using Notification.Infrastructure.Messaging;
using RabbitMQ.Client;

namespace Notification.Worker;

public sealed class Worker(
    ILogger<Worker> logger,
    IServiceScopeFactory scopeFactory,
    IOptions<RabbitMqOptions> rabbitMqOptions,
    IConfiguration configuration) : BackgroundService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly RabbitMqOptions _rabbitMqOptions = rabbitMqOptions.Value;
    private IConnection? _connection;
    private IChannel? _channel;
    private HubConnection? _hubConnection;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ConnectRealtimeAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await EnsureRabbitMqChannelAsync(stoppingToken);
                var result = await _channel!.BasicGetAsync(
                    RabbitMqPublisher.QueueName,
                    autoAck: false,
                    stoppingToken);

                if (result is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                    continue;
                }

                var message = JsonSerializer.Deserialize<NotificationMessage>(
                    result.Body.Span,
                    JsonOptions);

                if (message is null)
                {
                    await _channel.BasicNackAsync(
                        result.DeliveryTag,
                        multiple: false,
                        requeue: true,
                        stoppingToken);
                    continue;
                }

                await ProcessDeliveryAsync(message, stoppingToken);
                await _channel.BasicAckAsync(
                    result.DeliveryTag,
                    multiple: false,
                    stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(
                    exception,
                    "Worker khong the xu ly hang doi RabbitMQ.");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_hubConnection is not null)
        {
            await _hubConnection.DisposeAsync();
        }

        if (_channel is not null)
        {
            await _channel.DisposeAsync();
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }

        await base.StopAsync(cancellationToken);
    }

    private async Task ProcessDeliveryAsync(
        NotificationMessage message,
        CancellationToken stoppingToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var delivery = await db.Deliveries
            .Include(item => item.Campaign)
            .Include(item => item.Recipient)
            .SingleOrDefaultAsync(
                item => item.Ma == message.DeliveryId &&
                        item.MaChienDich == message.CampaignId,
                stoppingToken);

        if (delivery is null)
        {
            logger.LogWarning(
                "Bo qua message khong ton tai Delivery {DeliveryId}, Campaign {CampaignId}.",
                message.DeliveryId,
                message.CampaignId);
            return;
        }

        await Task.Delay(TimeSpan.FromMilliseconds(500), stoppingToken);

        delivery.TrangThai = DeliveryStatus.Sent;
        delivery.NgayGui = DateTimeOffset.UtcNow;
        delivery.ThongBaoLoi = null;

        var campaign = delivery.Campaign;
        await db.SaveChangesAsync(stoppingToken);
        await UpdateCampaignStatusAsync(
            db,
            campaign,
            stoppingToken);
        await db.Entry(campaign).ReloadAsync(stoppingToken);

        var deliveryEvent = new DeliveryRealtimeEvent(
            delivery.Ma,
            delivery.MaChienDich,
            delivery.MaNguoiNhan,
            delivery.TrangThai.ToString(),
            delivery.SoLanThuLai,
            delivery.ThongBaoLoi,
            DateTimeOffset.UtcNow);

        await SendRealtimeAsync(
            "ReportDeliveryStatus",
            deliveryEvent,
            stoppingToken);

        await SendRealtimeAsync(
            "ReportCampaignStatus",
            new CampaignRealtimeEvent(
                campaign.Ma,
                campaign.TenChienDich,
                campaign.TrangThai.ToString(),
                DateTimeOffset.UtcNow),
            stoppingToken);
    }

    private static async Task UpdateCampaignStatusAsync(
        ApplicationDbContext db,
        Notification.Core.Entities.Campaign campaign,
        CancellationToken cancellationToken)
    {
        var allTerminal = await db.Deliveries
            .Where(item => item.MaChienDich == campaign.Ma)
            .AllAsync(
                item => item.TrangThai == DeliveryStatus.Sent ||
                        item.TrangThai == DeliveryStatus.Failed,
                cancellationToken);

        if (allTerminal)
        {
            var hasFailures = await db.Deliveries
                .Where(item => item.MaChienDich == campaign.Ma)
                .AnyAsync(
                    item => item.TrangThai == DeliveryStatus.Failed,
                    cancellationToken);
            var completedStatus = hasFailures
                ? CampaignStatus.CompletedWithErrors
                : CampaignStatus.Completed;
            var completedAt = DateTimeOffset.UtcNow;

            await db.Campaigns
                .Where(item =>
                    item.Ma == campaign.Ma &&
                    item.TrangThai != CampaignStatus.Completed &&
                    item.TrangThai != CampaignStatus.CompletedWithErrors)
                .ExecuteUpdateAsync(
                    update => update
                        .SetProperty(item => item.TrangThai, completedStatus)
                        .SetProperty(item => item.NgayHoanThanh, completedAt),
                    cancellationToken);
            return;
        }

        await db.Campaigns
            .Where(item =>
                item.Ma == campaign.Ma &&
                item.TrangThai != CampaignStatus.Completed &&
                item.TrangThai != CampaignStatus.CompletedWithErrors)
            .ExecuteUpdateAsync(
                update => update.SetProperty(
                    item => item.TrangThai,
                    CampaignStatus.Processing),
                cancellationToken);
    }

    private async Task ConnectRealtimeAsync(CancellationToken cancellationToken)
    {
        var hubUrl = configuration["NotificationApi:HubUrl"]
            ?? "http://localhost:5047/hubs/notifications";

        _hubConnection = new HubConnectionBuilder()
            .WithUrl(hubUrl)
            .WithAutomaticReconnect()
            .Build();

        try
        {
            await _hubConnection.StartAsync(cancellationToken);
            logger.LogInformation(
                "Worker da ket noi SignalR tai {HubUrl}.",
                hubUrl);
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Khong the ket noi SignalR tai {HubUrl}. Worker van tiep tuc xu ly queue.",
                hubUrl);
        }
    }

    private async Task SendRealtimeAsync(
        string hubMethod,
        object eventData,
        CancellationToken cancellationToken)
    {
        if (_hubConnection?.State != HubConnectionState.Connected)
        {
            return;
        }

        await _hubConnection.InvokeAsync(
            hubMethod,
            eventData,
            cancellationToken);
    }

    private async Task EnsureRabbitMqChannelAsync(CancellationToken cancellationToken)
    {
        if (_connection?.IsOpen == true && _channel?.IsOpen == true)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_rabbitMqOptions.Password))
        {
            throw new InvalidOperationException(
                "Chua cau hinh mat khau RabbitMQ. Hay dat bien moi truong RabbitMq__Password.");
        }

        var factory = new ConnectionFactory
        {
            HostName = _rabbitMqOptions.HostName,
            Port = _rabbitMqOptions.Port,
            UserName = _rabbitMqOptions.UserName,
            Password = _rabbitMqOptions.Password,
            AutomaticRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(5)
        };

        _connection = await factory.CreateConnectionAsync(cancellationToken);
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(
                publisherConfirmationsEnabled: true,
                publisherConfirmationTrackingEnabled: true),
            cancellationToken);

        await _channel.QueueDeclareAsync(
            queue: RabbitMqPublisher.QueueName,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: cancellationToken);

        await _channel.BasicQosAsync(
            prefetchSize: 0,
            prefetchCount: 1,
            global: false,
            cancellationToken);
    }
}
