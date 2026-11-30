# Installing and testing mods

## First launch

1. Build the launcher with [build.ps1](../build.ps1), or use the Windows launcher build. Keep the `NativeLauncher` folder beside the launcher executable so it can find the bundled vehicle builder and map selector data.
2. In **Settings**, select the Steam game folder that directly contains `game.exe`. Use the game's **Browse local files** action in Steam if you need the path. The launcher creates `Mods` inside that directory.
3. For maps and world placements, follow [Map game folder (0.1.4.7)](#map-game-folder-0147). Leave this field blank if you only use vehicles or tools. Vehicle sessions use the checked 0.1.4.8 Steam build and the local shared runtime template listed in [the README](../README.md#runtime-support).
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
3. Open launcher **Settings**, select **Browse** beside **Map game folder (0.1.4.7)**, pick the folder from step 1, and save. Import a map, then choose **Launch map game** and select it in **New Game**.

If you only have Steam 0.1.4.8, you need a separate compatible 0.1.4.7 copy for this map setup. The launcher does not download earlier game builds.

## Install, update and disable

- **Import mods** validates and copies the selected files. Passing packages appear in their manifest categories. A newly imported game package is enabled. An update with the same category and mod ID keeps the saved enable setting.
- **Open Mods** opens the configured folder. Drop a package there and press **Refresh** to discover it. A newly discovered game package starts disabled. A tool appears as **On demand** and runs only when you select it and choose **Run script** or **Run tool**.
- **Disable** keeps the package installed and excludes it from future sessions. Removal from the library means moving the file out of `Mods` and pressing **Refresh**.
- The header reports valid installed entries, enabled and disabled game packages, and on-demand or stored files. **Folder issues** lists files with invalid contents or duplicate IDs. To update a duplicate, import the preferred file. The accepted version can be checked with **Show package**.
- On upgrade, registered legacy mods are copied into the configured `Mods` folder. The enabled setting is carried across. The old packages stay in place. Changing the configured game folder copies the registered library to the new installation.

## Choose the right game session

- **Vehicles** → **Launch game** opens the shared vehicle session and its configured slot. Open the Field Journal, choose **Machine Dealer**, and look for the name from the mod manifest. For the starter, buy **Starter Loader**, then use **Tab** to cycle to the delivered vehicle.
- **Maps** → **Launch map game** opens the map-enabled copy. Choose **Create New Game**, select **Starter Worksite**, and use an empty slot in the map profile.
- **Items**, **Production Facilities** and **Prefabs** → enable the desired placement packages and use **Launch map game**. Select **MAIN MAP v2 · Worksite Mods** to test the three placement starters. Each placement package declares its target map. The Starter Worksite is a separate custom map.
- **Launch stock game** is available in the vehicle view when the enabled vehicle count is zero. Stock Steam launch is also available independently from Steam.

For stock WL-19 plus Volvo, enable the Volvo package alone in **Vehicles** and open the shared vehicle session. The stock WL-19 remains in the game and in the dealer. The Volvo L120H has its own offer. The Starter Loader package is optional for vehicle authors.

Map sessions and shared vehicle sessions use distinct save profiles. To resume a shared vehicle save, keep the same enabled packages. Test a change to the vehicle selection in another slot before using it in an established world.

## Troubleshooting

| What you see | What to check |
| --- | --- |
| No package appears after copying | Use **Open Mods** to check the configured location. Place the archive at the folder root and press **Refresh**. |
| The package imports but starts disabled | Files picked up by Refresh require **Enable**. Imported updates keep the previous state. |
| A file appears in Folder issues | Open the issue details. A duplicate can be resolved by keeping one copy with the declared ID. Correct a malformed archive with the authoring guide. |
| There is no dealer entry | Confirm that the package is enabled in **Vehicles**, then use **Launch game** on the matching Steam build. The mod appears under its manifest name. |
| The launcher asks for a map game folder | Follow [Map game folder (0.1.4.7)](#map-game-folder-0147). Select the folder that directly contains the 0.1.4.7 game executable and assets. |
| The game rejects a selected map | Check the map export's terrain entries, byte counts and checksum. Test the export by creating a world in an empty slot. |
| A placement variant fails to build | Check `target_map`, enable the target if it is custom, and confirm that every asset ID and X/Z position is valid for that map. |
| Windows cannot create or write Mods | Check that the configured game directory is writable by your Windows account. The game can also be installed through Steam in a writable library. |
| Launch says the shared template is missing | Follow the exact compatibility paths in the README. A matching game build and the verified local runtime template are separate prerequisites. |

The [mod authoring guide](../MOD-AUTHORING.md) documents package fields, exact model names and pre-release checks.
