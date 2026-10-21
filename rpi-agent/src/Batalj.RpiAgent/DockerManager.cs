using System.Diagnostics;

namespace Batalj.RpiAgent;

public static class DockerManager
{
    private static readonly string ComposeFile =
        Environment.GetEnvironmentVariable("COMPOSE_FILE") ?? "/etc/batalj/docker-compose.yml";

    public static async Task<string> PullAndUpdateAsync()
    {
        var pull = await RunAsync("docker", $"compose -f {ComposeFile} pull");
        var up = await RunAsync("docker", $"compose -f {ComposeFile} up -d");
        return $"pull: {pull}\nup: {up}";
    }

    public static async Task<string> RestartAsync() =>
        await RunAsync("docker", $"compose -f {ComposeFile} restart");

    public static async Task<List<string>> GetContainerStatusAsync()
    {
        var output = await RunAsync("docker", $"compose -f {ComposeFile} ps --format json");
        return output.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    public static async Task<string> GetCurrentVersionAsync()
    {
        // Read the image digest of the backend container as a proxy for the current version.
        var output = await RunAsync("docker", "inspect --format={{.Image}} batalj-backend");
        return output.Trim()[..Math.Min(7, output.Trim().Length)];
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
