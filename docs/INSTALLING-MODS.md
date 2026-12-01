# Installing and testing mods

## First launch

1. Build the launcher with [build.ps1](../build.ps1), or use the Windows launcher build. Keep the `NativeLauncher` folder beside the launcher executable so it can find the bundled vehicle builder and map selector data.
2. In **Settings**, select the Steam game folder that directly contains `game.exe`. Use the game's **Browse local files** action in Steam if you need the path. The launcher creates `Mods` inside that directory.
3. Maps, placements and vehicle sessions use the checked 0.1.4.8 Steam build. Loader-only sessions also require the local shared runtime template listed in [the README](../README.md#runtime-support). Configure the [optional 0.1.4.7 copy](#map-game-folder-0147) to reopen saves made with the legacy map menu.
4. Download a starter from the [package list](../README.md#download-starter-packages) and keep its extension. Choose **Import mods**. For a standalone script or tool, open **Scripts / Tools** before importing.

Example layout on Windows:

```text
Groundwork Simulator/
├── game.exe
├── assets/
└── Mods/
    ├── starter-loader.gwsvehicle
    ├── starter-worksite.groundwork-simulator-map
    ├── starter-wash-table.gwsmod
    ├── starter-trommel.gwsmod
    ├── starter-site-cabin.gwsmod
    └── starter-tool.cmd
```

Keep packages as files at the top level of `Mods`. The launcher scans that directory. Put source projects, unpacked archives and work in progress in your authoring folder.

## Map game folder (0.1.4.7)

1. Locate your own Windows Groundwork Simulator 0.1.4.7 backup. Keep it in a separate folder outside your regular Steam game directory. You can name it anything. For example, `C:\Games\Groundwork 0.1.4.7` should directly contain `game.exe` and `assets\assets.pak`.
2. Download and extract [Menu Map Selector v0.3.2](https://github.com/Set5dot0/groundwork-simulator-mods/releases/tag/menu-map-selector-v0.3.2) by SetAName. Copy `menu-patch-data.json` and `menu-payload.bin` from its `builds/0.1.4.7` folder into `NativeLauncher/MapPatch` beside the launcher. The launcher applies these files to a private game session.
3. Open launcher **Settings**, select **Browse** beside **Map game folder (0.1.4.7)**, pick the folder from step 1, and save. Import a map, then choose **Launch map game**, open the legacy map menu and select the map in **New Game**.

Leave the legacy folder blank if you only use Steam 0.1.4.8. The launcher does not download earlier game builds.

## Install, update and disable

- **Import mods** validates and copies the selected files. Passing packages appear in their manifest categories. A newly imported game package is enabled. An update with the same category and mod ID keeps the saved enable setting.
- **Open Mods** opens the configured folder. Drop a package there and press **Refresh** to discover it. A newly discovered game package starts disabled. A tool appears as **On demand** and runs only when you select it and choose **Run script** or **Run tool**.
- **Disable** keeps the package installed and excludes it from future sessions. Removal from the library means moving the file out of `Mods` and pressing **Refresh**.
- The header reports valid installed entries, enabled and disabled game packages, and on-demand or stored files. **Folder issues** lists files with invalid contents or duplicate IDs. To update a duplicate, import the preferred file. The accepted version can be checked with **Show package**.
- On upgrade, registered legacy mods are copied into the configured `Mods` folder. The enabled setting is carried across. The old packages stay in place. Changing the configured game folder copies the registered library to the new installation.

## Choose the right game session

- **Vehicles** → **Launch game** opens the shared vehicle session and its configured slot. Open the Field Journal, choose **Machine Dealer**, and look for the name from the mod manifest. For the starter, buy **Starter Loader**, then use **Tab** to cycle to the delivered vehicle.
- **Maps** → **Launch map game** shows the enabled maps. Select **Starter Worksite** and launch. The launcher reuses the same local save for each map and placement combination.
- **Items**, **Production Facilities** and **Prefabs** → enable the desired placement packages and use **Launch map game**. Select **MAIN MAP v2** with the three enabled packages to test the placement starters. Each placement package declares its target map. The Starter Worksite is a separate custom map.
- **Launch stock game** is available in the vehicle view when the enabled vehicle count is zero. Stock Steam launch is also available independently from Steam.

For stock WL-19 plus Volvo, enable the Volvo package alone in **Vehicles** and open the shared vehicle session. The stock WL-19 remains in the game and in the dealer. The Volvo L120H has its own offer. The Starter Loader package is optional for vehicle authors.

Map sessions and shared vehicle sessions use distinct save profiles. Choose **Open legacy 0.1.4.7 map menu** to use the existing legacy map slots. Changing the contents of a map or its enabled placement set creates a separate 0.1.4.8 world. To resume a shared vehicle save, keep the same enabled packages. Test a change to the vehicle selection in another slot before using it in an established world.

## Use the tipper and its PTO together

Install the two packages from the [downloads](../README.md#download-mods). The **UK Aggregate Tipper** appears under **Vehicles**. **Groundwork PTO** appears under **Scripts / Tools** as a runtime dependency. Enable the trailer. The launcher enables its installed PTO and prevents disabling it while the trailer is enabled.

You can enable the Volvo and the tipper together. The stock WL-19 and Platform Trailer remain available. The tipper uses stock platform towing physics and animates the body and tailgate. Its dealer payload rating is catalogue information. This build has no loose-material fill, live payload weight or physics-based discharge. The shared tipper runtime uses the stock WL-19 instrumentation for loader mods. Use the regular Volvo-only runtime for the Volvo's separate live-display integration.

For the tipper, hitch a compatible tractor and park. **Numpad 0** engages PTO, **8** raises, **5** holds, **2** lowers and **9** toggles the PTO panel. In a custom map, tick **Include enabled vehicle mods** when launching. The map, placement packages and vehicle selection form its own local save profile.

The legacy standalone tipper ZIP remains available for old standalone saves. For a new installation, use the two packages and the current launcher.

### Configure the PTO panel

Build the launcher from the current source and import [Groundwork PTO with panel configuration](../downloads/groundwork-pto-configurable.gwsmod?raw=1) in place of the original PTO package. The launcher uses the newly imported package for the same mod ID.

Launch your tipper session once. Close the game and edit `Tipper PTO.ini` beside `Groundwork Shared Vehicle Mods.exe` in that session's folder under `Shared Runtimes`, beside the launcher. Each prepared session stores its own settings.

```ini
[Panel]
Visible=1
Layout=Compact
Corner=BottomRight
ScalePercent=85
OffsetX=24
OffsetY=36
```

`Layout` accepts `Full` or `Compact`. Full adds the air, hydraulic pressure and oil temperature gauges. `Corner` accepts `TopLeft`, `TopRight`, `BottomLeft` or `BottomRight`. `ScalePercent` accepts 65–160. Offsets measure the gap inwards from the selected edges at 100% Windows scaling. The panel fits within the game window. Set `Visible=0` to start with the panel hidden.

Edit `[Keys]` to change the bindings. PTO defaults to `NUMPAD0`. Use `NONE` to disable a binding. Edit `[Engine]` to adjust the raise, hold and lower RPM targets from 600 to 1,800. Relaunch the game to apply changes.

## Troubleshooting

| What you see | What to check |
| --- | --- |
| No package appears after copying | Use **Open Mods** to check the configured location. Place the archive at the folder root and press **Refresh**. |
| The package imports but starts disabled | Files picked up by Refresh require **Enable**. Imported updates keep the previous state. |
| A file appears in Folder issues | Open the issue details. A duplicate can be resolved by keeping one copy with the declared ID. Correct a malformed archive with the authoring guide. |
| There is no dealer entry | Confirm that the package is enabled in **Vehicles**, then use **Launch game** on the matching Steam build. The mod appears under its manifest name. |
| The game rejects a selected map | Check the Steam build, the map export's terrain entries, byte counts and checksum. Launch a fresh map or placement combination from the launcher. |
| A placement variant fails to build | Check `target_map`, enable the target if it is custom, and confirm that every asset ID and X/Z position is valid for that map. |
| Windows cannot create or write Mods | Check that the configured game directory is writable by your Windows account. The game can also be installed through Steam in a writable library. |
| Launch says the shared template is missing | Follow the exact compatibility paths in the README. A matching game build and the verified local runtime template are separate prerequisites. |

The [mod authoring guide](../MOD-AUTHORING.md) documents package fields, exact model names and pre-release checks.
