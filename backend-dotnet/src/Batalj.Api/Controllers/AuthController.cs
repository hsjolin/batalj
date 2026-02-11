using Batalj.Api.Helpers;
using Batalj.Api.Middleware;
using Batalj.Api.Models;
using Batalj.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Batalj.Api.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public class AuthController : ControllerBase
{
    private readonly GroupService _groupService;
    private readonly CacheService _cacheService;

    public AuthController(GroupService groupService, CacheService cacheService)
    {
        _groupService = groupService;
        _cacheService = cacheService;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        if (string.IsNullOrEmpty(request.GroupSlug) || string.IsNullOrEmpty(request.Password))
        {
            return BadRequest(new { error = "Group slug and password required" });
        }

        var group = await _groupService.GetBySlugAsync(request.GroupSlug);
        if (group == null || !PasswordHelper.VerifyPassword(request.Password, group.Password))
        {
            return Unauthorized(new { error = "Invalid group ID or password" });
        }

        Response.SetAuthCookie(group.Id!);

        return Ok(new
        {
            success = true,
            groupSlug = group.Slug,
            groupId = group.Id
        });
    }

    [HttpGet("verify-token/{token}")]
    public async Task<IActionResult> VerifyToken(string token)
    {
        // First, check if this is a pending group activation token
        var pendingGroup = _cacheService.Get<PendingGroup>($"PendingGroup-{token}");
        if (pendingGroup != null)
        {
            // Create the group from pending data
            var group = await _groupService.CreateAsync(new Group
            {
                Name = pendingGroup.Name,
                Slug = pendingGroup.Slug,
                Password = pendingGroup.PasswordHash,
                Notes = ""
            });

            if (group?.Id == null)
            {
                return StatusCode(500, new { error = "Could not create group" });
            }

            Response.SetAuthCookie(group.Id);

            return Ok(new
            {
                success = true,
                groupSlug = group.Slug
            });
        }

        // Otherwise, check if it's an invite token for an existing group
        var (inviteGroup, email) = await _groupService.GetInviteTokenAsync(token);
        if (inviteGroup == null)
        {
            return NotFound(new { error = "Invalid or expired token" });
        }

        // Mark token as used
        await _groupService.MarkInviteTokenUsedAsync(token);

        Response.SetAuthCookie(inviteGroup.Id!);

        return Ok(new
        {
            success = true,
            groupSlug = inviteGroup.Slug
        });
    }

    [HttpPost("logout")]
    public IActionResult Logout()
    {
        Response.ClearAuthCookie();
        return Ok(new { success = true });
    }
}

public class LoginRequest
{
    public string? GroupSlug { get; set; }
    public string? Password { get; set; }
}
