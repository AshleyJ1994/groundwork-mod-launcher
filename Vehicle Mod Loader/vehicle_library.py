"""Persistent package selection for the shared vehicle launcher."""

from dataclasses import asdict, dataclass, field
import json
import os
from pathlib import Path
from tempfile import NamedTemporaryFile
from typing import NamedTuple

from vehicle_package import read_package
from vehicle_runtime import DEFAULT_GAME, digest

WINDOW_SIZES = ("1024x700", "1280x800", "1600x900", "1920x1080")
DIRECTORY = Path(os.environ.get("LOCALAPPDATA", str(Path.home()))) / "GroundworkVehicleModLoader"


@dataclass(frozen=True)
class LibraryEntry:
    mod_id: str
    name: str
    archive: str
    fingerprint: str
    enabled: bool = True


@dataclass
class LoaderConfig:
    game: str = str(DEFAULT_GAME)
    slot: int = 10
    window_size: str = WINDOW_SIZES[0]
    safe_mode: bool = True
    packages: dict[str, LibraryEntry] = field(default_factory=dict)


class ImportResult(NamedTuple):
    entries: list[LibraryEntry]
    failures: list[tuple[str, str]]


class Library:
    def __init__(self, directory=DIRECTORY):
        self.directory = directory
        self.settings = directory / "settings.json"

    def read(self):
        if not self.settings.is_file():
            return LoaderConfig()
        raw = json.loads(self.settings.read_text(encoding="utf-8"))
        packages = [LibraryEntry(**record) for record in raw.pop("packages")]
        config = LoaderConfig(**raw, packages={record.mod_id: record for record in packages})
        if not 1 <= config.slot <= 10 or config.window_size not in WINDOW_SIZES:
            raise ValueError("Saved session settings are invalid")
        return config

    def write(self, config):
        self.directory.mkdir(parents=True, exist_ok=True)
        payload = asdict(config)
        payload["packages"] = list(payload["packages"].values())
        with NamedTemporaryFile(mode="w", encoding="utf-8", dir=self.directory,
                                prefix="settings-", suffix=".tmp", delete=False) as temp:
            path = Path(temp.name)
            try:
                json.dump(payload, temp, indent=2)
                temp.write("\n")
            except BaseException:
                temp.close()
                path.unlink()
                raise
        try:
            os.replace(path, self.settings)
        finally:
            path.unlink(missing_ok=True)

    def import_archives(self, archives):
        entries, failures = [], []
        managed = self.directory / "Packages"
        managed.mkdir(parents=True, exist_ok=True)
        for path in archives:
            try:
                fingerprint = digest(path)
                package = read_package(path)
                destination = managed / f"{package.mod_id}-{fingerprint[:20]}.gwsvehicle"
                if not destination.is_file():
                    with NamedTemporaryFile(dir=managed, suffix=".gwsvehicle", delete=False) as temp:
                        staged = Path(temp.name)
                    try:
                        from shutil import copyfile
                        copyfile(path, staged)
                        if digest(staged) != fingerprint:
                            raise ValueError("Package changed during import")
                        os.replace(staged, destination)
                    finally:
                        staged.unlink(missing_ok=True)
                elif digest(destination) != fingerprint:
                    raise ValueError("The library copy of this package has changed")
                entries.append(LibraryEntry(package.mod_id, package.name, str(destination), fingerprint))
            except (OSError, ValueError) as error:
                failures.append((path.name, str(error)))
        return ImportResult(entries, failures)
