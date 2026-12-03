using Api.Common.Paging;


using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Unit.Common;

public sealed class PagingTests
{
    private sealed record Row(Guid Id, int Rank, string Name);

    [Fact]
    public void PageRequest_uses_spec_defaults()
    {
        var request = new PageRequest();

        Assert.Equal(1, request.Page);
        Assert.Equal(25, request.PageSize);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Validate_rejects_page_below_one(int page)
    {
        var result = new PageRequest(page, 25).Validate();

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Validate_rejects_page_size_outside_one_to_one_hundred(int pageSize)
    {
        var result = new PageRequest(1, pageSize).Validate();

        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Validation, result.FirstError.Type);
        Assert.Equal("validation_failed", result.FirstError.Code);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(25)]
    [InlineData(100)]
    public void Validate_accepts_boundary_page_sizes(int pageSize)
    {
        var result = new PageRequest(1, pageSize).Validate();

        Assert.True(result.IsSuccess);
        Assert.Equal(pageSize, result.Value.PageSize);
    }

    [Fact]
    public async Task ToPagedAsync_returns_page_shape_and_total_pages()
    {
        await using PagingDbContext db = Context(Rows());
        IOrderedQueryable<Row> query = db.Rows.OrderBy(row => row.Rank);

        PagedResponse<Row> page = await query.ToPagedAsync(
            new PageRequest(2, 2),
            TestContext.Current.CancellationToken);

        Assert.Equal(2, page.Page);
        Assert.Equal(2, page.PageSize);
        Assert.Equal(5, page.Total);
        Assert.Equal(3, page.TotalPages);
        Assert.Equal([3, 4], page.Items.Select(row => row.Rank).ToArray());
    }

    [Fact]
    public async Task ToPagedAsync_appends_id_tiebreaker_to_the_caller_ordering()
    {
        Guid first = Guid.Parse("00000000-0000-0000-0000-000000000001");
        Guid second = Guid.Parse("00000000-0000-0000-0000-000000000002");
        Guid third = Guid.Parse("00000000-0000-0000-0000-000000000003");
        await using PagingDbContext db = Context(
            new Row(third, 1, "third"),
            new Row(first, 1, "first"),
            new Row(second, 1, "second"));

        PagedResponse<Row> page = await db.Rows
            .OrderBy(row => row.Rank)
            .ToPagedAsync(new PageRequest(1, 10), TestContext.Current.CancellationToken);

        Assert.Equal([first, second, third], page.Items.Select(row => row.Id).ToArray());
    }

    [Fact]
    public async Task ToPagedAsync_returns_empty_shape_for_empty_query()
    {
        await using PagingDbContext db = Context();
        IOrderedQueryable<Row> query = db.Rows.OrderBy(row => row.Rank);

        PagedResponse<Row> page = await query.ToPagedAsync(
            new PageRequest(),
            TestContext.Current.CancellationToken);

        Assert.Empty(page.Items);
        Assert.Equal(0, page.Total);
        Assert.Equal(0, page.TotalPages);
        Assert.Equal(1, page.Page);
        Assert.Equal(25, page.PageSize);
    }

    private static PagingDbContext Context(params Row[] rows)
    {
        var options = new DbContextOptionsBuilder<PagingDbContext>()
            .UseInMemoryDatabase($"paging-{Guid.NewGuid()}")
            .Options;
        var db = new PagingDbContext(options);
        db.Rows.AddRange(rows);
        db.SaveChanges();
        return db;
    }

    private static Row[] Rows() =>
    [
        new Row(Guid.Parse("00000000-0000-0000-0000-000000000005"), 1, "one"),
        new Row(Guid.Parse("00000000-0000-0000-0000-000000000004"), 2, "two"),
        new Row(Guid.Parse("00000000-0000-0000-0000-000000000003"), 3, "three"),
        new Row(Guid.Parse("00000000-0000-0000-0000-000000000002"), 4, "four"),
        new Row(Guid.Parse("00000000-0000-0000-0000-000000000001"), 5, "five")
    ];

    private sealed class PagingDbContext(DbContextOptions<PagingDbContext> options) : DbContext(options)
    {
        public DbSet<Row> Rows => Set<Row>();
    }
}
