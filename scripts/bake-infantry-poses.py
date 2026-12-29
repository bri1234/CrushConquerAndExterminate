"""Bake the missing rigid attack poses. Run Blender in background mode with
--python scripts/bake-infantry-poses.py -- PATH_TO_ORIGINAL_ASSETS.
Only animation streams are appended, preserving the original geometry and materials.
"""

import json
import struct
import sys
from math import radians
from pathlib import Path

from mathutils import Matrix, Vector


# Forward lean, torso twist, shoulder lift and absolute forearm lift per side, in degrees.
# The clan archer, berserker and pyromaniac carry their arms in the torso mesh.
POSES = {
    "Berzerker": (13, -9, {}),
    "SpiritArcher": (4, -12, {}),
    "Pyromaniac": (9, 6, {}),
    "Rioter": (8, 14, {"1": (30, 0), "-1": (64, 0)}),
    "Seeder": (7, 9, {"1": (23, 35), "-1": (51, 45)}),
    "PodLauncher": (6, -6, {"1": (18, 30), "-1": (26, 42)}),
    "WeedKiller": (8, 0, {"1": (34, 24), "-1": (34, 24)}),
    "SporeMissile": (5, -10, {"1": (38, 31), "-1": (14, 17)}),
    "Steriliser": (6, 8, {"1": (27, 24), "-1": (42, 17)}),
}


def hinge(pivot, angle):
    """Rotate a chain around its original joint in the GLB's Y-up frame."""
    return Matrix.Translation(pivot) @ Matrix.Rotation(radians(angle), 4, 'X') @ Matrix.Translation(-pivot)


def pose(nodes, name):
    """Use Blender rigid transforms to keep elbows, shoulders and attached weapons together."""
    lean, twist, arms = POSES[name]
    origins = {node["name"]: Vector(node.get("translation", [0, 0, 0])) for node in nodes}
    waist = origins["Body"]
    torso = hinge(waist, lean) @ Matrix.Rotation(radians(twist), 4, 'Y')
    transforms = {"Body": torso, "Head": torso}
    if "Cannon" in origins:
        transforms["Cannon"] = torso @ hinge(origins["Cannon"], -24)

    for side, (shoulder, forearm) in arms.items():
        upper, lower = "Arm" + side, "Forearm" + side
        transforms[upper] = torso @ hinge(origins[upper], -shoulder)
        if lower in origins:
            transforms[lower] = transforms[upper] @ hinge(origins[lower], shoulder - forearm)

    for index, node in enumerate(nodes):
        key = node["name"]
        if key in transforms:
            assert not any(k in node for k in ("rotation", "matrix", "children"))
            transform = transforms[key]
            yield index, "translation", tuple(transform @ origins[key])
            q = transform.to_quaternion()
            yield index, "rotation", (q.x, q.y, q.z, q.w)


def bake(source, target, name):
    """Append a held, two-key pose to the original binary glTF."""
    raw = source.read_bytes()
    length, = struct.unpack_from("<I", raw, 12)
    model = json.loads(raw[20:20 + length])
    data = bytearray(raw[28 + length:])
    clip = {"name": "Throw" if name == "Rioter" else "Shoot", "channels": [], "samplers": []}
    assert [a["name"] for a in model["animations"]] == ["Move_loop"]

    def append(kind, values, **bounds):
        """Add two tightly packed float keys."""
        block = struct.pack("<" + "f" * len(values), *values)
        views = model["bufferViews"]
        views.append({"buffer": 0, "byteOffset": len(data), "byteLength": len(block)})
        data.extend(block)
        model["accessors"].append({"bufferView": len(views) - 1, "componentType": 5126,
                                   "count": 2, "type": kind, **bounds})
        return len(model["accessors"]) - 1

    clock = append("SCALAR", (0, 1 / 30), min=[0], max=[1 / 30])
    for index, path, value in pose(model["nodes"], name):
        output = append("VEC" + str(len(value)), value * 2)
        clip["channels"].append({"sampler": len(clip["samplers"]), "target": {"node": index, "path": path}})
        clip["samplers"].append({"input": clock, "output": output, "interpolation": "LINEAR"})

    model["animations"].append(clip)
    model["buffers"][0]["byteLength"] = len(data)
    header = json.dumps(model, separators=(",", ":")).encode()
    header += b" " * (-len(header) % 4)
    target.write_bytes(struct.pack("<4sIII4s", b"glTF", 2, 28 + len(header) + len(data), len(header), b"JSON")
                       + header + struct.pack("<I4s", len(data), b"BIN\0") + data)


if __name__ == "__main__":
    source = Path(sys.argv[sys.argv.index("--") + 1])
    target = Path(__file__).resolve().parents[1] / "assets"
    for entry in json.loads((source / "models.json").read_text(encoding="utf-8")):
        if entry["name"] in POSES:
            for path in entry["lods"]:
                bake(source / path, target / path, entry["name"])
