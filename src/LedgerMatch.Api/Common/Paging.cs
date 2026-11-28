using System.Linq.Expressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace LedgerMatch.Api.Common;

public interface IPagedQuery
{
    /// <summary>1-based page number.</summary>
    int Page { get; }

    /// <summary>Items per page (1-100).</summary>
    int PageSize { get; }
}

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public abstract class PagedQueryValidator<T> : AbstractValidator<T>
    where T : IPagedQuery
{
    public const int MaxPageSize = 100;

    protected PagedQueryValidator()
    {
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, MaxPageSize);
    }
}

public static class PagingExtensions
{
    /// <summary>Counts and fetches one page; the query must already be ordered deterministically.</summary>
    public static async Task<PagedResponse<TResult>> ToPagedResponseAsync<TSource, TResult>(
        this IOrderedQueryable<TSource> query,
        IPagedQuery page,
        Expression<Func<TSource, TResult>> projection,
        CancellationToken cancellationToken)
    {
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip((page.Page - 1) * page.PageSize)
            .Take(page.PageSize)
            .Select(projection)
            .ToListAsync(cancellationToken);

        return new PagedResponse<TResult>(items, page.Page, page.PageSize, total);
    }
}
