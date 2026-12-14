using Microsoft.EntityFrameworkCore;

namespace Velora.Api.Framework.Database;

public sealed record PaginatedResult<T>(
    IReadOnlyList<T> Data,
    PaginationMeta Meta);

public sealed record PaginationMeta(
    int Total,
    int PerPage,
    int CurrentPage,
    int LastPage);

public static class EloquentExtensions
{
    public static async Task<PaginatedResult<T>> PaginateAsync<T>(
        this IQueryable<T> query,
        int perPage = 15,
        int page = 1,
        CancellationToken ct = default)
    {
        var safePer = Math.Max(1, perPage);
        var safePage = Math.Max(1, page);
        var total = await query.CountAsync(ct);
        var lastPage = Math.Max(1, (int)Math.Ceiling(total / (double)safePer));
        var data = await query
            .Skip((safePage - 1) * safePer)
            .Take(safePer)
            .ToListAsync(ct);

        return new PaginatedResult<T>(data, new PaginationMeta(total, safePer, safePage, lastPage));
    }

    public static void SoftDelete<T>(this T entity) where T : class, ISoftDeletable
    {
        entity.DeletedAt = DateTimeOffset.UtcNow;
    }

    public static void Restore<T>(this T entity) where T : class, ISoftDeletable
    {
        entity.DeletedAt = null;
    }
}
