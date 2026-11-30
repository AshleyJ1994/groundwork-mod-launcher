# Mod author guide

## Vehicles

Import a `.gwsvehicle` ZIP with `manifest.json` and `model.glb` at its root. Use a unique, stable `mod_id` of 1–64 lower-case letters, digits, hyphens or underscores, starting with a letter or digit. The name shown in the dealer comes from `name`. The package writer generates the version 1 manifest and the size and SHA-256 records for every payload.

The shared 0.1.4.8 runtime uses WL-19 geometry and joint bindings. Export a binary glTF 2.0 file with exactly these 14 nodes, in this exact order in both the glTF node array and default scene:

```text
wheel_4, door, wheel_2, front, a2, p2, p1, a1, h2, h3, wheel_1, body, ground, wheel_3
```

Each node must be a root with its own triangle mesh and no children. Keep the four wheel centres and the origins for the door, articulation, boom, bucket and rams aligned with the corresponding WL-19 joints. The packer validates structure and naming. Check joint positions, articulation and the full lift, curl and dump range in the game. Embed the single binary buffer and all textures. The GLB limit is 128 MiB.

The source packer is [`pack_vehicle`](Vehicle%20Mod%20Loader/vehicle_package.py) in `Vehicle Mod Loader/vehicle_package.py`. From the repo root, start Python with the module directory on the import path:

```powershell
$env:PYTHONPATH = (Resolve-Path './Vehicle Mod Loader').Path
python -c "from vehicle_package import pack_vehicle; pack_vehicle('my-loader.gwsvehicle', 'My Loader', 'my-loader.glb', mod_id='my-loader')"
```

Use the `wl19` runtime profile for a new loader. The schema also recognises `volvo-full-dash`. Optional WAV files go under `audio/` in the archive. Pass the source directory as `audio_dir` to the packer. Recognised names include `Engine_low_exterior.wav`, `Engine_load_exterior.wav`, `Engine_accel_exterior.wav`, `Bucket_entry.wav`, `Hydraulic_pressure.wav` and `Hydraulic_lift.wav`. See `AUDIO_TARGETS` for the full list. The current shared dealer build uses the packaged GLB and name. It has no general per-mod audio, dashboard or thumbnail binding. The Volvo dealer art is a separate local input specific to that build.

Import the archive, enable it and choose **Launch game**. The shared builder accepts up to ten distinct mod IDs in one session and gives them separate dealer offers. Keep the same enabled set when reopening a shared save. If you change the set, test in a separate save first.

## Maps

Import an exported `.groundwork-simulator-map` archive. Its root `manifest.json` must have `format` set to `groundwork-simulator-map`, numeric `formatVersion` set to `1`, a display `name` and a unique `slug`. Keep the export's project data, terrain entries and content hash intact. To target the map with a placement package, the map also needs its normal `project.json` entity lists and manifest dimensions. Enable it and choose **Launch map game**, then select it in **New Game**.

## Items, Production Facilities and Prefabs

Each uses a `.gwsmod` ZIP with a root `manifest.json`. Use the exact category label below. Include `format: "groundwork-mod"`, numeric `version: 1`, a stable unique `mod_id`, `name`, `target_map` and `placements`. Set `target_map` to the map's exact slug. The stock target is `main-map-v2`. Enable other targets under **Maps**.

Include 1–512 placements. Each needs a stock `asset_id` and a numeric `position` array `[X, Y, Z]` in map metres, within the target map bounds. `label` and `heading` in radians are optional.

- **Items** accepts `gold-table` for the stock wash table. [Starter Wash Table example](examples/Starter%20Wash%20Table.manifest.json)
- **Production Facilities** accepts `mobile-trommel` and `small-conveyor` for stock working equipment. [Starter Trommel example](examples/Starter%20Trommel.manifest.json)
- **Prefabs** accepts stock prop `assetId` values present in the target map, such as `village-house` on `main-map-v2`. One package can place several props. Each can optionally specify a positive `scale` up to 8. [Starter Site Cabin example](examples/Starter%20Site%20Cabin.manifest.json)

Enable the packages, choose **Launch map game**, then select the **Worksite Mods** variant under **New Game**. The adapter creates a new variant using stock meshes and behaviour. Custom models and production logic need a separate game runtime integration.

## Scripts / Tools

Select **Scripts / Tools** and import a standalone `.exe`, `.cmd`, `.bat` or `.ps1`. Use **Run tool** or **Run script** to start it manually. A `.gwsmod` with the `Scripts / Tools` category can be stored in the library. The archive has no automatic entry point. DLLs can be stored for reference. The launcher has no in-game script or DLL loading interface.
