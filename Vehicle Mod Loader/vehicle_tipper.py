"""Read the two verified packages for the released 0.1.4.8 tipper."""

from dataclasses import dataclass
from hashlib import sha256
import json
from pathlib import Path
from zipfile import BadZipFile, ZIP_DEFLATED, ZipFile

TIPPER = "uk-aggregate-tipper"
PTO = "groundwork-pto"
ROLE_TIPPER = "aggregate-tipper"
ROLE_PTO = "aggregate-tipper-pto"
TIPPER_EXE_SHA = "ea1458a1a26ba8dec6fe7e349ba8feb8e7b901c305b643d9467ada5ab1c86680"

RELEASE = {
    TIPPER: {
        "patch.json": (4297, "2eeb2350945a8227580b5fd76c20e5ee188c868d991f19de345d02ec764a2501"),
        "patch-data.bin": (5113299, "0e58ea40a097b0d722b8ef76fa474c87387371478cf552e7cdd88394d83ae571"),
        "tipper-preview.pak": (1580004, "3734fd84a286a13e02eae9b734926b6987dc0839b01ed85cf701a97ad175621a"),
    },
    PTO: {
        "GroundworkTipperPTO.dll": (184320, "bdfd3c9f37c22160b883b074ade9c8c233581a83a9c23c1833995513714f1333"),
        "Tipper PTO.ini": (576, "0a87180ed158fb9852386dea215bcee5099074c69c7ce87e2bd9c84b7681da4f"),
    },
}
CONFIGURABLE_PTO = {
    "GroundworkTipperPTO.dll": (181760, "7e20baa5224cb1f79eed40df212e50ff328e4f5ec86f92f9f1e5b3570567e219"),
    "Tipper PTO.ini": (621, "0a8e9f214bbe917b4d50c82001390e2cabd8f1c01e5abdaa60181bca52de0554"),
}


def manifest(mod_id):
    trailer = mod_id == TIPPER
    return {
        "format": "groundwork-mod", "version": 1, "mod_id": mod_id,
        "name": "UK Aggregate Tipper" if trailer else "Groundwork PTO",
        "category": "Vehicles" if trailer else "Scripts / Tools",
        "runtime_role": ROLE_TIPPER if trailer else ROLE_PTO,
        "requires": [PTO] if trailer else [],
    }


@dataclass(frozen=True)
class Addon:
    metadata: dict
    payloads: dict


def read_member(archive, name, limit, expected=None):
    info = archive.getinfo(name)
    if info.is_dir() or not 0 < info.file_size <= limit or (expected and info.file_size != expected[0]):
        raise ValueError(f"Invalid size for {name}")
    data = archive.read(info)
    if expected and sha256(data).hexdigest() != expected[1]:
        raise ValueError(f"{name} does not match the released tipper build")
    return data


def read_addon(path):
    if path.stat().st_size > 8 * 1024 * 1024:
        raise ValueError("The tipper add-on exceeds the archive size limit")
    try:
        with ZipFile(path) as archive:
            metadata = json.loads(read_member(archive, "manifest.json", 4096))
            if not isinstance(metadata, dict):
                raise ValueError("Invalid add-on manifest")
            mod_id = metadata.get("mod_id")
            if not isinstance(mod_id, str) or mod_id not in RELEASE or metadata != manifest(mod_id):
                raise ValueError("Unknown or incompatible shared vehicle add-on")
            expected = RELEASE[mod_id]
            if sorted(archive.namelist()) != sorted(["manifest.json", *expected]):
                raise ValueError("The add-on files do not match its manifest")
            if mod_id == PTO and archive.getinfo("GroundworkTipperPTO.dll").file_size == CONFIGURABLE_PTO["GroundworkTipperPTO.dll"][0]:
                expected = CONFIGURABLE_PTO
            payloads = {name: read_member(archive, name, details[0], details) for name, details in expected.items()}
            return Addon(metadata, payloads)
    except (BadZipFile, KeyError, NotImplementedError, RuntimeError) as error:
        raise ValueError("Invalid tipper add-on archive") from error


def build_seed(stock, trailer, output, *, profile=None):
    """Reproduce the tested tipper executable from the user’s local Steam copy."""
    data = trailer.payloads["patch-data.bin"]
    patch = json.loads(trailer.payloads["patch.json"])
    stock_bytes = stock.read_bytes()
    image = bytearray(stock_bytes)
    for offset, start, size in patch["replace"]:
        image[offset:offset + size] = data[start:start + size]
    for kind, start, size in patch["append"]:
        block = stock_bytes if kind == "game" else data
        image.extend(block[start:start + size])
    if sha256(image).hexdigest() != TIPPER_EXE_SHA:
        raise ValueError("The tipper seed does not match the known 0.1.4.8 build")
    if profile is not None:
        original = b"groundwork-tipper-v1"
        if len(profile) != len(original) or image.count(original) != 1:
            raise ValueError("Unexpected tipper save profile")
        offset = image.index(original)
        image[offset:offset + len(original)] = profile
    output.write_bytes(image)


def split_release(source, output):
    """Package the released trailer and native PTO as independent downloads."""
    output.mkdir(parents=True, exist_ok=True)
    with ZipFile(source) as original:
        for mod_id, expected in RELEASE.items():
            destination = output / (mod_id + ".gwsmod")
            assets = {name: read_member(original, name, details[0], details) for name, details in expected.items()}
            with ZipFile(destination, "x", ZIP_DEFLATED) as archive:
                archive.writestr("manifest.json", json.dumps(manifest(mod_id), indent=2) + "\n")
                for name, data in assets.items():
                    archive.writestr(name, data)
            read_addon(destination)


if __name__ == "__main__":
    import argparse

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("released_zip", type=Path)
    parser.add_argument("output_folder", type=Path)
    arguments = parser.parse_args()
    split_release(arguments.released_zip, arguments.output_folder)
