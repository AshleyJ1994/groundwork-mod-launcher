# Mod author guide

[Download and import a starter package for any category](README.md#download-starter-packages).

## File formats at a glance

| Category | Import format | Required contents |
| --- | --- | --- |
| Vehicles | `.gwsvehicle` ZIP | Root `manifest.json`, root `model.glb`, optional named `audio/*.wav` |
| Maps | `.groundwork-simulator-map` ZIP export | Root `manifest.json`, root `project.json`, terrain binaries and other entries from the export |
| Items | `.gwsmod` ZIP | Root `manifest.json` with `category` set to `Items` and item placements |
| Production Facilities | `.gwsmod` ZIP | Root `manifest.json` with `category` set to `Production Facilities` and facility placements |
| Prefabs | `.gwsmod` ZIP | Root `manifest.json` with `category` set to `Prefabs` and prop placements |
| Scripts / Tools | Standalone `.exe`, `.cmd`, `.bat` or `.ps1` | Import the runnable file directly. A `.gwsmod` archive is supported for storage. |

Use the final extension shown above and keep `manifest.json` directly inside the archive. Write manifests as UTF-8 JSON. Archive entry names use forward slashes and the exact spelling shown here.

## Vehicles

Import a `.gwsvehicle` ZIP with `manifest.json` and `model.glb` at its root. Use a unique, stable `mod_id` of 1–64 lower-case letters, digits, hyphens or underscores, starting with a letter or digit. The name shown in the dealer comes from `name`. The package writer generates the version 1 manifest and the size and SHA-256 records for every payload.

### Archive layout

```text
my-loader.gwsvehicle
├── manifest.json
├── model.glb
└── audio/                          optional
    ├── Engine_low_exterior.wav
    └── Hydraulic_lift.wav
```

An archive without audio contains two files. Its manifest has these exact fields:

```json
{
  "format": "groundwork-vehicle",
  "version": 1,
  "name": "My Loader",
  "mod_id": "my-loader",
  "runtime": "wl19",
  "model": {
    "path": "model.glb",
    "size": 0,
    "sha256": "<SHA-256 of model.glb>"
  },
  "audio": {}
}
```

The size and hash above are placeholders. The packer fills them with the byte count and a 64-character lower-case hex digest. Each optional clip adds an `audio` entry keyed by its exact WAV filename. Its record has the same `path`, `size` and `sha256` fields. Use RIFF/WAVE mono PCM16 at 48 kHz, up to 8 MiB per clip and 32 MiB total. Keep textures inside the GLB as embedded PNG, JPEG, KTX2 or WebP. The package accepts ZIP stored or deflated entries and a fixed set of filenames. Keep Blender and FBX source files alongside your authoring project.

### Model export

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

### Archive layout

```text
my-map.groundwork-simulator-map
├── manifest.json
├── project.json
├── terrain/
│   ├── base-height.f32
│   ├── base-surface.u8
│   ├── runtime-height.f32
│   ├── runtime-surface.u8
│   └── …                           keep all layers from the export
└── thumbnail.webp                  when supplied by the export
```

This is an export layout from `main-map-v2`. Terrain layers use binary `.f32` or `.u8` entries. The exporter defines the full entry list and writes the root `manifest.json`, including `entries`, `counts` and `contentHash`. The placement adapter reads `entities` and `spawns` from `project.json` and `originX`, `originZ`, `widthM` and `lengthM` from manifest `dimensions`.

Import an exported `.groundwork-simulator-map` archive. Its root `manifest.json` must have `format` set to `groundwork-simulator-map`, numeric `formatVersion` set to `1`, a display `name` and a unique `slug`. Keep the export's project data, terrain entries and content hash intact. To target the map with a placement package, the map also needs its normal `project.json` entity lists and manifest dimensions. Enable it and choose **Launch map game**, then select it in **New Game**.

## Items, Production Facilities and Prefabs

Each uses a `.gwsmod` ZIP with a root `manifest.json`. Use the exact category label below. Include `format: "groundwork-mod"`, numeric `version: 1`, a stable unique `mod_id`, `name`, `target_map` and `placements`. Set `target_map` to the map's exact slug. The stock target is `main-map-v2`. Enable other targets under **Maps**.

### Complete package example

```text
starter-trommel.gwsmod
└── manifest.json
```

```json
{
  "format": "groundwork-mod",
  "version": 1,
  "mod_id": "starter-trommel",
  "name": "Starter Trommel",
  "category": "Production Facilities",
  "target_map": "main-map-v2",
  "placements": [
    {
      "asset_id": "mobile-trommel",
      "position": [-208, 0, 54],
      "label": "Starter Trommel"
    }
  ]
}
```

For the other world categories, use their matching sample manifests below. To build an example from the repository root in Windows PowerShell or PowerShell 7, run:

```powershell
Add-Type -AssemblyName System.IO.Compression.FileSystem
$example = (Resolve-Path 'examples/Starter Trommel.manifest.json').Path
$output = Join-Path (Get-Location).Path 'starter-trommel.gwsmod'
$zip = [IO.Compression.ZipFile]::Open($output, [IO.Compression.ZipArchiveMode]::Create)
try {
    [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $zip, $example, 'manifest.json'
    ) | Out-Null
} finally {
    $zip.Dispose()
}
```

Use a fresh output filename for each build. Keep `mod_id` stable across updates. IDs and target slugs use 1–64 lower-case letters, digits, underscores or hyphens, starting with a letter or digit. Positions are world coordinates. The adapter validates X and Z against the map footprint.

Include 1–512 placements. Each needs a stock `asset_id` and a numeric `position` array `[X, Y, Z]` in map metres, within the target map bounds. `label` and `heading` in radians are optional.

- **Items** accepts `gold-table` for the stock wash table. [Starter Wash Table example](examples/Starter%20Wash%20Table.manifest.json)
- **Production Facilities** accepts `mobile-trommel` and `small-conveyor` for stock working equipment. [Starter Trommel example](examples/Starter%20Trommel.manifest.json)
- **Prefabs** accepts stock prop `assetId` values present in the target map, such as `village-house` on `main-map-v2`. One package can place several props. Each can optionally specify a positive `scale` up to 8. [Starter Site Cabin example](examples/Starter%20Site%20Cabin.manifest.json)

Enable the packages, choose **Launch map game**, then select the **Worksite Mods** variant under **New Game**. The adapter creates a new variant using stock meshes and behaviour. Custom models and production logic need a separate game runtime integration.

## Scripts / Tools

Select **Scripts / Tools** and import a standalone `.exe`, `.cmd`, `.bat` or `.ps1`. Use **Run tool** or **Run script** to start it manually. A `.gwsmod` with the `Scripts / Tools` category can be stored in the library. The archive has no automatic entry point. DLLs can be stored for reference. The launcher has no in-game script or DLL loading interface.

For a library-only tool archive, the same root manifest layout is used with these fields:

```json
{
  "format": "groundwork-mod",
  "version": 1,
  "mod_id": "my-tool",
  "name": "My Tool",
  "category": "Scripts / Tools"
}
```
