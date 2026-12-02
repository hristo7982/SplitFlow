using SplitFlow.Api.Services;
using Xunit;

namespace SplitFlow.Api.Tests;

public sealed class DebtSettlementServiceTests
{
    [Fact]
    public void Simplifies_balances_into_minimal_valid_transfers()
    {
        var balances = new[]
        {
            new BalanceResult(Guid.NewGuid(), "A", -5m),
            new BalanceResult(Guid.NewGuid(), "B", -5m),
            new BalanceResult(Guid.NewGuid(), "C", 10m)
        };

        var transfers = DebtSettlementService.Simplify(balances);

        Assert.Equal(2, transfers.Count);
        Assert.Equal(10m, transfers.Sum(t => t.Amount));
        Assert.All(transfers, transfer => Assert.Equal(5m, transfer.Amount));
    }

    [Fact]
    public void Returns_no_transfers_when_all_balances_are_zero()
    {
        var balances = new[] { new BalanceResult(Guid.NewGuid(), "A", 0m), new BalanceResult(Guid.NewGuid(), "B", 0m) };
        Assert.Empty(DebtSettlementService.Simplify(balances));
    }
}
