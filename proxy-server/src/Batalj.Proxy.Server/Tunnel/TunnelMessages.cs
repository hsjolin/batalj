using System.Text.Json.Serialization;

namespace Batalj.Proxy.Server.Tunnel;

// Base discriminated union via Type field
public record TunnelMessage(
    [property: JsonPropertyName("type")] string Type);

// Agent → Proxy
public record RegisterMessage(
    [property: JsonPropertyName("hostname")] string Hostname,
    [property: JsonPropertyName("version")] string Version)
    : TunnelMessage("register");

public record HttpResponseMessage(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("status")] int Status,
    [property: JsonPropertyName("headers")] Dictionary<string, string> Headers,
    [property: JsonPropertyName("body")] string Body)
    : TunnelMessage("http_response");

public record StatusResponseMessage(
    [property: JsonPropertyName("hostname")] string Hostname,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("containers")] List<string> Containers)
    : TunnelMessage("status_response");

// Proxy → Agent
public record HttpRequestMessage(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("method")] string Method,
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("headers")] Dictionary<string, string> Headers,
    [property: JsonPropertyName("body")] string Body)
    : TunnelMessage("http_request");

public record CommandMessage(
    [property: JsonPropertyName("command")] string Command)
    : TunnelMessage("command");
