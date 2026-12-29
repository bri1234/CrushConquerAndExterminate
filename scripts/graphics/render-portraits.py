"""Render the production catalog's LOD0 models with Blender in background mode."""

import json
import re
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "artifacts/ui-work/portraits"
OUT.mkdir(parents=True, exist_ok=True)


def portrait(model, path):
    """Frame the evaluated mesh in a small orthographic studio."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(ROOT / "assets" / model["lods"][0]))
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 6
    scene.cycles.max_bounces = 3
    scene.cycles.use_denoising = True
    scene.render.resolution_percentage = 100
    scene.render.resolution_x = scene.render.resolution_y = 192
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(path)
    scene.world = bpy.data.worlds.new("Sky")
    scene.world.color = (.47, .54, .65)
    scene.view_settings.look = "AgX - Medium High Contrast"
    scene.view_settings.exposure = .65

    for direction, energy, color in [
        ((-3, -4, 6), 4, (1, .84, .64)),
        ((1, 3, 2), 5, (.55, .82, 1)),
        ((4, -2, 1), 1.4, (1, .98, .93)),
    ]:
        bpy.ops.object.light_add(type="SUN")
        sun = bpy.context.object
        sun.rotation_euler = Vector(direction).to_track_quat("Z", "Y").to_euler()
        sun.data.energy = energy
        sun.data.color = color
        sun.data.angle = .45

    bpy.ops.object.camera_add()
    cam = scene.camera = bpy.context.object
    cam.data.type = "ORTHO"
    direction = Vector((4, -6, 2 if model["type"] == "Infantry" else 4.5))
    rotation = direction.to_track_quat("Z", "Y")
    cam.rotation_euler = rotation.to_euler()
    graph = bpy.context.evaluated_depsgraph_get()
    points = []
    for obj in graph.objects:
        if obj.type == "MESH" and not obj.hide_render:
            transform = rotation.inverted().to_matrix().to_4x4() @ obj.matrix_world
            points.extend(transform @ v.co for v in obj.data.vertices)
    low = Vector(map(min, zip(*points)))
    high = Vector(map(max, zip(*points)))
    span = max(high - low)
    cam.location = rotation @ ((high + low) / 2 + Vector((0, 0, span * 2)))
    cam.data.clip_start = span * .01
    cam.data.clip_end = span * 5
    cam.data.ortho_scale = max((high - low)[:2]) * 1.05
    bpy.ops.render.render(write_still=True)


models = {m["name"]: m for m in json.loads((ROOT / "assets/models.json").read_text())}
catalog = (ROOT / "src/GameRenderLib/Render/Models/ModelCatalog.cs").read_text()
names = dict(re.findall(r'(\d+) => "(\w+)"', catalog))
production = (ROOT / "src/GameCoreLib/Production/ProductionDefinitionData.cs").read_text()
for key, faction, index in re.findall(r"new\((\d+), GameSpriteFaction\.(\w+), [\w.]+, (\d+),", production):
    target = OUT / f"{faction}-{index}.png"
    portrait(models[names[key]], target)
