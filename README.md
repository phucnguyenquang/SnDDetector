# SnDDetector

`SnDDetector` is a read-only cTrader overlay that displays the current promoted supply and demand inventory from the deterministic `chat-v6.8-terminal-v3` pipeline.

The C# detector follows the dashboard v3 authority, including the explicit 2026-10-03 structural/provenance identity repair. Five corrected, source-hash-pinned UTC oracles cover the complete candidate inventory and ordered promotions. Original oracles remain preserved at dashboard commit `0d5a2860cc4f04665b9dd87ad05edf18192a43b1`; see [current compatibility evidence](docs/CORRECTNESS_2026-10-03.md). The implementation includes:

- H1/M30 formation detection and source-timeframe lifecycle reconstruction;
- latest closed H4 wick confluence;
- current closed M5 ATR, Bid, and spread-aware canonical promotion;
- refined entry fills, structural outlines, spatial numbering, labels, and bounded chart ownership;
- full detection and promotion at each new M1 opening, with stable zone selection between cycles.

The indicator runs on any chart symbol and timeframe, but deliberately retains the source engine's XAU-tuned cent rounding and 3–18 price-unit structural-risk limits. Results on non-XAU symbols are not calibrated. Detector parity is not evidence of trading efficacy.

## Architecture and runtime behavior

- `SnDDetector/Core/` contains the cTrader-independent detector, immutable market inputs, complete candidate evidence, and promotion logic.
- `SnDDetector/Integration/` converts cTrader bars into closed UTC snapshots and coalesces source, quote, history, and reconnect changes.
- `SnDDetector/Rendering/` owns a bounded diff-based chart model. Per-instance prefixes isolate drawings and cleanup from other indicators and manual chart objects.
- `SnDDetector/SnDDetector.cs` is the read-only host. Initial series hydration is allowed to settle before bounded history loading, preventing partial-history redraw storms during startup.

Each observed new M1 candle triggers a full analysis using current Bid/spread and the available closed H1/M30 formation evidence, H4 confluence, and M5 ATR. M1 is a scheduling series only; its forming OHLC never enters detection. There is no three-second delay. The trigger is independent of the chart timeframe. Tick changes do not re-promote, re-rank, or replace zones. The previous display remains visible while the next cycle runs; publication is atomic and obsolete source/minute results are discarded. Startup, history recovery, and closed-session closure transitions can also refresh the inventory. The timer observes M1 openings and closure evidence without inventing candles from workstation time.

Zone lifecycle breaks remain source-timeframe closed-candle decisions, exactly as in the dashboard detector. Intrabar price crossings do not invalidate, flip, or replace formations. Native chart prices and viewport labels continue updating between cycles.

## Build and test

```bash
dotnet test SnDDetector.Tests/SnDDetector.Tests.csproj -c Release
dotnet build SnDDetector/SnDDetector.csproj -c Release -p:AlgoPublish=false
dotnet format SnDDetector/SnDDetector.csproj --verify-no-changes --no-restore
```

The package is written to `SnDDetector/bin/Release/net6.0/SnDDetector.algo`. `AlgoPublish=false` prevents automatic installation; compilation does not prove cTrader chart behavior.

The suite includes five corrected, source-hash-pinned dashboard parity oracles (with original inputs preserved), a separate Local MCP weekend integration fixture covering promotions and rejected competitors, and focused formation, lifecycle, malformed-row, timestamp, risk/collision/H4-boundary, history/coordinator, quote reranking, renderer ownership, object-cap, and multi-instance tests.

## Indicator parameters

- `Maximum zones`: display cap from 1–8; the detector still preserves the complete candidate inventory.
- `Outline thickness` and `Label font size`: chart border and text sizes.
- `Show labels` and `Show structural bounds`: presentation-only visibility controls.
- `Show quality in labels`: adds the quality score to compact labels; off by default.
- `Status at top`: moves the right-aligned status panel from bottom to top; off by default.
- `Supply color`, `Demand color`, `Border opacity`, and `Fill opacity`: presentation-only styling.
- `Projection horizon (hours)`: right-side rectangle extension, default 24 hours.
- `Instance tag`: optional human label; runtime ownership is unique even when multiple instances use the same tag.

The host retains exactly H4 180, H1 168, M30 192, and M5 288 **closed** bars, matching the dashboard. It requests one extra raw row per timeframe to allow for an active forming bar. During trading, successor-bar evidence establishes closure and the terminal row stays excluded. During a broker-reported closed session, an elapsed terminal row is included using cTrader server UTC time; this avoids waiting for Monday's first tick to acknowledge Friday's final bar. Unknown closure context remains conservative. A one-second host timer checks closure watermarks; unchanged M1 and closure watermarks do not rescan the detector; viewport changes can reposition labels. Initial hydration and sequential bounded loading still precede evaluation.

The 2026-09-12 weekend regression reproduces the prior Supply 3 Q1.10 / Demand 4 M30 Q1.05 selection when the final M5 bar is excluded, and matches the dashboard's Supply 3 Q1.12 / Demand 4 H1 Q1.29 when included. The closure and promotion rules remain unchanged. The 2026-10-03 identity compatibility repair uses separate corrected fixtures while preserving the original files.

An explicit source reload permits one coalesced history retry for that timeframe, including when its bar count is unchanged or lower; ordinary no-progress callbacks do not rearm retries. If the required closed history or M5 ATR is unavailable, the host shows a non-actionable status instead of inventing zones.

cTrader documents that Friday's last bar-close event waits for Monday's next tick: [bar events](https://help.ctrader.com/ctrader-algo/documentation/cbots/cbot-bar-events/). The closed-session fallback uses [MarketHours.IsOpened](https://help.ctrader.com/ctrader-algo/references/MarketData/Symbols/MarketHours/), not a workstation weekend heuristic.

## Reading the overlay

`S3 · H1` means the third spatially numbered supply zone, formed on H1. `D` identifies demand. Enabling quality details appends `Quality 1.12`. Numbers indicate chart order, not quality rank. H1/M30 remain the formation timeframes regardless of the chart timeframe.

**Q is the deterministic zone quality score, from 0 to 2**, rounded to two decimals. Its five components are departure strength/speed (up to 0.5), confirmed structure (0.4), compactness relative to formation ATR (up to 0.3), lifecycle freshness after retests/penetration/dwell (up to 0.6), and H4 wick confluence (0.2). Q ≥ 1.50 is classified as strong. Q is neither a win probability nor an entry signal.

Promotion prioritizes structural-stop feasibility, bid inside the entry band, and distance buckets measured in half the current closed M5 ATR before comparing Q. A higher-Q candidate can therefore lose to a nearer candidate in a better distance bucket.

Supply defaults to violet (`#B49AFF`) and demand to cyan (`#58D6E7`). Entry bands have solid edges and a default 12% fill. Optional structural bounds use thin dashed outlines at 30% of the configured border opacity. Structural and entry bands can be identical, as with an FVG.

Labels have transparent backgrounds and right-aligned text, inset 2 pixels from the plot edge. Their vertical positions start at entry midpoints and shift to avoid label collisions; there are no connector lines. This layout does not reserve blank chart space or guarantee separation from candles. Zoom, scroll, resize, and the one-second viewport check update label layout without rerunning detection. Offscreen labels are hidden; if chart height cannot fit the visible labels, the status reports the additional hidden count. Zone rectangles remain unchanged.

Quality text is optional. The dark status panel defaults to bottom right and can be moved to top right. Saved cTrader instances retain their existing colors, opacity, and other settings across package updates.

Overlap suppression applies within each supply/demand side. Opposite sides can overlap: the weekend Demand 1 H1 FVG at 4342.42–4380.44 contains all four supply zones by the shared detector's rules. Turning off structural outlines does not narrow that entry band.

## Safety boundary

`AccessRights.None` is mandatory. The indicator has no order, position, account, filesystem, or network capability. It displays zone quality but does not emit an overall trade score, alerts, triggers, trade plans, or execution instructions.

## Oracle maintenance

Oracle refresh is an explicit compatibility operation, not a normal test step:

```bash
"../../../TRADING DASHBOARD/.venv/bin/python" tools/export_dashboard_oracles.py \
  --dashboard-root "../../../TRADING DASHBOARD" \
  --input-oracles SnDDetector.Tests/Fixtures/Oracles \
  --output SnDDetector.Tests/Fixtures/CorrectedOracles

"../../../TRADING DASHBOARD/.venv/bin/python" tools/export_dashboard_oracles.py \
  --dashboard-root "../../../TRADING DASHBOARD" \
  --weekend-input SnDDetector.Tests/Fixtures/Integration/weekend-20260912.json \
  --output SnDDetector.Tests/Fixtures/CorrectedIntegration
```

The explicit 2026-10-03 compatibility repair binds original structural bounds and frozen defense provenance to formation identities. Original fixtures remain unchanged; active corrected fixtures reuse their exact inputs and record source hashes from the repaired dashboard working tree at export time. Its base commit alone does not identify that captured repair; the published authority is documented separately. See [correctness repair](docs/CORRECTNESS_2026-10-03.md).

Review the authority SHA, source hashes, and resulting detector changes before accepting refreshed fixtures. Never silently update fixtures to make a divergent port pass.

## Deployment

The identity repair was installed on 2026-10-03 at 22:53 ICT in cTrader 5.9.154. Existing XAUUSD M5/H1 instances loaded and displayed eight-zone status and labels. All 44 tests pass. See [current deployment evidence](docs/DEPLOYMENT_2026-10-03.md) for package identity, rollback backup and closed-market verification limits. The following records describe earlier releases.

The M1 scheduling change was installed on 2026-09-15 at 00:11 ICT. Both XAUUSD M5 and H1 instances automatically reloaded. See [M1 deployment evidence](docs/DEPLOYMENT_2026-09-15.md) for package hashes, rollback backup, and visual-verification limits. The evidence below describes the previous build.

The final UI refresh was installed and visually verified on the existing XAUUSD M5 chart on 2026-09-13 at 00:14 ICT: eight transparent, right-aligned labels with no connector lines. Current instance settings were preserved (quality enabled, status at top, border 50%, fill 0%); these differ from the defaults. See [historical UI deployment evidence](docs/DEPLOYMENT_2026-09-13.md) for exact package identity and backups.

At the earlier UI release, all 41 automated tests passed. Release compilation, formatting verification and diff checks passed. Detector logic, promotion rules, retained history, AccessRights.None and pinned fixtures are unchanged. The market was closed; live tick/bar transitions and other chart timeframes remain unverified for this build.

Install only from a verified Release build. Back up any existing target, copy the exact `.algo` to `~/cAlgo/Sources/Indicators/SnDDetector.algo`, compare SHA-256 hashes, then reload and verify the indicator in cTrader. Package identity, installation, chart load, and visual behavior are separate evidence levels.

The previous history/ATR fixes and weekend closure deployment are recorded in [historical deployment evidence](docs/DEPLOYMENT_2026-09-12.md).
