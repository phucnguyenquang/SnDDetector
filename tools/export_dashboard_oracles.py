#!/usr/bin/env python3
"""Export immutable SnDDetector parity oracles from TRADING DASHBOARD."""

from __future__ import annotations

import argparse
from collections.abc import Mapping
from datetime import datetime, timezone
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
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
    default_output = Path(__file__).resolve().parents[1] / "SnDDetector.Tests/Fixtures/Oracles"
    parser = argparse.ArgumentParser()
    parser.add_argument("--dashboard-root", type=Path, default=default_dashboard)
    parser.add_argument("--output", type=Path, default=default_output)
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    dashboard = args.dashboard_root.resolve()
    output = args.output.resolve()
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
    for name in BUNDLES:
        bundle = source_root / name
        market = load_market_snapshot(replay_dir=bundle)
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
            price=market.live.bid,
            spread=market.live.spread,
        )
        raw_snapshot = bundle / "market-snapshot-v1.json"
        payload = {
            "schema": "snd-detector-oracle-v1",
            "authority": {
                "commit": authority_sha,
                "files": authority_hashes,
                "source_snapshot_sha256": sha256(raw_snapshot),
            },
            "name": name,
            "input": {
                "bid": market.live.bid,
                "spread": market.live.spread,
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
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
