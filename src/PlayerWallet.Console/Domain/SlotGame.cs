namespace PlayerWallet.Console.Domain;

/// <summary>Applies the fixed game rules and generates gross payouts in whole cents.</summary>
public sealed class SlotGame(Random? random = null) : IGame
{
    private const decimal MinimumBet = 1m;
    private const decimal MaximumBet = 10m;
    private const int LossPercent = 50;
    private const int SmallWinPercent = 40;
    private const int SmallWinMultiplier = 2;
    private const int LargeWinMultiplier = 10;

    private readonly Random _random = random ?? Random.Shared;

    /// <summary>Checks whether a stake is inside the inclusive game limits.</summary>
    /// <param name="stake">The stake to check.</param>
    /// <returns>True when the stake can be played.</returns>
    public bool IsStakeWithinLimits(Money stake) => stake.Amount is >= MinimumBet and <= MaximumBet;

    /// <summary>Plays one round and returns its gross payout.</summary>
    /// <param name="stake">The stake, within the game limits.</param>
    /// <returns>The gross payout, or zero for a loss.</returns>
    public Money Play(Money stake)
    {
        if (!IsStakeWithinLimits(stake))
        {
            throw new ArgumentOutOfRangeException(nameof(stake));
        }

        return PayoutFor(Classify(_random.Next(0, 100)), stake);
    }

    private static PayoutBand Classify(int draw)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(draw);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(draw, 99);

        return draw switch
        {
            < LossPercent => PayoutBand.Loss,
            < LossPercent + SmallWinPercent => PayoutBand.SmallWin,
            _ => PayoutBand.LargeWin,
        };
    }

    private Money PayoutFor(PayoutBand band, Money stake)
    {
        int cents = decimal.ToInt32(stake.Amount * 100);
        return band switch
        {
            PayoutBand.Loss => default,
            PayoutBand.SmallWin => new Money(_random.Next(1, (SmallWinMultiplier * cents) + 1) / 100m),
            PayoutBand.LargeWin => new Money(_random.Next(
                (SmallWinMultiplier * cents) + 1,
                (LargeWinMultiplier * cents) + 1) / 100m),
            _ => throw new ArgumentOutOfRangeException(nameof(band)),
        };
    }

    private enum PayoutBand
    {
        Loss,
        SmallWin,
        LargeWin,
    }
}
