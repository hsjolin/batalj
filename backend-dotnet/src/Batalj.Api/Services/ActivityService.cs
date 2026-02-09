using Batalj.Api.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Batalj.Api.Services;

public class ActivityService
{
    private readonly MongoDbService _db;

    public ActivityService(MongoDbService db)
    {
        _db = db;
    }

    public async Task<List<Activity>> GetByCompetitionIdAsync(string competitionId)
    {
        return await _db.Activities.Find(a => a.CompetitionId == competitionId).ToListAsync();
    }

    public async Task<Activity?> GetByIdAsync(string id)
    {
        if (id.Length != 24) return null;

        return await _db.Activities.Find(a => a.Id == id).FirstOrDefaultAsync();
    }

    public async Task<Activity> CreateAsync(Activity activity)
    {
        await _db.Activities.InsertOneAsync(activity);
        return activity;
    }

    public async Task<bool> UpdateAsync(string id, object updates)
    {
        if (id.Length != 24) return false;

        var updateDoc = new BsonDocument("$set", updates.ToBsonDocument());
        var result = await _db.Activities.UpdateOneAsync(
            a => a.Id == id,
            new BsonDocumentUpdateDefinition<Activity>(updateDoc)
        );

        return result.IsAcknowledged && result.ModifiedCount == 1;
    }

    public async Task DeleteAsync(string id)
    {
        if (id.Length != 24) return;

        await _db.Activities.DeleteOneAsync(a => a.Id == id);
    }
}
