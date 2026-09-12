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

H1 and M30 formations are rescanned only when their source generation changes. H4 quality and M5 ATR refresh from closed source bars; quote and spread changes use promotion-only reranking. The overlay begins rectangles at confirmation time and does not claim historical promotion state before that point.

## Build and test

```bash
dotnet test SnDDetector.Tests/SnDDetector.Tests.csproj
dotnet build SnDDetector/SnDDetector.csproj -c Release -p:AlgoPublish=false
dotnet format SnDDetector/SnDDetector.csproj --verify-no-changes --no-restore
```

The package is written to `SnDDetector/bin/Release/net6.0/SnDDetector.algo`. `AlgoPublish=false` prevents automatic installation; compilation does not prove cTrader chart behavior.

The current suite contains 28 xUnit cases: five complete dashboard replay oracles plus focused formation, lifecycle, malformed-row, timestamp, risk/collision/H4-boundary, history/coordinator, quote reranking, renderer ownership, object-cap, and multi-instance tests.

## Indicator parameters

- `Maximum zones`: display cap from 1–8; the detector still preserves the complete candidate inventory.
- `Show labels` and `Show structural bounds`: presentation-only visibility controls.
- `Supply color`, `Demand color`, `Border opacity`, and `Fill opacity`: presentation-only styling.
- `Projection horizon (hours)`: right-side rectangle extension, default 24 hours.
- `Instance tag`: optional human label; runtime ownership is unique even when multiple instances use the same tag.

The host reads the latest H4 180, H1 168, M30 192, and M5 288 raw bars and conservatively excludes each forming terminal bar. If the required closed history or M5 ATR is unavailable, it shows a non-actionable status instead of inventing zones.

## Safety boundary

`AccessRights.None` is mandatory. The indicator has no order, position, account, filesystem, or network capability. It does not emit alerts, triggers, scores, trade plans, or execution instructions.

## Oracle maintenance

Oracle refresh is an explicit compatibility operation, not a normal test step:

```bash
"../../../TRADING DASHBOARD/.venv/bin/python" tools/export_dashboard_oracles.py \
  --dashboard-root "../../../TRADING DASHBOARD"
```

Review the authority SHA, source hashes, and resulting detector changes before accepting refreshed fixtures. Never silently update fixtures to make a divergent port pass.

## Deployment

Install only from a verified Release build. Back up any existing target, copy the exact `.algo` to `~/cAlgo/Sources/Indicators/SnDDetector.algo`, compare SHA-256 hashes, then reload and verify the indicator in cTrader. Package identity, installation, chart load, and visual behavior are separate evidence levels.

The 2026-09-12 validation loaded two isolated XAUUSD M5 instances in FTMO Platform cTrader 5.9.142 and displayed the expected promoted-zone overlays. The final installed package remained responsive after initial history hydration. The market was inactive, so live tick/close transitions, reconnect behavior, non-time chart families, and live removal remain runtime checks rather than completed evidence.
