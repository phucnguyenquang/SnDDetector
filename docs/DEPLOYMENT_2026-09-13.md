# UI refresh deployment — 2026-09-13

## Current installed build

The final build removes connector lines and uses transparent labels aligned to the right plot edge. Installed at 00:14 ICT; cTrader logged the XAUUSD M5 reload at 17:14:01.808 UTC on September 12. All eight labels were visually verified. Current settings: quality enabled, status at top, border 50%, fill 0%.

- Package SHA-256: `95ac3c27b4b43fb1247d3592caa6f326028453ed9109012dc8766cec3fe1dc4e`
- DLL SHA-256: `b049a1627c7d86efd8c579ead49f5241bce6b31b7b299bc1f5431f26076f0ca1`
- Immediate rollback backup: `~/cAlgo/Backups/SnDDetector/20260912T171400Z/SnDDetector.algo`
- Backup package SHA-256: `d169b293338c829698f805e2104e76807b99185a22ed400f176791e23a60d520`

Final source verification: 41 tests, Release compilation, formatting and diff checks pass. Market-closed M5 visual verification does not cover live updates or other timeframes. The records below preserve the earlier packages from this design iteration.

## Initial UI deployment (superseded)

Installed at 00:06:59 ICT (2026-09-12 17:06:59 UTC). Source and installed package bytes matched before and after chart verification.

- Installed target: `~/cAlgo/Sources/Indicators/SnDDetector.algo`
- Package SHA-256: `8fa5a2baf37e0fb820abe5571e25a5ee27802a3d60c84319a537e1bf354163b5`
- Release DLL SHA-256: `bc5e5b63d19000d123b3668aea65770f57951c93264c0ad378cd2b995cd4605e`
- Previous package backup: `~/cAlgo/Backups/SnDDetector/20260912T170659Z/SnDDetector.algo`
- Backup SHA-256: `9cd262c5ef53f030ba4c76fe86b73a26dd155fd2acf673edb49845fd64882653`

FTMO Platform cTrader 5.9.142 automatically reloaded the existing XAUUSD M5 instance at 17:07:01.269 UTC. Applied this instance's new defaults through its settings: violet supply, cyan demand, 12% fill (previously 5%). All other exposed parameter values matched the prior instance. The final reload log reported 17:07:38.884 UTC, with no error in the visible instance log.

At 00:07:47 ICT, verified all eight compact badges, violet/cyan zone styling, connectors, and the bottom-right `S&D · 8 zones` status. Other indicators and the adjacent H1 chart were preserved. No app restart or cloud conflict resolution was required.

Release compilation, 41 tests, formatting verification and diff checks passed during implementation. Market closed: live tick/bar updates and other chart timeframes remain unverified. This deployment establishes package identity, chart load, historical initialization and the observed M5 appearance only.

## Transparent label follow-up

Replaced label backgrounds with transparency and right-aligned text at a 2-pixel plot-edge inset. Status panel styling is unchanged. Release build, formatting and diff checks passed.

Backup: `/Users/phucnguyen/cAlgo/Backups/SnDDetector/20260912T171221Z/SnDDetector.algo`

Package SHA-256: `d169b293338c829698f805e2104e76807b99185a22ed400f176791e23a60d520`

DLL SHA-256: `f9836dfb171ad1e60d6cd97ad6dedc39f2dcc7a20da36ab892a8bf6df52ff6b1`

Verified automatic XAUUSD M5 reload at 17:12:22.772 UTC and initialized chart appearance: eight transparent, right-aligned labels, including quality text. Preserved the user's current settings (quality enabled, status at top, border 50%, fill 0%). Installed package remained byte-identical to Release. Live updates remain unverified while the market is closed.

## Connector removal

Removed label connector drawing; transparent right-aligned labels and zone geometry are unchanged. Release build, formatting and diff checks passed.

Backup: `/Users/phucnguyen/cAlgo/Backups/SnDDetector/20260912T171400Z/SnDDetector.algo`

Package SHA-256: `95ac3c27b4b43fb1247d3592caa6f326028453ed9109012dc8766cec3fe1dc4e`

DLL SHA-256: `b049a1627c7d86efd8c579ead49f5241bce6b31b7b299bc1f5431f26076f0ca1`

Verified XAUUSD M5 reload at 17:14:01.808 UTC. All eight labels remained visible with no diagonal connectors. Current instance styling was preserved. Installed package bytes matched Release after visual verification.
