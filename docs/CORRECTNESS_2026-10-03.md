# Structural and provenance identity repair — 3 October 2026

The user requested the dashboard's confirmed detector repair in this sibling
indicator. Original identities used refined entry bands, allowing different
structural unions or defense groups to collide. Rolling-window changes could
then replace evidence under the same identity. This port binds original
structural bounds and, for swing/reaction groups, SHA-256 of frozen UTC defense
evidence timestamps. Reversals continue binding their parent identity.

Fingerprint encoding is UTF-8 with Python-compatible UTC timestamp formatting:
whole seconds have no fraction; microseconds retain six digits. A fractional
provenance regression demonstrated that trimming trailing zeroes creates a
nonmatching fingerprint. That conversion is corrected for evidence hashing.
Public detector/model signatures, geometry, quality formula, rank priorities,
four-per-side promotion, risk limits, history hydration, closure handling,
M1 scheduling, rendering and `AccessRights.None` are unchanged. Exact identity
tie-breakers can choose a different equally ranked defense group.

The dashboard research fixes for M1 period-end inclusion, opening-state M5 touch
observations and labelled M1 obstacle proxies do not apply: this indicator has
no offline research evaluator, touch-outcome archive or executable setup score.
No research runner, account/trading functionality or persistence was added.

## Compatibility evidence

- Two identity regression tests and all five corrected parity cases failed on
  the original port before the repair (seven failures). The fractional timestamp
  fingerprint test separately failed before its formatting correction.
- Active `CorrectedOracles/` fixtures compare every emitted candidate, inert and
  rejected evidence, and ordered promotions against corrected Python results.
- The original five `Oracles/` inputs and expected outputs are preserved.
  Corrected fixtures record original file hashes; tests verify these hashes and
  exact input equality. No deleted dashboard archive is restored.
- `CorrectedIntegration/` reuses the existing closed-session input, with expected
  promotions and rejected competitors calculated by Python under the same
  retained-depth and server-time closure policy. The original integration file
  is preserved. Closure and older terminal-exclusion behavior still have tests.
- Fixture exports captured the repaired dashboard working tree before publication,
  pinned by source hashes rather than claiming the original base commit contains
  those changes. The published authority is recorded below; export metadata remains
  an accurate record of the original capture.

Dashboard detector source SHA-256: `dc7d8d07a205045e06b6c208599282fd192c2b5140b278ba2ab98a620c51cac9`.

## Delivery boundary

Run the full C# suite, Release build with `AlgoPublish=false`, formatting checks
and `git diff --check`. Corrected fixture exports must reproduce byte for byte.
Build/package evidence is separate from installation and live chart evidence.
The subsequent explicit user request authorizes deployment, documentation updates,
commit and push for both projects. This release makes no trading-efficacy claim.

Verification completed: all 44 tests pass, Release build has zero warnings and
errors, both C# formatting checks pass, exporter Ruff checks pass, and the diff
is clean. All five parity exports and the integration export reproduce byte for
byte. Original core and integration fixtures remain unchanged. Run logs and
source/fixture/package hashes are retained in the ignored
`artifacts/correctness-2026-10-03/` directory. The verified package was subsequently installed and loaded on the existing XAUUSD
M5/H1 charts; see [deployment evidence](DEPLOYMENT_2026-10-03.md) for exact hashes,
rollback location and closed-market runtime limits.

## Published Python authority

The dashboard repair is published as commit
[`a8518570a13524e72c5a72380dae5d55bfddba88`](https://github.com/phucnguyenquang/xau-trading-dashboard/commit/a8518570a13524e72c5a72380dae5d55bfddba88).
Its detector bytes match the source hash pinned in the corrected fixtures.
Fixture metadata retains the earlier export's working-tree/base-commit provenance;
it is not rewritten after publication. Original pre-repair fixtures remain pinned
to their original dashboard commit.
