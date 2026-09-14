# M1 analysis-cycle deployment — 2026-09-15

Installed at 00:11:07 ICT (2026-09-14 17:11:07 UTC).

- Installed target: `/Users/phucnguyen/cAlgo/Sources/Indicators/SnDDetector.algo`
- Package SHA-256: `7e08667ed5c54c1b490e8cfb21442f2aee80926e271d620d6c49f97478c62444`
- Release DLL SHA-256: `6c13df69302753c4ed8f8dc3d65f73ff2c3a7933a7e02f202df2a367e60a3b48`
- Rollback backup: `/Users/phucnguyen/cAlgo/Backups/SnDDetector/20260914T171107Z/SnDDetector.algo`
- Backup SHA-256: `95ac3c27b4b43fb1247d3592caa6f326028453ed9109012dc8766cec3fe1dc4e`

Installed package bytes matched Release before and after chart inspection. Prior verification: Release build, all 41 tests including pinned dashboard parity, formatting, and diff checks passed. Detector core and pinned oracles are unchanged.

cTrader 5.9.142 automatically loaded the XAUUSD M5 instance at 17:11:09.092 UTC and H1 at 17:11:09.093 UTC, confirmed in their local indicator logs. No errors appeared in those logs during verification. Existing indicator parameters were preserved. H1 displayed supply/demand rectangles and an eight-zone status during live price updates at approximately 00:12:46 ICT.

M5 instance loading is confirmed, but its zone drawings were not clearly visible in the captured viewport. Intermittent UI automation errors prevented completing M5 visual inspection. Drawing visibility was briefly toggled and restored to its original state. Exact M1 refresh timing and tick-to-tick selection stability were not instrumented or conclusively verified visually; those are covered by source review and scheduler tests, not claimed as runtime proof. No other chart timeframe was changed.
