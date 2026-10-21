using System.Diagnostics;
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
            wgPublicKey = GetWireGuardPublicKey(),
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

    /// <summary>
    /// Derives this device's WireGuard public key from its private key
    /// (read from the WireGuard config file). Used as stable identity so
    /// the proxy can match the report to the right device.
    /// </summary>
    private string? GetWireGuardPublicKey()
    {
        try
        {
            var privateKey = File.ReadAllLines(config.WireGuardConfigFile)
                .Select(l => l.Trim())
                .FirstOrDefault(l => l.StartsWith("PrivateKey", StringComparison.OrdinalIgnoreCase)
                                      && l.Contains('='));
            if (privateKey == null) return null;
            var key = privateKey.Split('=', 2)[1].Trim();

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "wg",
                    Arguments = "pubkey",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            process.Start();
            process.StandardInput.Write(key);
            process.StandardInput.Close();
            var publicKey = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit(3000);

            return process.ExitCode == 0 ? publicKey : null;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Could not derive WireGuard public key");
            return null;
        }
    }
}
