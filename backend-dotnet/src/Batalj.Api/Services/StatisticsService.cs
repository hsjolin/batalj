using Batalj.Api.Models;
using MongoDB.Driver;

namespace Batalj.Api.Services;

public class StatisticsService
{
    private readonly MongoDbService _db;
    private readonly ActivityService _activityService;
    private readonly ScoreService _scoreService;
    private readonly ContactService _contactService;
    private readonly CompetitionService _competitionService;
    private readonly CacheService _cacheService;

    public StatisticsService(
        MongoDbService db,
        ActivityService activityService,
        ScoreService scoreService,
        ContactService contactService,
        CompetitionService competitionService,
        CacheService cacheService)
    {
        _db = db;
        _activityService = activityService;
        _scoreService = scoreService;
        _contactService = contactService;
        _competitionService = competitionService;
        _cacheService = cacheService;
    }

    public async Task<List<ContactStatistics>> GetCompetitionStatisticsAsync(string competitionId)
    {
        if (competitionId.Length != 24)
        {
            return new List<ContactStatistics>();
        }

        var competitionStatisticsKey = CacheKeys
            .MakeCompetitionStatisticsKey(competitionId);

        return await _cacheService.ReadThroughAsync(
            competitionStatisticsKey,
            () => GetCompetitionStatisticsInternalAsync(competitionId),
            TimeSpan.FromDays(30)) ?? [];
    }

    public async Task<List<ContactStatistics>> GetGroupStatisticsAsync(string groupId)
    {
        if (groupId.Length != 24)
        {
            return new List<ContactStatistics>();
        }

        var groupStatisticsKey = CacheKeys
            .MakeGroupStatisticsKey(groupId);

        return await _cacheService.ReadThroughAsync(
            groupStatisticsKey,
            () => GetGroupStatisticsInternalAsync(groupId),
            TimeSpan.FromDays(30)) ?? [];
    }

    private async Task<List<ContactStatistics>> GetGroupStatisticsInternalAsync(string groupId)
    {
        // Get all competitions for this group
        var competitions = await _competitionService.GetByGroupIdAsync(groupId);
        var contactStatsMap = new Dictionary<string, ContactStatistics>();

        // Aggregate statistics from all competitions
        foreach (var competition in competitions)
        {
            var compStats = await GetCompetitionStatisticsAsync(competition.Id!);

            foreach (var stats in compStats)
            {
                if (!contactStatsMap.TryGetValue(stats.ContactId, out var aggregated))
                {
                    aggregated = new ContactStatistics
                    {
                        ContactId = stats.ContactId,
                        ContactName = stats.ContactName,
                        TotalPoints = 0,
                        ActivityResults = new List<ActivityResult>()
                    };
                    contactStatsMap[stats.ContactId] = aggregated;
                }

                aggregated.TotalPoints += stats.TotalPoints;
                aggregated.ActivityResults.AddRange(stats.ActivityResults);
            }
        }

        // Sort results with tie-breaking logic
        var results = contactStatsMap.Values.ToList();
        results.Sort((a, b) =>
        {
            // First, sort by total points (descending)
            if (b.TotalPoints != a.TotalPoints)
            {
                return b.TotalPoints.CompareTo(a.TotalPoints);
            }

            // Tie-breaker 1: Count number of first places
            var aFirstPlaces = a.ActivityResults.Count(r => r.Placement == 1);
            var bFirstPlaces = b.ActivityResults.Count(r => r.Placement == 1);
            if (bFirstPlaces != aFirstPlaces)
            {
                return bFirstPlaces.CompareTo(aFirstPlaces);
            }

            // Tie-breaker 2: Count number of second places
            var aSecondPlaces = a.ActivityResults.Count(r => r.Placement == 2);
            var bSecondPlaces = b.ActivityResults.Count(r => r.Placement == 2);
            if (bSecondPlaces != aSecondPlaces)
            {
                return bSecondPlaces.CompareTo(aSecondPlaces);
            }

            // Tie-breaker 3: Count number of third places
            var aThirdPlaces = a.ActivityResults.Count(r => r.Placement == 3);
            var bThirdPlaces = b.ActivityResults.Count(r => r.Placement == 3);
            if (bThirdPlaces != aThirdPlaces)
            {
                return bThirdPlaces.CompareTo(aThirdPlaces);
            }

            // If still tied, maintain alphabetical order by name
            return string.Compare(a.ContactName, b.ContactName, StringComparison.CurrentCulture);
        });

        return results;
    }

    private async Task<List<ContactStatistics>> GetCompetitionStatisticsInternalAsync(string competitionId)
    {
        // Get all activities for this competition
        var activities = await _activityService.GetByCompetitionIdAsync(competitionId);
        var contactStatsMap = new Dictionary<string, ContactStatistics>();

        // Process each activity
        foreach (var activity in activities)
        {
            var scores = await _scoreService.GetByEventIdAsync(activity.Id!);
            if (scores.Count == 0) continue;

            // Calculate result values based on activity type
            var resultsWithValues = scores.Select(score =>
            {
                double value = score.Result + (score.Adjustment ?? 0);

                if (activity.ActivityType == ActivityType.TIME_MATCHING && score.Time1.HasValue && score.Time2.HasValue)
                {
                    value = Math.Abs(score.Time1.Value - score.Time2.Value) + (score.Adjustment ?? 0);
                }
                else if (activity.ActivityType == ActivityType.CLOSEST_WINS && activity.TargetValue.HasValue)
                {
                    value = Math.Abs(score.Result - activity.TargetValue.Value) + (score.Adjustment ?? 0);
                }

                return new
                {
                    Score = score,
                    CalculatedValue = value,
                    Placement = 0
                };
            }).ToList();

            // Sort based on activity type
            bool isLowerBetter = activity.ActivityType == ActivityType.TIME_SHORT_BETTER ||
                                 activity.ActivityType == ActivityType.POINTS_LOW_BETTER ||
                                 activity.ActivityType == ActivityType.TIME_MATCHING ||
                                 activity.ActivityType == ActivityType.CLOSEST_WINS;

            if (isLowerBetter)
            {
                resultsWithValues = resultsWithValues.OrderBy(r => r.CalculatedValue).ToList();
            }
            else
            {
                resultsWithValues = resultsWithValues.OrderByDescending(r => r.CalculatedValue).ToList();
            }

            // Assign placements (handle ties)
            var placements = new int[resultsWithValues.Count];
            int currentPlacement = 1;

            for (int i = 0; i < resultsWithValues.Count; i++)
            {
                if (i > 0 && resultsWithValues[i].CalculatedValue == resultsWithValues[i - 1].CalculatedValue)
                {
                    // Same placement as previous (tie)
                    placements[i] = placements[i - 1];
                }
                else
                {
                    placements[i] = currentPlacement;
                }
                currentPlacement = i + 2; // Next placement accounts for ties
            }

            // Award points and aggregate
            for (int i = 0; i < resultsWithValues.Count; i++)
            {
                var result = resultsWithValues[i];
                var placement = placements[i];
                var points = GetPointsForPlacement(placement);
                var contactId = result.Score.ContactId;

                if (!contactStatsMap.TryGetValue(contactId, out var stats))
                {
                    // Get contact name
                    var contact = await _contactService.GetByIdAsync(contactId);
                    string contactName = "Unknown";

                    if (contact != null)
                    {
                        if (!string.IsNullOrEmpty(contact.First) && !string.IsNullOrEmpty(contact.Last))
                        {
                            contactName = $"{contact.First} {contact.Last}";
                        }
                        else
                        {
                            contactName = contact.First ?? contact.Last ?? "Namnlös";
                        }
                    }

                    stats = new ContactStatistics
                    {
                        ContactId = contactId,
                        ContactName = contactName,
                        TotalPoints = 0,
                        ActivityResults = new List<ActivityResult>()
                    };
                    contactStatsMap[contactId] = stats;
                }

                stats.TotalPoints += points;
                stats.ActivityResults.Add(new ActivityResult
                {
                    ActivityId = activity.Id!,
                    ActivityName = activity.Name,
                    Placement = placement,
                    Points = points,
                    ResultValue = result.CalculatedValue
                });
            }
        }

        // Sort results with tie-breaking logic
        var results = contactStatsMap.Values.ToList();
        results.Sort((a, b) =>
        {
            // First, sort by total points (descending)
            if (b.TotalPoints != a.TotalPoints)
            {
                return b.TotalPoints.CompareTo(a.TotalPoints);
            }

            // Tie-breaker 1: Count number of first places
            var aFirstPlaces = a.ActivityResults.Count(r => r.Placement == 1);
            var bFirstPlaces = b.ActivityResults.Count(r => r.Placement == 1);
            if (bFirstPlaces != aFirstPlaces)
            {
                return bFirstPlaces.CompareTo(aFirstPlaces);
            }

            // Tie-breaker 2: Count number of second places
            var aSecondPlaces = a.ActivityResults.Count(r => r.Placement == 2);
            var bSecondPlaces = b.ActivityResults.Count(r => r.Placement == 2);
            if (bSecondPlaces != aSecondPlaces)
            {
                return bSecondPlaces.CompareTo(aSecondPlaces);
            }

            // Tie-breaker 3: Count number of third places
            var aThirdPlaces = a.ActivityResults.Count(r => r.Placement == 3);
            var bThirdPlaces = b.ActivityResults.Count(r => r.Placement == 3);
            if (bThirdPlaces != aThirdPlaces)
            {
                return bThirdPlaces.CompareTo(aThirdPlaces);
            }

            // If still tied, maintain alphabetical order by name
            return string.Compare(a.ContactName, b.ContactName, StringComparison.CurrentCulture);
        });

        return results;
    }

    private static int GetPointsForPlacement(int placement)
    {
        return placement switch
        {
            1 => 10,
            2 => 7,
            3 => 5,
            4 => 3,
            5 => 1,
            _ => 0
        };
    }
}
