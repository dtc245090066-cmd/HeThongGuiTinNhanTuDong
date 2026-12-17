using Microsoft.EntityFrameworkCore;
using Notification.Api.Services;
using Notification.Infrastructure.Data;
using Notification.Infrastructure.Messaging;
using Notification.Api.Hubs;
using Notification.Api.GraphQL;
using Notification.Grpc.Contracts;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

var chuoiKetNoi = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Chua cau hinh ConnectionStrings:DefaultConnection.");

builder.Services.AddDbContext<ApplicationDbContext>(tuyChon =>
    tuyChon.UseSqlServer(chuoiKetNoi));

builder.Services.AddScoped<ICampaignService, CampaignService>();
builder.Services.AddScoped<ICampaignRealtimeNotifier, CampaignRealtimeNotifier>();
builder.Services.AddGrpcClient<CampaignQuery.CampaignQueryClient>(tuyChon =>
{
    var diaChi = builder.Configuration["Grpc:CampaignServiceUrl"]
        ?? throw new InvalidOperationException("Chua cau hinh Grpc:CampaignServiceUrl.");
    tuyChon.Address = new Uri(diaChi);
});
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection("RabbitMq"));
builder.Services.AddSingleton<INotificationPublisher, RabbitMqPublisher>();
builder.Services.AddProblemDetails();
builder.Services.AddControllers();
builder.Services.AddSwaggerGen();
builder.Services
    .AddGraphQLServer()
    .AddQueryType<CampaignQueries>();
builder.Services.AddSignalR();
builder.Services.AddCors(options =>
{
    options.AddPolicy("NotificationClients", policy =>
        policy.AllowAnyHeader()
            .AllowAnyMethod()
            .SetIsOriginAllowed(_ => true)
            .AllowCredentials());
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseExceptionHandler();
app.UseHttpsRedirection();

app.UseAuthorization();

app.UseCors("NotificationClients");
app.MapControllers();
app.MapGraphQL("/graphql");
app.MapHub<NotificationHub>("/hubs/notifications");

app.Run();
