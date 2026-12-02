using SplitFlow.Api.Contracts;
using SplitFlow.Api.Services;
using Xunit;

namespace SplitFlow.Api.Tests;

public sealed class ExpenseSplitServiceTests
{
    private readonly ExpenseSplitService _service = new();
    private readonly Guid _a = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private readonly Guid _b = Guid.Parse("00000000-0000-0000-0000-000000000002");
    private readonly Guid _c = Guid.Parse("00000000-0000-0000-0000-000000000003");
    private HashSet<Guid> Members => [_a, _b, _c];

    [Fact]
    public void Equal_split_distributes_remainder_cents_and_preserves_total()
    {
        var request = Request(10m, "equal", new(_a), new(_b), new(_c));

        Assert.True(_service.TryCalculate(request, Members, out var shares, out _));
        Assert.Equal(10m, shares!.Values.Sum());
        Assert.Equal(new[] { 3.34m, 3.33m, 3.33m }, new[] { shares[_a], shares[_b], shares[_c] });
    }

    [Fact]
    public void Exact_split_accepts_only_shares_that_sum_to_expense()
    {
        var valid = Request(10m, "exact", new(_a, 2.25m), new(_b, 3.75m), new(_c, 4m));
        Assert.True(_service.TryCalculate(valid, Members, out var shares, out _));
        Assert.Equal(10m, shares!.Values.Sum());

        var invalid = Request(10m, "exact", new(_a, 2m), new(_b, 3m), new(_c, 4m));
        Assert.False(_service.TryCalculate(invalid, Members, out _, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Percentage_split_rounds_to_cents_and_preserves_total()
    {
        var request = Request(10m, "percentage", new(_a, Percent: 33.33m), new(_b, Percent: 33.33m), new(_c, Percent: 33.34m));

        Assert.True(_service.TryCalculate(request, Members, out var shares, out _));
        Assert.Equal(10m, shares!.Values.Sum());
        Assert.All(shares.Values, amount => Assert.Equal(0m, amount * 100m % 1m));
    }

    [Fact]
    public void Rejects_duplicate_or_nonmember_share_ids()
    {
        var duplicate = Request(10m, "equal", new(_a), new(_a));
        Assert.False(_service.TryCalculate(duplicate, Members, out _, out _));

        var outsider = Guid.NewGuid();
        var outsideRequest = Request(10m, "equal", new(_a), new(outsider));
        Assert.False(_service.TryCalculate(outsideRequest, Members, out _, out _));
    }

    private CreateExpenseRequest Request(decimal amount, string type, params ShareInput[] shares) =>
        new("Test expense", "Other", amount, _a, type, [.. shares]);
}
