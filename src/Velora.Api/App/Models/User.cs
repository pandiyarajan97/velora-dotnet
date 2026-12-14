using System.Text.Json.Serialization;
using Velora.Api.Framework.Database;

namespace Velora.Api.App.Models;

public sealed class User : ITimestamped
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;

    [JsonIgnore]
    public string PasswordHash { get; set; } = string.Empty;

    public string Role { get; set; } = "member";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    [JsonIgnore]
    public List<Post> Posts { get; set; } = [];
}
