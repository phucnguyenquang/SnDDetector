# Identity correctness deployment — 2026-10-03

Installed at 22:53:25 ICT (15:53:25 UTC), under the user's explicit deployment
and publication request. This ports the dashboard's confirmed structural and
frozen-defense identity repair; scoring weights and promotion rules are unchanged.

- Installed target: `/Users/phucnguyen/cAlgo/Sources/Indicators/SnDDetector.algo`
- Package SHA-256: `a3091ef25074b122b16534d70306cd0f195b65d09135470e948813da36982feb`
- Release DLL SHA-256: `38261362e2a137dc53d8e2df8a3bf9f7936ab514554097752eca73d3469769a4`
- Rollback backup: `/Users/phucnguyen/cAlgo/Backups/SnDDetector/20261003T155325Z/SnDDetector.algo`
- Previous package and backup SHA-256: `7e08667ed5c54c1b490e8cfb21442f2aee80926e271d620d6c49f97478c62444`

The installed bytes matched the verified Release artifact before and after chart
inspection. cTrader 5.9.154 presented a Local/Cloud conflict for SnDDetector; the
verified Local package was selected. Existing parameters were preserved.

Local indicator logs confirm XAUUSD H1 loaded at 15:53:50.022 UTC and M5 at
15:53:50.023 UTC. Neither instance log contained an error during inspection.
At 22:54:05 ICT, both charts displayed the S&D eight-zone status and supply/demand
labels; H1 also clearly displayed the indicator's zone outlines. Other indicators
share these charts, so every background rectangle cannot be attributed to this
indicator. Drawing visibility was temporarily enabled for inspection and restored
to its original hidden setting. No chart timeframe or indicator parameter changed.

cTrader explicitly reported the XAUUSD market closed. This verifies installation,
startup and historical chart rendering; it does not verify live ticks, new M1
refresh timing, reconnects or trading efficacy.

Release verification: 44 automated tests passed, Release compilation had zero
warnings/errors, C# formatting checks passed, and exporter Ruff checks passed.
The original oracle/integration files remain unchanged; corrected exports reproduce
byte for byte. See [repair and compatibility evidence](CORRECTNESS_2026-10-03.md).
Historical deployment documents remain unchanged.

The final verification build regenerated the package container with a different
hash, while the Release DLL hash remained identical. The exact installed
container is preserved locally as `artifacts/deployed-2026-10-03.algo`; the hash
above identifies that installed artifact, not a later regenerated container.
