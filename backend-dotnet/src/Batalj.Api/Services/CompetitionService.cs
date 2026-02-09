using Batalj.Api.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Batalj.Api.Services;

public class CompetitionService
{
    private readonly MongoDbService _db;

    public CompetitionService(MongoDbService db)
    {
        _db = db;
    }

    public async Task<List<Competition>> GetByGroupIdAsync(string groupId)
    {
        return await _db.Competitions.Find(c => c.GroupId == groupId).ToListAsync();
    }

    public async Task<Competition?> GetByIdAsync(string id)
    {
        if (id.Length != 24) return null;

        return await _db.Competitions.Find(c => c.Id == id).FirstOrDefaultAsync();
    }

    public async Task<Competition> CreateAsync(Competition competition)
    {
        await _db.Competitions.InsertOneAsync(competition);
        return competition;
    }

    public async Task<bool> UpdateAsync(string id, object updates)
    {
        if (id.Length != 24) return false;

        var updateDoc = new BsonDocument("$set", updates.ToBsonDocument());
        var result = await _db.Competitions.UpdateOneAsync(
            c => c.Id == id,
            new BsonDocumentUpdateDefinition<Competition>(updateDoc)
        );

        return result.IsAcknowledged && result.ModifiedCount == 1;
    }

    public async Task DeleteAsync(string id)
    {
        if (id.Length != 24) return;

        await _db.Competitions.DeleteOneAsync(c => c.Id == id);
    }
}
