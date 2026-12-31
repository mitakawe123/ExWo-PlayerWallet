using PlayerWallet.Console.Application;
using PlayerWallet.Console.Domain;

namespace PlayerWallet.Application.Tests;

/// <summary>Verifies explicit success and rejection statuses.</summary>
public sealed class OperationResultTests
{
    /// <summary>A committed operation reports success with its balance and payout.</summary>
    [Fact]
    public void SuccessfulOperationReportsSuccess()
    {
        var balance = new Money(12m);
        var payout = new Money(2m);
        OperationResult result = OperationResult.Success(balance, payout);

        Assert.Equal(WalletOperationStatus.Success, result.Status);
        Assert.True(result.IsSuccess);
        Assert.Equal(balance, result.Balance);
        Assert.Equal(payout, result.Payout);
    }

    /// <summary>A committed payout cannot exceed the resulting balance.</summary>
    [Fact]
    public void SuccessfulOperationRejectsImpossiblePayout() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => OperationResult.Success(new Money(1m), new Money(2m)));

    /// <summary>A rejected operation preserves its status and has no committed payout.</summary>
    [Theory]
    [InlineData(WalletOperationStatus.InvalidAmount)]
    [InlineData(WalletOperationStatus.InsufficientFunds)]
    [InlineData(WalletOperationStatus.InvalidBet)]
    [InlineData(WalletOperationStatus.BalanceLimitExceeded)]
    public void RejectedOperationReportsFailure(WalletOperationStatus status)
    {
        var balance = new Money(10m);
        OperationResult result = OperationResult.Rejected(status, balance);

        Assert.Equal(status, result.Status);
        Assert.False(result.IsSuccess);
        Assert.Equal(balance, result.Balance);
        Assert.Equal(default, result.Payout);
    }

    /// <summary>A default result cannot be mistaken for a committed operation.</summary>
    [Fact]
    public void DefaultResultIsUnspecified()
    {
        OperationResult result = default;
        Assert.Equal(WalletOperationStatus.Unspecified, result.Status);
        Assert.False(result.IsSuccess);
    }

    /// <summary>A rejection requires a defined failure status.</summary>
    [Theory]
    [InlineData(WalletOperationStatus.Success)]
    [InlineData(WalletOperationStatus.Unspecified)]
    [InlineData((WalletOperationStatus)999)]
    public void RejectionRequiresFailureStatus(WalletOperationStatus status) =>
        Assert.Throws<ArgumentException>(() => OperationResult.Rejected(status, default));
}
