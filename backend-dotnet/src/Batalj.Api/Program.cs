using Batalj.Api.Configuration;
using Batalj.Api.Middleware;
using Batalj.Api.Services;
using Batalj.Api.WebSockets;
using MailKit;
using System.Text.Json;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

// Configuration - load local overrides (not checked in) if present
builder.Configuration.AddJsonFile("appsettings.local.json", optional: true);

builder.Services.Configure<MongoDbSettings>(options =>
{
    options.ConnectionString = Environment.GetEnvironmentVariable("MONGODB_URI")
        ?? builder.Configuration["MongoDb:ConnectionString"]
        ?? "mongodb://localhost:27017/?retryWrites=true";
    options.DatabaseName = builder.Configuration["MongoDb:DatabaseName"] ?? "batalj";
});

builder.Services.Configure<WebContext>(options =>
{
    options.BaseUrl = Environment.GetEnvironmentVariable("BASE_URL")
        ?? builder.Configuration["BaseUrl"]
        ?? "not_set";
});

builder.Services.Configure<SmtpSettings>(options =>
{
    options.Host = Environment.GetEnvironmentVariable("SMTP_HOST")
        ?? builder.Configuration["Smtp:Host"]
        ?? "localhost";
    options.Port = int.Parse(Environment.GetEnvironmentVariable("SMTP_PORT")
        ?? builder.Configuration["Smtp:Port"]
        ?? "25");
    options.User = Environment.GetEnvironmentVariable("SMTP_USER")
        ?? builder.Configuration["Smtp:User"]
        ?? "mail";
    options.Password = Environment.GetEnvironmentVariable("SMTP_PASSWORD")
        ?? builder.Configuration["Smtp:Password"]
        ?? "";
    options.From = Environment.GetEnvironmentVariable("SMTP_FROM")
        ?? builder.Configuration["Smtp:From"]
        ?? "noreply@test.com";
});



// Services
builder.Services.AddSingleton<MongoDbService>();
builder.Services.AddSingleton<CacheService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<CacheService>());
builder.Services.AddSingleton<WebSocketConnectionManager>();
builder.Services.AddScoped<GroupService>();
builder.Services.AddScoped<ContactService>();
builder.Services.AddScoped<CompetitionService>();
builder.Services.AddScoped<ActivityService>();
builder.Services.AddScoped<ScoreService>();
builder.Services.AddScoped<StatisticsService>();
builder.Services.AddScoped<EmailService>();

builder.Services.AddCors();

// Controllers
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    });

var app = builder.Build();

// CORS
#if DEBUG
app.UseCors(policy => policy
    .SetIsOriginAllowed(_ => true)
    .AllowCredentials()
    .AllowAnyMethod()
    .AllowAnyHeader());
#else
app.UseCors(policy => policy
    .WithOrigins("https://batalj.app")
    .AllowCredentials()
    .AllowAnyMethod()
    .AllowAnyHeader());
#endif

// WebSockets
app.UseWebSockets();
app.MapWebSocketEndpoint();

// Authentication middleware
app.UseMiddleware<CookieAuthMiddleware>();

// Controllers
app.MapControllers();

// Graceful shutdown
var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
var wsManager = app.Services.GetRequiredService<WebSocketConnectionManager>();

lifetime.ApplicationStopping.Register(() =>
{
    Console.WriteLine("Gracefully closing http server");
    wsManager.CloseAllConnections();
});

var port = Environment.GetEnvironmentVariable("PORT") ?? "3000";
Console.WriteLine($"Attempting to run server on port {port}");

app.Run($"http://0.0.0.0:{port}");
