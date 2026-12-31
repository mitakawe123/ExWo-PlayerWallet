using PlayerWallet.Console.Domain;

namespace PlayerWallet.Console.Application;

/// <summary>Coordinates wallet operations and explicit persistence.</summary>
public sealed class WalletService(IWalletRepository repository, IGame game)
{
    private const string DuplicateWalletMessage = "A new wallet identifier already exists.";
    private const string MissingWalletMessage = "The wallet does not exist.";
    private const string ConflictMessage = "The wallet changed before it could be saved.";

    private readonly IWalletRepository _repository = repository ?? throw new ArgumentNullException(nameof(repository));

    private readonly IGame _game = game ?? throw new ArgumentNullException(nameof(game));

    /// <summary>Creates a new empty wallet for a session.</summary>
    public async Task<Guid> CreateWalletAsync()
    {
        var wallet = new Wallet(Guid.CreateVersion7(), default);
        if (!await _repository.CreateAsync(wallet))
        {
            throw new InvalidOperationException(DuplicateWalletMessage);
        }

        return wallet.Id;
    }

    /// <summary>Returns the current wallet balance.</summary>
    public async Task<Money> GetBalanceAsync(Guid id) => (await LoadAsync(id)).Balance;

    /// <summary>Deposits a positive cent-precision amount.</summary>
    public async Task<OperationResult> DepositAsync(Guid id, decimal amount)
    {
        Wallet wallet = await LoadAsync(id);
        if (amount > Money.MaximumAmount && decimal.Round(amount, 2) == amount)
        {
            return OperationResult.Rejected(WalletOperationStatus.BalanceLimitExceeded, wallet.Balance);
        }

        if (!Money.IsValid(amount) || amount is 0)
        {
            return OperationResult.Rejected(WalletOperationStatus.InvalidAmount, wallet.Balance);
        }

        WalletOperationStatus status = wallet.Deposit(new Money(amount));
        if (status is not WalletOperationStatus.Success)
        {
            return OperationResult.Rejected(status, wallet.Balance);
        }

        await SaveAsync(wallet);
        return OperationResult.Success(wallet.Balance);
    }

    /// <summary>Withdraws a positive amount without overdrawing the wallet.</summary>
    public async Task<OperationResult> WithdrawAsync(Guid id, decimal amount)
    {
        Wallet wallet = await LoadAsync(id);
        if (!Money.IsValid(amount) || amount is 0)
        {
            return OperationResult.Rejected(WalletOperationStatus.InvalidAmount, wallet.Balance);
        }

        WalletOperationStatus status = wallet.Withdraw(new Money(amount));
        if (status is not WalletOperationStatus.Success)
        {
            return OperationResult.Rejected(status, wallet.Balance);
        }

        await SaveAsync(wallet);
        return OperationResult.Success(wallet.Balance);
    }

    /// <summary>Generates and commits one round, without retrying or rerolling on conflicts.</summary>
    public async Task<OperationResult> PlaceBetAsync(Guid id, decimal amount)
    {
        Wallet wallet = await LoadAsync(id);
        if (!Money.IsValid(amount) || amount is 0)
        {
            return OperationResult.Rejected(WalletOperationStatus.InvalidAmount, wallet.Balance);
        }

        var stake = new Money(amount);
        if (!_game.IsStakeWithinLimits(stake))
        {
            return OperationResult.Rejected(WalletOperationStatus.InvalidBet, wallet.Balance);
        }

        WalletOperationStatus debitStatus = wallet.ValidateDebit(stake);
        if (debitStatus is not WalletOperationStatus.Success)
        {
            return OperationResult.Rejected(debitStatus, wallet.Balance);
        }

        Money payout = _game.Play(stake);
        WalletOperationStatus settlementStatus = wallet.SettleBet(stake, payout);
        if (settlementStatus is not WalletOperationStatus.Success)
        {
            return OperationResult.Rejected(settlementStatus, wallet.Balance);
        }

        await SaveAsync(wallet);
        return OperationResult.Success(wallet.Balance, payout);
    }

    private async Task<Wallet> LoadAsync(Guid id) =>
        await _repository.GetAsync(id) ?? throw new InvalidOperationException(MissingWalletMessage);

    private async Task SaveAsync(Wallet wallet)
    {
        if (!await _repository.SaveAsync(wallet))
        {
            throw new InvalidOperationException(ConflictMessage);
        }
    }
}
