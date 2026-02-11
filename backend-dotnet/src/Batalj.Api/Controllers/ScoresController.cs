using Batalj.Api.Middleware;
using Batalj.Api.Models;
using Batalj.Api.Services;
using Batalj.Api.WebSockets;
using Microsoft.AspNetCore.Mvc;

namespace Batalj.Api.Controllers;

// Events route (legacy)
[ApiController]
[Route("api/v1/groups/{groupSlug}/competitions/{competitionId}/events/{eventId}/scores")]
public class EventScoresController : ScoresControllerBase
{
    public EventScoresController(
        GroupService groupService,
        CompetitionService competitionService,
        ActivityService activityService,
        ScoreService scoreService,
        WebSocketConnectionManager wsManager,
        CacheService cacheService)
        : base(
            groupService, 
            competitionService, 
            activityService, 
            scoreService, 
            wsManager,
            cacheService)
    {
    }
}

// Activities route (new naming)
[ApiController]
[Route("api/v1/groups/{groupSlug}/competitions/{competitionId}/activities/{eventId}/scores")]
public class ActivityScoresController : ScoresControllerBase
{
    public ActivityScoresController(
        GroupService groupService,
        CompetitionService competitionService,
        ActivityService activityService,
        ScoreService scoreService,
        WebSocketConnectionManager wsManager,
        CacheService cacheService)
        : base(
            groupService, 
            competitionService, 
            activityService, 
            scoreService, 
            wsManager,
            cacheService)
    {
    }
}

public abstract class ScoresControllerBase : ControllerBase
{
    private readonly GroupService _groupService;
    private readonly CompetitionService _competitionService;
    private readonly ActivityService _activityService;
    private readonly ScoreService _scoreService;
    private readonly WebSocketConnectionManager _wsManager;
    private readonly CacheService _cacheService;

    protected ScoresControllerBase(
        GroupService groupService,
        CompetitionService competitionService,
        ActivityService activityService,
        ScoreService scoreService,
        WebSocketConnectionManager wsManager,
        CacheService cacheService)
    {
        _groupService = groupService;
        _competitionService = competitionService;
        _activityService = activityService;
        _scoreService = scoreService;
        _wsManager = wsManager;
        _cacheService = cacheService;
    }

    protected async Task<(Group? group, Activity? activity, IActionResult? error)> ValidateAccessAsync(
        string groupSlug, string competitionId, string eventId)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return (null, null, Unauthorized(new { error = "Not authenticated" }));
        }

        var group = await _groupService.GetBySlugAsync(groupSlug);
        if (group == null)
        {
            return (null, null, NotFound(new { Message = $"Group with slug {groupSlug} was not found" }));
        }

        if (group.Id != currentGroup.Id)
        {
            return (null, null, Unauthorized(new { error = "Not authorized to access this group" }));
        }

        var competition = await _competitionService.GetByIdAsync(competitionId);
        if (competition == null || competition.GroupId != group.Id)
        {
            return (null, null, NotFound(new { Message = $"Competition with id {competitionId} was not found" }));
        }

        var activity = await _activityService.GetByIdAsync(eventId);
        if (activity == null || activity.CompetitionId != competitionId)
        {
            return (null, null, NotFound(new { Message = $"Event with id {eventId} was not found" }));
        }

        return (group, activity, null);
    }

    [HttpGet]
    public async Task<IActionResult> GetScores(string groupSlug, string competitionId, string eventId)
    {
        var (group, activity, error) = await ValidateAccessAsync(groupSlug, competitionId, eventId);
        if (error != null) return error;

        var scores = await _scoreService.GetByEventIdAsync(eventId);
        return Ok(scores);
    }

    [HttpPost]
    public async Task<IActionResult> CreateScore(string groupSlug, string competitionId, string eventId, [FromBody] CreateScoreRequest request)
    {
        var (group, activity, error) = await ValidateAccessAsync(groupSlug, competitionId, eventId);
        if (error != null) return error;

        var score = await _scoreService.CreateAsync(new Score
        {
            EventId = eventId,
            ContactId = request.ContactId ?? "",
            ScoreValue = request.Score,
            Result = request.Result,
            Adjustment = request.Adjustment,
            Time1 = request.Time1,
            Time2 = request.Time2
        });

        _cacheService.Invalidate(CacheKeys.MakeAllStatisticsKeys());

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Score,
            GroupId = group!.Id!
        });

        return Ok(score);
    }

    [HttpPut("{scoreId}")]
    public async Task<IActionResult> UpdateScore(string groupSlug, string competitionId, string eventId, string scoreId, [FromBody] object updates)
    {
        var (group, activity, error) = await ValidateAccessAsync(groupSlug, competitionId, eventId);
        if (error != null) return error;

        var result = await _scoreService.UpdateAsync(scoreId, updates);

        _cacheService.Invalidate(CacheKeys.MakeAllStatisticsKeys());

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Score,
            GroupId = group!.Id!
        });

        return Ok(result);
    }

    [HttpDelete("{scoreId}")]
    public async Task<IActionResult> DeleteScore(string groupSlug, string competitionId, string eventId, string scoreId)
    {
        var (group, activity, error) = await ValidateAccessAsync(groupSlug, competitionId, eventId);
        if (error != null) return error;

        await _scoreService.DeleteAsync(scoreId);
        _cacheService.Invalidate(CacheKeys.MakeAllStatisticsKeys());

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Score,
            GroupId = group!.Id!
        });

        return Ok(new { success = true });
    }
}

public class CreateScoreRequest
{
    public string? ContactId { get; set; }
    public double Score { get; set; }
    public double Result { get; set; }
    public double? Adjustment { get; set; }
    public double? Time1 { get; set; }
    public double? Time2 { get; set; }
}
