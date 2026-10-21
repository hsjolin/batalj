using System.Diagnostics;

namespace Batalj.RpiAgent;

/// <summary>
/// Self-healing fallback that keeps the WireGuard interface up.
/// wg-quick normally handles this at boot; if the interface goes down
/// for any reason this supervisor brings it back.
/// </summary>
public class WireGuardSupervisor(AgentConfig config, ILogger<WireGuardSupervisor> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var iface = Path.GetFileNameWithoutExtension(config.WireGuardConfigFile);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var up = await RunAsync($"ip link show {iface}");
                if (!up)
                {
                    logger.LogWarning("WireGuard interface {Iface} is down, bringing it up", iface);
                    await RunAsync($"wg-quick up {config.WireGuardConfigFile}");
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "WireGuard supervisor check failed");
            }

            try
            {
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private static async Task<bool> RunAsync(string command)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "/bin/sh",
                Arguments = $"-c \"{command}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        await process.WaitForExitAsync();
        return process.ExitCode == 0;
    }
}
