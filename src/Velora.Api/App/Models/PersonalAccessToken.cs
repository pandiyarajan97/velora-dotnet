namespace Velora.Api.App.Models;

public sealed class PersonalAccessToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Name { get; set; } = "api-token";
    public string TokenHash { get; set; } = string.Empty;
    public string Abilities { get; set; } = "[\"*\"]";
    public DateTimeOffset CreatedAt { get; set; }

    public User? User { get; set; }
}
