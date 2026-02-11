namespace Batalj.Api.Models;

public class PendingGroup
{
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
}
