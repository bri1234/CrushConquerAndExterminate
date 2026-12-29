"""Extract rigid barrel nodes from the supplied single-mesh turrets.
Run python scripts/split-model-barrels.py PATH_TO_ORIGINAL_ASSETS.
"""

import json
import struct
import sys
from pathlib import Path


# Front edge of the fixed cradle in local +Z, measured on the supplied meshes.
CRADLE = {
    "HoverBuggy": 0.20, "ATV": 0.36, "ViperTank": 0.45,
    "Ironclad": 0.85, "Crinoid": 0.27, "WarMastodon": 0.85,
    "WarHippo": 0.95, "Tankbot": 0.55, "ArcStrider": 0.73,
    "GrimReaper": 0.53, "GuardDroid": 1.68, "PlasmaTank": 1.55,
}


def split(model, data, primitive, limit):
    """Keep connected surfaces together even at UV seams and flat-shaded edges."""
    def read(index, fmt):
        """Read a packed source accessor."""
        accessor = model["accessors"][index]
        view = model["bufferViews"][accessor["bufferView"]]
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        stride = view.get("byteStride", struct.calcsize(fmt))
        return [struct.unpack_from(fmt, data, start + i * stride) for i in range(accessor["count"])]

    vertices = read(primitive["attributes"]["POSITION"], "<fff")
    original = model["accessors"][primitive["indices"]]
    fmt = {5123: "<H", 5125: "<I"}[original["componentType"]]
    indices = [i for i, in read(primitive["indices"], fmt)]
    roots = {}

    def root(point):
        """Return the representative vertex for a connected component."""
        while roots.setdefault(point, point) != point:
            point = roots[point]
        return point

    for start in range(0, len(indices), 3):
        a, b, c = (vertices[i] for i in indices[start:start + 3])
        roots[root(b)] = root(a)
        roots[root(c)] = root(a)

    moving = {root(p) for p in vertices if p[2] > limit}
    groups = ([], [])
    for i in indices:
        groups[root(vertices[i]) in moving].append(i)

    for group in groups:
        if not group:
            yield None
        elif len(group) == len(indices):
            yield primitive
        else:
            # Reuse the vertex streams, textures and material of the source primitive.
            block = struct.pack("<" + str(len(group)) + fmt[-1], *group)
            data.extend(bytes(-len(data) % 4))
            model["bufferViews"].append({"buffer": 0, "byteOffset": len(data), "byteLength": len(block),
                                         "target": 34963})
            data.extend(block)
            model["accessors"].append({"bufferView": len(model["bufferViews"]) - 1, "type": "SCALAR",
                                       "componentType": original["componentType"], "count": len(group)})
            yield dict(primitive, indices=len(model["accessors"]) - 1)


def extract(source, target, limit):
    """Attach the moving geometry to the existing aiming pivot at identity."""
    raw = source.read_bytes()
    length, = struct.unpack_from("<I", raw, 12)
    model = json.loads(raw[20:20 + length])
    data = bytearray(raw[28 + length:])
    mount, = [node for node in model["nodes"] if node["name"] in ("Mount", "Turret", "Crest")]
    mesh = model["meshes"][mount["mesh"]]
    fixed, moving = [], []
    for primitive in mesh["primitives"]:
        base, barrel = split(model, data, primitive, limit)
        if base:
            fixed.append(base)
        if barrel:
            moving.append(barrel)

    assert fixed and moving, source
    mesh["primitives"] = fixed
    mount.setdefault("children", []).append(len(model["nodes"]))
    model["nodes"].append({"name": "Barrel", "mesh": len(model["meshes"])})
    model["meshes"].append({"name": "Barrel", "primitives": moving})
    data.extend(bytes(-len(data) % 4))
    model["buffers"][0]["byteLength"] = len(data)
    header = json.dumps(model, separators=(",", ":")).encode()
    header += b" " * (-len(header) % 4)
    target.write_bytes(struct.pack("<4sIII4s", b"glTF", 2, 28 + len(header) + len(data), len(header), b"JSON")
                       + header + struct.pack("<I4s", len(data), b"BIN\0") + data)


if __name__ == "__main__":
    source = Path(sys.argv[1])
    target = Path(__file__).resolve().parents[1] / "assets"
    for entry in json.loads((source / "models.json").read_text(encoding="utf-8")):
        if entry["name"] in CRADLE:
            for path in entry["lods"]:
                extract(source / path, target / path, CRADLE[entry["name"]])
