using System.Text.Json;

namespace Batalj.RpiAgent;

public record AgentConfig(
    ProxyConfig Proxy,
    string LocalAppUrl = "http://localhost:7701",
    string WireGuardConfigFile = "/etc/batalj/wg0.conf",
    int AgentPort = 7710,
    string MongoContainerName = "batalj-mongodb")
{
    public static AgentConfig Load(string? path = null)
    {
        path ??= Environment.GetEnvironmentVariable("BATALJ_CONFIG") ?? "/etc/batalj/config.json";

        if (!File.Exists(path))
            throw new FileNotFoundException($"Config file not found: {path}");

        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<AgentConfig>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Failed to deserialize config.");
    }
}

public record ProxyConfig(string Url, string Token);
