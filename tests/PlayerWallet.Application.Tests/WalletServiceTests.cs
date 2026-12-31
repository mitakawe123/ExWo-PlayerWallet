using PlayerWallet.Console.Application;
using PlayerWallet.Console.Domain;
using PlayerWallet.Tests;

namespace PlayerWallet.Application.Tests;

/// <summary>Verifies use-case coordination and failure handling.</summary>
public sealed class WalletServiceTests
{
    /// <summary>Provides amounts that must be rejected.</summary>
    public static TheoryData<decimal> InvalidAmounts => new() { 0m, -1m, 0.001m };

    /// <summary>Provides stakes outside the inclusive game limits.</summary>
    public static TheoryData<decimal> InvalidStakes => new() { 0.99m, 10.01m };

    /// <summary>Creates an empty wallet and persists successful operations.</summary>
    [Fact]
    public async Task SessionOperationsPersistExpectedBalances()
    {
        var repository = new TestRepository();
        var service = new WalletService(repository, new SlotGame());
        Guid id = await service.CreateWalletAsync();
        Assert.Equal(0m, (await service.GetBalanceAsync(id)).Amount);
        Assert.Equal(10m, (await service.DepositAsync(id, 10)).Balance.Amount);

        OperationResult bet = await service.PlaceBetAsync(id, 5);
        Assert.Equal(WalletOperationStatus.Success, bet.Status);
        decimal payout = bet.Payout.Amount;
        Assert.InRange(payout, 0m, 50m);
        Assert.Equal(10m - 5m + payout, bet.Balance.Amount);

        decimal remaining = bet.Balance.Amount;
        Assert.Equal(remaining - 5m, (await service.WithdrawAsync(id, 5)).Balance.Amount);
    }

    /// <summary>Commits the stake and gross payout as one balance change.</summary>
    [Fact]
    public async Task BetCommitsTheGrossPayout()
    {
        var repository = new TestRepository();
        var service = new WalletService(repository, new SlotGame());
        Guid id = await service.CreateWalletAsync();
        await service.DepositAsync(id, 10);
        OperationResult result = await service.PlaceBetAsync(id, 5);
        Assert.Equal(WalletOperationStatus.Success, result.Status);
        Assert.Equal(10m - 5m + result.Payout.Amount, result.Balance.Amount);
        Assert.Equal(2, repository.Saves);
    }

    /// <summary>Accepts a bet for the whole balance.</summary>
    [Fact]
    public async Task BetForTheWholeBalanceSucceeds()
    {
        var repository = new TestRepository();
        var service = new WalletService(repository, new SlotGame());
        Guid id = await service.CreateWalletAsync();
        await service.DepositAsync(id, 5);
        OperationResult result = await service.PlaceBetAsync(id, 5);
        Assert.Equal(WalletOperationStatus.Success, result.Status);
        Assert.Equal(result.Payout.Amount, result.Balance.Amount);
        Assert.Equal(2, repository.Saves);
    }

    /// <summary>Creates time-ordered wallet identifiers.</summary>
    [Fact]
    public async Task WalletIdentifiersAreVersion7()
    {
        var service = new WalletService(new TestRepository(), new SlotGame());
        Guid id = await service.CreateWalletAsync();
        Assert.Equal(7, id.Version);
    }

    /// <summary>Reports no payout for deposits and withdrawals.</summary>
    [Fact]
    public async Task NonBetOperationsReportNoPayout()
    {
        var service = new WalletService(new TestRepository(), new SlotGame());
        Guid id = await service.CreateWalletAsync();
        Assert.Equal(0m, (await service.DepositAsync(id, 10)).Payout.Amount);
        Assert.Equal(0m, (await service.WithdrawAsync(id, 5)).Payout.Amount);
    }

    /// <summary>Treats a missing wallet as an unexpected failure rather than a user outcome.</summary>
    [Fact]
    public async Task MissingWalletIsAnUnexpectedFailure()
    {
        var service = new WalletService(new TestRepository(), new SlotGame());
        Guid id = Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetBalanceAsync(id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DepositAsync(id, 5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.WithdrawAsync(id, 5));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PlaceBetAsync(id, 5));
    }

    /// <summary>Rejects an overdraft without changing the stored balance.</summary>
    [Fact]
    public async Task OverdraftLeavesTheBalanceUnchanged()
    {
        var repository = new TestRepository();
        var service = new WalletService(repository, new SlotGame());
        Guid id = await service.CreateWalletAsync();
        await service.DepositAsync(id, 10);
        OperationResult result = await service.WithdrawAsync(id, 11);
        Assert.Equal(WalletOperationStatus.InsufficientFunds, result.Status);
        Assert.Equal(10m, result.Balance.Amount);
        Assert.Equal(0m, result.Payout.Amount);
        Assert.Equal(1, repository.Saves);
    }

    /// <summary>Rejects invalid amounts without saving.</summary>
    [Theory]
    [MemberData(nameof(InvalidAmounts))]
    public async Task InvalidAmountsDoNotSave(decimal amount)
    {
        var repository = new TestRepository();
        var random = new ScriptedRandom();
        var service = new WalletService(repository, new SlotGame(random));
        Guid id = await service.CreateWalletAsync();
        Assert.Equal(WalletOperationStatus.InvalidAmount, (await service.DepositAsync(id, amount)).Status);
        Assert.Equal(WalletOperationStatus.InvalidAmount, (await service.WithdrawAsync(id, amount)).Status);
        Assert.Equal(WalletOperationStatus.InvalidAmount, (await service.PlaceBetAsync(id, amount)).Status);
        Assert.Equal(0, repository.Saves);
        Assert.Empty(random.Ranges);
    }

    /// <summary>Rejects insufficient funds and out-of-range stakes without saving.</summary>
    [Fact]
    public async Task RejectedBetsDoNotSave()
    {
        var repository = new TestRepository();
        var random = new ScriptedRandom();
        var service = new WalletService(repository, new SlotGame(random));
        Guid id = await service.CreateWalletAsync();
        Assert.Equal(WalletOperationStatus.InsufficientFunds, (await service.PlaceBetAsync(id, 5)).Status);
        Assert.Equal(WalletOperationStatus.InvalidBet, (await service.PlaceBetAsync(id, 11)).Status);
        Assert.Equal(0, repository.Saves);
        await service.DepositAsync(id, 4.99m);
        Assert.Equal(OperationResult.Rejected(WalletOperationStatus.InsufficientFunds, new Money(4.99m)), await service.PlaceBetAsync(id, 5));
        Assert.Equal(1, repository.Saves);
        Assert.Equal(4.99m, (await service.GetBalanceAsync(id)).Amount);
        Assert.Empty(random.Ranges);
    }

    /// <summary>Enforces the inclusive bet limits before playing.</summary>
    [Theory]
    [MemberData(nameof(InvalidStakes))]
    public async Task BetsOutsideTheLimitsAreRejected(decimal stake)
    {
        var repository = new TestRepository();
        var random = new ScriptedRandom();
        var service = new WalletService(repository, new SlotGame(random));
        Guid id = await service.CreateWalletAsync();
        await service.DepositAsync(id, 100);
        Assert.Equal(WalletOperationStatus.InvalidBet, (await service.PlaceBetAsync(id, stake)).Status);
        Assert.Equal(1, repository.Saves);
        Assert.Empty(random.Ranges);
    }

    /// <summary>Does not retry a conflicted save and leaves the stored balance unchanged.</summary>
    [Fact]
    public async Task ConflictIsNotRetried()
    {
        var repository = new TestRepository();
        var random = new ScriptedRandom(90, 3535);
        var service = new WalletService(repository, new SlotGame(random));
        Guid id = await service.CreateWalletAsync();
        await service.DepositAsync(id, 10);
        repository.Conflict = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PlaceBetAsync(id, 5));
        Assert.Equal(10m, (await service.GetBalanceAsync(id)).Amount);
        Assert.Equal(2, repository.Saves);
        Assert.Equal(2, random.Ranges.Count);
    }

    /// <summary>Propagates unexpected persistence failures without changing stored state.</summary>
    [Fact]
    public async Task PersistenceFailureDoesNotLeakMutatedWallet()
    {
        var repository = new TestRepository();
        var service = new WalletService(repository, new SlotGame());
        Guid id = await service.CreateWalletAsync();
        repository.Fail = true;
        await Assert.ThrowsAsync<IOException>(() => service.DepositAsync(id, 10));
        Assert.Equal(0m, (await service.GetBalanceAsync(id)).Amount);
    }

    /// <summary>Commits known payouts and exact balances for each outcome.</summary>
    [Fact]
    public async Task ScriptedRoundsPersistExactBalances()
    {
        var repository = new TestRepository();
        var random = new ScriptedRandom(49, 50, 315, 90, 3535);
        var service = new WalletService(repository, new SlotGame(random));
        Guid id = await service.CreateWalletAsync();
        await service.DepositAsync(id, 20);

        Assert.Equal(OperationResult.Success(new Money(15)), await service.PlaceBetAsync(id, 5));
        Assert.Equal(OperationResult.Success(new Money(13.15m), new Money(3.15m)), await service.PlaceBetAsync(id, 5));
        Assert.Equal(OperationResult.Success(new Money(43.50m), new Money(35.35m)), await service.PlaceBetAsync(id, 5));
        Assert.Equal(43.50m, (await service.GetBalanceAsync(id)).Amount);
        Assert.Equal(4, repository.Saves);
        Assert.Equal(5, random.Ranges.Count);
    }

    /// <summary>Rejects overflow without saving and permits later valid operations.</summary>
    [Fact]
    public async Task BalanceLimitRejectionsDoNotSave()
    {
        var repository = new TestRepository();
        var random = new ScriptedRandom(90, 1000, 0);
        var service = new WalletService(repository, new SlotGame(random));
        Guid id = await service.CreateWalletAsync();
        var maximum = new Money(Money.MaximumAmount);
        Assert.Equal(OperationResult.Success(maximum), await service.DepositAsync(id, maximum.Amount));

        var rejected = OperationResult.Rejected(WalletOperationStatus.BalanceLimitExceeded, maximum);
        Assert.Equal(rejected, await service.DepositAsync(id, 0.01m));
        Assert.Equal(rejected, await service.DepositAsync(id, Money.MaximumAmount + 1m));
        Assert.Empty(random.Ranges);
        Assert.Equal(rejected, await service.PlaceBetAsync(id, 1));
        Assert.Equal(1, repository.Saves);
        Assert.Equal(maximum, await service.GetBalanceAsync(id));
        Assert.Equal(OperationResult.Success(new Money(maximum.Amount - 1)), await service.PlaceBetAsync(id, 1));
        Assert.Equal(2, repository.Saves);
        Assert.Equal(3, random.Ranges.Count);
    }
}
