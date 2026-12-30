# holdings-reconciliation-engine

Two sets of books should agree. This C# engine rebuilds what an investor should hold from its trades, compares that with what was published, and suggests a likely cause for every difference.

It runs on real data: the Federal Reserve's own Treasury holdings, which the New York Fed publishes every week, one line per security.

Built with AI pair-programming (Claude Code); I reviewed and ran it.

## What it found

- **The books agree to the dollar.** Over 416 weeks (January 2019 to December 2026) the engine made 167,744 position checks against 16,868 trades and found no differences. The latest total is $4.5 trillion.
- **A perfect score proves nothing by itself**, because a broken check would also find no differences. So I planted bookkeeping mistakes in the real ledger and counted how many the engine caught.

| | Planted | Noticed | Cause named correctly |
|---|---|---|---|
| One mistake in a week | 2,100 | 2,100 | 2,095 |
| Up to five mistakes in a week | 2,100 | 2,100 | 2,076 |

Read the last column with care. I wrote both the mistakes and the rules that recognise them, so it is a best case. Real books also go wrong in ways nobody planned for, and those come out as "missing trade" or "unexplained" for a person to look at.

## How it works

1. Start from last week's published position in each security.
2. Add trades that settled since then: Fed market operations (New York Fed) and awards at Treasury auctions (TreasuryDirect). Drop what matured.
3. Compare with this week's published position. Anything over the tolerance in `rules.json` is a break.
4. Look at the pattern each break leaves:

| Cause | Pattern |
|---|---|
| Wrong security | One security is short by what another is over, and a trade of that size exists |
| Late trade | The break reverses a week later, and a trade explains it |
| Position typo | The break reverses a week later, and no trade explains it |
| Wrong sign | Off by exactly twice a trade |
| Duplicate trade | The same trade is in the ledger twice |
| Digits swapped | A trade would fit with two neighbouring digits exchanged |
| Missing trade | Nothing in the ledger accounts for it |

Each week starts from the *published* figure, not from the engine's own running total. One mistake therefore shows up in the week it happened and does not spread to every week after it. Amounts use `decimal`, never floating point.

Results are saved in SQL tables (SQLite). Running the same weeks again replaces them and leaves no duplicates.

## Run it

Needs the .NET 10 SDK. The first full run downloads about 83 MB of public data; no account or key is needed.

```
dotnet test
dotnet run -c Release --project src/Recon.Cli -- run --smoke            # last seven weeks
dotnet run -c Release --project src/Recon.Cli -- run                    # 2019 to 2026
dotnet run -c Release --project src/Recon.Cli -- test-with-mistakes
```

`src/Recon.Core/Engine.cs` does the matching, `Explainer.cs` names causes, `Feeds.cs` reads the sources. To enable CI, copy `ci/github-actions.yml` to `.github/workflows/`.

## Limits

- Treasury securities only. Agency mortgage bonds are not covered.
- Face value only. Inflation adjustments on TIPS and market prices are not reconciled.
- The two trade feeds and the holdings are all official publications, so they are much cleaner than most firms' internal data.
