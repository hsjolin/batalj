using Batalj.Api.Middleware;
using Batalj.Api.Models;
using Batalj.Api.Services;
using Batalj.Api.WebSockets;
using Microsoft.AspNetCore.Mvc;

namespace Batalj.Api.Controllers;

[ApiController]
[Route("api/v1/groups/{groupSlug}/contacts")]
public class ContactsController : ControllerBase
{
    private readonly GroupService _groupService;
    private readonly ContactService _contactService;
    private readonly WebSocketConnectionManager _wsManager;

    public ContactsController(
        GroupService groupService,
        ContactService contactService,
        WebSocketConnectionManager wsManager)
    {
        _groupService = groupService;
        _contactService = contactService;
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
    public async Task<IActionResult> GetContacts(string groupSlug)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var contacts = await _contactService.GetByGroupIdAsync(group!.Id!);
        return Ok(contacts);
    }

    [HttpPost]
    public async Task<IActionResult> CreateContact(string groupSlug, [FromBody] CreateContactRequest request)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var contact = await _contactService.CreateAsync(new Contact
        {
            GroupId = group!.Id!,
            First = request.First ?? "",
            Last = request.Last ?? "",
            Notes = request.Notes ?? "",
            Avatar = request.Avatar ?? "",
            Email = request.Email
        });

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Contact,
            GroupId = group.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/contacts"
        });

        return Ok(contact);
    }

    [HttpGet("{contactId}")]
    public async Task<IActionResult> GetContact(string groupSlug, string contactId)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var contact = await _contactService.GetByIdAsync(contactId);
        if (contact == null || contact.GroupId != group!.Id)
        {
            return NotFound(new { Message = $"Contact with id {contactId} was not found" });
        }

        return Ok(contact);
    }

    [HttpPut("{contactId}")]
    public async Task<IActionResult> UpdateContact(string groupSlug, string contactId, [FromBody] object updates)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var contact = await _contactService.GetByIdAsync(contactId);
        if (contact == null || contact.GroupId != group!.Id)
        {
            return NotFound(new { Message = $"Contact with id {contactId} was not found" });
        }

        var result = await _contactService.UpdateAsync(contactId, updates);

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Contact,
            GroupId = group.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/contacts"
        });

        return Ok(result);
    }

    [HttpDelete("{contactId}")]
    public async Task<IActionResult> DeleteContact(string groupSlug, string contactId)
    {
        var (group, error) = await GetAndValidateGroupAsync(groupSlug);
        if (error != null) return error;

        var contact = await _contactService.GetByIdAsync(contactId);
        if (contact == null || contact.GroupId != group!.Id)
        {
            return NotFound(new { Message = $"Contact with id {contactId} was not found" });
        }

        await _contactService.DeleteAsync(contactId);

        await _wsManager.BroadcastToGroupAsync(new DataUpdatedContext
        {
            Type = EntityType.Contact,
            GroupId = group.Id!,
            Uri = $"/api/v1/groups/{groupSlug}/contacts"
        });

        return Ok(new { success = true });
    }
}

public class CreateContactRequest
{
    public string? First { get; set; }
    public string? Last { get; set; }
    public string? Notes { get; set; }
    public string? Avatar { get; set; }
    public string? Email { get; set; }
}
