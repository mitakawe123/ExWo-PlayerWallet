using System.Globalization;
using PlayerWallet.Console.Application;
using PlayerWallet.Console.Domain;
using PlayerWallet.Console.Infrastructure;
using PlayerWallet.Tests;

namespace PlayerWallet.Console.Tests;

/// <summary>Verifies command parsing, result formatting, and complete console sessions.</summary>
public sealed class ConsoleApplicationTests
{
    /// <summary>Rejects malformed commands and ambiguous amount notation.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("deposit")]
    [InlineData("deposit 1 extra")]
    [InlineData("deposit 1,50")]
    [InlineData("deposit 1e2")]
    [InlineData("deposit 1.234")]
    [InlineData("deposit 1\t2")]
    [InlineData("deposit 1.000000000000000000000000000000001")]
    [InlineData("withdraw NaN")]
    [InlineData("exit 1")]
    [InlineData("exit now")]
    [InlineData("unknown 2")]
    [InlineData("1 10")]
    [InlineData("Deposit,Bet 5")]
    [InlineData("deposit 1 2")]
    public void InvalidCommandsAreRejected(string input) => Assert.False(CommandParser.TryParse(input, out _, out _));

    /// <summary>Accepts cent-precision amounts, including trailing zeros.</summary>
    [Theory]
    [InlineData("deposit 1.23", "1.23")]
    [InlineData("deposit 1.230", "1.23")]
    [InlineData("bet 10", "10")]
    [InlineData("withdraw 0.01", "0.01")]
    public void ParserAcceptsCentPrecisionAmounts(string input, string expected)
    {
        Assert.True(CommandParser.TryParse(input, out _, out decimal amount));
        Assert.Equal(decimal.Parse(expected, CultureInfo.InvariantCulture), amount);
    }

    /// <summary>Supports case-insensitive commands and surrounding whitespace.</summary>
    [Fact]
    public void ParserAcceptsWhitespaceAndCase()
    {
        Assert.True(CommandParser.TryParse("  DePoSiT   10.50  ", out CommandKind command, out decimal amount));
        Assert.Equal(CommandKind.Deposit, command);
        Assert.Equal(10.50m, amount);
    }

    /// <summary>Parses span slices and whitespace without accepting additional arguments.</summary>
    [Fact]
    public void ParserReadsSpanSlices()
    {
        const string Input = "xx\tBeT\t5.00\tyy";
        Assert.True(CommandParser.TryParse(Input.AsSpan(2, Input.Length - 4), out CommandKind command, out decimal amount));
        Assert.Equal(CommandKind.Bet, command);
        Assert.Equal(5m, amount);
        Assert.True(CommandParser.TryParse(" ExIt ".AsSpan(), out command, out _));
        Assert.Equal(CommandKind.Exit, command);
    }

    /// <summary>Formats amounts and outcomes as the brief shows.</summary>
    [Fact]
    public void ResultFormattingMatchesTheBrief()
    {
        Assert.Equal(
            "Your deposit of $10 was successful. Your current balance is: $10",
            ConsoleApplication.FormatSuccess(
                CommandKind.Deposit,
                10m,
                OperationResult.Success(new Money(10m))));
        Assert.Equal(
            "Your deposit of $10.50 was successful. Your current balance is: $10.50",
            ConsoleApplication.FormatSuccess(
                CommandKind.Deposit,
                10.5m,
                OperationResult.Success(new Money(10.5m))));
        Assert.Equal(
            "Your withdrawal of $40.35 was successful. Your current balance is: $0",
            ConsoleApplication.FormatSuccess(
                CommandKind.Withdraw,
                40.35m,
                OperationResult.Success(new Money(0m))));
        Assert.Equal(
            "Your withdrawal of $44.00 was successful. Your current balance is: $6",
            ConsoleApplication.FormatSuccess(
                CommandKind.Withdraw,
                44.00m,
                OperationResult.Success(new Money(6m))));
        Assert.Equal(
            "Congrats - you won $35.35! Your current balance is: $40.35",
            ConsoleApplication.FormatSuccess(
                CommandKind.Bet,
                5m,
                OperationResult.Success(new Money(40.35m), new Money(35.35m))));
        Assert.Equal(
            "Congrats - you won $0.15! Your current balance is: $0.15",
            ConsoleApplication.FormatSuccess(
                CommandKind.Bet,
                5m,
                OperationResult.Success(new Money(0.15m), new Money(0.15m))));
        Assert.Equal(
            "No luck this time! Your current balance is: $5",
            ConsoleApplication.FormatSuccess(
                CommandKind.Bet,
                5m,
                OperationResult.Success(new Money(5m))));
    }

    /// <summary>Fails when a wallet rule is added without a message.</summary>
    [Fact]
    public void EveryWalletRuleHasAMessage()
    {
        foreach (WalletOperationStatus status in Enum.GetValues<WalletOperationStatus>())
        {
            if (status is not (WalletOperationStatus.Success or WalletOperationStatus.Unspecified))
            {
                Assert.False(string.IsNullOrWhiteSpace(ConsoleMessages.For(status)), status.ToString());
            }
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => ConsoleMessages.For(WalletOperationStatus.Success));
        Assert.Throws<ArgumentOutOfRangeException>(() => ConsoleMessages.For(WalletOperationStatus.Unspecified));
    }

    /// <summary>Runs a session, recovers from errors, and exits cleanly.</summary>
    [Fact]
    public async Task FullSessionShowsCommittedBalances()
    {
        using var input = new StringReader("deposit 10\nbet 5\nwithdraw 100\nwat\nwithdraw 5\nexit\ndeposit 5\n");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var service = new WalletService(new InMemoryWalletRepository(), new SlotGame());
        var app = new ConsoleApplication(service, input, output);
        Assert.Equal(0, await app.RunAsync());
        string transcript = output.ToString();
        Assert.Contains("Your deposit of $10 was successful. Your current balance is: $10", transcript, StringComparison.Ordinal);
        Assert.True(
            transcript.Contains("Congrats - you won $", StringComparison.Ordinal)
            ^ transcript.Contains("No luck this time!", StringComparison.Ordinal));
        Assert.Contains("Insufficient funds. Your current balance is: $", transcript, StringComparison.Ordinal);
        Assert.Contains("Invalid command.", transcript, StringComparison.Ordinal);
        Assert.Contains("Your withdrawal of $5 was successful. Your current balance is: $", transcript, StringComparison.Ordinal);
        Assert.Contains("Thank you for playing!", transcript, StringComparison.Ordinal);
        Assert.EndsWith("Press any key to exit." + Environment.NewLine, transcript, StringComparison.Ordinal);
        Assert.DoesNotContain("Your deposit of $5", transcript, StringComparison.Ordinal);
    }

    /// <summary>Reports expected errors with the unchanged balance and keeps the session alive.</summary>
    [Fact]
    public async Task ErrorsShowTheCurrentBalance()
    {
        using var input = new StringReader("withdraw 1\nbet 11\nbet 5\ndeposit -1\nwat\nexit\n");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var service = new WalletService(new InMemoryWalletRepository(), new SlotGame());
        Assert.Equal(0, await new ConsoleApplication(service, input, output).RunAsync());
        string transcript = output.ToString();
        Assert.Contains("Insufficient funds. Your current balance is: $0", transcript, StringComparison.Ordinal);
        Assert.Contains("Bet is outside the allowed limits. Your current balance is: $0", transcript, StringComparison.Ordinal);
        Assert.Contains(
            "Amount must be positive and have no fractional cents. Your current balance is: $0",
            transcript,
            StringComparison.Ordinal);
        Assert.Contains(
            "Invalid command. Use deposit, withdraw, or bet with an amount, or exit. Your current balance is: $0",
            transcript,
            StringComparison.Ordinal);
    }

    /// <summary>Echoes a submitted amount with the precision the player typed.</summary>
    [Fact]
    public async Task SubmittedAmountsKeepTheirScale()
    {
        using var input = new StringReader("deposit 50\nwithdraw 44.00\nexit\n");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var service = new WalletService(new InMemoryWalletRepository(), new SlotGame());
        Assert.Equal(0, await new ConsoleApplication(service, input, output).RunAsync());
        Assert.Contains(
            "Your withdrawal of $44.00 was successful. Your current balance is: $6",
            output.ToString(),
            StringComparison.Ordinal);
    }

    /// <summary>Ends gracefully on EOF, including after rejected amounts.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("deposit -1\ndeposit 0.001\n")]
    public async Task EndOfInputExitsCleanly(string commands)
    {
        using var input = new StringReader(commands);
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var service = new WalletService(new InMemoryWalletRepository(), new SlotGame());
        Assert.Equal(0, await new ConsoleApplication(service, input, output).RunAsync());
        Assert.Contains("Thank you for playing!", output.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Shows exact balances for all three outcomes after a rejected bet.</summary>
    [Fact]
    public async Task ScriptedSessionShowsExactOutcomes()
    {
        using var input = new StringReader("bet 5\ndeposit 20\nbet 5\nbet 5\nbet 5\nexit\n");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var random = new ScriptedRandom(49, 50, 315, 90, 3535);
        var service = new WalletService(new InMemoryWalletRepository(), new SlotGame(random));
        Assert.Equal(0, await new ConsoleApplication(service, input, output).RunAsync());

        string transcript = output.ToString();
        Assert.Contains("Insufficient funds. Your current balance is: $0", transcript, StringComparison.Ordinal);
        Assert.Contains("No luck this time! Your current balance is: $15", transcript, StringComparison.Ordinal);
        Assert.Contains("Congrats - you won $3.15! Your current balance is: $13.15", transcript, StringComparison.Ordinal);
        Assert.Contains("Congrats - you won $35.35! Your current balance is: $43.50", transcript, StringComparison.Ordinal);
        Assert.Equal(5, random.Ranges.Count);
        Assert.Contains("Thank you for playing!", transcript, StringComparison.Ordinal);
    }

    /// <summary>Reports deposit and payout overflow without ending the session.</summary>
    [Fact]
    public async Task BalanceLimitErrorsKeepSessionRunning()
    {
        string maximum = Money.MaximumAmount.ToString("0.00", CultureInfo.InvariantCulture);
        string reduced = (Money.MaximumAmount - 1m).ToString("0.00", CultureInfo.InvariantCulture);
        using var input = new StringReader($"deposit {maximum}\ndeposit 0.01\nbet 1\nwithdraw 1\nexit\n");
        using var output = new StringWriter(CultureInfo.InvariantCulture);
        var service = new WalletService(new InMemoryWalletRepository(), new SlotGame(new ScriptedRandom(90, 1000)));
        Assert.Equal(0, await new ConsoleApplication(service, input, output).RunAsync());

        string transcript = output.ToString();
        string error = $"Balance limit exceeded. Your current balance is: ${maximum}";
        Assert.Equal(2, transcript.Split(error, StringSplitOptions.None).Length - 1);
        Assert.Contains($"Your withdrawal of $1 was successful. Your current balance is: ${reduced}", transcript, StringComparison.Ordinal);
        Assert.Contains("Thank you for playing!", transcript, StringComparison.Ordinal);
        Assert.DoesNotContain("An unexpected error", transcript, StringComparison.Ordinal);
    }
}
