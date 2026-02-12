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
    [BsonRepresentation(BsonType.Decimal128, AllowTruncation = true)]
    public decimal ScoreValue { get; set; }

    [BsonElement("result")]
    [BsonRepresentation(BsonType.Decimal128, AllowTruncation = true)]
    public decimal Result { get; set; }

    [BsonElement("adjustment")]
    [BsonIgnoreIfNull]
    [BsonRepresentation(BsonType.Decimal128, AllowTruncation = true)]
    public decimal? Adjustment { get; set; }

    [BsonElement("time1")]
    [BsonIgnoreIfNull]
    [BsonRepresentation(BsonType.Decimal128, AllowTruncation = true)]
    public decimal? Time1 { get; set; }

    [BsonElement("time2")]
    [BsonIgnoreIfNull]
    [BsonRepresentation(BsonType.Decimal128, AllowTruncation = true)]
    public decimal? Time2 { get; set; }
}
