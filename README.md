# Groundwork Mod Launcher

A Windows C# launcher for Groundwork Simulator mods. It manages map sessions, shared vehicle sessions and on-demand tools. The executable uses a bundled build helper for vehicle preparation.

## Build locally

1. Install Python 3.14 and the packages in requirements-build.txt for the build. The shipped launcher and builder run as EXEs.
2. Run build.ps1 on Windows. The launcher is written to Vehicle Mod Loader/Groundwork Mod Launcher.exe.
3. Point Settings at your own game copies. The game archives and executables come from your local installation.

## Runtime support

- Vehicles use the tested 0.1.4.8 Steam build and the matching local Volvo Additive Live Displays.exe template. The helper expects this template in rea-backends/Per-machine-playtest. The expected hash lives in build_shared_vehicle_dealer.py. The template and its artwork are external inputs.
- Maps and world placements use the tested 0.1.4.7 copy. Put the original Menu Map Selector 0.3.2 build data for 0.1.4.7 in Vehicle Mod Loader/NativeLauncher/MapPatch. The expected filenames are menu-patch-data.json and menu-payload.bin. The launcher stages and verifies a separate executable, then configures an isolated map save profile.
- Select a Worksite Mods map variant in New Game to apply enabled placements. Place stock props and gameplay prototypes using the package examples. Maps and vehicles target different game builds.

## Author a mod

The [mod author guide](MOD-AUTHORING.md) lists the required files, exact vehicle node names and order, and supported asset IDs for every category.

## Example packages

Each examples/*.manifest.json can be packaged by copying it into an empty directory as manifest.json, zipping that single file at the archive root, and renaming the archive to .gwsmod. Import the package in the launcher, enable it, then choose Launch map game. Select MAIN MAP v2 · Worksite Mods in New Game.

The repository contains launcher and build source plus authored placement examples. Menu Map Selector is by SetAName. [Map selector downloads and attribution](https://groundworksimulatorwiki.com/mods/)
