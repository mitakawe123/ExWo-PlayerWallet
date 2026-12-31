namespace PlayerWallet.Console.Domain;

/// <summary>Protects a wallet balance from invalid money movements.</summary>
public sealed class Wallet
{
    /// <summary>Creates a wallet with its balance and last persisted version.</summary>
    public Wallet(Guid id, Money balance, long version = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        Id = id;
        Balance = balance;
        Version = version;
    }

    /// <summary>Gets the wallet identifier.</summary>
    public Guid Id { get; }

    /// <summary>Gets the current balance.</summary>
    public Money Balance { get; private set; }

    /// <summary>Gets the persisted version used to reject stale saves.</summary>
    public long Version { get; }

    /// <summary>Adds a positive amount without changing state on failure.</summary>
    /// <param name="amount">The amount to add.</param>
    /// <returns>The operation status.</returns>
    public WalletOperationStatus Deposit(Money amount)
    {
        if (amount.Amount is 0)
        {
            return WalletOperationStatus.InvalidAmount;
        }

        return CreditFrom(Balance.Amount, amount);
    }

    /// <summary>Withdraws a positive amount that the wallet can cover.</summary>
    /// <param name="amount">The amount to remove.</param>
    /// <returns>The operation status.</returns>
    public WalletOperationStatus Withdraw(Money amount)
    {
        WalletOperationStatus status = ValidateDebit(amount);
        if (status is not WalletOperationStatus.Success)
        {
            return status;
        }

        Balance = new Money(Balance.Amount - amount.Amount);
        return WalletOperationStatus.Success;
    }

    /// <summary>Applies a positive stake and gross payout as one balance change.</summary>
    /// <param name="stake">The stake to deduct.</param>
    /// <param name="payout">The gross payout to credit.</param>
    /// <returns>The operation status.</returns>
    /// <remarks>
    /// The wallet enforces money invariants only. Stake limits belong to the game rules and are
    /// checked by the caller before it settles, so the wallet stays usable for any game.
    /// </remarks>
    public WalletOperationStatus SettleBet(Money stake, Money payout)
    {
        WalletOperationStatus status = ValidateDebit(stake);
        if (status is not WalletOperationStatus.Success)
        {
            return status;
        }

        return CreditFrom(Balance.Amount - stake.Amount, payout);
    }

    /// <summary>Checks whether a positive debit is covered without changing the balance.</summary>
    public WalletOperationStatus ValidateDebit(Money amount)
    {
        if (amount.Amount is 0)
        {
            return WalletOperationStatus.InvalidAmount;
        }

        return amount.Amount > Balance.Amount ? WalletOperationStatus.InsufficientFunds : WalletOperationStatus.Success;
    }

    private WalletOperationStatus CreditFrom(decimal remainingBalance, Money credit)
    {
        // Check before adding: an out-of-range sum might lose cent precision.
        if (credit.Amount > Money.MaximumAmount - remainingBalance)
        {
            return WalletOperationStatus.BalanceLimitExceeded;
        }

        Balance = new Money(remainingBalance + credit.Amount);
        return WalletOperationStatus.Success;
    }
}
