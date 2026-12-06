using System.Text.Json;

namespace Batalj.RpiAgent;

public record AgentConfig(
    ProxyConfig Proxy,
    string LocalAppUrl = "http://localhost:7701",
    string WireGuardConfigFile = "/etc/batalj/wg0.conf",
    int AgentPort = 7710,
    string MongoContainerName = "batalj-mongodb",
    string BaseComposeFile = "/etc/batalj/base/docker-compose.yml",
    string DeploymentComposeFile = "/etc/batalj/deployment/docker-compose.yml")
{
    public static AgentConfig Load(string? path = null)
    {
        path ??= Environment.GetEnvironmentVariable("BATALJ_CONFIG") ?? "/etc/batalj/config.json";

        if (!File.Exists(path))
            throw new FileNotFoundException($"Config file not found: {path}");

        var json = File.ReadAllText(path);
        var config = JsonSerializer.Deserialize<AgentConfig>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Failed to deserialize config.");

        if (string.IsNullOrWhiteSpace(config.Proxy?.Url) ||
            string.IsNullOrWhiteSpace(config.Proxy?.Token))
        {
            throw new InvalidOperationException(
                $"Config file {path} is missing proxy.url and/or proxy.token. " +
                "Expected format: { \"proxy\": { \"url\": \"https://...\", \"token\": \"...\" } }");
        }

        return config;
    }
}

public record ProxyConfig(string Url, string Token);
