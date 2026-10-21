using Batalj.RpiAgent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var host = Host.CreateDefaultBuilder(args)
    .ConfigureLogging(logging =>
    {
        logging.ClearProviders();
        logging.AddSimpleConsole(o => o.TimestampFormat = "[HH:mm:ss] ");
    })
    .ConfigureServices((_, services) =>
    {
        var configPath = args.FirstOrDefault() ??
                         Environment.GetEnvironmentVariable("BATALJ_CONFIG") ??
                         "/etc/batalj/config.json";

        var config = AgentConfig.Load(configPath);
        services.AddSingleton(config);
        services.AddSingleton<TunnelClient>();
        services.AddHostedService<AgentHostedService>();
    })
    .Build();

await host.RunAsync();

// ─── Hosted service wrapper ────────────────────────────────────────────────
public class AgentHostedService(TunnelClient client) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken ct) => client.RunAsync(ct);
}
