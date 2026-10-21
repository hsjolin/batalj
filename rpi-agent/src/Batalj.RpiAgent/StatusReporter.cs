using System.Text;
using System.Text.Json;

namespace Batalj.RpiAgent;

/// <summary>
/// Periodically reports presence to the proxy (host, WireGuard public key,
/// version). This is what makes the device show up as LastSeen in the
/// admin UI even if the proxy's active probe has not run recently.
/// </summary>
public class StatusReporter(AgentConfig config, ILogger<StatusReporter> logger)
    : BackgroundService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReportAsync();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Status report failed");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ReportAsync()
    {
        var payload = JsonSerializer.Serialize(new
        {
            hostname = Environment.MachineName,
            wgPublicKey = WireGuardKeys.GetPublicKeyFromConfig(config.WireGuardConfigFile),
            version = AgentInfo.Version
        });

        var url = $"{config.Proxy.Url.TrimEnd('/')}/api/device-status";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", config.Proxy.Token);

        using var response = await Http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Proxy rejected status report: {StatusCode}", (int)response.StatusCode);
        }
    }
}
