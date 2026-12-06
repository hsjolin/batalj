using Batalj.RpiAgent;

var configPath = args.FirstOrDefault()
                 ?? Environment.GetEnvironmentVariable("BATALJ_CONFIG")
                 ?? "/etc/batalj/config.json";
var config = AgentConfig.Load(configPath);

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(o => o.TimestampFormat = "[HH:mm:ss] ");

builder.Services.AddSingleton(config);
builder.Services.AddSingleton<DeploymentService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<DeploymentService>());
builder.Services.AddHostedService<VpnSupervisor>();
builder.Services.AddHostedService<StatusReporter>();
builder.Services.AddHostedService<MongoSyncService>();

var app = builder.Build();

// Listen on all interfaces so the agent is reachable from the proxy
// over the VPN. The host firewall should block other networks.
app.Urls.Add($"http://0.0.0.0:{config.AgentPort}");

app.UseMiddleware<AppTokenMiddleware>();

// ─── Agent API (called by the proxy over the VPN) ──────────────────────────
app.MapGet("/status", async () =>
{
    var baseContainers = await SafeAsync(
        () => DockerManager.GetContainerStatusAsync(config.BaseComposeFile), new List<string>());
    var appContainers = File.Exists(config.DeploymentComposeFile)
        ? await SafeAsync(
            () => DockerManager.GetContainerStatusAsync(config.DeploymentComposeFile), new List<string>())
        : new List<string>();

    return Results.Ok(new
    {
        hostname = Environment.MachineName,
        version = AgentInfo.Version,
        localAppUrl = config.LocalAppUrl,
        baseContainers,
        appContainers
    });
});

app.MapPost("/command", async (CommandRequest req, DeploymentService deployment) =>
{
    var result = await RunCommandAsync(req.Command, config, deployment);
    return Results.Ok(new { result });
});

await app.RunAsync();

static async Task<string> RunCommandAsync(
    string command, AgentConfig config, DeploymentService deployment)
{
    switch (command)
    {
        // Deployment sync: fetch and apply the proxy's compose YAML if changed
        case "pull_update":
            return await deployment.SyncNowAsync();
        case "restart":
            return await SafeAsync(
                () => DockerManager.RestartAsync(config.DeploymentComposeFile), "failed");
        case "status":
            var containers = await SafeAsync(
                () => DockerManager.GetContainerStatusAsync(config.BaseComposeFile),
                new List<string>());
            if (File.Exists(config.DeploymentComposeFile))
            {
                containers.AddRange(await SafeAsync(
                    () => DockerManager.GetContainerStatusAsync(config.DeploymentComposeFile),
                    new List<string>()));
            }
            return string.Join('\n', containers);
        default:
            return $"Unknown command: {command}";
    }
}

static async Task<T> SafeAsync<T>(Func<Task<T>> action, T fallback)
{
    try { return await action(); }
    catch { return fallback; }
}

record CommandRequest(string Command);
