namespace Batalj.Api.Services;

public static class CacheKeys
{
    public static string MakeCompetitionStatisticsKey(string competitionId) 
        => $"Statistics-Competition-{competitionId}";

    public static string MakeGroupStatisticsKey(string groupId) 
        => $"Statistics-Group-{groupId}";

    public static string MakeAllStatisticsKeys() 
        => "Statistics";
}