# Audit fixes deployment — 2026-09-12

## Changes

- P2 history recovery: an explicit source reload rearms one coalesced retry for its timeframe, including unchanged or reduced bar counts. Pending requests remain protected; ordinary no-progress history callbacks do not reset the retry guard.
- P3 ATR status: full and cached promotion results expose the closed M5 ATR used. The host distinguishes unavailable ATR from an ordinary zero-zone result using the same status formatter on both paths.
- Detector selection, quality, lifecycle, closure rules, retained depths, AccessRights.None, and all pinned fixtures are preserved.

## Automated verification

Full Release suite: 39 passed, zero failures or skips. Five new cases cover same/lower-count history recovery, duplicate reload coalescing, pending requests and timeframe isolation, unavailable ATR on full/cached promotion with recovery, and a valid empty inventory. Existing oracle and weekend closure tests pass. Release build: zero warnings/errors. Formatting verification and Git diff checks pass.

## Installed identity and backup

Installed at `~/cAlgo/Sources/Indicators/SnDDetector.algo` at 2026-09-12 16:48:12 UTC (23:48:12 ICT). Source and installed SHA-256 matched before and after cTrader startup and chart verification.

Package SHA-256:

```text
9cd262c5ef53f030ba4c76fe86b73a26dd155fd2acf673edb49845fd64882653
```

Release `SnDDetector.dll` SHA-256:

```text
800c2d29d98656e2d0007a3ccfa5af0415d958d90cef5e1eb8a69a6e4a11bf53
```

Previous package preserved at `~/cAlgo/Backups/SnDDetector/20260912T164812Z/SnDDetector.algo`, SHA-256 `8b856fb1af38884e7fba527f66c37d26a09d4358aaca93be2ba851b8eb39a9f7`. When rollback is requested, restore that exact backup to the installation path, compare hashes, then reload the indicator.

## Chart evidence and limits

Started FTMO Platform cTrader 5.9.142 after installation. The app reported a SnDDetector local/cloud version conflict; selected Local for this algorithm only. The existing XAUUSD M5 instance loaded with its settings preserved. The log displayed:

```text
12/09/2026 16:48:32.984 | Info | Indicator instance [SnDDetector, XAUUSD, m5] loaded.
```

At approximately 23:49 ICT, the chart displayed `SnDDetector: 8 promoted zone(s).` and visible zone labels including Supply 3 H1 Q1.12. This verifies startup and ordinary chart rendering using the installed package. No sibling project was edited or deployed.

The market was closed. Live tick/close transitions, an actual reconnect/history outage, unavailable-ATR status on a live chart, and other chart families were not exercised. The corresponding recovery/status logic has deterministic test coverage; there is still no end-to-end automated cTrader host harness. Package install, chart load, and this limited visual check do not establish trading efficacy.

---

# Historical deployment: weekend closure fix — 2026-09-12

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
