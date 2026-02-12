using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Batalj.Api.Models;

public class Activity
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string? Id { get; set; }

    [BsonElement("competitionId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string CompetitionId { get; set; } = string.Empty;

    [BsonElement("name")]
    public string Name { get; set; } = string.Empty;

    [BsonElement("notes")]
    public string Notes { get; set; } = string.Empty;

    [BsonElement("activityType")]
    [BsonRepresentation(BsonType.String)]
    public ActivityType ActivityType { get; set; }

    [BsonElement("targetValue")]
    [BsonIgnoreIfNull]
    public decimal? TargetValue { get; set; }
}
