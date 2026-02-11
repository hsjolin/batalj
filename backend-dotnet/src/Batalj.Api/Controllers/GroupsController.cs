using System.Text.RegularExpressions;
using Batalj.Api.Helpers;
using Batalj.Api.Middleware;
using Batalj.Api.Models;
using Batalj.Api.Services;
using Batalj.Api.WebSockets;
using Microsoft.AspNetCore.Mvc;

namespace Batalj.Api.Controllers;

[ApiController]
[Route("api/v1/groups")]
public partial class GroupsController : ControllerBase
{
    private readonly GroupService _groupService;
    private readonly CacheService _cacheService;
    private readonly EmailService _emailService;
    private readonly StatisticsService _statisticsService;
    private readonly WebSocketConnectionManager _wsManager;

    public GroupsController(
        GroupService groupService,
        CacheService cacheService,
        EmailService emailService,
        StatisticsService statisticsService,
        WebSocketConnectionManager wsManager)
    {
        _groupService = groupService;
        _cacheService = cacheService;
        _emailService = emailService;
        _statisticsService = statisticsService;
        _wsManager = wsManager;
    }

    [HttpPost("newSlug")]
    public async Task<IActionResult> CreateNewSlug([FromBody] NewSlugRequest request)
    {
        if (!VerifyInput(request))
        {
            return BadRequest(new { Message = "Bad request" });
        }

        var groupSlug = await _groupService.GenerateUniqueSlugAsync(request.Name!);
        if (string.IsNullOrEmpty(groupSlug))
        {
            return BadRequest(new { Message = $"Unable to generate unique slug from {request.Name}" });
        }

        var token = PasswordHelper.GenerateInviteToken();

        var pendingGroup = new PendingGroup
        {
            Name = request.Name!,
            PasswordHash = PasswordHelper.HashPassword(request.Password!),
            Slug = groupSlug,
            Token = token
        };

        // Fire and forget email sending
        _ = _emailService.SendNewGroupEmailAsync(request.Mail!, request.Name!, token, request.Password!, groupSlug);
        _cacheService.Set($"PendingGroup-{token}", pendingGroup);

        return Ok(new { slug = groupSlug });
    }

    [HttpPost]
    public async Task<IActionResult> CreateGroup([FromBody] CreateGroupRequest request)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return Unauthorized(new { error = "Not authenticated" });
        }

        var group = await _groupService.CreateAsync(new Models.Group
        {
            Name = request.Name ?? "",
            Notes = request.Notes ?? "",
            Password = !string.IsNullOrEmpty(request.Password)
                ? PasswordHelper.HashPassword(request.Password)
                : ""
        });

        if (group?.Id != null)
        {
            return Ok(group);
        }

        return BadRequest(new { Message = $"Unable to create group {request.Name}" });
    }

    [HttpGet("{groupSlug}")]
    public async Task<IActionResult> GetGroup(string groupSlug)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return Unauthorized(new { error = "Not authenticated" });
        }

        var group = await _groupService.GetBySlugAsync(groupSlug);
        if (group == null)
        {
            return NotFound(new { Message = $"Group with slug {groupSlug} was not found" });
        }

        // Verify the user has access to this group
        if (group.Id != currentGroup.Id)
        {
            return Unauthorized(new { error = "Not authorized to access this group" });
        }

        return Ok(group);
    }

    [HttpPut("{groupSlug}")]
    public async Task<IActionResult> UpdateGroup(string groupSlug, [FromBody] object updates)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return Unauthorized(new { error = "Not authenticated" });
        }

        var group = await _groupService.GetBySlugAsync(groupSlug);
        if (group == null)
        {
            return NotFound(new { Message = $"Group with slug {groupSlug} was not found" });
        }

        if (group.Id != currentGroup.Id)
        {
            return Unauthorized(new { error = "Not authorized to access this group" });
        }

        var result = await _groupService.UpdateAsync(group.Id!, updates);
        return Ok(result);
    }

    [HttpDelete("{groupSlug}")]
    public async Task<IActionResult> DeleteGroup(string groupSlug)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return Unauthorized(new { error = "Not authenticated" });
        }

        var group = await _groupService.GetBySlugAsync(groupSlug);
        if (group == null)
        {
            return NotFound(new { Message = $"Group with slug {groupSlug} was not found" });
        }

        if (group.Id != currentGroup.Id)
        {
            return Unauthorized(new { error = "Not authorized to access this group" });
        }

        await _groupService.DeleteAsync(group.Id!);
        return Ok(new { success = true });
    }

    [HttpPost("{groupSlug}/invite")]
    public async Task<IActionResult> InviteToGroup(string groupSlug, [FromBody] InviteRequest request)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return Unauthorized(new { error = "Not authenticated" });
        }

        var group = await _groupService.GetBySlugAsync(groupSlug);
        if (group == null)
        {
            return NotFound(new { Message = $"Group with slug {groupSlug} was not found" });
        }

        if (group.Id != currentGroup.Id)
        {
            return Unauthorized(new { error = "Not authorized to access this group" });
        }

        if (string.IsNullOrEmpty(request.Email))
        {
            return BadRequest(new { error = "Email required" });
        }

        var token = PasswordHelper.GenerateInviteToken();
        await _groupService.AddInviteTokenAsync(group.Id!, token, request.Email);

        try
        {
            await _emailService.SendInviteEmailAsync(request.Email, group.Name, token);
            return Ok(new { success = true });
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Failed to send invite email: {ex.Message}");
            return StatusCode(500, new { error = "Failed to send invitation email" });
        }
    }

    [HttpGet("{groupSlug}/statistics")]
    public async Task<IActionResult> GetGroupStatistics(string groupSlug)
    {
        var currentGroup = HttpContext.GetCurrentGroup();
        if (currentGroup == null)
        {
            return Unauthorized(new { error = "Not authenticated" });
        }

        var group = await _groupService.GetBySlugAsync(groupSlug);
        if (group == null)
        {
            return NotFound(new { Message = $"Group with slug {groupSlug} was not found" });
        }

        if (group.Id != currentGroup.Id)
        {
            return Unauthorized(new { error = "Not authorized to access this group" });
        }

        var stats = await _statisticsService.GetGroupStatisticsAsync(group.Id!);
        return Ok(stats);
    }

    private static bool VerifyInput(NewSlugRequest? request)
    {
        if (request == null) return false;

        if (string.IsNullOrWhiteSpace(request.Name)) return false;
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length < 4) return false;
        if (string.IsNullOrEmpty(request.Mail) || !IsValidEmail(request.Mail)) return false;

        return true;
    }

    private static bool IsValidEmail(string email)
    {
        return EmailRegex().IsMatch(email);
    }

    [GeneratedRegex(@"^[^\s@]+@[^\s@]+\.[^\s@]+$")]
    private static partial Regex EmailRegex();
}

public class NewSlugRequest
{
    public string? Name { get; set; }
    public string? Password { get; set; }
    public string? Mail { get; set; }
}

public class CreateGroupRequest
{
    public string? Name { get; set; }
    public string? Notes { get; set; }
    public string? Password { get; set; }
}

public class InviteRequest
{
    public string? Email { get; set; }
}
