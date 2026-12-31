using System.Diagnostics;

namespace PlayerWallet.Console.Tests;

/// <summary>Verifies the real executable, startup wiring, and redirected console I/O.</summary>
public sealed class ExecutableTests
{
    /// <summary>Runs a complete executable session and verifies the exit code and transcript.</summary>
    [Fact]
    public async Task ExecutableRunsACompleteSession()
    {
        const string Commands = "deposit 10\nwithdraw 3\nbet 11\nbet 8\nbet 5\nexit\ndeposit 999\n";
        string transcript = await RunExecutableAsync(Commands);

        Assert.Contains("Your deposit of $10 was successful. Your current balance is: $10", transcript, StringComparison.Ordinal);
        Assert.Contains("Your withdrawal of $3 was successful. Your current balance is: $7", transcript, StringComparison.Ordinal);
        Assert.Contains("Bet is outside the allowed limits. Your current balance is: $7", transcript, StringComparison.Ordinal);
        Assert.Contains("Insufficient funds. Your current balance is: $7", transcript, StringComparison.Ordinal);
        Assert.True(
            transcript.Contains("No luck this time! Your current balance is: $2", StringComparison.Ordinal)
            ^ transcript.Contains("Congrats - you won $", StringComparison.Ordinal));
        Assert.Contains("Thank you for playing!", transcript, StringComparison.Ordinal);
        Assert.EndsWith("Press any key to exit." + Environment.NewLine, transcript, StringComparison.Ordinal);
        Assert.DoesNotContain("Your deposit of $999", transcript, StringComparison.Ordinal);
    }

    /// <summary>Exits successfully when redirected input reaches EOF without an exit command.</summary>
    [Fact]
    public async Task ExecutableExitsOnEndOfInput()
    {
        string transcript = await RunExecutableAsync("deposit 1\n");
        Assert.Contains("Your deposit of $1 was successful. Your current balance is: $1", transcript, StringComparison.Ordinal);
        Assert.Contains("Thank you for playing!", transcript, StringComparison.Ordinal);
    }

    private static async Task<string> RunExecutableAsync(string commands)
    {
        string executableAssembly = typeof(ConsoleApplication).Assembly.Location;
        var startInfo = new ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        startInfo.ArgumentList.Add(executableAssembly);

        using var process = new Process { StartInfo = startInfo };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        Assert.True(process.Start());

        try
        {
            Task<string> standardOutput = process.StandardOutput.ReadToEndAsync(timeout.Token);
            Task<string> standardError = process.StandardError.ReadToEndAsync(timeout.Token);

            await process.StandardInput.WriteAsync(commands.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);

            string transcript = await standardOutput;
            string errors = await standardError;
            Assert.True(process.ExitCode is 0, $"Exit code: {process.ExitCode}. {errors}\n{transcript}");
            Assert.Empty(errors);
            return transcript;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync();
            }
        }
    }
}
