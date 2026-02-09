using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Batalj.Api.Models;

public class Score
{
    [BsonId]
    [BsonRepresentation(BsonType.ObjectId)]
    [JsonPropertyName("_id")]
    public string? Id { get; set; }

    [BsonElement("contactId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string ContactId { get; set; } = string.Empty;

    [BsonElement("eventId")]
    [BsonRepresentation(BsonType.ObjectId)]
    public string EventId { get; set; } = string.Empty;

    [BsonElement("score")]
    [JsonPropertyName("score")]
    public double ScoreValue { get; set; }

    [BsonElement("result")]
    public double Result { get; set; }

    [BsonElement("adjustment")]
    [BsonIgnoreIfNull]
    public double? Adjustment { get; set; }

    [BsonElement("time1")]
    [BsonIgnoreIfNull]
    public double? Time1 { get; set; }

    [BsonElement("time2")]
    [BsonIgnoreIfNull]
    public double? Time2 { get; set; }
}
