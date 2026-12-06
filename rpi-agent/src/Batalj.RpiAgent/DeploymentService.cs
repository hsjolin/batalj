using System.Text.Json;

namespace Batalj.RpiAgent;

/// <summary>
/// Fetches the deployment (compose YAML) the proxy has configured for the
/// app and applies it when it changes. This is how apps get deployed:
/// the SD card setup only installs VPN + proxy connection + MongoDB -
/// everything else arrives over the VPN through this service.
/// </summary>
public class DeploymentService(AgentConfig config, ILogger<DeploymentService> logger)
    : BackgroundService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly SemaphoreSlim _syncLock = new(1, 1);

    private string HashFile => config.DeploymentComposeFile + ".hash";

    /// <summary>
    /// Runs a sync cycle immediately (used by the pull_update command)
    /// and returns the result. Blocks if a sync is already in progress.
    /// </summary>
    public async Task<string> SyncNowAsync()
    {
        await _syncLock.WaitAsync();
        try
        {
            return await SyncAsync(force: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Manual deployment sync failed");
            return $"Deployment sync failed: {ex.Message}";
        }
        finally
        {
            _syncLock.Release();
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await _syncLock.WaitAsync(stoppingToken);
                try
                {
                    await SyncAsync(force: false);
                }
                finally
                {
                    _syncLock.Release();
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Deployment sync failed");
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

    private async Task<string> SyncAsync(bool force)
    {
        var url = $"{config.Proxy.Url.TrimEnd('/')}/api/deployment";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", config.Proxy.Token);

        using var response = await Http.SendAsync(request);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        if (!root.TryGetProperty("yaml", out var yamlProp) ||
            yamlProp.ValueKind != JsonValueKind.String)
        {
            return force ? "No deployment configured on the proxy." : "";
        }

        var yaml = yamlProp.GetString()!;
        var hash = root.GetProperty("hash").GetString();

        var currentHash = File.Exists(HashFile)
            ? (await File.ReadAllTextAsync(HashFile)).Trim()
            : null;

        if (hash == currentHash && !force)
        {
            return "";
        }

        if (hash == currentHash)
        {
            logger.LogInformation("Forced deployment sync (pull_update)");
        }
        else
        {
            logger.LogInformation("New deployment detected (hash {Hash}), applying", hash);
        }

        var result = await ApplyDeploymentAsync(yaml);

        if (result.failed)
        {
            // Do NOT store the hash: the next cycle (or a pull_update)
            // will retry the apply automatically.
            logger.LogWarning("Deployment apply failed, will retry on next cycle:\n{Output}", result.output);
            return force ? $"Deployment apply failed: {result.output}" : "";
        }

        await File.WriteAllTextAsync(HashFile, hash ?? "");
        return $"Deployment applied (hash {hash}).";
    }

    private async Task<(bool failed, string output)> ApplyDeploymentAsync(string yaml)
    {
        var dir = Path.GetDirectoryName(config.DeploymentComposeFile);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        await File.WriteAllTextAsync(config.DeploymentComposeFile, yaml);

        // Pull first for clearer logs, then bring the stack up.
        var output = await DockerManager.PullAndUpdateAsync(config.DeploymentComposeFile);
        var failed = output.Contains("ERROR");
        logger.LogInformation("Deployment apply:\n{Output}", output);
        return (failed, output);
    }
}
