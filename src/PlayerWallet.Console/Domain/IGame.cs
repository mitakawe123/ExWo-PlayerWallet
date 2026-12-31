namespace PlayerWallet.Console.Domain;

/// <summary>Defines stake validation and gross payout generation for a game.</summary>
public interface IGame
{
    /// <summary>Checks whether the stake is inside the game's limits.</summary>
    bool IsStakeWithinLimits(Money stake);

    /// <summary>Plays one round with a valid stake and returns its gross payout.</summary>
    Money Play(Money stake);
}
