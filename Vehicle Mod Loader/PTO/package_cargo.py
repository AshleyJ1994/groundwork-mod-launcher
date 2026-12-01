"""Package the cargo preview from an approved legacy tipper, local game and compiled PTO sources."""
import argparse
from hashlib import sha256
import json
from pathlib import Path
from struct import pack, unpack_from
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile

from add_tipper_soil import soil_model
from cargo_patch import apply_bed, apply_walk
from vehicle_tipper import PTO, TIPPER, build_seed, manifest, read_addon


def cargo_recipe(original, modified, recipe, patch_data):
    if len(modified) < len(original):
        raise ValueError("The cargo seed cannot shrink")
    for page in range(0, len(original), 4096):
        old = original[page:page + 4096]
        new = modified[page:page + len(old)]
        if old == new:
            continue
        start = None
        for index in range(len(old) + 1):
            if index < len(old) and old[index] != new[index]:
                if start is None:
                    start = index
            elif start is not None:
                recipe["replace"].append([page + start, len(patch_data), index - start])
                patch_data.extend(new[start:index])
                start = None
    recipe["append"].append(["patch", len(patch_data), len(modified) - len(original)])
    patch_data.extend(modified[len(original):])


def write_package(directory, mod_id, files):
    with ZipFile(directory / f"{mod_id}.gwsmod", "x", ZIP_DEFLATED) as archive:
        archive.writestr("manifest.json", json.dumps(manifest(mod_id), indent=2) + "\n")
        for name, data in files.items():
            archive.writestr(name, data)
            print(name, len(data), sha256(data).hexdigest())


def package(stock, legacy, walk, bed, dll, ini, output):
    trailer = read_addon(legacy)
    if trailer.metadata["mod_id"] != TIPPER:
        raise ValueError("A legacy trailer archive is required")
    with TemporaryDirectory() as scratch:
        seed = Path(scratch) / "seed.exe"
        build_seed(stock, trailer, seed)
        original = seed.read_bytes()
    image = bytearray(original)
    plugin = dll.read_bytes()
    apply_walk(image, walk.read_bytes())
    apply_bed(image, bed.read_bytes(), plugin)
    print("seed", sha256(image).hexdigest())
    recipe = json.loads(trailer.payloads["patch.json"])
    patch_data = bytearray(trailer.payloads["patch-data.bin"])
    cargo_recipe(original, image, recipe, patch_data)
    model = trailer.payloads["tipper-preview.pak"]
    tag, start, size = unpack_from("<8sII", model)
    if tag != b"VOLVO001" or start < 16 or start + size != len(model):
        raise ValueError("Invalid tipper model sidecar")
    glb, _ = soil_model(model[start:])
    output.mkdir(parents=True, exist_ok=True)
    write_package(output, TIPPER, {
        "patch.json": json.dumps(recipe, separators=(",", ":")).encode(),
        "patch-data.bin": patch_data,
        "tipper-preview.pak": pack("<8sII", tag, start, len(glb)) + model[16:start] + glb,
    })
    write_package(output, PTO, {"GroundworkTipperPTO.dll": plugin, "Tipper PTO.ini": ini.read_bytes()})


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("stock", "legacy", "walk", "bed", "dll", "ini", "output"):
        parser.add_argument(name, type=Path)
    package(**vars(parser.parse_args()))
