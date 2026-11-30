"""Entry point for the bundled shared-vehicle build helper."""

import argparse
import json
from pathlib import Path
import sys

import vehicle_runtime
from vehicle_tipper import read_addon


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--project", type=Path, required=True)
    parser.add_argument("--game", type=Path)
    parser.add_argument("--library", type=Path)
    parser.add_argument("--validate", type=Path)
    parser.add_argument("--profile")
    parser.add_argument("packages", type=Path, nargs="*")
    args = parser.parse_args()
    if args.validate:
        if args.validate.suffix.casefold() == ".gwsmod":
            metadata = read_addon(args.validate).metadata
        else:
            package = vehicle_runtime.read_package(args.validate)
            metadata = {"name": package.name, "mod_id": package.mod_id}
        print(json.dumps(metadata, ensure_ascii=True))
        return
    if not args.game or not args.library or not args.packages:
        parser.error("A game folder, runtime library and vehicle package are required.")
    vehicle_runtime.PROJECT = args.project
    vehicle_runtime.SHARED_SEED = (
        args.project / "rea-backends" / "Per-machine-playtest" / "Volvo Additive Live Displays.exe"
    )
    fingerprint = vehicle_runtime.digest(Path(sys.executable)) if getattr(sys, "frozen", False) else None
    print(vehicle_runtime.prepare_shared(args.packages, args.game, args.library,
                                         builder_fingerprint=fingerprint, profile_name=args.profile))


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError) as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
