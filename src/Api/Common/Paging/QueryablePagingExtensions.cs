using System.Linq.Expressions;
using System.Reflection;

using Microsoft.EntityFrameworkCore;

namespace Api.Common.Paging;

public static class QueryablePagingExtensions
{
    public static async Task<PagedResponse<T>> ToPagedAsync<T>(
        this IOrderedQueryable<T> query,
        PageRequest request,
        CancellationToken cancellationToken = default)
    {
        IOrderedQueryable<T> ordered = AppendIdTiebreaker(query);
        int total = await ordered.CountAsync(cancellationToken);
        List<T> items = await ordered
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .ToListAsync(cancellationToken);

        int totalPages = (int)Math.Ceiling(total / (double)request.PageSize);
        return new PagedResponse<T>(items, request.Page, request.PageSize, total, totalPages);
    }

    private static IOrderedQueryable<T> AppendIdTiebreaker<T>(IOrderedQueryable<T> query)
    {
        PropertyInfo idProperty = typeof(T).GetProperty("Id")
            ?? throw new InvalidOperationException("Paging requires a type with an Id property.");

        ParameterExpression parameter = Expression.Parameter(typeof(T), "row");
        MemberExpression id = Expression.Property(parameter, idProperty);
        LambdaExpression selector = Expression.Lambda(id, parameter);
        MethodCallExpression call = Expression.Call(
            typeof(Queryable),
            nameof(Queryable.ThenBy),
            [typeof(T), idProperty.PropertyType],
            query.Expression,
            Expression.Quote(selector));

        return (IOrderedQueryable<T>)query.Provider.CreateQuery<T>(call);
    }
}
