using System.Text.Json.Serialization;
using Velora.Api.Framework.Database;

namespace Velora.Api.App.Models;

public sealed class Post : BaseEntity
{
    public int UserId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool Published { get; set; } = true;

    [JsonIgnore]
    public User? Author { get; set; }
}
