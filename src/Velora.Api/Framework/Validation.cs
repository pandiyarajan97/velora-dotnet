using System.ComponentModel.DataAnnotations;

namespace Velora.Api.Framework;

/// <summary>Validates DTOs using DataAnnotations and formats Laravel-style 422 JSON payloads.</summary>
public static class RequestValidator
{
    public static IResult? Validate<T>(T model, Func<T, Dictionary<string, string[]>?>? custom = null) where T : notnull
    {
        var errors = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var results = new List<ValidationResult>();
        var ctx = new ValidationContext(model);
        Validator.TryValidateObject(model, ctx, results, validateAllProperties: true);

        foreach (var r in results)
        {
            var members = r.MemberNames.Any() ? r.MemberNames : ["body"];
            foreach (var m in members)
            {
                var key = char.ToLowerInvariant(m[0]) + m[1..];
                if (!errors.TryGetValue(key, out var list))
                {
                    list = [];
                    errors[key] = list;
                }
                list.Add(r.ErrorMessage ?? "Invalid value.");
            }
        }

        if (custom?.Invoke(model) is { Count: > 0 } extra)
        {
            foreach (var (k, v) in extra)
            {
                if (!errors.TryGetValue(k, out var list))
                {
                    list = [];
                    errors[k] = list;
                }
                list.AddRange(v);
            }
        }

        if (errors.Count == 0) return null;

        return Results.Json(new
        {
            message = "The given data was invalid.",
            errors = errors.ToDictionary(kv => kv.Key, kv => kv.Value.ToArray())
        }, statusCode: StatusCodes.Status422UnprocessableEntity);
    }
}
