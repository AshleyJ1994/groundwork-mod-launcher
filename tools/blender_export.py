"""Run inside Blender with auto-execution disabled by convert_assets.py."""

from pathlib import Path
import sys

import bpy

source, output = map(Path, sys.argv[sys.argv.index("--") + 1:])
suffix = source.suffix.casefold()
if suffix != ".blend":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    if suffix == ".fbx":
        bpy.ops.wm.fbx_import(filepath=str(source), use_anim=False)
    elif suffix == ".obj":
        bpy.ops.wm.obj_import(filepath=str(source))
    else:
        bpy.ops.import_scene.gltf(filepath=str(source))

meshes = [obj for obj in bpy.context.view_layer.objects if obj.type == "MESH"]
if not meshes:
    raise ValueError("No meshes in the active Blender scene")
parents = [obj.name for obj in meshes if obj.parent is not None]
if parents:
    raise ValueError("Make these meshes scene roots and keep their transforms: " + ", ".join(parents))
for obj in bpy.context.view_layer.objects:
    obj.select_set(obj.type == "MESH")
bpy.ops.export_scene.gltf(
    filepath=str(output), export_format="GLB", use_selection=True, export_animations=False,
    export_skins=False, export_apply=True,
)
