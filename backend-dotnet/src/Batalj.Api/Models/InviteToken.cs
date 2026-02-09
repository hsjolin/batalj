using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace Batalj.Api.Models;

public class InviteToken
{
    [BsonElement("token")]
    public string Token { get; set; } = string.Empty;

    [BsonElement("email")]
    public string Email { get; set; } = string.Empty;

    [BsonElement("createdAt")]
    public DateTime CreatedAt { get; set; }

    [BsonElement("usedAt")]
    [BsonIgnoreIfNull]
    public DateTime? UsedAt { get; set; }
}
