using System.Diagnostics;

namespace Batalj.RpiAgent;

/// <summary>
/// Thin wrapper around the docker compose CLI. All methods take an
/// explicit compose file path: the base platform (MongoDB) and the
/// deployment fetched from the proxy are separate compose projects.
/// </summary>
public static class DockerManager
{
    public static async Task<string> PullAndUpdateAsync(string composeFile)
    {
        var pull = await RunAsync("docker", $"compose -f {composeFile} pull");
        var up = await RunAsync("docker", $"compose -f {composeFile} up -d");
        return $"pull: {pull}\nup: {up}";
    }

    public static async Task<string> UpAsync(string composeFile) =>
        await RunAsync("docker", $"compose -f {composeFile} up -d");

    public static async Task<string> RestartAsync(string composeFile) =>
        await RunAsync("docker", $"compose -f {composeFile} restart");

    public static async Task<List<string>> GetContainerStatusAsync(string composeFile)
    {
        var output = await RunAsync("docker", $"compose -f {composeFile} ps --format json");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    private static async Task<string> RunAsync(string command, string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = command,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        var stdout = await process.StandardOutput.ReadToEndAsync();
        var stderr = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();

        return process.ExitCode == 0 ? stdout : $"ERROR (exit {process.ExitCode}): {stderr}";
    }
}
