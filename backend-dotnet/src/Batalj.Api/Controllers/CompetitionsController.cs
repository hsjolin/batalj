using Batalj.Api.Middleware;
using Batalj.Api.Models;
using Batalj.Api.Services;
using Batalj.Api.WebSockets;
using Microsoft.AspNetCore.Mvc;

namespace Batalj.Api.Controllers;

[ApiController]
[Route("api/v1/groups/{groupSlug}/competitions")]
public class CompetitionsController : ControllerBase
{
    private readonly GroupService _groupService;
    private readonly CompetitionService _competitionService;
    private readonly StatisticsService _statisticsService;
    private readonly WebSocketConnectionManager _wsManager;

    public CompetitionsController(
        GroupService groupService,
        CompetitionService competitionService,
        StatisticsService statisticsService,
        WebSocketConnectionManager wsManager)
    {
        _groupService = groupService;
        _competitionService = competitionService;
        _statisticsService = statisticsService;
        _wsManager = wsManager;
    }

    private async Task<(Group? group, IActionResult? error)> GetAndValidateGroupAsync(string groupSlug)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return (null, Unauthorized(new { error = "Not authenticated" }));
        }

        var group = await _groupService.GetBySlugAsync(groupSlug);
        if (group == null)
        {
            return (null, NotFound(new { Message = $"Group with slug {groupSlug} was not found" }));
        }

        if (group.Id != currentGroup.Id)
        {
            return (null, Unauthorized(new { error = "Not authorized to access this group" }));
        }

        return (group, null);
    }

    [HttpGet]
    public async Task<IActionResult> GetCompetitions(string groupSlug)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var competitions = await _competitionService.GetByGroupIdAsync(group!.Id!);
        return Ok(competitions);
    }

    [HttpPost]
    public async Task<IActionResult> CreateCompetition(string groupSlug, [FromBody] CreateCompetitionRequest request)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var competition = await _competitionService.CreateAsync(new Competition
        {
            GroupId = group!.Id!,
            Name = request.Name ?? "",
            Notes = request.Notes ?? ""
        });

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Competition,
            GroupId = group.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/competitions"
        });

        return Ok(competition);
    }

    [HttpGet("{competitionId}")]
    public async Task<IActionResult> GetCompetition(string groupSlug, string competitionId)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var competition = await _competitionService.GetByIdAsync(competitionId);
        if (competition == null || competition.GroupId != group!.Id)
        {
            return NotFound(new { Message = $"Competition with id {competitionId} was not found" });
        }

        return Ok(competition);
    }

    [HttpPut("{competitionId}")]
    public async Task<IActionResult> UpdateCompetition(string groupSlug, string competitionId, [FromBody] object updates)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var competition = await _competitionService.GetByIdAsync(competitionId);
        if (competition == null || competition.GroupId != group!.Id)
        {
            return NotFound(new { Message = $"Competition with id {competitionId} was not found" });
        }

        var result = await _competitionService.UpdateAsync(competitionId, updates);

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Competition,
            GroupId = group.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/competitions"
        });

        return Ok(result);
    }

    [HttpDelete("{competitionId}")]
    public async Task<IActionResult> DeleteCompetition(string groupSlug, string competitionId)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var competition = await _competitionService.GetByIdAsync(competitionId);
        if (competition == null || competition.GroupId != group!.Id)
        {
            return NotFound(new { Message = $"Competition with id {competitionId} was not found" });
        }

        await _competitionService.DeleteAsync(competitionId);

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Competition,
            GroupId = group.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/competitions"
        });

        return Ok(new { success = true });
    }

    [HttpGet("{competitionId}/statistics")]
    public async Task<IActionResult> GetCompetitionStatistics(string groupSlug, string competitionId)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var competition = await _competitionService.GetByIdAsync(competitionId);
        if (competition == null || competition.GroupId != group!.Id)
        {
            return NotFound(new { Message = $"Competition with id {competitionId} was not found" });
        }

        var stats = await _statisticsService.GetCompetitionStatisticsAsync(competitionId);
        return Ok(stats);
    }
}

public class CreateCompetitionRequest
{
    public string? Name { get; set; }
    public string? Notes { get; set; }
}
