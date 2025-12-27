using DCMS.Api.Services;
using DCMS.Application.Interfaces;
using DCMS.Infrastructure.Data;
using DCMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

// Register Infrastructure services
builder.Services.AddDbContextFactory<DCMSDbContext>(options =>
    options.UseNpgsql(connectionString));

builder.Services.AddScoped<ICorrespondenceService, CorrespondenceService>();
builder.Services.AddScoped<IMeetingService, MeetingService>();
builder.Services.AddScoped<IAiService, AiChatService>();
builder.Services.AddSingleton<NumberingService>();

// Register API specific services
builder.Services.AddSingleton<ICurrentUserService, RemoteCurrentUserService>();
builder.Services.AddHostedService<TelegramBotService>();

var app = builder.Build();

// Configure the HTTP request pipeline.
app.UseHttpsRedirection();

app.MapGet("/", () => "DCMS AI API is running...");

app.Run();
