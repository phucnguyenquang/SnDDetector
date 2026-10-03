"""Export immutable SnDDetector parity oracles from TRADING DASHBOARD."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import subprocess
import sys
from collections.abc import Mapping
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

BUNDLES = (
    "20260827-154504",
    "20260827-170347",
    "20260827-220440",
    "20260828-004334",
    "20260828-053508",
)

AUTHORITY_FILES = (
    "xau_analys/core/zones/chat_v68_terminal_v3.py",
    "xau_analys/core/zones/causal.py",
    "xau_analys/core/zones/types.py",
    "xau_analys/core/zones/registry.py",
)


def normalize(value: Any) -> Any:
    if isinstance(value, datetime):
        stamp = value
        if stamp.tzinfo is None:
            stamp = stamp.replace(tzinfo=timezone.utc)
        return stamp.astimezone(timezone.utc).isoformat()
    if isinstance(value, Mapping):
        return {str(key): normalize(item) for key, item in value.items()}
    if isinstance(value, (list, tuple)):
        return [normalize(item) for item in value]
    return value


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def parse_args() -> argparse.Namespace:
    default_dashboard = Path(__file__).resolve().parents[4] / "TRADING DASHBOARD"
    default_output = (
        Path(__file__).resolve().parents[1] / "SnDDetector.Tests/Fixtures/Oracles"
    )
    parser = argparse.ArgumentParser()
    parser.add_argument("--dashboard-root", type=Path, default=default_dashboard)
    parser.add_argument("--output", type=Path, default=default_output)
    parser.add_argument(
        "--weekend-input", type=Path, help="Existing closed-session integration input"
    )
    parser.add_argument(
        "--input-oracles",
        type=Path,
        help="Reuse existing pinned inputs without restoring dashboard archives",
    )
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    dashboard = args.dashboard_root.resolve()
    output = args.output.resolve()
    input_root = args.input_oracles.resolve() if args.input_oracles else None
    weekend_input = args.weekend_input.resolve() if args.weekend_input else None
    if not all((dashboard / relative).is_file() for relative in AUTHORITY_FILES):
        raise SystemExit(f"dashboard authority not found at {dashboard}")

    sys.path.insert(0, str(dashboard))
    os.chdir(dashboard)

    import config  # noqa: F401  # Must precede project-local imports.
    from analysis.market_snapshot import load_market_snapshot
    from xau_analys.core.zones.registry import build_zone_sets

    authority_sha = subprocess.run(
        ["git", "rev-parse", "HEAD"],
        cwd=dashboard,
        check=True,
        capture_output=True,
        text=True,
    ).stdout.strip()
    authority_hashes = {
        relative: sha256(dashboard / relative) for relative in AUTHORITY_FILES
    }

    source_root = dashboard / "tests/fixtures/replay/chat_v2"
    output.mkdir(parents=True, exist_ok=True)
    for name in () if weekend_input else BUNDLES:
        bundle = source_root / name
        input_oracle = input_root / f"{name}.json" if input_root else None
        if input_oracle:
            if output == input_oracle.parent:
                raise SystemExit(
                    "corrected oracles require a separate output directory"
                )
            pinned = json.loads(input_oracle.read_text())
            original_input = pinned["input"]
            frames = {
                tf: [{**row, "dt": datetime.fromisoformat(row["dt"])} for row in rows]
                for tf, rows in original_input["frames"].items()
            }
            bid, spread = original_input["bid"], original_input["spread"]
        else:
            market = load_market_snapshot(replay_dir=bundle)
            bid, spread = market.live.bid, market.live.spread
            frames = {
                timeframe: [
                    {
                        **dict(row),
                        "dt": row["dt"].astimezone(timezone.utc),
                    }
                    for row in market.engine_frames[timeframe]
                ]
                for timeframe in ("H4", "H1", "M30", "M5")
            }
        promoted, evidence = build_zone_sets(
            frames["H1"],
            frames["M30"],
            frames["M5"],
            frames["H4"],
            price=bid,
            spread=spread,
        )
        raw_snapshot = bundle / "market-snapshot-v1.json"
        payload = {
            "schema": "snd-detector-oracle-v1",
            "authority": {
                "commit": authority_sha,
                "files": authority_hashes,
                "source_snapshot_sha256": pinned["authority"]["source_snapshot_sha256"]
                if input_oracle
                else sha256(raw_snapshot),
                "input_oracle_sha256": sha256(input_oracle) if input_oracle else None,
                "compatibility": "structural-provenance-identity-2026-10-03",
                "working_tree_authority": True,
            },
            "name": name,
            "input": {
                "bid": bid,
                "spread": spread,
                "frames": frames,
            },
            "expected": {
                "promoted": promoted,
                "candidates": [*promoted, *evidence],
            },
        }
        target = output / f"{name}.json"
        target.write_text(
            json.dumps(normalize(payload), indent=2, sort_keys=True) + "\n",
            encoding="utf-8",
        )
        print(f"{target.name}: {len(promoted)} promoted, {len(evidence)} evidence")
    if weekend_input:
        if output == weekend_input.parent:
            raise SystemExit(
                "corrected integration fixture requires separate output directory"
            )
        pinned = json.loads(weekend_input.read_text())
        clock = datetime.fromisoformat(pinned["server_time"].replace("Z", "+00:00"))
        depths = {"H4": 180, "H1": 168, "M30": 192, "M5": 288}
        seconds = {"H4": 14400, "H1": 3600, "M30": 1800, "M5": 300}
        frames = {}
        for tf, rows in pinned["frames"].items():
            frames[tf] = [
                {**row, "dt": datetime.fromisoformat(row["dt"]), "is_closed": True}
                for row in rows[-depths[tf] - 1 :]
                if datetime.fromisoformat(row["dt"]).timestamp() + seconds[tf]
                <= clock.timestamp()
            ][-depths[tf] :]
            if len(frames[tf]) != depths[tf]:
                raise SystemExit(f"insufficient closed {tf} integration input")
        promoted, evidence = build_zone_sets(
            frames["H1"],
            frames["M30"],
            frames["M5"],
            frames["H4"],
            price=pinned["bid"],
            spread=pinned["spread"],
        )
        geometry = lambda row: tuple(
            row[k]
            for k in (
                "type",
                "tf",
                "structural_low",
                "structural_high",
                "entry_low",
                "entry_high",
            )
        )
        wanted = {geometry(row) for row in pinned["rejected_competitors"]}
        rejected = [row for row in evidence if geometry(row) in wanted]
        if {geometry(row) for row in rejected} != wanted:
            raise SystemExit("integration competitors no longer reproduce")
        payload = {
            **pinned,
            "promoted": promoted,
            "rejected_competitors": rejected,
            "authority": {
                "commit": authority_sha,
                "files": authority_hashes,
                "input_oracle_sha256": sha256(weekend_input),
                "compatibility": "structural-provenance-identity-2026-10-03",
                "working_tree_authority": True,
            },
        }
        (output / weekend_input.name).write_text(
            json.dumps(normalize(payload), indent=2, sort_keys=True) + "\n"
        )
        print(
            f"{weekend_input.name}: {len(promoted)} promoted, {len(rejected)} rejected competitors"
        )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
