namespace PlayerWallet.Console.Domain;

/// <summary>Identifies the outcome of a wallet operation.</summary>
public enum WalletOperationStatus
{
    /// <summary>No operation result has been assigned.</summary>
    Unspecified = 0,

    /// <summary>The operation succeeded.</summary>
    Success,

    /// <summary>The amount must be positive and have cent precision.</summary>
    InvalidAmount,

    /// <summary>The wallet cannot cover the amount.</summary>
    InsufficientFunds,

    /// <summary>The stake is outside the allowed limits.</summary>
    InvalidBet,

    /// <summary>The resulting balance would exceed the supported monetary range.</summary>
    BalanceLimitExceeded,
}
