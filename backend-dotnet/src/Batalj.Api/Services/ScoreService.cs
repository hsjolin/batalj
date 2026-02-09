using Batalj.Api.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Batalj.Api.Services;

public class ScoreService
{
    private readonly MongoDbService _db;

    public ScoreService(MongoDbService db)
    {
        _db = db;
    }

    public async Task<List<Score>> GetByEventIdAsync(string eventId)
    {
        return await _db.Scores.Find(s => s.EventId == eventId).ToListAsync();
    }

    public async Task<Score?> GetByIdAsync(string id)
    {
        if (id.Length != 24) return null;

        return await _db.Scores.Find(s => s.Id == id).FirstOrDefaultAsync();
    }

    public async Task<Score> CreateAsync(Score score)
    {
        await _db.Scores.InsertOneAsync(score);
        return score;
    }

    public async Task<bool> UpdateAsync(string id, object updates)
    {
        if (id.Length != 24) return false;

        var updateDoc = new BsonDocument("$set", updates.ToBsonDocument());
        var result = await _db.Scores.UpdateOneAsync(
            s => s.Id == id,
            new BsonDocumentUpdateDefinition<Score>(updateDoc)
        );

        return result.IsAcknowledged && result.ModifiedCount == 1;
    }

    public async Task DeleteAsync(string id)
    {
        if (id.Length != 24) return;

        await _db.Scores.DeleteOneAsync(s => s.Id == id);
    }
}
