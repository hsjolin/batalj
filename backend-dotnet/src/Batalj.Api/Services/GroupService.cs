using Batalj.Api.Helpers;
using Batalj.Api.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Batalj.Api.Services;

public class GroupService
{
    private readonly MongoDbService _db;
    private readonly CacheService _cache;

    public GroupService(MongoDbService db, CacheService cache)
    {
        _db = db;
        _cache = cache;
    }

    public async Task<Group?> GetByIdAsync(string id)
    {
        if (id.Length != 24) return null;

        return await _db.Groups.Find(g => g.Id == id).FirstOrDefaultAsync();
    }

    public async Task<Group?> GetBySlugAsync(string slug)
    {
        return await _db.Groups.Find(g => g.Slug == slug).FirstOrDefaultAsync();
    }

    public async Task<Group> CreateAsync(Group group)
    {
        await _db.Groups.InsertOneAsync(group);
        return group;
    }

    public async Task<bool> UpdateAsync(string id, object updates)
    {
        if (id.Length != 24) return false;

        var updateDoc = new BsonDocument("$set", updates.ToBsonDocument());
        var result = await _db.Groups.UpdateOneAsync(
            g => g.Id == id,
            new BsonDocumentUpdateDefinition<Group>(updateDoc)
        );

        return result.IsAcknowledged && result.ModifiedCount == 1;
    }

    public async Task DeleteAsync(string id)
    {
        if (id.Length != 24) return;

        await _db.Groups.DeleteOneAsync(g => g.Id == id);
    }

    public async Task<bool> IsSlugAvailableAsync(string slug)
    {
        var existingGroup = await GetBySlugAsync(slug);
        var pendingGroup = _cache.Get<PendingGroup>(slug);
        return existingGroup == null && pendingGroup == null;
    }

    public async Task<string> GenerateUniqueSlugAsync(string baseName)
    {
        var slug = SlugHelper.MakeSlug(baseName);

        if (await IsSlugAvailableAsync(slug))
        {
            return slug;
        }

        var counter = 2;
        while (true)
        {
            var newSlug = $"{slug}{counter}";
            if (await IsSlugAvailableAsync(newSlug))
            {
                return newSlug;
            }
            counter++;
        }
    }

    public async Task<bool> AddInviteTokenAsync(string groupId, string token, string email)
    {
        if (groupId.Length != 24) return false;

        var inviteToken = new InviteToken
        {
            Token = token,
            Email = email,
            CreatedAt = DateTime.UtcNow
        };

        var update = Builders<Group>.Update.Push(g => g.InviteTokens, inviteToken);
        var result = await _db.Groups.UpdateOneAsync(g => g.Id == groupId, update);

        return result.IsAcknowledged && result.ModifiedCount == 1;
    }

    public async Task<(Group? Group, string? Email)> GetInviteTokenAsync(string token)
    {
        var filter = Builders<Group>.Filter.ElemMatch(g => g.InviteTokens, t => t.Token == token);
        var group = await _db.Groups.Find(filter).FirstOrDefaultAsync();

        if (group == null) return (null, null);

        var inviteToken = group.InviteTokens?.FirstOrDefault(t => t.Token == token);
        if (inviteToken == null) return (null, null);

        return (group, inviteToken.Email);
    }

    public async Task<bool> MarkInviteTokenUsedAsync(string token)
    {
        var filter = Builders<Group>.Filter.ElemMatch(g => g.InviteTokens, t => t.Token == token);
        var update = Builders<Group>.Update.Set("inviteTokens.$.usedAt", DateTime.UtcNow);
        var result = await _db.Groups.UpdateOneAsync(filter, update);

        return result.IsAcknowledged && result.ModifiedCount == 1;
    }
}
