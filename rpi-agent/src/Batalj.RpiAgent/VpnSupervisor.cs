using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Batalj.RpiAgent;

/// <summary>
/// WireGuard lifecycle:
/// 1. No wg-quick config yet -> self-register with the proxy (which
///    allocates a VPN IP and returns the peer settings) and write the
///    config, then bring the interface up.
/// 2. Config exists -> just keep the interface up (self-healing).
/// </summary>
public class VpnSupervisor(AgentConfig config, ILogger<VpnSupervisor> logger)
    : BackgroundService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private string InterfaceName =>
        Path.GetFileNameWithoutExtension(config.WireGuardConfigFile);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!File.Exists(config.WireGuardConfigFile))
                {
                    await RegisterAsync();
                }
                else if (!await IsInterfaceUpAsync())
                {
                    logger.LogWarning("WireGuard interface {Iface} is down, bringing it up", InterfaceName);
                    await RunAsync($"wg-quick up {config.WireGuardConfigFile}");
                }
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "WireGuard supervision cycle failed, retrying later");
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

    private async Task<bool> IsInterfaceUpAsync() =>
        await RunAsync($"ip link show {InterfaceName}");

    private async Task RegisterAsync()
    {
        logger.LogInformation("No WireGuard config found, self-registering with proxy");

        var privateKey = WireGuardKeys.GeneratePrivateKey();
        var publicKey = WireGuardKeys.DerivePublicKey(privateKey);

        var payload = JsonSerializer.Serialize(new
        {
            hostname = Environment.MachineName,
            wgPublicKey = publicKey,
            version = AgentInfo.Version
        });

        var url = $"{config.Proxy.Url.TrimEnd('/')}/api/devices/register";
        using var request = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", config.Proxy.Token);

        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var vpnIp = root.GetProperty("vpnIp").GetString();
        var clientConfig = root.GetProperty("clientConfig");
        var serverPublicKey = clientConfig.GetProperty("serverPublicKey").GetString();
        var endpointHost = clientConfig.GetProperty("endpointHost").GetString();
        var listenPort = clientConfig.GetProperty("listenPort").GetInt32();
        var allowedIps = clientConfig.GetProperty("allowedIps").GetString();
        var keepalive = clientConfig.GetProperty("persistentKeepalive").GetInt32();

        var dir = Path.GetDirectoryName(config.WireGuardConfigFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var conf = new StringBuilder()
            .AppendLine("[Interface]")
            .AppendLine($"Address = {vpnIp}/32")
            .AppendLine($"PrivateKey = {privateKey}")
            .AppendLine()
            .AppendLine("[Peer]")
            .AppendLine($"PublicKey = {serverPublicKey}")
            .AppendLine($"Endpoint = {endpointHost}:{listenPort}")
            .AppendLine($"AllowedIPs = {allowedIps}")
            .AppendLine($"PersistentKeepalive = {keepalive}")
            .ToString();

        await File.WriteAllTextAsync(config.WireGuardConfigFile, conf);
        logger.LogInformation("Registered as {VpnIp}, WireGuard config written", vpnIp);

        await RunAsync($"wg-quick up {config.WireGuardConfigFile}");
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
