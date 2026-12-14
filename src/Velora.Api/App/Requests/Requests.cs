using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Velora.Api.App.Requests;

public sealed class RegisterRequest
{
    [Required, MinLength(2), MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MinLength(6)]
    public string Password { get; set; } = string.Empty;

    [Required]
    [JsonPropertyName("password_confirmation")]
    public string PasswordConfirmation { get; set; } = string.Empty;
}

public sealed class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;
}

public sealed class StorePostRequest
{
    [Required, MinLength(3), MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required, MinLength(10)]
    public string Body { get; set; } = string.Empty;

    public bool Published { get; set; } = true;
}

public sealed class UpdatePostRequest
{
    [MinLength(3), MaxLength(150)]
    public string? Title { get; set; }

    [MinLength(10)]
    public string? Body { get; set; }

    public bool? Published { get; set; }
}

public sealed class RagIndexRequest
{
    [Required]
    public string Id { get; set; } = string.Empty;

    [Required, MinLength(5)]
    public string Text { get; set; } = string.Empty;

    public Dictionary<string, object?>? Metadata { get; set; }
}
