# SnDDetector

`SnDDetector` is a read-only cTrader overlay that displays the current promoted supply and demand inventory from the deterministic `chat-v6.8-terminal-v3` pipeline.

The C# detector is frozen against TRADING DASHBOARD commit `0d5a2860cc4f04665b9dd87ad05edf18192a43b1`. Five UTC-canonical replay oracles cover the complete candidate inventory as well as the eight promoted zones. The implementation includes:

- H1/M30 formation detection and source-timeframe lifecycle reconstruction;
- latest closed H4 wick confluence;
- current closed M5 ATR, Bid, and spread-aware canonical promotion;
- refined entry fills, structural outlines, spatial numbering, labels, and bounded chart ownership;
- quote-only re-promotion without rescanning formations.

The indicator runs on any chart symbol and timeframe, but deliberately retains the source engine's XAU-tuned cent rounding and 3–18 price-unit structural-risk limits. Results on non-XAU symbols are not calibrated. Detector parity is not evidence of trading efficacy.

## Architecture and runtime behavior

- `SnDDetector/Core/` contains the cTrader-independent detector, immutable market inputs, complete candidate evidence, and promotion logic.
- `SnDDetector/Integration/` converts cTrader bars into closed UTC snapshots and coalesces source, quote, history, and reconnect changes.
- `SnDDetector/Rendering/` owns a bounded diff-based chart model. Per-instance prefixes isolate drawings and cleanup from other indicators and manual chart objects.
- `SnDDetector/SnDDetector.cs` is the read-only host. Initial series hydration is allowed to settle before bounded history loading, preventing partial-history redraw storms during startup.

Bar-open, history/reload, and closed-row watermark changes invalidate the cached inventory. H4 quality and M5 ATR use closed source bars; quote and spread changes use promotion-only reranking. The overlay begins rectangles at confirmation time and does not claim historical promotion state before that point.

## Build and test

```bash
dotnet test SnDDetector.Tests/SnDDetector.Tests.csproj -c Release
dotnet build SnDDetector/SnDDetector.csproj -c Release -p:AlgoPublish=false
dotnet format SnDDetector/SnDDetector.csproj --verify-no-changes --no-restore
```

The package is written to `SnDDetector/bin/Release/net6.0/SnDDetector.algo`. `AlgoPublish=false` prevents automatic installation; compilation does not prove cTrader chart behavior.

The suite includes five pinned dashboard replay oracles, a separate Local MCP weekend integration fixture covering promotions and rejected competitors, and focused formation, lifecycle, malformed-row, timestamp, risk/collision/H4-boundary, history/coordinator, quote reranking, renderer ownership, object-cap, and multi-instance tests.

## Indicator parameters

- `Maximum zones`: display cap from 1–8; the detector still preserves the complete candidate inventory.
- `Outline thickness` and `Label font size`: chart border and text sizes.
- `Show labels` and `Show structural bounds`: presentation-only visibility controls.
- `Supply color`, `Demand color`, `Border opacity`, and `Fill opacity`: presentation-only styling.
- `Projection horizon (hours)`: right-side rectangle extension, default 24 hours.
- `Instance tag`: optional human label; runtime ownership is unique even when multiple instances use the same tag.

The host retains exactly H4 180, H1 168, M30 192, and M5 288 **closed** bars, matching the dashboard. It requests one extra raw row per timeframe to allow for an active forming bar. During trading, successor-bar evidence establishes closure and the terminal row stays excluded. During a broker-reported closed session, an elapsed terminal row is included using cTrader server UTC time; this avoids waiting for Monday's first tick to acknowledge Friday's final bar. Unknown closure context remains conservative. A one-second host timer checks closure watermarks; unchanged input does not rescan or redraw. Initial hydration and sequential bounded loading still precede evaluation.

The 2026-09-12 weekend regression reproduces the prior Supply 3 Q1.10 / Demand 4 M30 Q1.05 selection when the final M5 bar is excluded, and matches the dashboard's Supply 3 Q1.12 / Demand 4 H1 Q1.29 when included. The detection and promotion rules and pinned oracle files are unchanged.

An explicit source reload permits one coalesced history retry for that timeframe, including when its bar count is unchanged or lower; ordinary no-progress callbacks do not rearm retries. If the required closed history or M5 ATR is unavailable, the host shows a non-actionable status instead of inventing zones.

cTrader documents that Friday's last bar-close event waits for Monday's next tick: [bar events](https://help.ctrader.com/ctrader-algo/documentation/cbots/cbot-bar-events/). The closed-session fallback uses [MarketHours.IsOpened](https://help.ctrader.com/ctrader-algo/references/MarketData/Symbols/MarketHours/), not a workstation weekend heuristic.

## Reading the overlay

`Supply 3 | H1 | Q 1.12` means the third spatially numbered supply zone, formed on H1, with quality 1.12. Numbers indicate chart order, not quality rank. H1/M30 remain the formation timeframes regardless of the chart timeframe.

**Q is the deterministic zone quality score, from 0 to 2**, rounded to two decimals. Its five components are departure strength/speed (up to 0.5), confirmed structure (0.4), compactness relative to formation ATR (up to 0.3), lifecycle freshness after retests/penetration/dwell (up to 0.6), and H4 wick confluence (0.2). Q ≥ 1.50 is classified as strong. Q is neither a win probability nor an entry signal.

Promotion prioritizes structural-stop feasibility, bid inside the entry band, and distance buckets measured in half the current closed M5 ATR before comparing Q. A higher-Q candidate can therefore lose to a nearer candidate in a better distance bucket.

The filled rectangle is the entry band; the optional outline is the original structural band used for lifecycle/invalidation. They can be identical, as with an FVG. Overlap suppression applies within each supply/demand side. Opposite sides can overlap: the weekend Demand 1 H1 FVG at 4342.42–4380.44 contains all four supply zones by the shared detector's rules. Turning off structural outlines does not narrow that entry band.

## Safety boundary

`AccessRights.None` is mandatory. The indicator has no order, position, account, filesystem, or network capability. It displays zone quality but does not emit an overall trade score, alerts, triggers, trade plans, or execution instructions.

## Oracle maintenance

Oracle refresh is an explicit compatibility operation, not a normal test step:

```bash
"../../../TRADING DASHBOARD/.venv/bin/python" tools/export_dashboard_oracles.py \
  --dashboard-root "../../../TRADING DASHBOARD"
```

Review the authority SHA, source hashes, and resulting detector changes before accepting refreshed fixtures. Never silently update fixtures to make a divergent port pass.

## Deployment

Install only from a verified Release build. Back up any existing target, copy the exact `.algo` to `~/cAlgo/Sources/Indicators/SnDDetector.algo`, compare SHA-256 hashes, then reload and verify the indicator in cTrader. Package identity, installation, chart load, and visual behavior are separate evidence levels.

The latest audit fixes were deployed on 2026-09-12 at 23:48 ICT. FTMO Platform cTrader 5.9.142 loaded the verified local package on the existing XAUUSD M5 chart, which displayed eight promoted zones. Existing indicator settings were preserved. The installed package matched the Release package before and after chart verification.

All 39 automated tests, Release compilation, formatting verification, and diff checks passed. The five added regression cases cover bounded history recovery and unavailable/recovered ATR status. Detection and promotion rules and pinned fixtures are unchanged. The market was inactive; live tick/close transitions, actual reconnect recovery, unavailable-ATR chart rendering, and other chart families remain unverified for this build. See [deployment evidence](docs/DEPLOYMENT_2026-09-12.md) for current and historical package identities, backups, and verification limits.
