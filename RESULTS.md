# Results

Run on 30 December 2026 on a Windows 11 laptop (Intel i7-11800H), .NET SDK 10.0.405, Release build. Every number is copied from `out/summary.json` and `out/mistakes.json`.

## Tests

`dotnet test`: 18 passed.

## Reconciliation

`dotnet run -c Release --project src/Recon.Cli -- run`

| | |
|---|---|
| Weekly periods | 416 (2 January 2019 to 23 December 2026) |
| Position checks | 167,744 |
| Trades applied | 16,868, worth $13.28 trillion at face value (most of it maturing holdings rolled over at auction) |
| Differences over $1 | 0 |
| Published total, 23 December 2026 | $4,504,298,294,200 |
| Largest published total | $5,682,368,852,300 |
| Matching time, after loading | 0.2 s |

## Planted mistakes

`dotnet run -c Release --project src/Recon.Cli -- test-with-mistakes` (random seed 20261230, 300 of each kind)

| Kind | Noticed, alone | Named, alone | Noticed, up to five a week | Named, up to five a week |
|---|---|---|---|---|
| Digits swapped | 300 | 300 | 300 | 300 |
| Duplicate trade | 300 | 300 | 300 | 292 |
| Late trade | 300 | 300 | 300 | 295 |
| Missing trade | 300 | 300 | 300 | 299 |
| Position typo | 300 | 300 | 300 | 300 |
| Wrong security | 300 | 295 | 300 | 291 |
| Wrong sign | 300 | 300 | 300 | 299 |

No break appeared in a security that had not been touched. Every wrong name involved the "wrong security" rule, which gets confused when two mistakes in one week happen to be the same size.

With one mistake a week, 5 "wrong security" cases were only half named: one side was right and the other was called "missing trade".
