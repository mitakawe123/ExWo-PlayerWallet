using PlayerWallet.Console.Domain;
using PlayerWallet.Tests;

namespace PlayerWallet.Domain.Tests;

/// <summary>Verifies the fixed game rules, category boundaries, and payout bands.</summary>
public sealed class SlotGameTests
{
    private static readonly Money Stake = new(5m);

    /// <summary>Provides stakes outside the inclusive game limits.</summary>
    public static TheoryData<decimal> InvalidStakes => new() { 0.99m, 10.01m };

    /// <summary>Provides stakes and whether they are inside the inclusive game limits.</summary>
    public static TheoryData<decimal, bool> StakeLimits => new()
    {
        { 0m, false },
        { 0.99m, false },
        { 1m, true },
        { 10m, true },
        { 10.01m, false },
    };

    /// <summary>Provides representative stakes and their exact theoretical return percentages.</summary>
    public static TheoryData<decimal, decimal> TheoreticalReturns => new()
    {
        { 1m, 100.25m },
        { 5m, 100.05m },
        { 10m, 100.025m },
    };

    /// <summary>Accepts exactly the inclusive game limits.</summary>
    [Theory]
    [MemberData(nameof(StakeLimits))]
    public void StakeLimitsAreInclusive(decimal stake, bool expected) =>
        Assert.Equal(expected, new SlotGame().IsStakeWithinLimits(new Money(stake)));

    /// <summary>Checks the exact category boundaries through the public game API.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(49, 0)]
    [InlineData(50, 1)]
    [InlineData(89, 1)]
    [InlineData(90, 1001)]
    [InlineData(99, 1001)]
    public void PlayUsesTheDocumentedCategoryBoundaries(int draw, int expectedCents)
    {
        var random = expectedCents is 0
            ? new ScriptedRandom(draw)
            : new ScriptedRandom(draw, expectedCents);
        Assert.Equal(expectedCents / 100m, new SlotGame(random).Play(Stake).Amount);
        Assert.Equal(expectedCents is 0 ? 1 : 2, random.Ranges.Count);
    }

    /// <summary>Verifies the documented payout band for every possible category draw.</summary>
    [Fact]
    public void PlayCoversEveryCategoryDraw()
    {
        for (int draw = 0; draw < 100; draw++)
        {
            int expectedCents = draw switch
            {
                < 50 => 0,
                < 90 => 1,
                _ => 1001,
            };
            var random = expectedCents is 0
                ? new ScriptedRandom(draw)
                : new ScriptedRandom(draw, expectedCents);
            Assert.Equal(expectedCents / 100m, new SlotGame(random).Play(Stake).Amount);
            Assert.Equal(expectedCents is 0 ? 1 : 2, random.Ranges.Count);
        }
    }

    /// <summary>Rejects draws outside the 0 through 99 range from a faulty random source.</summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(100)]
    public void PlayRejectsDrawsOutsideTheRange(int draw) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlotGame(new InvalidDrawRandom(draw)).Play(Stake));

    /// <summary>Pays nothing for a loss.</summary>
    [Fact]
    public void LossPaysNothing() => Assert.Equal(0m, new SlotGame(new ScriptedRandom(49)).Play(Stake).Amount);

    /// <summary>Pays from one cent through twice the stake for a small win.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public void SmallWinsPayFromOneCentThroughTwiceTheStake(decimal stake)
    {
        int cents = decimal.ToInt32(stake * 100);
        var game = new SlotGame(new ScriptedRandom(50, 1, 89, 2 * cents));
        Assert.Equal(0.01m, game.Play(new Money(stake)).Amount);
        Assert.Equal(2 * stake, game.Play(new Money(stake)).Amount);
    }

    /// <summary>Pays above twice the stake through ten times the stake for a large win.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(10)]
    public void LargeWinsPayAboveTwiceThroughTenTimesTheStake(decimal stake)
    {
        int cents = decimal.ToInt32(stake * 100);
        var game = new SlotGame(new ScriptedRandom(90, (2 * cents) + 1, 99, 10 * cents));
        Assert.Equal((2 * stake) + 0.01m, game.Play(new Money(stake)).Amount);
        Assert.Equal(10 * stake, game.Play(new Money(stake)).Amount);
    }

    /// <summary>Keeps repeated draws inside the selected band.</summary>
    [Theory]
    [InlineData(50, 1, 1000)]
    [InlineData(90, 1001, 5000)]
    public void RepeatedDrawsStayInsideTheBand(int category, int minimum, int maximum)
    {
        var random = new Random(20260101);
        for (int draw = 0; draw < 500; draw++)
        {
            int payout = random.Next(minimum, maximum + 1);
            var game = new SlotGame(new ScriptedRandom(category, payout));
            Assert.Equal(payout / 100m, game.Play(Stake).Amount);
        }
    }

    /// <summary>Rejects out-of-range stakes without consuming random draws.</summary>
    [Theory]
    [MemberData(nameof(InvalidStakes))]
    public void OutOfRangeStakesDoNotDraw(decimal stake)
    {
        var random = new ScriptedRandom();
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlotGame(random).Play(new Money(stake)));
        Assert.Empty(random.Ranges);
    }

    /// <summary>Uses the same injected random source for category and payout draws across rounds.</summary>
    [Fact]
    public void PlayUsesTheInjectedSourceAcrossRounds()
    {
        var random = new ScriptedRandom(49, 89, 1000, 99, 5000);
        var game = new SlotGame(random);

        Assert.Equal(0m, game.Play(Stake).Amount);
        Assert.Equal(10m, game.Play(Stake).Amount);
        Assert.Equal(50m, game.Play(Stake).Amount);
        Assert.Collection(
            random.Ranges,
            range => Assert.Equal((0, 100), range),
            range => Assert.Equal((0, 100), range),
            range => Assert.Equal((1, 1001), range),
            range => Assert.Equal((0, 100), range),
            range => Assert.Equal((1001, 5001), range));
    }

    /// <summary>Accepts the inclusive stake limits and stays within the maximum payout.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void PlayStaysWithinTheMaximumPayout(decimal stake) =>
        Assert.InRange(new SlotGame().Play(new Money(stake)).Amount, 0m, 10 * stake);

    /// <summary>Rejects stakes outside the inclusive game limits.</summary>
    [Theory]
    [MemberData(nameof(InvalidStakes))]
    public void PlayRejectsStakesOutsideTheLimits(decimal stake) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlotGame().Play(new Money(stake)));

    /// <summary>Draws the band from 0 through 99 and prices a loss without a second draw.</summary>
    [Fact]
    public void ScriptedLossDrawsOnlyTheBand()
    {
        var random = new ScriptedRandom(0);
        Assert.Equal(0m, new SlotGame(random).Play(Stake).Amount);
        Assert.Collection(random.Ranges, range => Assert.Equal((0, 100), range));
    }

    /// <summary>Prices a small win from one cent through twice the stake.</summary>
    [Fact]
    public void ScriptedSmallWinDrawsWithinTwiceTheStake()
    {
        var random = new ScriptedRandom(50, 1);
        Assert.Equal(0.01m, new SlotGame(random).Play(Stake).Amount);
        Assert.Collection(
            random.Ranges,
            range => Assert.Equal((0, 100), range),
            range => Assert.Equal((1, 1001), range));
    }

    /// <summary>Spreads small wins across the whole band instead of always paying twice the stake.</summary>
    [Fact]
    public void SmallWinsCoverTheWholeBand()
    {
        const int Rounds = 10_000;
        var game = new SlotGame(new Random(20260101));
        int smallWins = 0;
        decimal total = 0m;
        decimal minimum = decimal.MaxValue;
        decimal maximum = 0m;
        for (int round = 0; round < Rounds; round++)
        {
            decimal payout = game.Play(Stake).Amount;
            if (payout is 0 || payout > 2 * Stake.Amount)
            {
                continue;
            }

            smallWins++;
            total += payout;
            minimum = Math.Min(minimum, payout);
            maximum = Math.Max(maximum, payout);
        }

        Assert.True(smallWins > 0);
        decimal mean = total / smallWins;
        Assert.InRange(mean, 0.9m * Stake.Amount, 1.1m * Stake.Amount);
        Assert.True(minimum < 0.1m * Stake.Amount, $"The smallest small win was {minimum}.");
        Assert.True(maximum > 1.9m * Stake.Amount, $"The largest small win was {maximum}.");
    }

    /// <summary>Prices a large win above twice the stake through ten times the stake.</summary>
    [Fact]
    public void ScriptedLargeWinDrawsAboveTwiceTheStake()
    {
        var random = new ScriptedRandom(90, 1001);
        Assert.Equal(10.01m, new SlotGame(random).Play(Stake).Amount);
        Assert.Collection(
            random.Ranges,
            range => Assert.Equal((0, 100), range),
            range => Assert.Equal((1001, 5001), range));
    }

    /// <summary>Returns about the stake over many rounds, as the published bands imply.</summary>
    [Fact]
    public void RoundsReturnAboutTheStakeOnAverage()
    {
        const int Rounds = 200_000;
        var random = new Random(20260101);
        var game = new SlotGame(random);
        decimal paid = 0m;
        for (int round = 0; round < Rounds; round++)
        {
            paid += game.Play(Stake).Amount;
        }

        Assert.InRange(paid / (Rounds * Stake.Amount), 0.98m, 1.02m);
    }

    /// <summary>Enumerates every possible payout and category for the exact theoretical return.</summary>
    [Theory]
    [MemberData(nameof(TheoreticalReturns))]
    public void TheoreticalReturnIncludesDiscreteCentBoundaries(decimal stake, decimal expectedPercent)
    {
        var money = new Money(stake);
        int cents = decimal.ToInt32(stake * 100);
        int losses = 0;
        int smallWins = 0;
        int largeWins = 0;
        for (int draw = 0; draw < 100; draw++)
        {
            var random = new ScriptedRandom(draw, draw < 90 ? 1 : (2 * cents) + 1);
            decimal payout = new SlotGame(random).Play(money).Amount;
            if (payout is 0)
            {
                losses++;
            }
            else if (payout <= 2 * stake)
            {
                smallWins++;
            }
            else
            {
                largeWins++;
            }
        }

        Assert.Equal(50, losses);
        Assert.Equal(40, smallWins);
        Assert.Equal(10, largeWins);

        decimal smallTotal = 0;
        for (int payout = 1; payout <= 2 * cents; payout++)
        {
            var random = new ScriptedRandom(50, payout);
            smallTotal += new SlotGame(random).Play(money).Amount;
            Assert.Collection(
                random.Ranges,
                range => Assert.Equal((0, 100), range),
                range => Assert.Equal((1, (2 * cents) + 1), range));
        }

        decimal largeTotal = 0;
        for (int payout = (2 * cents) + 1; payout <= 10 * cents; payout++)
        {
            var random = new ScriptedRandom(90, payout);
            largeTotal += new SlotGame(random).Play(money).Amount;
            Assert.Collection(
                random.Ranges,
                range => Assert.Equal((0, 100), range),
                range => Assert.Equal(((2 * cents) + 1, (10 * cents) + 1), range));
        }

        decimal expectedPayout = ((smallWins * smallTotal / (2 * cents))
            + (largeWins * largeTotal / (8 * cents))) / 100;
        Assert.Equal(stake + 0.0025m, expectedPayout);
        Assert.Equal(expectedPercent, expectedPayout / stake * 100);
    }

    /// <summary>Rejects invalid stakes before requesting a random draw.</summary>
    [Fact]
    public void InvalidStakeDoesNotDraw()
    {
        var random = new ScriptedRandom();
        Assert.Throws<ArgumentOutOfRangeException>(() => new SlotGame(random).Play(default));
        Assert.Empty(random.Ranges);
    }

    private sealed class InvalidDrawRandom(int draw) : Random
    {
        public override int Next(int minValue, int maxValue) => draw;
    }
}
