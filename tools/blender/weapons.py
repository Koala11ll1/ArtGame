"""
Builds the weapon models: blender --background --factory-startup --python tools/blender/weapons.py -- OUT_DIR

Writes mortar.glb, howitzer.glb and rockets.glb. Every object is one node of WeaponRig and its vertices are already
in that node's frame (Godot axes: Y up, barrels point along -Z), so the game only drops the meshes in:

  mortar    Baseplate (Yaw), Tube (Recoil, pivot at the ball socket), Ammo (rig root). Unit size; scaled per calibre.
  howitzer  Carriage (Yaw), Barrel (Recoil, pivot at the trunnions), Ammo (rig root).
  rockets   Trailer (rig root), Turntable (Yaw), Pod (Recoil).

Dimensions follow the procedural fallback in WeaponModels.cs: crew slots and muzzle points depend on them.
"""
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bkit import box, export, join, lathe, mirror_x, reset, torus, tube  # noqa: E402

TAU = math.pi * 2


def beam(name, mat, a, b, w, h, bev=0.01):
    """Rectangular beam from a to b (Godot points), width w and height h."""
    dx, dy, dz = b[0] - a[0], b[1] - a[1], b[2] - a[2]
    length = math.sqrt(dx * dx + dy * dy + dz * dz)
    c = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2, (a[2] + b[2]) / 2)
    yaw = math.atan2(dx, dz)
    pitch = math.asin(-dy / length)
    return box(name, mat, c, (w, h, length), bev, yaw=yaw, pitch=pitch)


def ring_of(n, fn):
    return [fn(k, TAU * k / n) for k in range(n)]


def wheel(prefix, center, R, width, rim_mat="metal", lugs=20, hub=0.16):
    """Tyre with tread lugs, dished rim, hub and nuts; axis along X."""
    x, y, z = center
    side = 1 if x >= 0 else -1
    axis = (side, 0, 0)
    w = width / 2
    t = R * 0.2
    parts = [
        lathe(prefix + "tyre", "rubber", [
            (R - t, -w * 0.85), (R - t * 0.35, -w), (R - 0.01, -w * 0.8), (R, -w * 0.4),
            (R, w * 0.4), (R - 0.01, w * 0.8), (R - t * 0.35, w), (R - t, w * 0.85),
        ], center, axis, seg=32, loop=True, angle=50),
        lathe(prefix + "rim", rim_mat, [
            (hub * 0.6, w * 0.95), (hub, w * 0.95), (hub * 1.25, w * 0.35), (R - t * 1.1, w * 0.35),
            (R - t * 0.95, w * 0.75), (R - t * 0.9, w * 0.75), (R - t * 0.9, -w * 0.75), (R - t, -w * 0.75),
            (R - t * 1.1, -w * 0.25), (hub * 1.25, -w * 0.25), (hub, -w * 0.6), (hub * 0.6, -w * 0.6),
        ], center, axis, seg=28, loop=True, angle=40),
        lathe(prefix + "hub", "metal_dark", [(hub * 0.65, 0), (hub * 0.65, w * 1.2), (hub * 0.4, w * 1.45), (0, w * 1.5)],
              center, axis, seg=14),
    ]
    for k in range(lugs):
        a = TAU * k / lugs
        parts.append(box(f"{prefix}lug{k}", "rubber", (x, y + math.cos(a) * (R + 0.008), z + math.sin(a) * (R + 0.008)),
                         (width * 0.7, R * 0.045, R * 0.11), 0.004, pitch=a, roll=0))
    for k in range(6):
        a = TAU * k / 6
        p = (x + side * w * 1.0, y + math.cos(a) * hub * 0.95, z + math.sin(a) * hub * 0.95)
        parts.append(tube(f"{prefix}nut{k}", "steel", p, (p[0] + side * 0.025, p[1], p[2]), hub * 0.12, seg=6))
    return parts


def wood_box(prefix, c, size, lid=True, bands=True):
    """Ammunition crate: planks, metal corner bands, rope handles."""
    x, y, z = c
    sx, sy, sz = size
    parts = [box(prefix + "body", "wood", c, size, 0.012)]
    if lid:
        parts.append(box(prefix + "lid", "wood_dark", (x, y + sy / 2 + 0.015, z), (sx + 0.02, 0.03, sz + 0.02), 0.008))
    if bands:
        for f in (-0.38, 0.38):
            parts.append(box(prefix + f"band{f}", "metal_dark", (x + f * sx, y + 0.01, z), (0.035, sy + 0.04, sz + 0.012), 0.004))
    for side in (-1, 1):
        parts.append(torus(prefix + f"handle{side}", "leather", (x + side * (sx / 2 + 0.015), y + sy * 0.15, z), (1, 0, 0),
                           sz * 0.12, 0.012, 10, 5))
    return parts


# ───────────────────────────── Mortar ─────────────────────────────

def mortar_round(prefix, base, direction, scale=1.0):
    """82 mm bomb lying on the ground: teardrop body, fuze, tail boom with fins and charge rings."""
    dx, dy, dz = direction
    r = 0.041 * scale

    def p(h):
        return (base[0] + dx * h, base[1] + dy * h, base[2] + dz * h)

    parts = [
        lathe(prefix + "body", "metal_tan", [
            (0.012 * scale, 0), (0.02 * scale, 0.01 * scale), (r * 0.85, 0.05 * scale), (r, 0.1 * scale),
            (r, 0.16 * scale), (r * 0.8, 0.24 * scale), (0.014 * scale, 0.28 * scale), (0, 0.285 * scale),
        ], base, direction, seg=14, angle=60),
        lathe(prefix + "fuze", "brass", [(0.014 * scale, 0), (0.011 * scale, 0.035 * scale), (0.004 * scale, 0.05 * scale), (0, 0.052 * scale)],
              p(0.282 * scale), direction, seg=10),
        tube(prefix + "boom", "metal_dark", p(0.01 * scale), p(-0.11 * scale), 0.011 * scale, seg=8),
    ]
    for k in range(3):
        parts.append(tube(prefix + f"charge{k}", "sandbag", p(-0.02 * scale - k * 0.025 * scale), p(-0.037 * scale - k * 0.025 * scale),
                          0.022 * scale, seg=10))
    # Four fins in the plane perpendicular to the round's axis (rounds always lie along a horizontal axis).
    side = (dz, 0, -dx)
    for k in range(4):
        a = TAU * k / 4 + math.pi / 4
        off = (side[0] * math.cos(a) * 0.022 * scale, math.sin(a) * 0.022 * scale, side[2] * math.cos(a) * 0.022 * scale)
        c = p(-0.095 * scale)
        parts.append(box(prefix + f"fin{k}", "metal_dark", (c[0] + off[0], c[1] + off[1], c[2] + off[2]),
                         (0.003, 0.03 * scale, 0.05 * scale), 0, yaw=math.atan2(dx, dz), roll=a))
    return parts


def build_mortar(out):
    reset()
    # Baseplate (Yaw frame): dished round plate with radial stiffeners, carry handles and the ball socket.
    plate = [
        lathe("plate", "metal", [
            (0, 0.0), (0.52, 0.0), (0.56, 0.025), (0.55, 0.055), (0.5, 0.065), (0.2, 0.085), (0.13, 0.11), (0, 0.11),
        ], (0, 0, 0), (0, 1, 0), seg=32),
        lathe("socket", "metal_dark", [(0.13, 0.0), (0.13, 0.13), (0.1, 0.15), (0.075, 0.15), (0.07, 0.11), (0, 0.11)],
              (0, 0, 0), (0, 1, 0), seg=18),
        lathe("ball", "steel", [(0, -0.075), (0.05, -0.06), (0.075, 0.0), (0.06, 0.05), (0, 0.075)], (0, 0.1, 0), (0, 1, 0), seg=14),
    ]
    for k in range(6):
        a = TAU * k / 6 + math.pi / 6
        ca, sa = math.cos(a), math.sin(a)
        plate.append(beam(f"rib{k}", "metal", (ca * 0.14, 0.1, sa * 0.14), (ca * 0.5, 0.07, sa * 0.5), 0.035, 0.05, 0.006))
    for side in (-1, 1):
        plate.append(torus(f"handle{side}", "steel", (side * 0.47, 0.085, 0), (0, 0, 1), 0.06, 0.009, 12, 5))
    for k in range(12):
        a = TAU * k / 12
        plate.append(tube(f"bolt{k}", "metal_dark", (math.cos(a) * 0.44, 0.07, math.sin(a) * 0.44),
                          (math.cos(a) * 0.44, 0.085, math.sin(a) * 0.44), 0.012, seg=6))
    join(plate, "Baseplate")

    # Tube (Recoil frame): pivot at the ball, muzzle at z = -1.35.
    L = 1.35
    tube_parts = [
        lathe("barrel", "metal", [
            (0.0, -0.08), (0.045, -0.08), (0.066, -0.06), (0.07, 0.03), (0.064, 0.07), (0.0575, 0.09),
            (0.0545, L - 0.07), (0.063, L - 0.065), (0.063, L), (0.041, L), (0.041, L - 0.3), (0, L - 0.3),
        ], (0, 0, 0), (0, 0, -1), seg=24, angle=30),
        lathe("collar", "metal_dark", [
            (0.058, L * 0.6), (0.078, L * 0.61), (0.078, L * 0.71), (0.058, L * 0.72), (0.055, L * 0.72), (0.055, L * 0.6),
        ], (0, 0, 0), (0, 0, -1), seg=18, loop=True),
        lathe("breechring", "metal_dark", [(0.072, 0.0), (0.074, 0.02), (0.074, 0.05), (0.072, 0.065), (0.06, 0.065), (0.06, 0.0)],
              (0, 0, 0), (0, 0, -1), seg=18, loop=True),
        # Sight unit on the left of the collar
        box("sightbracket", "metal_dark", (-0.1, 0.03, -L * 0.66), (0.05, 0.05, 0.09), 0.006),
        box("sightbody", "metal_dark", (-0.13, 0.085, -L * 0.66), (0.06, 0.1, 0.13), 0.01),
        tube("sightscope", "metal_dark", (-0.13, 0.15, -L * 0.6), (-0.13, 0.15, -L * 0.74), 0.018, seg=10),
        tube("sightlens", "dark", (-0.13, 0.15, -L * 0.74), (-0.13, 0.15, -L * 0.745), 0.015, seg=10),
        tube("sighteye", "rubber", (-0.13, 0.15, -L * 0.6), (-0.13, 0.15, -L * 0.57), 0.022, 0.024, seg=10),
        tube("sightknob", "steel", (-0.165, 0.07, -L * 0.66), (-0.19, 0.07, -L * 0.66), 0.018, seg=10),
        tube("sightlevel", "brass", (-0.11, 0.13, -L * 0.64), (-0.11, 0.13, -L * 0.69), 0.008, seg=8),
        # Firing-pin cap at the breech
        lathe("firingcap", "steel", [(0.03, 0.0), (0.03, 0.025), (0.02, 0.035), (0, 0.035)], (0, 0, -0.08), (0, 0, 1), seg=12),
    ]
    join(tube_parts, "Tube")

    # Spare bombs and an open crate (rig frame, next to the plate where the loader kneels).
    ammo = wood_box("crate", (0.98, 0.09, 0.6), (0.5, 0.18, 0.36), lid=False)
    ammo.append(box("lidleaning", "wood_dark", (0.98, 0.22, 0.81), (0.52, 0.32, 0.025), 0.006, pitch=-0.35))
    for k in range(3):
        ammo += mortar_round(f"in{k}_", (0.84 + k * 0.13, 0.2, 0.72), (0, 0, -1))
    for k in range(2):
        ammo += mortar_round(f"out{k}_", (0.7 + k * 0.1, 0.042, 0.3), (0.15, 0, -1) if k else (0, 0, -1))
    join(ammo, "Ammo")
    export(os.path.join(out, "mortar.glb"), ["Baseplate", "Tube", "Ammo"])


# ───────────────────────────── Howitzer ─────────────────────────────

def howitzer_shell(prefix, base, direction):
    def p(h):
        return (base[0] + direction[0] * h, base[1] + direction[1] * h, base[2] + direction[2] * h)
    return [
        lathe(prefix + "body", "metal_tan", [
            (0.0, 0.0), (0.105, 0.0), (0.115, 0.02), (0.115, 0.36), (0.1, 0.5), (0.065, 0.62), (0.03, 0.68),
        ], base, direction, seg=18, angle=50),
        lathe(prefix + "band", "brass", [(0.112, 0.05), (0.122, 0.055), (0.122, 0.1), (0.112, 0.105), (0.11, 0.08)],
              base, direction, seg=18, loop=True),
        lathe(prefix + "fuze", "metal_dark", [(0.03, 0.0), (0.026, 0.06), (0.012, 0.11), (0, 0.115)], p(0.68), direction, seg=10),
        lathe(prefix + "base", "dark", [(0.0, -0.005), (0.09, -0.005), (0.09, 0.0)], base, direction, seg=12),
    ]


def build_howitzer(out):
    reset()
    axle_y = 0.75
    carriage = [tube("axle", "metal_dark", (-1.15, axle_y, 0), (1.15, axle_y, 0), 0.07, seg=12)]
    for side in (-1, 1):
        carriage += wheel(f"w{side}", (side * 1.2, axle_y, 0), 0.76, 0.3, "metal", lugs=22, hub=0.17)
        # Split trail: box-section beam tapering to a spade, with a carry handle and a towing ring at the end.
        start, end = (side * 0.35, axle_y - 0.05, 0.2), (side * 1.5, 0.15, 4.6)
        carriage.append(beam(f"trail{side}", "metal", start, end, 0.24, 0.3, 0.015))
        mid = tuple(start[i] + (end[i] - start[i]) * 0.55 for i in range(3))
        carriage.append(beam(f"trailtop{side}", "metal_dark", (start[0], start[1] + 0.16, start[2]), (end[0], end[1] + 0.16, end[2]),
                             0.28, 0.025, 0.004))
        yaw = math.atan2(end[0] - start[0], end[2] - start[2])
        carriage.append(box(f"spade{side}", "metal_dark", (end[0], end[1] - 0.12, end[2] + 0.17), (0.75, 0.6, 0.05), 0.01, yaw=yaw, pitch=0.25))
        for k in (-1, 1):
            carriage.append(box(f"spaderib{side}{k}", "metal_dark", (end[0] + k * 0.18 * math.cos(yaw), end[1] + 0.05, end[2] + 0.05),
                                (0.04, 0.3, 0.3), 0.005, yaw=yaw))
        carriage.append(torus(f"tow{side}", "steel", (end[0], end[1] + 0.32, end[2] - 0.1), (math.cos(yaw), 0, -math.sin(yaw)), 0.12, 0.022, 14, 6))
        carriage.append(tube(f"lever{side}", "steel", (end[0], end[1] + 0.25, end[2]), (end[0] - side * 0.4, end[1] + 0.25, end[2]), 0.03, seg=8))
        carriage.append(beam(f"brace{side}", "metal", (side * 0.2, axle_y + 0.05, -0.1), mid, 0.08, 0.1, 0.008))
        # Equilibrator spring next to the saddle
        carriage.append(tube(f"spring{side}", "metal_dark", (side * 0.42, axle_y + 0.15, 0.55), (side * 0.42, axle_y + 0.7, -0.1), 0.07, seg=12))
        carriage.append(tube(f"springrod{side}", "steel", (side * 0.42, axle_y + 0.7, -0.1), (side * 0.42, axle_y + 0.75, -0.2), 0.03, seg=8))
        # Trunnion brackets that carry the cradle at pivot height
        carriage.append(box(f"cheek{side}", "metal", (side * 0.33, axle_y + 0.55, 0.0), (0.07, 0.75, 0.8), 0.012))
        carriage.append(lathe(f"trunnion{side}", "metal_dark", [(0.11, 0.0), (0.11, 0.05), (0.08, 0.08), (0, 0.08)],
                              (side * 0.36, axle_y + 0.75, 0), (side, 0, 0), seg=14))
    # Saddle and traverse mechanism
    carriage.append(box("saddle", "metal", (0, axle_y + 0.25, 0), (0.75, 0.4, 0.9), 0.03))
    carriage.append(lathe("traverse", "metal_dark", [(0.4, 0.0), (0.4, 0.06), (0.32, 0.08), (0, 0.08)], (0, axle_y + 0.03, 0), (0, 1, 0), seg=20))
    # Hand wheels: elevation on the left, traverse on the right
    for side, y, z in ((-1, axle_y + 0.6, 0.45), (1, axle_y + 0.35, 0.5)):
        c = (side * 0.62, y, z)
        carriage.append(torus(f"hw{side}", "steel", c, (1, 0, 0), 0.15, 0.015, 18, 6))
        for k in range(3):
            a = TAU * k / 3
            carriage.append(tube(f"hws{side}{k}", "steel", c, (c[0], c[1] + math.cos(a) * 0.15, c[2] + math.sin(a) * 0.15), 0.01, seg=6))
        carriage.append(tube(f"hwh{side}", "wood_dark", (c[0], c[1] + 0.15, c[2]), (c[0] + side * 0.09, c[1] + 0.15, c[2]), 0.014, seg=6))
        carriage.append(tube(f"hwshaft{side}", "metal_dark", c, (side * 0.38, c[1], c[2]), 0.02, seg=8))
    # Shield: two angled armour plates with bent tops, rivets and a sight window, plus a lower apron.
    shield = []
    for side in (-1, 1):
        cx, cy, cz = side * 0.75, axle_y + 0.75, -0.75
        yaw, pitch = side * 0.18, -0.15
        shield.append(box(f"plate{side}", "metal", (cx, cy, cz), (1.3, 1.3, 0.05), 0.012, yaw=yaw, pitch=pitch))
        shield.append(box(f"lip{side}", "metal", (cx, cy + 0.66, cz + 0.1), (1.3, 0.05, 0.25), 0.01, yaw=yaw))
        for k in range(7):
            u = -0.6 + k * 0.2
            px = cx + u * math.cos(yaw)
            pz = cz - u * math.sin(yaw) + 0.035
            for v in (-0.6, 0.6):
                py = cy + v
                shield.append(tube(f"rv{side}{k}{v}", "metal_dark", (px, py, pz - 0.06 * v), (px, py, pz - 0.06 * v + 0.02), 0.018, seg=6))
        shield.append(beam(f"strut{side}", "metal_dark", (side * 0.35, axle_y + 0.2, -0.05), (cx, cy - 0.3, cz + 0.08), 0.06, 0.06, 0.006))
    shield.append(box("window", "dark", (-0.5, axle_y + 1.05, -0.72), (0.22, 0.14, 0.07), 0.01, yaw=-0.18, pitch=-0.15))
    shield.append(box("apron", "metal", (0, axle_y - 0.05, -0.55), (1.6, 0.5, 0.04), 0.01, pitch=0.2))
    join(carriage + shield, "Carriage")

    # Barrel group (Recoil frame): pivot at the trunnions, muzzle at z = -5.6.
    L = 5.6
    barrel = [
        box("cradle", "metal", (0, -0.17, -0.4), (0.46, 0.28, 2.4), 0.03),
        box("cradleside", "metal_dark", (0, -0.17, -0.4), (0.5, 0.08, 2.2), 0.01),
        lathe("tube", "metal", [
            (0.0, -0.6), (0.24, -0.6), (0.245, -0.95), (0.2, -1.0), (0.17, -0.6), (0.17, 0.0), (0.155, 1.6), (0.13, 1.62),
            (0.12, 1.7), (0.108, L - 0.56), (0.13, L - 0.55), (0.175, L - 0.5), (0.175, L - 0.42), (0.13, L - 0.4),
            (0.13, L - 0.15), (0.175, L - 0.13), (0.175, L), (0.075, L), (0.075, L - 0.6), (0, L - 0.6),
        ], (0, 0, 0), (0, 0, -1), seg=28, angle=30),
        box("breech", "metal_dark", (0, 0, 1.15), (0.52, 0.52, 0.35), 0.035),
        box("breechblock", "steel", (0, -0.02, 1.33), (0.3, 0.3, 0.04), 0.01),
        tube("breechlever", "steel", (0.24, 0.0, 1.28), (0.48, -0.12, 1.42), 0.025, seg=8),
        lathe("breechknob", "wood_dark", [(0.035, 0.0), (0.04, 0.05), (0.03, 0.1), (0, 0.11)], (0.48, -0.12, 1.42), (0.8, -0.4, 0.45), seg=10),
        tube("brakewin", "dark", (-0.19, 0, -L + 0.28), (0.19, 0, -L + 0.28), 0.07, seg=4),
        tube("brakewin2", "dark", (-0.19, 0, -L + 0.06), (0.19, 0, -L + 0.06), 0.05, seg=4),
        box("elevarc", "metal_dark", (0.3, -0.28, 0.0), (0.05, 0.42, 0.85), 0.01),
    ]
    for side in (-1, 1):
        barrel.append(lathe(f"recup{side}", "metal", [(0.0, -0.55), (0.06, -0.55), (0.085, -0.5), (0.085, 1.75), (0.06, 1.82), (0, 1.82)],
                            (side * 0.13, 0.27, 0), (0, 0, -1), seg=16))
        barrel.append(box(f"recupclamp{side}", "metal_dark", (side * 0.13, 0.2, -1.2), (0.22, 0.12, 0.1), 0.01))
    for k in range(9):
        a = -0.6 + k * 0.15
        barrel.append(box(f"tooth{k}", "steel", (0.3, -0.28 - math.cos(a) * 0.24, math.sin(a) * 0.24), (0.06, 0.04, 0.04), 0.003, pitch=a))
    # Panoramic sight on the left of the cradle
    barrel += [
        box("sightmount", "metal_dark", (-0.32, 0.1, 0.55), (0.12, 0.15, 0.2), 0.012),
        tube("sightpost", "metal_dark", (-0.36, 0.17, 0.55), (-0.36, 0.42, 0.55), 0.03, seg=10),
        lathe("sighthead", "metal_dark", [(0.06, 0.0), (0.065, 0.05), (0.05, 0.12), (0, 0.12)], (-0.36, 0.42, 0.55), (0, 1, 0), seg=12),
        tube("sighteye", "rubber", (-0.36, 0.3, 0.55), (-0.36, 0.3, 0.68), 0.025, seg=10),
        tube("sightlens", "dark", (-0.36, 0.47, 0.49), (-0.36, 0.47, 0.485), 0.03, seg=10),
    ]
    join(barrel, "Barrel")

    # Ammunition behind the gun (rig frame).
    ammo = wood_box("c1", (-2.4, 0.25, 2.3), (1.4, 0.5, 0.6)) + wood_box("c2", (-2.4, 0.76, 2.3), (1.4, 0.5, 0.6))
    ammo += wood_box("c3", (-2.35, 0.2, 3.05), (1.2, 0.4, 0.5), lid=False)
    for k in range(3):
        ammo += howitzer_shell(f"s{k}", (2.3, 0.122, 1.8 + k * 0.3), (1, 0, 0))
    for k in range(2):
        ammo += [
            lathe(f"case{k}", "brass", [(0.0, 0.0), (0.13, 0.0), (0.13, 0.015), (0.12, 0.02), (0.118, 0.5), (0.0, 0.5)],
                  (-2.65 + k * 0.3, 0.0, 3.06), (0, 1, 0), seg=18, angle=50),
        ]
    join(ammo, "Ammo")
    export(os.path.join(out, "howitzer.glb"), ["Carriage", "Barrel", "Ammo"])


# ───────────────────────────── Rocket launcher ─────────────────────────────

def build_rockets(out):
    reset()
    tr = []
    # Chassis: two side rails, cross-members, chequer-plate deck and side skirts.
    for side in (-1, 1):
        tr.append(box(f"rail{side}", "metal_dark", (side * 0.6, 0.78, 0.2), (0.14, 0.22, 4.1), 0.012))
        tr.append(box(f"skirt{side}", "metal", (side * 0.98, 0.86, 0.2), (0.05, 0.22, 4.2), 0.008))
    for z in (-1.6, -0.5, 0.6, 1.9):
        tr.append(box(f"cross{z}", "metal_dark", (0, 0.78, z), (1.3, 0.12, 0.1), 0.01))
    tr.append(box("deck", "metal", (0, 0.98, 0.2), (2.0, 0.06, 4.2), 0.012))
    for z in (-1.1, 1.4):
        for side in (-1, 1):
            tr += wheel(f"w{z}{side}", (side * 1.1, 0.52, z), 0.52, 0.24, "metal", lugs=18, hub=0.12)
            # Mudguard arching over the wheel
            for k in range(5):
                a = -1.1 + k * 0.55
                tr.append(box(f"fender{z}{side}{k}", "metal", (side * 1.1, 0.52 + math.cos(a) * 0.62, z + math.sin(a) * 0.62),
                              (0.32, 0.03, 0.36), 0.006, pitch=a))
        tr.append(tube(f"axle{z}", "metal_dark", (-1.0, 0.52, z), (1.0, 0.52, z), 0.06, seg=10))
        for side in (-1, 1):
            tr.append(beam(f"leaf{z}{side}", "steel", (side * 0.6, 0.62, z - 0.45), (side * 0.6, 0.62, z + 0.45), 0.08, 0.05, 0.005))
    # Stabiliser jacks with crank handles and foot pads
    for x, z in ((-1.2, -1.8), (1.2, -1.8), (-1.2, 2.2), (1.2, 2.2)):
        tr.append(box(f"jackarm{x}{z}", "metal_dark", (x * 0.8, 0.85, z), (abs(x) * 0.5, 0.12, 0.14), 0.01))
        tr.append(tube(f"jackouter{x}{z}", "metal", (x, 1.05, z), (x, 0.45, z), 0.075, seg=10))
        tr.append(tube(f"jackinner{x}{z}", "steel", (x, 0.45, z), (x, 0.05, z), 0.05, seg=10))
        tr.append(lathe(f"jackpad{x}{z}", "metal_dark", [(0.0, 0.0), (0.2, 0.0), (0.18, 0.05), (0.06, 0.07), (0, 0.07)], (x, 0, z), (0, 1, 0), seg=12))
        tr.append(tube(f"crank{x}{z}", "steel", (x, 1.07, z), (x + 0.15 * (1 if x > 0 else -1), 1.07, z), 0.012, seg=6))
    # Drawbar A-frame with towing eye and jockey wheel
    for side in (-1, 1):
        tr.append(beam(f"draw{side}", "metal", (side * 0.55, 0.78, 2.25), (0, 0.5, 3.55), 0.08, 0.1, 0.008))
    tr.append(torus("eye", "steel", (0, 0.5, 3.7), (0, 1, 0), 0.09, 0.025, 14, 6))
    tr.append(tube("jockey", "steel", (0.08, 0.78, 3.0), (0.08, 0.2, 3.0), 0.035, seg=8))
    tr.append(torus("jockeyw", "rubber", (0.08, 0.12, 3.0), (1, 0, 0), 0.08, 0.035, 14, 6))
    # Tool box and spare rocket crate on the deck
    tr.append(box("toolbox", "metal_dark", (0.7, 1.11, 1.95), (0.45, 0.2, 0.5), 0.015))
    tr += wood_box("rc", (-0.62, 1.15, 1.85), (0.6, 0.28, 0.6))
    join(tr, "Trailer")

    tt = [
        lathe("ring", "metal_dark", [(0.0, 0.0), (0.82, 0.0), (0.82, 0.08), (0.78, 0.12), (0.7, 0.14), (0.7, 0.2), (0, 0.2)],
              (0, 0.97, 0), (0, 1, 0), seg=32),
        box("mount", "metal", (0, 1.5, 0.4), (0.9, 0.75, 0.65), 0.04),
        box("seat", "metal_dark", (0.0, 1.22, 0.95), (0.5, 0.08, 0.35), 0.01),
        tube("hydraulic", "steel", (0, 1.25, -0.25), (0, 1.85, -0.75), 0.045, seg=10),
        tube("hydraulicbody", "metal_dark", (0, 1.15, -0.1), (0, 1.45, -0.45), 0.075, seg=12),
    ]
    for k in range(16):
        a = TAU * k / 16
        tt.append(tube(f"bolt{k}", "steel", (math.cos(a) * 0.76, 1.08, math.sin(a) * 0.76), (math.cos(a) * 0.76, 1.12, math.sin(a) * 0.76), 0.018, seg=6))
    for side in (-1, 1):
        tt.append(box(f"cheek{side}", "metal", (side * 0.55, 1.8, 0.3), (0.1, 1.0, 0.9), 0.025))
        tt.append(lathe(f"trunnion{side}", "metal_dark", [(0.14, 0.0), (0.14, 0.05), (0.1, 0.08), (0, 0.08)],
                        (side * 0.6, 2.1, 0.4), (side, 0, 0), seg=14))
    tt.append(torus("handwheel", "steel", (0.62, 1.55, 0.75), (1, 0, 0), 0.13, 0.014, 16, 6))
    join(tt, "Turntable")

    pod = []
    L, z0 = 3.4, 1.1
    for row in range(2):
        for col in range(3):
            x, y = (col - 1) * 0.34, 0.1 + row * 0.34
            pod.append(lathe(f"t{row}{col}", "metal", [
                (0.12, 0.0), (0.155, 0.0), (0.155, 0.08), (0.148, 0.1), (0.148, L - 0.1), (0.155, L - 0.08), (0.155, L), (0.12, L),
            ], (x, y, z0), (0, 0, -1), seg=16, loop=True, angle=35))
            pod.append(lathe(f"bore{row}{col}", "dark", [(0.12, 0.0), (0.12, 0.02), (0, 0.02)], (x, y, z0 - 0.3), (0, 0, 1), seg=12))
            pod.append(lathe(f"nose{row}{col}", "rocket_tip", [(0.11, 0.0), (0.105, 0.12), (0.07, 0.26), (0.02, 0.33), (0, 0.34)],
                             (x, y, -L + z0 + 0.36), (0, 0, -1), seg=12))
    for z in (0.9, -0.6, -2.1):
        pod += [
            box(f"bt{z}", "metal_dark", (0, 0.61, z), (1.1, 0.05, 0.12), 0.008),
            box(f"bb{z}", "metal_dark", (0, -0.07, z), (1.1, 0.05, 0.12), 0.008),
            box(f"bl{z}", "metal_dark", (-0.53, 0.27, z), (0.05, 0.73, 0.12), 0.008),
            box(f"br{z}", "metal_dark", (0.53, 0.27, z), (0.05, 0.73, 0.12), 0.008),
        ]
    pod += [
        beam("spine", "metal_dark", (0, -0.12, 1.0), (0, -0.12, -2.2), 0.2, 0.08, 0.008),
        box("junction", "metal_dark", (0.42, 0.45, 1.2), (0.14, 0.2, 0.18), 0.012),
        tube("cable", "rubber", (0.42, 0.45, 1.3), (0.2, 0.05, 1.5), 0.02, seg=6),
        box("sight", "metal_dark", (-0.62, 0.45, 0.6), (0.1, 0.14, 0.3), 0.01),
        tube("sightscope", "metal_dark", (-0.62, 0.56, 0.75), (-0.62, 0.56, 0.4), 0.025, seg=10),
    ]
    join(pod, "Pod")
    export(os.path.join(out, "rockets.glb"), ["Trailer", "Turntable", "Pod"])


if __name__ == "__main__":
    out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "game/assets/weapons"
    os.makedirs(out, exist_ok=True)
    build_mortar(out)
    build_howitzer(out)
    build_rockets(out)
