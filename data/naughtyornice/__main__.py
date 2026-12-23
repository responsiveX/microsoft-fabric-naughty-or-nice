"""Command-line entry point: python -m naughtyornice [options]."""

from __future__ import annotations

import argparse
import sys
from pathlib import Path

from .config import DEFAULT_CONFIG_PATH, load_config
from .pipeline import compare_manifests, run


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="naughtyornice", description="Generates the Naughty or Nice demo data.")
    parser.add_argument("--config", type=Path, default=DEFAULT_CONFIG_PATH, help="Path to the YAML config file.")
    parser.add_argument("--set", dest="overrides", action="append", default=[], metavar="SECTION.KEY=VALUE",
                        help="Override a config value, for example --set children.totalChildren=100000. Repeatable.")
    parser.add_argument("--seed", type=int, help="Shortcut for --set generation.seed=VALUE.")
    parser.add_argument("--total-children", type=int, help="Shortcut for --set children.totalChildren=VALUE.")
    parser.add_argument("--output-directory", help="Shortcut for --set generation.outputDirectory=VALUE.")
    parser.add_argument("--skip-validation", action="store_true", help="Skip the end-of-run validation checks.")
    parser.add_argument("--compare-manifest", nargs=2, type=Path, metavar=("FIRST", "SECOND"),
                        help="Compare two manifest.json files (ignoring the run timestamp) and exit.")
    args = parser.parse_args(argv)

    if args.compare_manifest:
        return compare_manifests(*args.compare_manifest)

    overrides = list(args.overrides)
    if args.seed is not None:
        overrides.append(f"generation.seed={args.seed}")
    if args.total_children is not None:
        overrides.append(f"children.totalChildren={args.total_children}")
    if args.output_directory:
        overrides.append(f"generation.outputDirectory={args.output_directory}")
    config = load_config(args.config, overrides)
    return run(config, skip_validation=args.skip_validation)


if __name__ == "__main__":
    sys.exit(main())
