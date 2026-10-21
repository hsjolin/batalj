using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Batalj.RpiAgent;

/// <summary>
/// Keeps the MongoDB replica set in sync with the app's devices:
/// - initiates the set with this device when it is uninitialized,
/// - adds other devices as they register,
/// - adds the proxy-hosted arbiter when there are exactly two devices.
///
/// Every agent runs this loop; reconfiguration only succeeds on the
/// primary, so the others' attempts are expected to fail and ignored.
/// </summary>
public class MongoSyncService(AgentConfig config, ILogger<MongoSyncService> logger)
    : BackgroundService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Give the VPN supervisor time to register before the first sync.
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SyncAsync();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "MongoDB replica set sync failed");
            }

            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task SyncAsync()
    {
        var publicKey = WireGuardKeys.GetPublicKeyFromConfig(config.WireGuardConfigFile);
        if (publicKey == null)
        {
            logger.LogDebug("No WireGuard config yet, skipping replica set sync");
            return;
        }

        // Fetch the app's current device list from the proxy.
        var url = $"{config.Proxy.Url.TrimEnd('/')}/api/devices";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", config.Proxy.Token);
        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        var self = root.GetProperty("devices").EnumerateArray()
            .FirstOrDefault(d => d.GetProperty("wgPublicKey").GetString() == publicKey);
        if (self.ValueKind == JsonValueKind.Undefined)
        {
            logger.LogDebug("Device not registered on proxy yet, skipping replica set sync");
            return;
        }

        var selfHost = $"{self.GetProperty("vpnIp").GetString()}:27017";
        var selfIp = self.GetProperty("vpnIp").GetString() ?? "";
        var otherDevices = root.GetProperty("devices").EnumerateArray()
            .Where(d => d.GetProperty("wgPublicKey").GetString() != publicKey)
            .ToList();
        var members = otherDevices
            .Select(d => $"{d.GetProperty("vpnIp").GetString()}:27017")
            .ToList();

        // Only the device with the lowest VPN IP may initiate the replica
        // set; otherwise two nodes could each initiate their own set.
        var allIps = root.GetProperty("devices").EnumerateArray()
            .Select(d => d.GetProperty("vpnIp").GetString() ?? "")
            .ToList();
        var mayInitiate = allIps.Count == 0 ||
                          allIps.Select(IpToNumber).Min() == IpToNumber(selfIp);

        string? arbiter = null;
        if (root.TryGetProperty("arbiterVpnIp", out var arb) &&
            arb.ValueKind == JsonValueKind.String &&
            members.Count > 0)
        {
            arbiter = $"{arb.GetString()}:27017";
        }

        var script = BuildScript(selfHost, members, arbiter, mayInitiate);
        var output = await DockerExecMongoshAsync(script);
        if (!string.IsNullOrWhiteSpace(output))
        {
            logger.LogInformation("Replica set sync: {Output}", output.Trim());
        }
    }

    private static long IpToNumber(string ip)
    {
        var parts = ip.Split('.');
        return parts.Length == 4 && long.TryParse(parts[3], out var last)
            ? last
            : long.MaxValue;
    }

    /// <summary>
    /// Builds a mongosh script that converges the replica set toward the
    /// desired member list. Non-primary nodes get errors from rs.reconfig
    /// which mongosh prints - that is fine.
    /// </summary>
    private static string BuildScript(
        string selfHost, IReadOnlyList<string> others, string? arbiter, bool mayInitiate) => $$"""
        function fail(e) { print('SKIP: ' + e.codeName); }
        try {
            var st = rs.status(); // assignment: keeps mongosh from printing the whole object
        } catch (e) {
            if (e.codeName !== 'NotYetInitialized') fail(e);
            else if ({{(mayInitiate ? "true" : "false")}}) {
                printjson(rs.initiate({_id: 'batalj', members: [{_id: 0, host: '{{selfHost}}'}]}));
                sleep(5000);
            }
            else {
                print('SKIP: set not initialized and this node does not have the lowest VPN IP');
            }
        }
        try {
            var conf = rs.conf();
            var hosts = conf.members.map(function(m) { return m.host; });
            var id = conf.members.length;
            {{string.Join("\n            ", others.Select(o =>
                $"if (!hosts.includes('{o}')) {{ try {{ printjson(rs.add('{o}')); }} catch (e) {{ fail(e); }} }}"))}}
            {{(arbiter != null
                ? $"if (!hosts.includes('{arbiter}')) {{ try {{ db.adminCommand({{ setDefaultRWConcern: 1, defaultWriteConcern: {{ w: 'majority' }} }}); printjson(rs.add({{host: '{arbiter}', arbiterOnly: true}})); }} catch (e) {{ fail(e); }} }}"
                : "// no arbiter needed")}}
        } catch (e) { fail(e); }
        """;

    private async Task<string> DockerExecMongoshAsync(string script)
    {
        var scriptFile = Path.Combine(Path.GetTempPath(), $"batalj-rs-{Guid.NewGuid():N}.js");
        await File.WriteAllTextAsync(scriptFile, script);
        try
        {
            var container = config.MongoContainerName;
            // Feed the script to mongosh inside the mongodb container.
            return await RunCaptureAsync(
                $"docker exec -i {container} mongosh --quiet < {scriptFile}");
        }
        finally
        {
            try { File.Delete(scriptFile); } catch { }
        }
    }

    private static async Task<string> RunCaptureAsync(string command)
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
        var output = await process.StandardOutput.ReadToEndAsync();
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Replica set command failed (exit {process.ExitCode}): {error.Trim()}");
        }

        return output;
    }
}
