using Batalj.Api.Models;
using MongoDB.Bson;
using MongoDB.Driver;

namespace Batalj.Api.Services;

public class ContactService
{
    private readonly MongoDbService _db;

    public ContactService(MongoDbService db)
    {
        _db = db;
    }

    public async Task<List<Contact>> GetByGroupIdAsync(string groupId)
    {
        return await _db.Contacts.Find(c => c.GroupId == groupId).ToListAsync();
    }

    public async Task<Contact?> GetByIdAsync(string id)
    {
        if (id.Length != 24) return null;

        return await _db.Contacts.Find(c => c.Id == id).FirstOrDefaultAsync();
    }

    public async Task<Contact> CreateAsync(Contact contact)
    {
        await _db.Contacts.InsertOneAsync(contact);
        return contact;
    }

    public async Task<bool> UpdateAsync(string id, object updates)
    {
        if (id.Length != 24) return false;

        var updateDoc = new BsonDocument("$set", updates.ToBsonDocument());
        var result = await _db.Contacts.UpdateOneAsync(
            c => c.Id == id,
            new BsonDocumentUpdateDefinition<Contact>(updateDoc)
        );

        return result.IsAcknowledged && result.ModifiedCount == 1;
    }

    public async Task DeleteAsync(string id)
    {
        if (id.Length != 24) return;

        await _db.Contacts.DeleteOneAsync(c => c.Id == id);
    }
}
