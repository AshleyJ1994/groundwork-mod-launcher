"""Build the original Groundwork import samples. Requires Pillow for the map thumbnail."""

import hashlib
import io
import json
import math
from pathlib import Path
import struct
import sys
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

from PIL import Image, ImageDraw

EXAMPLES = Path(__file__).resolve().parent
STARTERS = EXAMPLES / "starters"
sys.path.insert(0, str(EXAMPLES.parent / "Vehicle Mod Loader"))
from vehicle_package import WL19_PARTS, pack_vehicle


def encode(data):
    return json.dumps(data, separators=(",", ":"), allow_nan=False).encode("utf-8")


def write_archive(path, payloads):
    with ZipFile(path, "w") as archive:
        for name, data in payloads.items():
            archive.writestr(ZipInfo(name), data, compress_type=ZIP_DEFLATED, compresslevel=9)


def box(x, y, z, width, height, length):
    vertices = [(x + dx * width / 2, y + dy * height / 2, z + dz * length / 2)
                for dx, dy, dz in ((-1,-1,-1), (1,-1,-1), (1,1,-1), (-1,1,-1),
                                   (-1,-1,1), (1,-1,1), (1,1,1), (-1,1,1))]
    faces = ((0,3,2,1), (4,5,6,7), (0,4,7,3), (1,2,6,5), (0,1,5,4), (3,7,6,2))
    return [vertices[i] for a,b,c,d in faces for i in (a,b,c,a,c,d)]


def wheel(x, z):
    left, right = x - .29, x + .29
    rim = [(0.78 + .77 * math.cos(i * math.tau / 16), z + .77 * math.sin(i * math.tau / 16))
           for i in range(16)]
    points = []
    for (y0, z0), (y1, z1) in zip(rim, rim[1:] + rim[:1]):
        a, b, c, d = (left,y0,z0), (left,y1,z1), (right,y1,z1), (right,y0,z0)
        points.extend((a,b,c,a,c,d,(left,.78,z),b,a,(right,.78,z),d,c))
    return points


def loader_glb():
    parts = {
        "body": box(0,.83,-1.02,1.70,.65,2.75) + box(0,1.43,-1.40,1.58,.58,1.70)
                + box(0,2.19,-.32,1.44,.94,1.10) + box(0,2.72,-.32,1.66,.15,1.20),
        "door": box(.735,2.15,-.33,.06,.92,.76),
        "front": box(0,.92,1.12,1.37,.66,1.63) + box(0,1.46,1.10,1.19,1,.48),
        "a1": box(-.49,1.07,2.14,.16,.26,1.64) + box(.49,1.07,2.14,.16,.26,1.64),
        "a2": box(0,.26,3.28,2.62,.12,1.08) + box(0,.65,2.82,2.62,.74,.13)
              + box(-1.26,.51,3.27,.12,.60,1.08) + box(1.26,.51,3.27,.12,.60,1.08),
        "p1": box(0,1.23,1.79,1.04,.11,.14),
        "p2": box(0,2.02,1.97,.15,.15,1.58),
        "h2": box(0,.92,2.48,.16,.14,.67),
        "h3": box(0,1.43,2.55,.24,1.11,.22),
        "ground": [(-.1,0,-.1),(-.1,0,.1),(.1,0,.1),(-.1,0,-.1),(.1,0,.1),(.1,0,-.1)],
        "wheel_1": wheel(1.04,1.64),
        "wheel_2": wheel(-1.04,1.64),
        "wheel_3": wheel(1.04,-1.63),
        "wheel_4": wheel(-1.04,-1.63),
    }
    colours = [(0.89,.43,.08,1), (.10,.28,.37,1), (.12,.14,.15,1), (.03,.035,.041,1)]
    materials = [{"pbrMetallicRoughness": {"baseColorFactor": rgba, "metallicFactor": 0,
                                          "roughnessFactor": .87}} for rgba in colours]
    nodes, meshes, views, accessors = [], [], [], []
    binary = bytearray()
    for i, name in enumerate(WL19_PARTS):
        vertices = parts[name]
        data = b"".join(struct.pack("<3f", *vertex) for vertex in vertices)
        nodes.append({"name": name, "mesh": i})
        material = 3 if name.startswith("wheel_") else 1 if name == "door" else 0 if name in ("body", "front") else 2
        meshes.append({"primitives": [{"attributes": {"POSITION": i}, "material": material}]})
        views.append({"buffer": 0, "byteOffset": len(binary), "byteLength": len(data), "target": 34962})
        accessors.append({"bufferView": i, "componentType": 5126, "count": len(vertices), "type": "VEC3",
                          "min": list(map(min, zip(*vertices))), "max": list(map(max, zip(*vertices)))})
        binary.extend(data)
    doc = {"asset": {"version": "2.0", "generator": "Groundwork starter builder"},
           "scene": 0, "scenes": [{"nodes": list(range(len(nodes)))}], "nodes": nodes, "meshes": meshes,
           "materials": materials, "accessors": accessors, "bufferViews": views,
           "buffers": [{"byteLength": len(binary)}]}
    json_chunk = encode(doc)
    json_chunk += b" " * (-len(json_chunk) % 4)
    return (struct.pack("<4sII", b"glTF", 2, 28 + len(json_chunk) + len(binary))
            + struct.pack("<I4s", len(json_chunk), b"JSON") + json_chunk
            + struct.pack("<I4s", len(binary), b"BIN\0") + binary)


def build_map():
    width, length = 128, 128
    points = (width + 1) * (length + 1)
    name = "Starter Worksite"
    identity = {
        "format": "groundwork-simulator-map", "formatVersion": 1, "id": "map-786a313e-af55-4f91-a64f-89d34504d35c",
        "slug": "starter-worksite", "name": name, "author": "Groundwork Mod Launcher contributors",
        "createdAt": "2026-11-30T12:00:00Z", "updatedAt": "2026-11-30T12:00:00Z",
        "description": "A gravel practice yard with a low earth bank.",
        "dimensions": {"cellSizeM": 1, "originX": -64, "originZ": -64, "widthM": width, "lengthM": length,
                       "cellsX": width, "cellsZ": length, "pointsX": width + 1,
                       "pointsZ": length + 1, "pointCount": points},
    }
    terrain = {
        "baseHeight": "base-height.f32", "baseSurface": "base-surface.u8", "baseGrass": "base-grass.u8",
        "runtimeHeight": "runtime-height.f32", "runtimeSurface": "runtime-surface.u8",
        "runtimeGrass": "runtime-grass.u8", "protectedMask": "protected.u8", "waterDepth": "water-depth.f32",
        "waterVelocityX": "water-velocity-x.f32", "waterVelocityZ": "water-velocity-z.f32",
        "goldRichness": "gold-richness.u8", "goldDepth": "gold-depth.u8", "goldThickness": "gold-thickness.u8",
        "goldDepthHigh": "gold-depth-high.u8", "materialSurface": "material-surface.u8",
    }
    entries = {"manifest": "manifest.json", "project": "project.json", "thumbnail": "thumbnail.webp",
               **{key: "terrain/" + file for key, file in terrain.items()}}
    coordinates = [(x, z) for z in range(-64, 65) for x in range(-64, 65)]
    heights = b"".join(struct.pack("<f", 4 * max(0, 1 - math.hypot(x - 25, z + 24) / 19) ** 2)
                       for x, z in coordinates)
    surface = bytes(2 if abs(x) <= 24 and -8 <= z <= 35 else 1 for x, z in coordinates)
    layers = {key: bytes(points * (4 if filename.endswith("f32") else 1)) for key, filename in terrain.items()}
    layers.update(baseHeight=heights, runtimeHeight=heights, baseSurface=surface, runtimeSurface=surface)
    spawns = [
        {"id": "starter-player", "kind": "player", "label": "Starter Yard", "position": [0,0,17],
         "heading": 0, "startMode": "on-foot", "tags": [], "vehicleSpawnId": "starter-pickup"},
        {"id": "starter-pickup", "kind": "vehicle", "label": "Pickup", "prototypeId": "old-pickup",
         "position": [6,0,16], "heading": 0, "tags": [], "mapMachine": False,
         "initialState": {"parkingBrake": True, "payloadM3": 0}},
    ]
    palette = dict(grass="#657c40", dirt="#865c43", gravel="#99958b", asphalt="#404245",
                   sand="#bd9c67", clay="#936749", mud="#5d4b40", rock="#696662")
    project = {
        **identity, "seed": 417, "template": "flat", "entities": [], "spawns": spawns,
        "paths": [], "soilPiles": [], "zones": [], "rumourTrails": [], "water": [], "waters": [],
        "roads": {"edges": [], "nodes": []}, "railways": {"lines": []},
        "environment": {"environmentVersion": 2, "sunElevationDegrees": 38, "sunAzimuthDegrees": 215,
                        "sunIntensity": 2.7, "fillIntensity": 1.8, "timeOfDayHours": 10,
                        "skyColor": "#a9bed1", "sunColor": "#fff0d7"},
        "terrain": {field: entries[key] for field, key in (
            ("baseHeightEntry", "baseHeight"), ("baseSurfaceEntry", "baseSurface"), ("grassDensityEntry", "baseGrass"),
            ("goldDepthEntry", "goldDepth"), ("goldDepthHighEntry", "goldDepthHigh"),
            ("goldRichnessEntry", "goldRichness"), ("goldThicknessEntry", "goldThickness"),
            ("materialSurfaceEntry", "materialSurface"))},
        "surfacePalette": [{"key": key, "color": colour} for key, colour in palette.items()],
        "vegetationPreset": "cartoon-grass",
        "mission": {"enabled": False, "title": name, "description": identity["description"], "stages": [],
                    "completionText": "", "timeLimitSeconds": None},
    }
    thumb = Image.new("RGB", (320, 240), "#916f56")
    draw = ImageDraw.Draw(thumb)
    draw.rectangle((28, 108, 292, 220), fill="#a6a59c")
    for r, colour in ((52, "#9d7d5d"), (36, "#af8964"), (20, "#c69b6f")):
        draw.ellipse((226-r, 76-r, 226+r, 76+r), fill=colour)
    draw.text((43, 186), name.upper(), fill="#25251f")
    buffer = io.BytesIO()
    thumb.save(buffer, format="WEBP", lossless=True)
    payloads = {"project.json": encode(project), **{entries[k]: v for k, v in layers.items()},
                "thumbnail.webp": buffer.getvalue()}
    manifest = {
        **identity, "entries": entries, "thumbnail": "thumbnail.webp",
        "compatibility": {"bevy": True, "browserMinimumVersion": "0.0.124"},
        "contentHash": hashlib.sha256(b"".join(payloads.values())).hexdigest(),
        "counts": {"entities": 0, "railways": 0, "roads": 0, "spawns": 2, "vehicles": 1, "stages": 0, "waters": 0},
    }
    write_archive(STARTERS / "starter-worksite.groundwork-simulator-map",
                  {"manifest.json": encode(manifest), **payloads})


def main():
    STARTERS.mkdir(exist_ok=True)
    for filename in ("Starter Wash Table", "Starter Trommel", "Starter Site Cabin"):
        source = EXAMPLES / (filename + ".manifest.json")
        write_archive(STARTERS / (filename.lower().replace(" ", "-") + ".gwsmod"),
                      {"manifest.json": source.read_bytes()})
    with TemporaryDirectory() as temp:
        path = Path(temp)
        model = path / "model.glb"
        model.write_bytes(loader_glb())
        archive = path / "starter-loader.gwsvehicle"
        pack_vehicle(archive, "Starter Loader", model, mod_id="starter-loader")
        with ZipFile(archive) as source:
            write_archive(STARTERS / archive.name, {name: source.read(name) for name in source.namelist()})
    build_map()


if __name__ == "__main__":
    main()
