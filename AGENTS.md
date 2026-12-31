# Repository guide

This repository is a small .NET console exercise with a single executable and four test projects. The application uses an in-memory wallet and does not require external services. Use this guide as a navigation aid; verify claims against code, tests, and the assessment requirements independently.

## Build and verification

Use the SDK pinned by `global.json`.

```sh
dotnet restore PlayerWallet.slnx
dotnet format PlayerWallet.slnx --verify-no-changes --no-restore
dotnet build PlayerWallet.slnx --configuration Release --no-restore
dotnet test PlayerWallet.slnx --configuration Release --no-build --no-restore
dotnet run --project src/PlayerWallet.Console --configuration Release
```

## Code map

| Area | Entry points | Responsibility |
| --- | --- | --- |
| Domain | `Domain/Money.cs`, `Domain/Wallet.cs`, `Domain/SlotGame.cs` | Money invariants, balance changes, fixed payout rules |
| Application | `Application/WalletService.cs`, `Application/IWalletRepository.cs`, `Application/OperationResult.cs` | Validate input, coordinate operations and persistence, return business errors |
| Infrastructure | `Infrastructure/InMemoryWalletRepository.cs` | Independent wallet snapshots, locking, conditional saves |
| Console | `Program.cs`, `ConsoleApplication.cs`, `CommandParser.cs`, `ConsoleMessages.cs` | Session lifetime, input parsing, display formatting |
| Tests | `tests/PlayerWallet.*.Tests/` | Domain, application, repository, and console behavior |

Source paths above are relative to `src/PlayerWallet.Console/` except for the tests folder.

## Review checklist

- Trace a command from parsing through `WalletService`, domain behavior, repository save and output.
- Verify exact cent arithmetic, rejection of nonpositive amounts, insufficient funds, and inclusive stake limits.
- Verify payout classification and gross settlement, including the boundary between the two winning bands.
- Verify wallet snapshots are independent, stale writes fail, and a conflict is not silently retried.
- Inspect tests for deterministic probability-boundary checks, wallet invariants, full console sessions, and concurrent writers. Run the tests rather than treating this guide as proof of passing results.
- Keep the exercise scope distinct from production needs: no durable ledger, real payment provider, or regulated random-number service is included.
