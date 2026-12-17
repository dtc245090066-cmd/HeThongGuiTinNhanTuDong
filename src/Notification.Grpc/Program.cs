using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.EntityFrameworkCore;
using Notification.Grpc.Services;
using Notification.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Chua cau hinh ConnectionStrings:DefaultConnection.");

builder.WebHost.ConfigureKestrel(options =>
    options.ListenLocalhost(5055, listenOptions =>
        listenOptions.Protocols = HttpProtocols.Http2));
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<CampaignQueryService>();

app.Run();
