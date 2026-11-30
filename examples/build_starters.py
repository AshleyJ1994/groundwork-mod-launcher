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


def beam(x, y0, z0, y1, z1, width, depth):
    angle = math.atan2(y1-y0, z1-z0)
    y_mid, z_mid = (y0+y1)/2, (z0+z1)/2
    return [(px, y_mid + py*math.cos(angle) + pz*math.sin(angle),
             z_mid - py*math.sin(angle) + pz*math.cos(angle))
            for px, py, pz in box(x, 0, 0, width, depth, math.hypot(y1-y0, z1-z0))]


def cylinder(x, z, y, radius, half_width, segments=20):
    left, right = x - half_width, x + half_width
    rim = [(y + radius * math.cos(i * math.tau / segments), z + radius * math.sin(i * math.tau / segments))
           for i in range(segments)]
    points = []
    for (y0, z0), (y1, z1) in zip(rim, rim[1:] + rim[:1]):
        a, b, c, d = (left,y0,z0), (left,y1,z1), (right,y1,z1), (right,y0,z0)
        points.extend((a,b,c,a,c,d,(left,y,z),b,a,(right,y,z),d,c))
    return points


def quads(a, b, c, d):
    return [a, b, c, a, c, d]


def profile(x, width, outline):
    """Extrude a convex side outline written as (z, y) pairs."""
    clockwise = sum(z0*y1-z1*y0 for (z0,y0),(z1,y1) in zip(outline,outline[1:]+outline[:1])) < 0
    if not clockwise:
        outline = outline[::-1]
    left = [(x-width/2,y,z) for z,y in outline]
    right = [(x+width/2,y,z) for z,y in outline]
    triangles = []
    for i in range(1, len(outline)-1):
        triangles.extend((left[0],left[i+1],left[i],right[0],right[i],right[i+1]))
    for i in range(len(outline)):
        j = (i+1) % len(outline)
        triangles.extend(quads(left[i],left[j],right[j],right[i]))
    return triangles


def tyre(x, z):
    section = ((-.277,.425),(-.306,.57),(-.292,.675),(-.215,.727),
               (.215,.727),(.292,.675),(.306,.57),(.277,.425))
    sidewall, tread = [], []
    y = .78
    def point(offset, radius, angle):
        return x+offset, y+radius*math.cos(angle), z+radius*math.sin(angle)
    segments = 32
    for i in range(segments):
        a, b = i*math.tau/segments, (i+1)*math.tau/segments
        for (left,r0),(right,r1) in zip(section,section[1:]):
            sidewall.extend(quads(point(left,r0,a),point(left,r0,b),point(right,r1,b),point(right,r1,a)))
    for side in (-1,1):
        for i in range(20):
            a = i*math.tau/20 + side*.055
            shape = [(.025*side,a-.12),(.252*side,a+.025),(.253*side,a+.205),(.027*side,a+.072)]
            if side > 0:
                shape.reverse()
            inner = [point(offset,.697,angle) for offset,angle in shape]
            outer = [point(offset,.772 if abs(offset)<.1 else .753,angle) for offset,angle in shape]
            tread.extend(quads(*outer))
            for k in range(4):
                j = (k+1)%4
                tread.extend(quads(inner[k],inner[j],outer[j],outer[k]))
    return sidewall, tread


def mudguard(x, z):
    bands = []
    for i in range(11):
        a = math.radians(-64+i*128/11)
        b = math.radians(-64+(i+1)*128/11)
        outer = [(z+.865*math.sin(t),.78+.865*math.cos(t)) for t in (a,b)]
        inner = [(z+.812*math.sin(t),.78+.812*math.cos(t)) for t in (b,a)]
        bands.extend(profile(x,.57,outer+inner))
    return bands


def bucket_shell():
    floor = [(4.08,.16),(3.50,.16),(3.17,.20),(2.93,.32),(2.81,.54),
             (2.77,.79),(2.77,1.03),(2.81,1.15)]
    shell = []
    for (z0,y0),(z1,y1) in zip(floor,floor[1:]):
        shell.extend(quads((-1.26,y0,z0),(1.26,y0,z0),(1.26,y1,z1),(-1.26,y1,z1)))
        shell.extend(quads((1.26,y0-.05,z0),(-1.26,y0-.05,z0),
                          (-1.26,y1-.05,z1),(1.26,y1-.05,z1)))
    cheek = floor + [(3.01,1.13),(4.08,.21)]
    for x in (-1.29,1.29):
        shell.extend(profile(x,.09,cheek))
    return shell


def loader_parts():
    paint, glass, frame, rubber, steel, lamp, tread = range(7)
    bonnet = [(-3.43,1.15),(-.98,1.34),(-.99,2.04),(-1.48,2.16),
              (-2.29,2.09),(-3.01,1.93),(-3.36,1.71)]
    roof = [(-1.24,3.49),(.41,3.49),(.46,3.56),(.33,3.65),(-1.13,3.65),(-1.25,3.60)]
    ballast = [(-3.43,.83),(-2.55,.83),(-2.55,1.17),(-3.37,1.32),(-3.53,1.19),(-3.53,.96)]
    body = [
        (paint, box(0,.85,-1.02,1.48,.48,2.56)+profile(0,1.55,bonnet)+profile(0,1.90,ballast)
                +profile(0,1.67,roof)+box(0,1.87,-.40,1.57,.24,1.52)),
        (frame, profile(0,1.40,[(-3.31,1.66),(-2.30,2.09),(-1.04,2.10),
                                (-1.04,2.17),(-2.29,2.16),(-3.37,1.74)])
                +box(0,1.58,-3.40,1.39,.35,.054)+box(0,2.39,-3.19,.15,1.20,.16)
                +box(0,3.66,-1.14,.24,.13,.18)),
        (steel, sum((box(0,1.46+i*.050,-3.433,1.20,.019,.016) for i in range(6)),[])),
        (glass, profile(0,1.29,[(.23,2.11),(.36,2.12),(.13,3.47),(.09,3.47)])
                +box(0,2.76,-1.086,1.28,1.33,.032)
                +profile(-.70,.025,[(-1.06,2.14),(.34,2.14),(.12,3.46),(-1.06,3.46)])),
    ]
    front = [(paint,box(0,.89,1.08,1.39,.61,1.58)+
              profile(0,1.30,[(.67,1.02),(1.86,.96),(1.43,1.41),(1.16,1.94),(.72,1.93)])
              +box(0,1.35,.54,1.94,.13,.20))]
    for side in (-1,1):
        body.extend((
            (frame, beam(side*.70,2.10,.32,3.49,.10,.075,.09)+box(side*.70,2.76,-1.09,.086,1.47,.09)
                    +box(side*.75,3.60,-.40,.14,.16,.16)+box(side*.58,3.49,.33,.18,.14,.17)
                    +mudguard(side*1.04,-1.63)),
            (paint,box(side*.83,1.29,-.31,.28,.10,.42)+box(side*.91,1.01,-.31,.28,.09,.40)
                   +box(side*.94,.74,-.31,.28,.09,.39)),
            (steel,box(side*.97,1.56,-.54,.036,.79,.035)),
            (lamp,box(side*.75,1.54,-3.43,.20,.11,.08)),
        ))
        front.extend(((frame,mudguard(side*1.04,1.64)),(lamp,box(side*.94,1.36,.64,.18,.14,.13))))
    door_outline = [(-1.06,2.14),(-.15,2.14),(-.08,3.46),(-1.06,3.46)]
    parts = {
        "body": body,
        "door": [(frame, box(.70,2.77,-1.06,.065,1.37,.065)+beam(.70,2.14,-.15,3.46,-.08,.063,.064)
                         +box(.70,2.16,-.60,.063,.08,.93)+box(.70,3.43,-.58,.063,.08,.96)),
                 (steel,box(.735,2.50,-.22,.06,.17,.06)),
                 (glass,profile(.70,.028,door_outline))],
        "front": front,
        "a1": [(frame, sum((profile(side*.49,.18,[(1.09,1.25),(2.88,.39),(3.02,.41),
                          (3.04,.62),(2.59,.87),(1.24,1.61),(1.09,1.55)]) for side in (-1,1)),[])),
               (steel,cylinder(-.57,1.20,1.42,.134,.026)+cylinder(.57,1.20,1.42,.134,.026))],
        "a2": [(frame,bucket_shell()), (steel,box(0,.14,4.06,2.77,.077,.20)+box(0,1.13,2.80,2.67,.10,.18))],
        "p1": [(steel, cylinder(0,1.79,1.23,.067,.52))],
        "p2": [(steel,beam(0,2.08,1.18,1.97,2.77,.14,.13))],
        "h2": [(steel,beam(0,.91,2.09,.87,2.80,.12,.11))],
        "h3": [(frame,beam(0,1.01,1.97,2.04,2.77,.23,.20))],
        "ground": [(frame, [(-.1,0,-.1),(-.1,0,.1),(.1,0,.1),(-.1,0,-.1),(.1,0,.1),(.1,0,-.1)])],
    }
    for i,x,z in ((1,1.04,1.64),(2,-1.04,1.64),(3,1.04,-1.63),(4,-1.04,-1.63)):
        sign = 1 if x > 0 else -1
        rim = x + sign*.276
        sidewall, lugs = tyre(x,z)
        bolts = []
        for bolt in range(8):
            angle = bolt*math.tau/8
            bolts.extend(cylinder(rim+sign*.039,z+.246*math.sin(angle),.78+.246*math.cos(angle),.033,.016,6))
        parts[f"wheel_{i}"] = [(rubber,sidewall),(tread,lugs),(paint,cylinder(x,z,.78,.45,.28)),
                               (steel,cylinder(rim+sign*.027,z,.78,.162,.05)+bolts)]
    return parts


COLOURS = [(0.76,.36,.056,1),(.16,.31,.43,.39),(.085,.10,.11,1),
           (.034,.039,.044,1),(.37,.40,.43,1),(.88,.69,.39,1),(.057,.064,.070,1)]


def normal(a, b, c):
    ux, uy, uz = (bv-av for av,bv in zip(a,b))
    vx, vy, vz = (cv-av for av,cv in zip(a,c))
    cross = uy*vz-uz*vy, uz*vx-ux*vz, ux*vy-uy*vx
    size = math.sqrt(sum(component**2 for component in cross))
    return tuple(component/size for component in cross) if size else (0,1,0)


def loader_glb(parts):
    materials = [{"pbrMetallicRoughness": {"baseColorFactor": rgba, "metallicFactor": 0,
                                          "roughnessFactor": .82}} for rgba in COLOURS]
    materials[1].update(alphaMode="BLEND", doubleSided=True)
    nodes, meshes, views, accessors = [], [], [], []
    binary = bytearray()

    def accessor(rows, bounds=False):
        data = b"".join(struct.pack("<3f", *row) for row in rows)
        attrib = {"bufferView": len(views), "componentType": 5126, "count": len(rows), "type": "VEC3"}
        if bounds:
            attrib.update(min=list(map(min, zip(*rows))), max=list(map(max, zip(*rows))))
        views.append({"buffer": 0, "byteOffset": len(binary), "byteLength": len(data), "target": 34962})
        i = len(accessors)
        accessors.append(attrib)
        binary.extend(data)
        return i

    for i, name in enumerate(WL19_PARTS):
        nodes.append({"name": name, "mesh": i})
        primitives = []
        for material, vertices in parts[name]:
            normals = [value for a, b, c in zip(vertices[::3], vertices[1::3], vertices[2::3])
                       for value in [normal(a,b,c)] * 3]
            attributes = {"POSITION": accessor(vertices, bounds=True), "NORMAL": accessor(normals)}
            primitives.append({"attributes": attributes, "material": material})
        meshes.append({"primitives": primitives})
    doc = {"asset": {"version": "2.0", "generator": "Groundwork starter builder"},
           "scene": 0, "scenes": [{"nodes": list(range(len(nodes)))}], "nodes": nodes, "meshes": meshes,
           "materials": materials, "accessors": accessors, "bufferViews": views,
           "buffers": [{"byteLength": len(binary)}]}
    json_chunk = encode(doc)
    json_chunk += b" " * (-len(json_chunk) % 4)
    return (struct.pack("<4sII", b"glTF", 2, 28 + len(json_chunk) + len(binary))
            + struct.pack("<I4s", len(json_chunk), b"JSON") + json_chunk
            + struct.pack("<I4s", len(binary), b"BIN\0") + binary)


def loader_thumbnail(parts, target):
    image = Image.new("RGBA", (512,512), (0,0,0,0))
    draw = ImageDraw.Draw(image)
    draw.ellipse((41, 340, 479, 427), fill=(46,41,30,52))
    triangles = []
    for name, groups in parts.items():
        if name == "ground":
            continue
        for material, vertices in groups:
            for a,b,c in zip(vertices[::3],vertices[1::3],vertices[2::3]):
                points = [(256 + 63*(.77*x - .64*z), 359 - 64*(.91*y - .27*x - .33*z))
                          for x,y,z in (a,b,c)]
                depth = sum(.64*x + .36*y + .77*z for x,y,z in (a,b,c))
                nx,ny,nz = normal(a,b,c)
                bright = min(1,.52+max(0,.18*nx+.50*ny+.27*nz))
                colour = tuple(round(255*min(1,channel**.63*bright)) for channel in COLOURS[material][:3])
                triangles.append((depth,points,colour))
    for _, points, colour in sorted(triangles, key=lambda row: row[0]):
        draw.polygon(points, fill=(*colour,255))
    image.resize((256,256), Image.Resampling.LANCZOS).save(target)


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
    layers.update(baseHeight=heights, runtimeHeight=heights, baseSurface=surface, runtimeSurface=surface,
                  materialSurface=bytes([9]) * (16 * width * length))
    spawns = [
        {"id": "starter-player", "kind": "player", "label": "Starter Yard", "position": [0,0,17],
         "heading": 0, "startMode": "on-foot", "tags": [], "vehicleSpawnId": "starter-pickup"},
        {"id": "starter-pickup", "kind": "vehicle", "label": "Pickup", "prototypeId": "old-pickup",
         "position": [6,0,16], "heading": 0, "tags": [], "mapMachine": False,
         "initialState": {"parkingBrake": True, "payloadM3": 0}},
    ]
    palette = dict(grass="#657c40", dirt="#865c43", gravel="#99958b", asphalt="#404245",
                   sand="#bd9c67", clay="#936749", mud="#5d4b40", rock="#696662")
    water_system = {
        "boundaries": None, "boundary": "wall", "clarityM": .55, "foamColor": "#d4e2db",
        "foamGain": 1, "interactionGain": 1, "rainfallMmPerHour": 0, "roughness": "earth",
        "sources": [], "turbidityColor": "#62806b", "waveScale": 1,
    }
    project = {
        **identity, "seed": 417, "template": "flat", "entities": [], "spawns": spawns,
        "paths": [], "soilPiles": [], "zones": [], "rumourTrails": [], "water": [], "waterV2": water_system,
        "waters": [{"id": "water-v2-system", "label": "Water V2", "type": "waterV2",
                    "settings": {key: water_system[key] for key in (
                        "boundary", "clarityM", "interactionGain", "rainfallMmPerHour", "roughness")},
                    **{key: water_system[key] for key in (
                        "foamColor", "foamGain", "sources", "turbidityColor", "waveScale")}}],
        "editor": {"version": 1, "layers": {"byId": {}, "isolatedLayerId": None},
                   "physicsPreview": {"colliders": True, "diggableAreas": True, "enabled": False,
                                      "stoneReleaseZones": True, "vehicleContacts": True}},
        "roads": {"edges": [], "nodes": []}, "railways": {"lines": []},
        "environment": {"environmentVersion": 2, "sunElevationDegrees": 38, "sunAzimuthDegrees": 215,
                        "sunIntensity": 2.7, "fillIntensity": 1.8, "timeOfDayHours": 10,
                        "skyColor": "#a9bed1", "sunColor": "#fff0d7", "ambientSound": "none",
                        "ambientVolume": .24, "environmentIntensity": 0, "exposure": 1.2,
                        "fillGroundColor": "#5a5041", "fillSkyColor": "#dde7ec", "fogColor": "#a9bed1",
                        "fogDensity": 0, "lightingPreset": "custom", "rainIntensity": 0, "shadowSoftness": 1,
                        "timePreset": "custom", "toneMapping": "none", "visibilityPreset": "custom",
                        "weatherPreset": "dry"},
        "terrain": {field: entries[key] for field, key in (
            ("baseHeightEntry", "baseHeight"), ("baseSurfaceEntry", "baseSurface"), ("grassDensityEntry", "baseGrass"),
            ("goldDepthEntry", "goldDepth"), ("goldDepthHighEntry", "goldDepthHigh"),
            ("goldRichnessEntry", "goldRichness"), ("goldThicknessEntry", "goldThickness"),
            ("materialSurfaceEntry", "materialSurface"))},
        "surfacePalette": [{"key": key, "color": colour} for key, colour in palette.items()],
        "surfaceMaterialGrassPalette": ["#657c40", "#465f38", "#9a874f", "#a46338", "#a77d3e",
                                        "#a95f2b", "#a67132", "#4b3828", "#674a34"],
        "surfaceMaterialGrassUnderlayVersion": 2, "surfaceMaterialForestFloorVersion": 2,
        "mudPlusTrackLayoutVersion": 2, "vegetationPreset": "cartoon-grass",
        "surfaceDetail": {"cellSizeM": 1, "tileSizeM": 32, "strokes": []},
        "terrainNoiseDetail": {"cellSizeM": .125, "strokes": []},
        "terrainTireTracks": {"cellSizeM": .125, "strokes": []},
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
        parts = loader_parts()
        model.write_bytes(loader_glb(parts))
        thumbnail = path / 'thumbnail.png'
        loader_thumbnail(parts, thumbnail)
        archive = path / "starter-loader.gwsvehicle"
        pack_vehicle(archive, "Starter Loader", model, mod_id="starter-loader", thumbnail_path=thumbnail)
        with ZipFile(archive) as source:
            write_archive(STARTERS / archive.name, {name: source.read(name) for name in source.namelist()})
    build_map()


if __name__ == "__main__":
    main()
