# PlayerWallet

[![CI](https://github.com/mitakawe123/ExWo-PlayerWallet/actions/workflows/ci.yml/badge.svg)](https://github.com/mitakawe123/ExWo-PlayerWallet/actions/workflows/ci.yml)

A .NET 11 console wallet exercise: deposit, withdraw, and bet against an
in-memory wallet that starts at zero for each session.

## Run

```sh
dotnet restore PlayerWallet.slnx
dotnet format PlayerWallet.slnx --verify-no-changes --no-restore
dotnet build PlayerWallet.slnx --configuration Release --no-restore
dotnet test PlayerWallet.slnx --configuration Release --no-build --no-restore
dotnet run --project src/PlayerWallet.Console --configuration Release
```

Requires .NET SDK 11.0.100 or a compatible patch, as configured in `global.json`.
No database or container runtime is needed.

## Commands

| Command | Meaning |
| --- | --- |
| `deposit <amount>` | Add funds |
| `withdraw <amount>` | Remove funds |
| `bet <amount>` | Play one round |
| `exit` | End the session |

Amounts use a decimal point and cent precision. Invalid input prints a message,
leaves the balance unchanged, and keeps the session running. `exit` and
end-of-input end the session. Deposits and settlements that would exceed
`Money.MaximumAmount` are rejected without changing the balance. Invalid stakes and insufficient funds are
checked before random draws. A payout that would exceed the balance limit is rejected
after drawing, without saving or deducting the stake.

## Game rules

- Bets are accepted from $1.00 through $10.00 inclusive.
- Each round draws one category: 50% loss, 40% small win, 10% large win.
- A loss pays $0. A small win pays uniformly in whole cents from $0.01 through
  twice the stake, so the drawn win is anything from near zero to 2x the stake,
  not always 2x. A large win pays uniformly in whole cents above twice the stake
  through ten times the stake.
- The payout is gross winnings: `new balance = old balance - bet + payout`.
- The brief does not specify the distribution inside a band, so uniform sampling
  is used. A small win can therefore be less than the stake.

### Theoretical return

For a stake of `s` dollars, the small-win band includes $0.01 and `2s`;
the large-win band excludes `2s` and includes `10s`. Uniform sampling in
whole cents gives the following exact conditional means:

| Outcome | Probability | Mean gross payout |
| --- | ---: | ---: |
| Loss | 50% | $0 |
| Small win | 40% | `s + $0.005` |
| Large win | 10% | `6s + $0.005` |

The expected gross payout is
`0.4 × (s + $0.005) + 0.1 × (6s + $0.005) = s + $0.0025`.
The theoretical return to player (expected gross payout divided by stake) is
`100% × (1 + 0.0025 / s)`, where `s` is the stake in dollars. It is
approximately 100% (slightly above because both winning bands start one cent
above their lower continuous boundary).

For a $5 stake: the small-win mean is $5.005, the large-win mean is $30.005,
the expected gross payout is $5.0025, and the exact theoretical return is
**100.05%**. This describes the payout distribution before any wallet balance
limit or storage failure; it is not a prediction of individual outcomes.

## Design decisions

| Decision | Why |
| --- | --- |
| One console project, split by folder | There is one executable and one production implementation of each contract. Extra projects would add references and build steps without separating anything that changes independently. |
| `Wallet` owns money invariants; `SlotGame` owns the game rules | The wallet can settle any stake its balance covers, so another game can reuse it. The $1–$10 limit and the payout bands have exactly one home. |
| Optimistic concurrency (`Version` plus a conditional save) | The store decides how a stale write is detected; the in-memory dictionary and a future database implement the same contract. Funds are checked on the loaded snapshot before drawing and the final balance is saved once. A conflict fails the operation instead of retrying, because a retry would reroll the round. |
| Explicit operation status | Domain operations return `WalletOperationStatus.Success` or a specific rejection status. Application results expose the same status and an `IsSuccess` property. Factory methods prevent inconsistent results; a default result is unspecified, not successful. |
| `IGame` with constructor injection | Both game methods accept validated `Money` values, and payout classification is private to the game. Production uses `SlotGame` with `Random.Shared`; tests supply a seeded or scripted `Random` for reproducible rounds. |
| `decimal` dollars with a cent-precision invariant | Exact at these ranges and readable at the call site. A production ledger would store integer minor units, and only `Money` would change. |
| Rules as constants, not configuration | This exercise defines one fixed game. All payout constants live privately in `SlotGame`. |
| No ledger, database, or DI container | Nothing in the console can observe a history; startup wires the two service dependencies directly. |

If this grew into a platform, the first additions would be an append-only ledger
keyed by wallet ID and version, a repository backed by a database transaction,
and idempotency keys on deposits once a payment provider is involved.

## Example

```text
Please, submit action:
deposit 10
Your deposit of $10 was successful. Your current balance is: $10

Please, submit action:
bet 5
Congrats - you won $35.35! Your current balance is: $40.35

Please, submit action:
bet 5
No luck this time! Your current balance is: $35.35

Please, submit action:
withdraw 44.00
Insufficient funds. Your current balance is: $35.35

Please, submit action:
exit
Thank you for playing! Hope to see you again soon.

Press any key to exit.
```

Successful deposits and withdrawals display submitted whole amounts without a
decimal point if entered that way (`$10`), or with two decimals if entered with
fractional digits (`$44.00`). Rejected commands display the unchanged balance.
Balances print whole amounts without cents (`$10`) and other amounts with two
decimals (`$35.35`).

## Structure

One console project, split by folder:

| Folder | Responsibility |
| --- | --- |
| `Domain/` | Money, wallet invariants, fixed game rules |
| `Application/` | Wallet use cases, storage contract, operation result |
| `Infrastructure/` | In-memory repository |
| Project root | Command parsing, console I/O, startup |

The wallet lives in memory and is lost when the process exits.

## Quality

Warnings are errors, analyzers run at the .NET 11 recommended level, and NuGet
audit fails a restore that pulls a known vulnerability. CI verifies formatting,
builds, and runs the tests with coverage. The console tests include both
deterministic text-stream sessions and process-level tests that launch the
compiled executable, send redirected input, and verify the exit code.

### Coverage

The CI workflow merges all four test projects' coverage reports. Its job summary
shows line and branch coverage; the downloadable `coverage` artifact contains
the merged Cobertura XML and an HTML report. Coverage measures executed code,
not proof of correctness.

To reproduce the reports locally using the version-pinned ReportGenerator tool:

```sh
dotnet restore PlayerWallet.slnx
dotnet build PlayerWallet.slnx --configuration Release --no-restore
dotnet test PlayerWallet.slnx --configuration Release --no-build --no-restore --collect "XPlat Code Coverage" --results-directory artifacts/test-results
dotnet tool restore
dotnet tool run reportgenerator '-reports:artifacts/test-results/**/coverage.cobertura.xml' '-targetdir:artifacts/coverage' '-reporttypes:Cobertura;MarkdownSummaryGithub;Html'
```

Use a clean `artifacts/test-results` directory for a fresh measurement. Open
`artifacts/coverage/index.html` for the detailed report or
`artifacts/coverage/SummaryGithub.md` for line and branch coverage totals.
