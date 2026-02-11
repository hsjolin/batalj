namespace Batalj.Api.Configuration;

public class MongoDbSettings
{
    public string ConnectionString { get; set; } = "mongodb://localhost:27017/?retryWrites=true";
    public string DatabaseName { get; set; } = "batalj";
}
