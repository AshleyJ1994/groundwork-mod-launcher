"""Manage loader packages and their Groundwork playtest sessions."""

import argparse
from dataclasses import replace
from pathlib import Path
from queue import Empty, Queue
import re
import sys
from threading import Thread
import tkinter as tk
from tkinter import filedialog, ttk

from vehicle_library import Library, LoaderConfig, WINDOW_SIZES
from vehicle_package import pack_vehicle
from vehicle_runtime import (
    DEFAULT_GAME, export_current_volvo, install_packages, installed_mods, launch,
    launch_shared, prepare_shared, stock_files,
)

ARCHIVES = (("Groundwork vehicle mod", "*.gwsvehicle"),)
BG = "#191d24"
PANEL = "#242b34"
INK = "#f0ede7"
MUTED = "#a8b3c2"
ACCENT = "#ffc65c"


class Loader:
    def __init__(self, root, game=None, library=None):
        self.root = root
        self.library = library if library is not None else Library()
        self.busy = False
        self.jobs = Queue()
        self.status = tk.StringVar(value="")
        self.summary = tk.StringVar()
        try:
            self.config = self.library.read()
        except (OSError, ValueError, TypeError, KeyError) as error:
            self.config = LoaderConfig()
            self.status.set(f"Settings could not be opened. {error}")
        if game is not None:
            self.config = replace(self.config, game=str(game))

        root.title("Groundwork Vehicle Mod Loader")
        root.geometry("920x580")
        root.minsize(780, 520)
        root.configure(background=BG)
        self.style()
        shell = ttk.Frame(root, padding=(28, 22))
        shell.pack(fill="both", expand=True)
        header = ttk.Frame(shell)
        header.pack(fill="x", pady=(0, 20))
        ttk.Label(header, text="Groundwork Vehicle Mods", style="Title.TLabel").pack(side="left")
        self.start = ttk.Button(header, text="Launch game", style="Accent.TButton", command=self.play)
        self.start.pack(side="right")

        self.tabs = ttk.Notebook(shell)
        self.tabs.pack(fill="both", expand=True)
        self.mods_tab = ttk.Frame(self.tabs, padding=(18, 16), style="Panel.TFrame")
        self.settings_tab = ttk.Frame(self.tabs, padding=(24, 23), style="Panel.TFrame")
        self.tools_tab = ttk.Frame(self.tabs, padding=(24, 20), style="Panel.TFrame")
        self.tabs.add(self.mods_tab, text="Mod library")
        self.tabs.add(self.settings_tab, text="Settings")
        self.tabs.add(self.tools_tab, text="Tools")
        self.build_library()
        self.build_settings()
        self.build_tools()

        footer = ttk.Frame(shell)
        footer.pack(fill="x", pady=(14, 0))
        ttk.Label(footer, textvariable=self.status, style="Muted.TLabel", wraplength=625).pack(side="left")
        ttk.Label(footer, textvariable=self.summary, style="Muted.TLabel").pack(side="right")
        self.refresh()
        self.root.after(80, self.poll)
        bundled = Path(__file__).parent / "Packages" / "Volvo L120H.gwsvehicle"
        if not self.library.settings.exists() and not self.status.get() and bundled.is_file():
            self.add_packages([bundled])

    def style(self):
        style = ttk.Style(self.root)
        style.theme_use("clam")
        style.configure(".", font=("Segoe UI", 10), background=BG, foreground=INK)
        style.configure("TFrame", background=BG)
        style.configure("Panel.TFrame", background=PANEL)
        style.configure("TLabel", background=BG, foreground=INK)
        style.configure("Panel.TLabel", background=PANEL, foreground=INK)
        style.configure("PanelHelp.TLabel", background=PANEL, foreground=MUTED, wraplength=620)
        style.configure("Title.TLabel", font=("Segoe UI Semibold", 24))
        style.configure("Muted.TLabel", foreground=MUTED)
        style.configure("TButton", background="#35404e", foreground=INK, borderwidth=0, padding=(14, 9))
        style.map("TButton", background=[("active", "#465365"), ("disabled", "#252b35")],
                  foreground=[("disabled", "#a8b3c2")])
        style.configure("Accent.TButton", background=ACCENT, foreground="#262115",
                        font=("Segoe UI Semibold", 10), padding=(19, 10))
        style.map("Accent.TButton", background=[("active", "#ffda88"), ("disabled", "#35404e")],
                  foreground=[("active", "#262115"), ("disabled", MUTED)])
        style.configure("TNotebook", background=BG, borderwidth=0)
        style.configure("TNotebook.Tab", background=BG, foreground=MUTED, padding=(16, 9))
        style.map("TNotebook.Tab", background=[("selected", PANEL)], foreground=[("selected", INK)])
        style.configure("Treeview", background="#20262f", fieldbackground="#20262f",
                        foreground=INK, borderwidth=0, rowheight=36)
        style.configure("Treeview.Heading", background="#303948", foreground=INK, borderwidth=0)
        style.map("Treeview", background=[("selected", "#455b73")], foreground=[("selected", "#ffffff")])
        style.configure("Panel.TCheckbutton", background=PANEL, foreground=INK)
        style.map("Panel.TCheckbutton", background=[("active", PANEL)])
        style.configure("TEntry", fieldbackground="#20262f", foreground=INK, insertcolor=INK)
        style.configure("TCombobox", fieldbackground="#20262f", foreground=INK)
        style.map("TCombobox", fieldbackground=[("readonly", "#20262f")], foreground=[("readonly", INK)])

    def build_library(self):
        top = ttk.Frame(self.mods_tab, style="Panel.TFrame")
        top.pack(fill="x", pady=(0, 14))
        self.import_button = ttk.Button(top, text="Import packages…", command=self.pick_packages)
        self.import_button.pack(side="left")
        self.toggle_button = ttk.Button(top, text="Enable / disable", command=self.toggle)
        self.toggle_button.pack(side="left", padx=8)
        shelf = ttk.Frame(self.mods_tab, style="Panel.TFrame")
        shelf.pack(fill="both", expand=True)
        self.tree = ttk.Treeview(shelf, columns=("vehicle", "id", "status"), show="headings")
        for column, title, width in (("vehicle", "Vehicle", 315), ("id", "Mod ID", 235), ("status", "Session", 117)):
            self.tree.heading(column, text=title, anchor="w")
            self.tree.column(column, width=width, stretch=column != "status")
        scroll = ttk.Scrollbar(shelf, command=self.tree.yview)
        self.tree.configure(yscrollcommand=scroll.set)
        self.tree.pack(side="left", fill="both", expand=True)
        scroll.pack(side="right", fill="y")
        self.tree.bind("<<TreeviewSelect>>", lambda event: self.buttons())
        self.tree.bind("<Double-1>", self.toggle_row)
        self.tree.bind("<space>", lambda event: self.toggle())
        ttk.Label(self.mods_tab, text="Enabled vehicles appear under Field Journal → Machine Dealer.",
                  style="PanelHelp.TLabel").pack(anchor="w", pady=(13, 0))

    def build_settings(self):
        tab = self.settings_tab
        tab.columnconfigure(1, weight=1)
        self.game = tk.StringVar(value=self.config.game)
        self.slot = tk.StringVar(value=str(self.config.slot))
        self.size = tk.StringVar(value=self.config.window_size)
        self.safe_mode = tk.BooleanVar(value=self.config.safe_mode)
        for row, title in enumerate(("Steam game folder", "Shared save slot", "Window size")):
            ttk.Label(tab, text=title, style="Panel.TLabel").grid(row=row, column=0, sticky="w", padx=(0, 18), pady=8)
        ttk.Entry(tab, textvariable=self.game).grid(row=0, column=1, sticky="ew")
        ttk.Button(tab, text="Browse…", command=self.choose_game).grid(row=0, column=2, padx=(10, 0))
        ttk.Combobox(tab, textvariable=self.slot, values=tuple(range(1, 11)), state="readonly", width=7).grid(
            row=1, column=1, sticky="w")
        ttk.Combobox(tab, textvariable=self.size, values=WINDOW_SIZES, state="readonly", width=14).grid(
            row=2, column=1, sticky="w")
        ttk.Checkbutton(tab, text="Start in safe mode", variable=self.safe_mode, style="Panel.TCheckbutton").grid(
            row=3, column=1, sticky="w", pady=10)
        ttk.Label(tab, text="Shared saves are stored in a separate Groundwork profile.",
                  style="PanelHelp.TLabel").grid(row=4, column=1, sticky="w", pady=(0, 12))
        self.apply_button = ttk.Button(tab, text="Save settings", command=self.save_settings)
        self.apply_button.grid(row=5, column=1, sticky="w")

    def build_tools(self):
        tab = self.tools_tab
        ttk.Label(tab, text="Package authoring", style="Panel.TLabel").pack(anchor="w", pady=(0, 8))
        self.pack_button = ttk.Button(tab, text="Pack a GLB…", command=self.pack_model)
        self.pack_button.pack(anchor="w", pady=(0, 7))
        self.export_button = ttk.Button(tab, text="Export current Volvo…", command=self.pack_volvo)
        self.export_button.pack(anchor="w", pady=(0, 20))
        ttk.Label(tab, text="Legacy replacement", style="Panel.TLabel").pack(anchor="w")
        self.legacy_install = ttk.Button(tab, text="Install legacy packages…", command=self.import_legacy)
        self.legacy_install.pack(anchor="w", pady=(7, 0))
        self.legacy_list = ttk.Combobox(tab, state="readonly", width=50)
        self.populate_legacy()
        self.legacy_list.pack(anchor="w", pady=8)
        self.legacy_button = ttk.Button(tab, text="Play regular slot 10", command=self.play_legacy)
        self.legacy_button.pack(anchor="w")
        ttk.Label(tab, text="Legacy replacements use the regular Groundwork save directory.",
                  style="PanelHelp.TLabel").pack(anchor="w", pady=(8, 0))

    def change(self, config):
        try:
            self.library.write(config)
        except (OSError, ValueError) as error:
            self.status.set(f"Could not save settings. {error}")
            return False
        self.config = config
        self.refresh()
        return True

    def refresh(self):
        previous = self.tree.selection()
        for item in self.tree.get_children():
            self.tree.delete(item)
        entries = sorted(self.config.packages.values(), key=lambda item: (item.name.casefold(), item.mod_id))
        for entry in entries:
            self.tree.insert("", "end", iid=entry.mod_id,
                             values=(entry.name, entry.mod_id, "Enabled" if entry.enabled else "Disabled"))
        if previous:
            self.tree.selection_set([item for item in previous if self.tree.exists(item)])
        count = sum(entry.enabled for entry in entries)
        self.summary.set(f"{count} enabled · slot {self.config.slot}")
        self.buttons()

    def buttons(self):
        controls = (self.import_button, self.apply_button, self.pack_button, self.export_button, self.legacy_install)
        for button in controls:
            button.state(["disabled" if self.busy else "!disabled"])
        self.start.state(["!disabled" if not self.busy and any(
            entry.enabled for entry in self.config.packages.values()) else "disabled"])
        self.toggle_button.state(["!disabled" if not self.busy and self.tree.selection() else "disabled"])
        self.legacy_button.state(["!disabled" if not self.busy and self.legacy else "disabled"])

    def work(self, message, operation, callback):
        if self.busy:
            return
        self.busy = True
        self.status.set(message)
        self.buttons()

        def run():
            try:
                self.jobs.put((callback, operation(), None))
            except Exception as error:
                self.jobs.put((None, None, error))

        Thread(target=run).start()

    def poll(self):
        try:
            callback, result, error = self.jobs.get_nowait()
        except Empty:
            pass
        else:
            self.busy = False
            if error is not None:
                self.status.set(str(error))
            else:
                callback(result)
            self.buttons()
        self.root.after(80, self.poll)

    def pick_packages(self):
        paths = filedialog.askopenfilenames(parent=self.root, title="Import vehicle mods", filetypes=ARCHIVES)
        if paths:
            self.add_packages([Path(path) for path in paths])

    def add_packages(self, paths):
        self.work("Validating packages…", lambda: self.library.import_archives(paths), self.finish_import)

    def finish_import(self, result):
        entries, failures = result
        updated = self.config.packages.copy()
        for entry in entries:
            old = updated.get(entry.mod_id)
            updated[entry.mod_id] = replace(entry, enabled=old.enabled) if old else entry
        if entries and not self.change(replace(self.config, packages=updated)):
            return
        self.status.set(f"Imported {len(entries)} package(s).")
        if failures:
            self.show_errors(failures)

    def show_errors(self, failures):
        dialog = tk.Toplevel(self.root, background=BG)
        dialog.title("Packages that could not be imported")
        dialog.transient(self.root)
        dialog.geometry("590x265")
        box = tk.Text(dialog, wrap="word", background=PANEL, foreground=INK)
        box.pack(fill="both", expand=True, padx=18, pady=14)
        box.insert("1.0", "\n\n".join(f"{name}\n{reason}" for name, reason in failures))
        box.configure(state="disabled")
        ttk.Button(dialog, text="Close", command=dialog.destroy).pack(pady=(0, 12))
        dialog.bind("<Escape>", lambda event: dialog.destroy())

    def toggle_row(self, event):
        item = self.tree.identify_row(event.y)
        if item:
            self.tree.selection_set(item)
            self.toggle()

    def toggle(self):
        selection = self.tree.selection()
        if self.busy or not selection:
            return
        entries = self.config.packages.copy()
        enabled = not all(entries[mod_id].enabled for mod_id in selection)
        for mod_id in selection:
            entries[mod_id] = replace(entries[mod_id], enabled=enabled)
        if self.change(replace(self.config, packages=entries)):
            self.status.set("Mod selection saved.")

    def choose_game(self):
        folder = filedialog.askdirectory(parent=self.root, initialdir=Path(self.game.get()).parent)
        if folder:
            self.game.set(folder)

    def save_settings(self):
        if self.busy:
            return
        try:
            game = stock_files(Path(self.game.get()))
            slot = int(self.slot.get())
            size = self.size.get()
            if not 1 <= slot <= 10 or size not in WINDOW_SIZES:
                raise ValueError("Choose a valid save slot and window size.")
        except (OSError, ValueError) as error:
            self.status.set(str(error))
            return
        if self.change(replace(self.config, game=str(game), slot=slot, window_size=size,
                               safe_mode=self.safe_mode.get())):
            self.status.set("Launch settings saved.")

    def play(self):
        config = self.config
        packages = [Path(entry.archive) for entry in config.packages.values() if entry.enabled]
        if packages:
            self.work("Preparing Groundwork…",
                      lambda: launch_shared(packages, Path(config.game), slot=config.slot,
                                            window_size=config.window_size, safe_mode=config.safe_mode),
                      lambda pid: self.status.set(f"Groundwork is running in shared slot {config.slot}."))

    def populate_legacy(self):
        self.legacy = installed_mods()
        self.legacy_list.configure(values=[
            f"{item.name} · {item.game_version} · {item.folder.name[:8]}" for item in self.legacy
        ])
        if self.legacy:
            self.legacy_list.current(0)

    def import_legacy(self):
        paths = filedialog.askopenfilenames(parent=self.root, title="Install legacy replacements",
                                            filetypes=ARCHIVES)
        if paths:
            self.work("Installing legacy packages…",
                      lambda: install_packages([Path(path) for path in paths], Path(self.config.game)),
                      self.finish_legacy_import)

    def finish_legacy_import(self, result):
        installed, failures = result
        self.populate_legacy()
        self.status.set(f"Installed {len(installed)} legacy package(s).")
        if failures:
            self.show_errors([(path.name, reason) for path, reason in failures])

    def play_legacy(self):
        index = self.legacy_list.current()
        if index >= 0:
            item = self.legacy[index]
            self.work("Launching the legacy replacement…", lambda: launch(item, Path(self.config.game)),
                      lambda pid: self.status.set(f"Started {item.name} in regular slot 10."))

    def pack_model(self):
        path = filedialog.askopenfilename(parent=self.root, filetypes=(("WL-19 layout GLB", "*.glb"),))
        if not path:
            return
        model = Path(path)
        mod_id = re.sub(r"[^a-z0-9]+", "-", model.stem.lower()).strip("-")[:48].rstrip("-")
        if not mod_id:
            self.status.set("Give the GLB a name using letters or digits.")
            return
        target = self.save_archive(mod_id + ".gwsvehicle")
        if target:
            audio = model.parent / "Audio"
            self.work("Packing the WL-19 model…", lambda: pack_vehicle(
                Path(target), model.stem, model, mod_id=mod_id, audio_dir=audio if audio.is_dir() else None),
                lambda result: self.status.set(f"Packed {Path(result).name}."))

    def pack_volvo(self):
        target = self.save_archive("Volvo L120H.gwsvehicle")
        if target:
            self.work("Exporting Volvo…", lambda: export_current_volvo(Path(target)),
                      lambda result: self.status.set(f"Exported {Path(target).name}."))

    def save_archive(self, filename):
        return filedialog.asksaveasfilename(parent=self.root, initialfile=filename, filetypes=ARCHIVES,
                                            defaultextension=".gwsvehicle", confirmoverwrite=False)



def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--export-volvo", type=Path)
    parser.add_argument("--install", type=Path, nargs="+", action="extend", metavar="PACKAGE")
    parser.add_argument("--prepare-shared", type=Path, nargs="+", metavar="PACKAGE")
    parser.add_argument("--play-together", type=Path, nargs="+", metavar="PACKAGE")
    parser.add_argument("--game", type=Path, default=DEFAULT_GAME)
    args = parser.parse_args()
    if args.export_volvo:
        export_current_volvo(args.export_volvo)
        print(args.export_volvo)
    if args.install:
        installed, failed = install_packages(args.install, args.game)
        for item in installed:
            print(item.folder)
        for package, error in failed:
            print(f"{package}: {error}", file=sys.stderr)
        if failed:
            raise SystemExit(1)
    if args.prepare_shared:
        print(prepare_shared(args.prepare_shared, args.game))
    if args.play_together:
        print(launch_shared(args.play_together, args.game))
    if not (args.export_volvo or args.install or args.prepare_shared or args.play_together):
        root = tk.Tk()
        Loader(root, args.game if args.game != DEFAULT_GAME else None)
        root.mainloop()


if __name__ == "__main__":
    main()
