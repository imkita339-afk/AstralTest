"""Bake two stages of flexion for each digit on the original textured glove surface."""
import numpy as np


# Knuckles and tips measured on the right glove, in Unity metres (X outward, Z thumbward).
# The left glove uses the same landmarks reflected across X.
DIGITS = (
    ('Thumb',  (-.044, .003,  .031), (.013, -.017,  .079), (45, 37, 13)),
    ('Index',  (-.002, .004,  .020), (.093, -.010,  .044), (61, 58, 21)),
    ('Middle', ( .002, .005, -.003), (.101, -.010, -.007), (65, 61, 23)),
    ('Ring',   (-.002, .003, -.030), (.084, -.012, -.053), (68, 61, 23)),
    ('Little', (-.040, .001, -.037), (.018, -.017, -.078), (62, 53, 18)),
)


def smooth(lo, hi, x):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def add_finger_shapes(obj):
    side = -1 if obj.name == 'Hand0' else 1
    mesh = obj.data
    basis = np.empty((len(mesh.vertices), 3), dtype=np.float32)
    mesh.vertices.foreach_get('co', basis.ravel())
    # Blender coordinates to a common right-hand frame. Do all binding in the rest pose.
    points = basis[:, (0, 2, 1)] * [-side, 1, -1]
    obj.shape_key_add(name='Basis', from_mix=False)
    distances, fractions = [], []
    for _, start, end, _ in DIGITS:
        start, end = np.array(start), np.array(end)
        line = (end - start)[[0, 2]]
        delta = (points - start)[:, [0, 2]]
        fraction = (delta @ line) / (line @ line)
        fractions.append(fraction)
        distances.append(np.linalg.norm(delta - np.clip(fraction, 0, 1)[:, None] * line, axis=1))
    distances = np.stack(distances, axis=1)
    # Spread the bend over the webbing, narrowing the blend where the fingers separate.
    web_width = (.013 + .022 * (1 - smooth(.015, .055, points[:, 0])))[:, None]
    weights = np.maximum(0, 1 - (distances - distances.min(axis=1)[:, None]) / web_width) ** 2
    weights /= weights.sum(axis=1)[:, None]

    for i, (name, start, end, angles) in enumerate(DIGITS):
        start, end = np.array(start), np.array(end)
        line = end - start
        # The thumb crosses toward the index, while the other fingertips fold into the palm.
        inward = (0, -.84, -.54) if name == 'Thumb' else (0, -1, 0)
        axis = np.cross(line, inward)
        axis /= np.linalg.norm(axis)
        for label, amount in (('Half', .5), ('Curl', 1.0)):
            result = points.copy()
            # Apply the distal rotation first so the nearer joints carry the entire fingertip.
            for joint, angle in reversed(tuple(zip((0, .48, .77), angles))):
                pivot = start + line * joint
                a = np.radians(angle * amount) * smooth(joint - .19, joint + .22, fractions[i])[:, None]
                rel = result - pivot
                result = pivot + rel * np.cos(a) + np.cross(axis, rel) * np.sin(a) + (rel @ axis)[:, None] * axis * (1 - np.cos(a))
            influence = weights[:, i] * smooth(-.053, -.036, points[:, 0])
            result = points + (result - points) * influence[:, None]
            co = np.ascontiguousarray(result[:, (0, 2, 1)] * [-side, -1, 1], dtype=np.float32)
            shape = obj.shape_key_add(name=name + label, from_mix=False)
            shape.data.foreach_set('co', co.ravel())
