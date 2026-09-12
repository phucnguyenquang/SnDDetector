# Weekend closure fix — 2026-09-12

## Change and reproduced cause

The previous adapter always dropped the terminal raw candle and retained one fewer closed row per timeframe than the dashboard. Excluding Friday's final M5 candle changed ATR14 from 2.5814285714 to 2.5264285714. Half-ATR distance buckets changed, selecting different overlapping candidates before quality was compared.

| Zone | Previous chart selection | Corrected/dashboard selection |
| --- | --- | --- |
| Supply 3 | H1 swing cluster, 4360.80–4370.29, Q1.10 | H1 rejection wick, 4361.58–4370.29, Q1.12 |
| Demand 4 | M30 reaction cluster, entry 4322.62–4329.07, Q1.05 | H1 FVG, 4326.27–4328.17, Q1.29 |

Matched Local MCP inputs produced identical Python/C# promoted identities and zero differences across 14 checked fields on 1,357 candidates. Removing only the last M5 candle reproduced both old selections. These are historical diagnostic results from the closed market, not current trading guidance.

The fix uses successor bars during active trading and closed-session plus elapsed-period server-time evidence for terminal bars. It retains the dashboard's exact closed depths and polls closure changes without repeated unchanged-input evaluation. The pure detector and five pinned oracles remain unchanged.

## Automated evidence

- The closed-depth regression failed before the fix: expected H4 180, actual 179.
- Full Release suite: 34 passed, zero failures or skips.
- Separate Local MCP weekend fixture verifies all eight promoted identities and the rejected competing formations.
- Period-boundary tests cover M5, M30, H1, H4, active-session exclusion, unknown clock kind, and no-tick closure/reopening behavior.
- Release build: zero warnings and errors.
- `dotnet format SnDDetector/SnDDetector.csproj --verify-no-changes --no-restore` and `git diff --check`: passed.

## Installed identity and rollback

Installed at `~/cAlgo/Sources/Indicators/SnDDetector.algo`; source and installed package SHA-256 matched before and after chart verification:

```text
8b856fb1af38884e7fba527f66c37d26a09d4358aaca93be2ba851b8eb39a9f7
```

Release `SnDDetector.dll` SHA-256:

```text
8cafd9474ee6c1fe573e527973c1a40b01cc47e647eb01d148e0bf31563d2900
```

Previous package backup: `~/cAlgo/Backups/SnDDetector/20260912T160610Z/SnDDetector.algo`. To roll back when requested, restore that package to the installation path, verify byte identity, then reload the chart indicator. Package hashes identify this deployment; subsequent rebuilds can produce different package bytes.

## Chart verification and limits

FTMO Platform cTrader 5.9.142, XAUUSD M5, approximately 23:07 ICT: reapplied existing SnDDetector settings after installation and observed eight promoted zones, including Supply 3 H1 Q1.12 and Demand 4 H1 Q1.29. Existing indicator parameters were preserved. The chart was zoomed out to expose all labels.

Bid/Ask remained 4347.45/4347.92 and the market was closed. Initialization and the corrected weekend display were verified. Live tick/close transitions, reconnect behavior, and other chart families were not verified for this build. The broad Demand 1 overlap is unchanged shared-detector behavior, not a deployment defect.
