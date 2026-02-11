using System.Text.Json;
using System.Text.Json.Serialization;
using MongoDB.Bson;
using MongoDB.Driver;

public static class BsonExtensions
{
    public static BsonDocumentUpdateDefinition<T> AsBsonDocumentUpdateDefinition<T>(this object obj)
    {
        var serializedJson = JsonSerializer.Serialize(obj, new JsonSerializerOptions
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        });

        var updateDoc = new BsonDocument("$set", BsonDocument.Parse(serializedJson));
        return new BsonDocumentUpdateDefinition<T>(updateDoc);
    }
}