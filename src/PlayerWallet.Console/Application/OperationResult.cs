using PlayerWallet.Console.Domain;

namespace PlayerWallet.Console.Application;

/// <summary>Describes a committed balance change or the rule that rejected it.</summary>
public readonly record struct OperationResult
{
    private OperationResult(Money balance, Money payout, WalletOperationStatus status)
    {
        Balance = balance;
        Payout = payout;
        Status = status;
    }

    /// <summary>Gets the balance after the operation, or the unchanged balance when rejected.</summary>
    public Money Balance { get; }

    /// <summary>Gets the committed gross payout; zero for a loss and for non-bet operations.</summary>
    public Money Payout { get; }

    /// <summary>Gets the explicit outcome of the operation.</summary>
    public WalletOperationStatus Status { get; }

    /// <summary>Gets whether the operation succeeded.</summary>
    public bool IsSuccess => Status is WalletOperationStatus.Success;

    /// <summary>Creates a result for a committed operation.</summary>
    /// <param name="balance">The balance after the operation.</param>
    /// <param name="payout">The gross payout, or zero when the operation paid nothing.</param>
    /// <returns>A successful result.</returns>
    public static OperationResult Success(Money balance, Money payout = default)
    {
        if (payout.Amount > balance.Amount)
        {
            throw new ArgumentOutOfRangeException(nameof(payout), payout, "The gross payout cannot exceed the resulting balance.");
        }

        return new OperationResult(balance, payout, WalletOperationStatus.Success);
    }

    /// <summary>Creates a result for an operation a wallet rule rejected.</summary>
    /// <param name="status">The status that rejected the operation.</param>
    /// <param name="balance">The unchanged balance.</param>
    /// <returns>A rejected result.</returns>
    public static OperationResult Rejected(WalletOperationStatus status, Money balance)
    {
        if (status is WalletOperationStatus.Success or WalletOperationStatus.Unspecified || !Enum.IsDefined(status))
        {
            throw new ArgumentException("A rejected operation requires a defined failure status.", nameof(status));
        }

        return new OperationResult(balance, default, status);
    }
}
