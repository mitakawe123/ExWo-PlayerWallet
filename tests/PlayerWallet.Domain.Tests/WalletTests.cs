using PlayerWallet.Console.Domain;

namespace PlayerWallet.Domain.Tests;

/// <summary>Verifies wallet money invariants and atomic settlement.</summary>
public sealed class WalletTests
{
    /// <summary>Provides amounts that cannot represent nonnegative cent values.</summary>
    public static TheoryData<decimal> InvalidAmounts => new() { -1m, 0.001m, 0.005m };

    /// <summary>Provides amounts that are valid money values.</summary>
    public static TheoryData<decimal> ValidAmounts => new() { 0m, 0.01m, 1.23m, 10m };

    /// <summary>Provides amounts and whether they are valid money values.</summary>
    public static TheoryData<decimal, bool> MoneyValidity => new()
    {
        { 0m, true },
        { 0.01m, true },
        { 10m, true },
        { 1.005m, false },
        { -0.01m, false },
    };

    /// <summary>Provides payouts and the expected gross-settlement balances.</summary>
    public static TheoryData<decimal, decimal> Settlements => new()
    {
        { 0m, 5m },
        { 0.01m, 5.01m },
        { 3m, 8m },
        { 5m, 10m },
        { 35.35m, 40.35m },
        { 50m, 55m },
    };

    /// <summary>Reports whether an amount can be stored as money.</summary>
    [Theory]
    [MemberData(nameof(MoneyValidity))]
    public void IsValidAcceptsOnlyNonnegativeCentAmounts(decimal amount, bool expected) =>
        Assert.Equal(expected, Money.IsValid(amount));

    /// <summary>Rejects values that cannot represent nonnegative cent amounts.</summary>
    [Theory]
    [MemberData(nameof(InvalidAmounts))]
    public void MoneyRejectsInvalidAmounts(decimal amount) => Assert.Throws<ArgumentOutOfRangeException>(() => new Money(amount));

    /// <summary>Accepts zero balances and exact cents.</summary>
    [Theory]
    [MemberData(nameof(ValidAmounts))]
    public void MoneyPreservesValidAmounts(decimal amount)
    {
        var money = new Money(amount);
        Assert.Equal(amount, money.Amount);
    }

    /// <summary>Rejects oversized amounts while retaining the maximum supported cent value.</summary>
    [Fact]
    public void MoneyEnforcesSupportedRange()
    {
        Assert.False(Money.IsValid(decimal.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(decimal.MaxValue));
        Assert.Equal(Money.MaximumAmount, new Money(Money.MaximumAmount).Amount);
        Assert.Equal(0m, new Money().Amount);
    }

    /// <summary>Supports exact withdrawals and rejects overdrafts without mutation.</summary>
    [Fact]
    public void WithdrawalCannotOverdraw()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(10));
        Assert.Equal(WalletOperationStatus.InsufficientFunds, wallet.Withdraw(new Money(11)));
        Assert.Equal(10m, wallet.Balance.Amount);
        Assert.Equal(WalletOperationStatus.Success, wallet.Withdraw(new Money(10)));
        Assert.Equal(0m, wallet.Balance.Amount);
    }

    /// <summary>Validates debit outcomes explicitly without changing the balance.</summary>
    [Fact]
    public void DebitValidationReturnsStatusWithoutMutation()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(10m));
        Assert.Equal(WalletOperationStatus.Success, wallet.ValidateDebit(new Money(10m)));
        Assert.Equal(WalletOperationStatus.InvalidAmount, wallet.ValidateDebit(default));
        Assert.Equal(WalletOperationStatus.InsufficientFunds, wallet.ValidateDebit(new Money(10.01m)));
        Assert.Equal(10m, wallet.Balance.Amount);
    }

    /// <summary>Rejects zero deposit, withdrawal, and stake amounts.</summary>
    [Fact]
    public void ZeroOperationsLeaveBalanceUnchanged()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(10));
        Assert.Equal(WalletOperationStatus.InvalidAmount, wallet.Deposit(default));
        Assert.Equal(WalletOperationStatus.InvalidAmount, wallet.Withdraw(default));
        Assert.Equal(WalletOperationStatus.InvalidAmount, wallet.SettleBet(default, new Money(1)));
        Assert.Equal(10m, wallet.Balance.Amount);
    }

    /// <summary>Preserves the wallet when a deposit exceeds the supported range.</summary>
    [Fact]
    public void DepositOverflowLeavesBalanceUnchanged()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(Money.MaximumAmount));
        Assert.Equal(WalletOperationStatus.BalanceLimitExceeded, wallet.Deposit(new Money(1)));
        Assert.Equal(WalletOperationStatus.BalanceLimitExceeded, wallet.Deposit(new Money(0.01m)));
        Assert.Equal(Money.MaximumAmount, wallet.Balance.Amount);
    }

    /// <summary>Rejects a settlement the balance cannot cover.</summary>
    [Fact]
    public void SettlementCannotExceedTheBalance()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(5));
        Assert.Equal(WalletOperationStatus.InsufficientFunds, wallet.SettleBet(new Money(10), new Money(1)));
        Assert.Equal(5m, wallet.Balance.Amount);
    }

    /// <summary>Leaves stake limits to the game rules, so any covered stake settles.</summary>
    [Fact]
    public void SettlementDoesNotApplyGameLimits()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(10));
        Assert.Equal(WalletOperationStatus.Success, wallet.SettleBet(new Money(0.5m), new Money(0.5m)));
        Assert.Equal(10m, wallet.Balance.Amount);
    }

    /// <summary>Uses gross payouts, including loss and payouts smaller than the stake.</summary>
    [Theory]
    [MemberData(nameof(Settlements))]
    public void SettlementUsesGrossPayout(decimal payout, decimal expected)
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(10));
        Assert.Equal(WalletOperationStatus.Success, wallet.SettleBet(new Money(5), new Money(payout)));
        Assert.Equal(expected, wallet.Balance.Amount);
    }

    /// <summary>Does not deduct the stake when the final balance exceeds the supported range.</summary>
    [Fact]
    public void SettlementOverflowIsAtomic()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(Money.MaximumAmount));
        Assert.Equal(WalletOperationStatus.BalanceLimitExceeded, wallet.SettleBet(new Money(1), new Money(10)));
        Assert.Equal(WalletOperationStatus.BalanceLimitExceeded, wallet.SettleBet(new Money(1), new Money(1.01m)));
        Assert.Equal(Money.MaximumAmount, wallet.Balance.Amount);
    }

    /// <summary>Accepts the exact maximum balance but rejects the next cent.</summary>
    [Fact]
    public void MaximumBalanceIsInclusive()
    {
        var wallet = new Wallet(Guid.NewGuid(), new Money(Money.MaximumAmount - 0.01m));
        Assert.Equal(WalletOperationStatus.Success, wallet.Deposit(new Money(0.01m)));
        Assert.Equal(Money.MaximumAmount, wallet.Balance.Amount);
        Assert.Equal(WalletOperationStatus.Success, wallet.SettleBet(new Money(1), new Money(1)));
        Assert.Equal(Money.MaximumAmount, wallet.Balance.Amount);
        Assert.Equal(WalletOperationStatus.Success, wallet.SettleBet(new Money(1), default));
        Assert.Equal(Money.MaximumAmount - 1, wallet.Balance.Amount);
        Assert.Equal(WalletOperationStatus.Success, wallet.SettleBet(new Money(1), new Money(2)));
        Assert.Equal(Money.MaximumAmount, wallet.Balance.Amount);
    }
}
