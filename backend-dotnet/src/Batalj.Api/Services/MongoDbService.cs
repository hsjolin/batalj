using Batalj.Api.Configuration;
using Batalj.Api.Models;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Batalj.Api.Services;

public class MongoDbService
{
    private readonly IMongoDatabase _database;
    private readonly ILogger<MongoDbService> _logger;

    public MongoDbService(IOptions<MongoDbSettings> settings, ILogger<MongoDbService> logger)
    {
        _logger = logger;
        var client = new MongoClient(settings.Value.ConnectionString);
        _database = client.GetDatabase(settings.Value.DatabaseName);

        EnsureCollectionsAndIndexes();
        _logger.LogInformation("MongoDB connection established");
    }

    public IMongoCollection<Group> Groups => _database.GetCollection<Group>("groups");
    public IMongoCollection<Contact> Contacts => _database.GetCollection<Contact>("contacts");
    public IMongoCollection<Competition> Competitions => _database.GetCollection<Competition>("competitions");
    public IMongoCollection<Activity> Activities => _database.GetCollection<Activity>("events");
    public IMongoCollection<Score> Scores => _database.GetCollection<Score>("scores");

    private void EnsureCollectionsAndIndexes()
    {
        try
        {
            // Create indexes for groups collection
            var slugIndex = new CreateIndexModel<Group>(
                Builders<Group>.IndexKeys.Ascending(g => g.Slug),
                new CreateIndexOptions { Unique = true }
            );
            Groups.Indexes.CreateOne(slugIndex);

            var tokenIndex = new CreateIndexModel<Group>(
                Builders<Group>.IndexKeys.Ascending("inviteTokens.token")
            );
            Groups.Indexes.CreateOne(tokenIndex);

            _logger.LogInformation("Database indexes ensured");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error creating indexes (may already exist)");
        }
    }
}
