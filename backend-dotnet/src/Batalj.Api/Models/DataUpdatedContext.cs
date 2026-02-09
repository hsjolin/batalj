using System.Text.Json.Serialization;

namespace Batalj.Api.Models;

public class DataUpdatedContext
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("groupId")]
    public string GroupId { get; set; } = string.Empty;

    [JsonPropertyName("uri")]
    public string Uri { get; set; } = string.Empty;
}

public static class EntityType
{
    public const string Competition = "competition";
    public const string Contact = "contact";
    public const string Event = "event";
    public const string Activity = "activity";
    public const string Group = "group";
    public const string Score = "score";
}
