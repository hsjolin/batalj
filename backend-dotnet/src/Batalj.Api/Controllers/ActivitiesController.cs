using Batalj.Api.Middleware;
using Batalj.Api.Models;
using Batalj.Api.Services;
using Batalj.Api.WebSockets;
using Microsoft.AspNetCore.Mvc;

namespace Batalj.Api.Controllers;

// Events route (legacy)
[ApiController]
[Route("api/v1/groups/{groupSlug}/competitions/{competitionId}/events")]
public class EventsController : ActivitiesControllerBase
{
    public EventsController(
        GroupService groupService,
        CompetitionService competitionService,
        ActivityService activityService,
        WebSocketConnectionManager wsManager)
        : base(groupService, competitionService, activityService, wsManager)
    {
    }
}

// Activities route (new naming)
[ApiController]
[Route("api/v1/groups/{groupSlug}/competitions/{competitionId}/activities")]
public class ActivitiesController : ActivitiesControllerBase
{
    public ActivitiesController(
        GroupService groupService,
        CompetitionService competitionService,
        ActivityService activityService,
        WebSocketConnectionManager wsManager)
        : base(groupService, competitionService, activityService, wsManager)
    {
    }
}

public abstract class ActivitiesControllerBase : ControllerBase
{
    protected readonly GroupService _groupService;
    protected readonly CompetitionService _competitionService;
    protected readonly ActivityService _activityService;
    protected readonly WebSocketConnectionManager _wsManager;

    protected ActivitiesControllerBase(
        GroupService groupService,
        CompetitionService competitionService,
        ActivityService activityService,
        WebSocketConnectionManager wsManager)
    {
        _groupService = groupService;
        _competitionService = competitionService;
        _activityService = activityService;
        _wsManager = wsManager;
    }

    protected async Task<(Group? group, Competition? competition, IActionResult? error)> ValidateAccessAsync(string groupSlug, string competitionId)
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

        return (group, competition, null);
    }

    [HttpGet]
    public async Task<IActionResult> GetActivities(string groupSlug, string competitionId)
    {
        var (group, competition, error) = await ValidateAccessAsync(groupSlug, competitionId);
        if (error != null) return error;

        var activities = await _activityService.GetByCompetitionIdAsync(competitionId);
        return Ok(activities);
    }

    [HttpPost]
    public async Task<IActionResult> CreateActivity(string groupSlug, string competitionId, [FromBody] CreateActivityRequest request)
    {
        var (group, competition, error) = await ValidateAccessAsync(groupSlug, competitionId);
        if (error != null) return error;

        var activity = await _activityService.CreateAsync(new Activity
        {
            CompetitionId = competitionId,
            Name = request.Name ?? "",
            Notes = request.Notes ?? "",
            ActivityType = request.ActivityType,
            TargetValue = request.TargetValue
        });

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Activity,
            GroupId = group!.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/competitions/{competitionId}/events"
        });

        return Ok(activity);
    }

    [HttpGet("{activityId}")]
    public async Task<IActionResult> GetActivity(string groupSlug, string competitionId, string activityId)
    {
        var (group, competition, error) = await ValidateAccessAsync(groupSlug, competitionId);
        if (error != null) return error;

        var activity = await _activityService.GetByIdAsync(activityId);
        if (activity == null || activity.CompetitionId != competitionId)
        {
            return NotFound(new { Message = $"Event with id {activityId} was not found" });
        }

        return Ok(activity);
    }

    [HttpPut("{activityId}")]
    public async Task<IActionResult> UpdateActivity(string groupSlug, string competitionId, string activityId, [FromBody] object updates)
    {
        var (group, competition, error) = await ValidateAccessAsync(groupSlug, competitionId);
        if (error != null) return error;

        var activity = await _activityService.GetByIdAsync(activityId);
        if (activity == null || activity.CompetitionId != competitionId)
        {
            return NotFound(new { Message = $"Event with id {activityId} was not found" });
        }

        var result = await _activityService.UpdateAsync(activityId, updates);

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Activity,
            GroupId = group!.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/competitions/{competitionId}/events"
        });

        return Ok(result);
    }

    [HttpDelete("{activityId}")]
    public async Task<IActionResult> DeleteActivity(string groupSlug, string competitionId, string activityId)
    {
        var (group, competition, error) = await ValidateAccessAsync(groupSlug, competitionId);
        if (error != null) return error;

        var activity = await _activityService.GetByIdAsync(activityId);
        if (activity == null || activity.CompetitionId != competitionId)
        {
            return NotFound(new { Message = $"Event with id {activityId} was not found" });
        }

        await _activityService.DeleteAsync(activityId);

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Activity,
            GroupId = group!.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/competitions/{competitionId}/events"
        });

        return Ok(new { success = true });
    }
}

public class CreateActivityRequest
{
    public string? Name { get; set; }
    public string? Notes { get; set; }
    public ActivityType ActivityType { get; set; }
    public double? TargetValue { get; set; }
}
