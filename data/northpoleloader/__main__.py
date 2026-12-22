"""Command-line entry point: python -m northpoleloader <loader> [options].

Each loader is a subcommand, so you can run one destination at a time, in any order, as often as you need.
"all" runs every loader in the recommended order. "status" shows what each loader has already loaded. "check"
signs in to every destination and reads it, without writing, so you can find a missing role, firewall rule, or
resource name before a long run. It doesn't need generator output.
"""

from __future__ import annotations

import argparse
import os
import sys
from pathlib import Path
from types import ModuleType

from . import coal, cosmos, lakehouse, sql
from .common import DEFAULT_OUTPUT_DIRECTORY, LoaderError, log
from .context import LoaderContext
from .targets import DEFAULT_PARAMETER_FILE, RESOURCE_GROUP_VARIABLE, az

# In the order "all" runs them.
LOADERS: list[ModuleType] = [cosmos, coal, sql, lakehouse]


def build_parser() -> argparse.ArgumentParser:
    common = argparse.ArgumentParser(add_help=False)
    common.add_argument("--output-directory", type=Path, default=DEFAULT_OUTPUT_DIRECTORY,
                        help="The generator's output folder, which contains manifest.json (default data/output).")
    common.add_argument("--resource-group", default=os.environ.get(RESOURCE_GROUP_VARIABLE) or None,
                        help=f"Resource group of the Azure resources (default: the {RESOURCE_GROUP_VARIABLE} "
                             "environment variable). Only cosmos --max-throughput needs it.")
    common.add_argument("--parameter-file", type=Path, default=DEFAULT_PARAMETER_FILE,
                        help="The infra parameter file that names the Azure resources "
                             "(default infra/main.bicepparam).")

    parser = argparse.ArgumentParser(
        prog="northpoleloader",
        description="Loads the generator's output into the North Pole DataWorks Azure sources. Run one loader at "
                    "a time, in any order. A rerun skips the part files that are already loaded.")
    subcommands = parser.add_subparsers(dest="command", required=True, metavar="<loader>")
    for loader in LOADERS:
        loader_parser = subcommands.add_parser(loader.NAME, parents=[common], help=loader.DESCRIPTION,
                                               description=loader.DESCRIPTION)
        loader.add_arguments(loader_parser)

    all_parser = subcommands.add_parser("all", parents=[common],
                                        help=f"Run every loader in order: {', '.join(l.NAME for l in LOADERS)}.")
    all_parser.add_argument("--dry-run", action="store_true", help="Pass --dry-run to every loader.")
    subcommands.add_parser("status", parents=[common], help="Show which parts each loader has loaded.")
    check_parser = subcommands.add_parser(
        "check", parents=[common],
        help="Sign in to every destination and read it, without writing. Doesn't need generator output.")
    check_parser.add_argument("--workspace", default=lakehouse.DEFAULT_WORKSPACE,
                              help=f"Fabric workspace name or ID (default '{lakehouse.DEFAULT_WORKSPACE}').")
    check_parser.add_argument("--lakehouse", default=lakehouse.DEFAULT_LAKEHOUSE,
                              help=f"Lakehouse name or ID (default {lakehouse.DEFAULT_LAKEHOUSE}).")
    return parser


def check(context: LoaderContext, args: argparse.Namespace) -> int:
    """Runs every loader's check, and reports each one, so one failure doesn't hide the others."""
    failures = 0
    try:
        account = az("account", "show", "--query", "{subscription:name, user:user.name}",
                     what="read the Azure CLI sign-in (run az login)")
        log(f"PASS  az: signed in as {account['user']}, subscription {account['subscription']}")
        outputs = context.outputs
        outputs.require("cosmosAccountEndpoint")
        group = f", resource group {outputs.resource_group}" if outputs.resource_group else ""
        log(f"PASS  names: from {outputs.source}{group}")
    except LoaderError as error:
        log(f"FAIL  {error}")
        return 1
    for loader in LOADERS:
        try:
            log(f"PASS  {loader.NAME}: {loader.check(context, args)}")
        except ImportError as error:
            failures += 1
            log(f"FAIL  {loader.NAME}: a package is missing ({error.name}). Run: "
                ".venv/Scripts/python -m pip install -r requirements-loader.txt")
        except Exception as error:  # Report every failure, including SDK errors, and go on to the next loader.
            failures += 1
            log(f"FAIL  {loader.NAME}: {error}")
    log("All checks passed. The checks read only, so write permissions are tested by the first load."
        if not failures else f"{failures} check(s) failed.")
    return 1 if failures else 0


def main(argv: list[str] | None = None) -> int:
    args = build_parser().parse_args(argv)
    context = LoaderContext(args.output_directory.resolve(), args.resource_group, args.parameter_file.resolve())
    try:
        if args.command == "check":
            return check(context, args)
        if args.command == "status":
            log(f"Manifest: {context.manifest.root / 'manifest.json'} (generated {context.manifest.generated_at_utc})")
            for loader in LOADERS:
                try:
                    loader.status(context)
                except LoaderError as error:  # One unreachable destination doesn't hide the others.
                    log(f"  {loader.NAME}: {error}")
            return 0
        if args.command == "all":
            for loader in LOADERS:
                loader_args = _defaults_for(loader, dry_run=args.dry_run)
                result = loader.run(context, loader_args)
                if result != 0:
                    return result
            return 0
        loader = next(l for l in LOADERS if l.NAME == args.command)
        return loader.run(context, args)
    except LoaderError as error:
        log(f"ERROR: {error}")
        return 1
    except KeyboardInterrupt:
        log("Stopped. Finished parts are recorded; run the same command again to continue.")
        return 130


def _defaults_for(loader: ModuleType, dry_run: bool) -> argparse.Namespace:
    """The loader's own defaults, as if it ran on its own, with --dry-run passed through."""
    parser = argparse.ArgumentParser(add_help=False)
    loader.add_arguments(parser)
    loader_args = parser.parse_args([])
    loader_args.dry_run = dry_run
    return loader_args


if __name__ == "__main__":
    sys.exit(main())
