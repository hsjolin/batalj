namespace Batalj.Api.Models;

public class ActivityResult
{
    public string ActivityId { get; set; } = string.Empty;
    public string ActivityName { get; set; } = string.Empty;
    public int Placement { get; set; }
    public int Points { get; set; }
    public decimal ResultValue { get; set; }
}

public class ContactStatistics
{
    public string ContactId { get; set; } = string.Empty;
    public string ContactName { get; set; } = string.Empty;
    public int TotalPoints { get; set; }
    public List<ActivityResult> ActivityResults { get; set; } = new();
}
