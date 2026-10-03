# SnDDetector — cTrader Indicator Guide

## Scope

- This project is a read-only cTrader overlay indicator for supply and demand zones.
- Preserve `AccessRights.None`; do not add order placement, position management, account mutation, network access, or filesystem access.
- Treat compile, package, install, chart load, and visual verification as separate evidence levels.

## Detector authority

- The current behavioral reference is the `chat-v6.8-terminal-v3` detector in `TRADING DASHBOARD/xau_analys/core/zones/chat_v68_terminal_v3.py`.
- Re-read the current Python implementation, its types, ranking helpers, registry, tests, and scoring contract before porting or changing detector behavior. Do not reconstruct behavior from this guide or old examples.
- Preserve closed-candle causality, timeframe roles, structural versus entry geometry, lifecycle/invalidation, provenance, and deterministic promotion semantics.
- Do not add cTrader-specific chart behavior to the detector core. Keep market-data adaptation, pure detection, candidate promotion, and rendering separable and testable.
- Port changes require parity fixtures covering both emitted zones and rejected candidates. Intentional divergences require an explicit documented decision.
- Original files under `SnDDetector.Tests/Fixtures/Oracles/` remain pinned to dashboard commit `0d5a2860cc4f04665b9dd87ad05edf18192a43b1` and must remain unchanged. Active `CorrectedOracles/` and `CorrectedIntegration/` fixtures explicitly adopt the 2026-10-03 structural/provenance identity repair, pinned by dashboard source hashes and original input hashes. Refresh only as an explicit compatibility change; never regenerate merely to make a failing port pass. Reuse existing inputs without restoring deleted dashboard archives.

## Project conventions

- `SnDDetector/SnDDetector.cs` is the cTrader host. Introduce pure C# files for substantial detector logic and list them explicitly in `SnDDetector/SnDDetector.csproj`.
- Keep quote-only promotion separate from formation/lifecycle detection so ticks do not rescan the full H1/M30 inventory.
- Preserve the deferred initial-series hydration and sequential bounded-history loading. cTrader can emit a dense per-row M5 callback burst during startup; capturing or rendering each partial generation can trip the host watchdog.
- Use UTC internally. During active trading, use successor-bar evidence and exclude the forming terminal row. When the broker reports a closed session, admit a terminal row only after its nominal period has elapsed according to cTrader server UTC time. Never substitute workstation time or a hard-coded weekend schedule.
- Retain H4 180, H1 168, M30 192, and M5 288 closed rows, requesting one extra raw row per timeframe for the active forming bar. Closure polling must invalidate changed source generations without rescanning unchanged input.
- Source `Reloaded` events may rearm one coalesced history retry for that timeframe, including unchanged or lower counts. Preserve pending requests and never rearm retries from ordinary no-progress history callbacks.
- Carry the actual closed M5 ATR in detection results; full and quote-only host paths must distinguish unavailable ATR from a valid empty promoted inventory.
- Keep the separate weekend integration fixture under `SnDDetector.Tests/Fixtures/Integration/`; it verifies promotions and rejected competitors through the closure adapter without refreshing pinned core oracles.
- Keep chart object names deterministic and owned by this indicator so refresh and cleanup cannot remove unrelated drawings.
- Bound retained history and chart objects; do not perform a full-history rescan on every tick.
- Preserve unrelated work and avoid editing or deploying sibling projects unless explicitly requested.

## Verification

- Compile: `dotnet build SnDDetector/SnDDetector.csproj -c Release -p:AlgoPublish=false`.
- Pure detector changes: add and run focused deterministic tests, then run the full project test suite.
- Closure/history changes: verify active forming-bar exclusion, closed-session period boundaries, exact retained depths, no-tick closure transitions, and the weekend dashboard regression.
- History recovery changes: test same/lower-count recovery, duplicate reload coalescing, pending-request protection, and isolation between timeframes. ATR status changes: test full and cached promotion, recovery, and valid empty inventory.
- Full automated suite: `dotnet test SnDDetector.Tests/SnDDetector.Tests.csproj -c Release`.
- Formatting: `dotnet format SnDDetector/SnDDetector.csproj --verify-no-changes --no-restore` and `git diff --check`.
- Rendering changes: compile, load the indicator in cTrader, and verify historical initialization plus live-bar updates on each supported timeframe.
- Deployment is not implied by a successful build. Package/install/reload only when requested, then verify the exact deployed assembly identity.
