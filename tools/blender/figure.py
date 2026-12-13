"""
Builds the rigged figure used for gun crews, sentries and builders: one skinned body plus every optional
piece (headgear, glasses, scarf, beards, vests, pouches) as separate objects the game shows or hides.

Run headless (Blender 4.x):
    blender --background --factory-startup --python tools/blender/figure.py -- game/assets/characters/figure.glb

Conventions shared with game/scripts/Client/Models/SkinnedFigure.cs:
  * Coordinates below are written in Godot space (Y up, the figure faces -Z); G() converts to Blender.
  * Joint positions match the procedural Soldier, so poses and props work unchanged.
  * Material names are slots: the game replaces them with its own shaders (camo, skin, webbing...).
  * Every vertex carries its rest position in UV0 (x, y) and UV1 (z), so object-space patterns do not
    swim when the skeleton bends. Head pieces store it relative to the head pivot.
"""
import math
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

OUT = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/tmp/figure.glb"
HEAD_PIVOT = (0.0, 1.54, 0.0)


def G(x, y, z):
    """Godot (x, y, z) -> Blender (x, -z, y)."""
    return Vector((x, -z, y))


# ───────────────────────────── scene / helpers ─────────────────────────────

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
COL = scene.collection

PLACEHOLDER = {
    "uniform": (0.31, 0.31, 0.21), "forearm": (0.31, 0.31, 0.21), "hand": (0.12, 0.11, 0.09),
    "skin": (0.7, 0.52, 0.41), "face": (0.7, 0.52, 0.41), "lips": (0.6, 0.35, 0.3), "eye_white": (0.85, 0.84, 0.8),
    "iris": (0.05, 0.04, 0.03), "hair": (0.1, 0.07, 0.05), "boot": (0.24, 0.18, 0.11), "rubber": (0.04, 0.04, 0.04),
    "gear": (0.3, 0.28, 0.19), "gear2": (0.24, 0.25, 0.16), "helmet": (0.3, 0.3, 0.2), "cloth": (0.2, 0.4, 0.9),
    "metal_dark": (0.08, 0.08, 0.08), "metal": (0.4, 0.4, 0.4), "lens": (0.02, 0.02, 0.03), "beanie": (0.12, 0.13, 0.1),
    "boonie": (0.31, 0.31, 0.21), "shemagh": (0.48, 0.44, 0.33), "hardhat": (0.95, 0.72, 0.08), "workwear": (0.17, 0.23, 0.34),
    "hivis": (1.0, 0.45, 0.05), "reflect": (0.8, 0.8, 0.8), "leather": (0.36, 0.22, 0.11), "tourniquet": (0.45, 0.06, 0.05),
    "steel": (0.45, 0.45, 0.46), "dark": (0.01, 0.01, 0.01),
}
_mats = {}


def mat(name):
    if name not in _mats:
        m = bpy.data.materials.new(name)
        c = PLACEHOLDER.get(name, (0.5, 0.5, 0.5))
        m.diffuse_color = (*c, 1.0)
        m.use_nodes = True
        m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*c, 1.0)
        _mats[name] = m
    return _mats[name]


def link(obj):
    COL.objects.link(obj)
    return obj


def new_obj(name, bm, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = link(bpy.data.objects.new(name, me))
    obj.data.materials.append(mat(material))
    return obj


def activate(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def apply_mods(obj):
    activate(obj)
    for m in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)


def smooth(obj, on=True):
    for p in obj.data.polygons:
        p.use_smooth = on


def add_slot(obj, name):
    """Material slot index for `name`, adding it if needed."""
    for i, s in enumerate(obj.material_slots):
        if s.material and s.material.name == name:
            return i
    obj.data.materials.append(mat(name))
    return len(obj.data.materials) - 1


def paint(obj, name, pred):
    """Assigns material `name` to faces whose centre (Godot coords) satisfies pred(x, y, z)."""
    idx = add_slot(obj, name)
    for p in obj.data.polygons:
        c = obj.matrix_world @ p.center
        if pred(c.x, c.z, -c.y):
            p.material_index = idx


def ellipsoid(name, material, c, r, seg=16, rings=10):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=1.0)
    bmesh.ops.scale(bm, vec=Vector((r[0], r[2], r[1])), verts=bm.verts)
    bmesh.ops.translate(bm, vec=G(*c), verts=bm.verts)
    o = new_obj(name, bm, material)
    smooth(o)
    return o


def box(name, material, c, size, bevel=0.0, seg=2):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((size[0], size[2], size[1])), verts=bm.verts)
    bmesh.ops.translate(bm, vec=G(*c), verts=bm.verts)
    o = new_obj(name, bm, material)
    if bevel > 0:
        b = o.modifiers.new("bevel", "BEVEL")
        b.width = bevel
        b.segments = seg
        b.limit_method = "NONE"
        apply_mods(o)
        smooth(o)
    return o


def tube(name, material, a, b, r0, r1, seg=12, caps=True):
    """Cylinder from Godot point a to b."""
    pa, pb = G(*a), G(*b)
    d = pb - pa
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r0, radius2=r1, depth=d.length)
    rot = d.to_track_quat("Z", "Y").to_matrix().to_4x4()
    bmesh.ops.transform(bm, matrix=Matrix.Translation((pa + pb) / 2) @ rot, verts=bm.verts)
    o = new_obj(name, bm, material)
    smooth(o)
    return o


def ring(name, material, y, rx, rz, height, thick, seg=32, dz=0.0):
    """Band around the body (belts, helmet bands, reflective stripes): an elliptic tube shell."""
    bm = bmesh.new()
    rows = []
    for k, (yy, grow) in enumerate([(y - height / 2, 0.0), (y + height / 2, 0.0)]):
        rows.append([bm.verts.new(G(math.cos(t) * rx, yy, math.sin(t) * rz + dz))
                     for t in (2 * math.pi * i / seg for i in range(seg))])
    for i in range(seg):
        j = (i + 1) % seg
        bm.faces.new((rows[0][i], rows[0][j], rows[1][j], rows[1][i]))
    o = new_obj(name, bm, material)
    s = o.modifiers.new("solid", "SOLIDIFY")
    s.thickness = thick
    s.offset = 1.0
    apply_mods(o)
    smooth(o)
    return o


def skin_graph(name, material, verts, edges, root=0, subdiv=2, smooth_iter=0, k=1.45):
    """
    Organic mesh from a vertex graph with per-vertex radii (Blender's Skin modifier).
    Subdivision shrinks the skin cage, so radii are scaled by k to end up close to the given size.
    """
    me = bpy.data.meshes.new(name)
    me.from_pydata([G(*v[0]) for v in verts], edges, [])
    o = link(bpy.data.objects.new(name, me))
    o.data.materials.append(mat(material))
    sk = o.modifiers.new("skin", "SKIN")
    sk.branch_smoothing = 0.6
    sk.use_smooth_shade = True
    for i, v in enumerate(verts):
        o.data.skin_vertices[0].data[i].radius = (v[1] * k, v[2] * k)
        o.data.skin_vertices[0].data[i].use_root = i == root
    if smooth_iter:
        sm = o.modifiers.new("smooth", "SMOOTH")
        sm.iterations = smooth_iter
        sm.factor = 0.5
    sd = o.modifiers.new("subd", "SUBSURF")
    sd.levels = subdiv
    sd.render_levels = subdiv
    apply_mods(o)
    smooth(o)
    return o


def deform(obj, fn):
    """fn(Vector godot) -> Vector godot, applied to every vertex."""
    for v in obj.data.vertices:
        g = Vector((v.co.x, v.co.z, -v.co.y))
        n = fn(g)
        v.co = G(n.x, n.y, n.z)


def join(objs, name):
    activate(objs[0])
    for o in objs[1:]:
        o.select_set(True)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o.data.name = name
    return o


# ───────────────────────────── skeleton ─────────────────────────────

arm_data = bpy.data.armatures.new("Rig")
rig = link(bpy.data.objects.new("Rig", arm_data))
activate(rig)
bpy.ops.object.mode_set(mode="EDIT")
BONES = {}


def bone(name, head, tail, parent=None, roll=0.0):
    b = arm_data.edit_bones.new(name)
    b.head = G(*head)
    b.tail = G(*tail)
    b.roll = roll
    if parent:
        b.parent = arm_data.edit_bones[parent]
    BONES[name] = (head, tail)


bone("hips", (0, 0.96, 0), (0, 0.84, 0))
bone("torso", (0, 0.96, 0), (0, 1.5, 0), "hips")
bone("head", HEAD_PIVOT, (0, 1.8, 0), "torso")
for s, n in ((-1, "l"), (1, "r")):
    x = s * 0.235
    bone(f"upper_arm_{n}", (x, 1.45, 0), (x, 1.16, 0), "torso")
    bone(f"forearm_{n}", (x, 1.16, 0), (x, 0.8, 0), f"upper_arm_{n}")
    hx = s * 0.095
    bone(f"thigh_{n}", (hx, 0.94, 0), (hx, 0.5, 0), "hips")
    bone(f"shin_{n}", (hx, 0.5, 0), (hx, 0.07, 0), f"thigh_{n}")
    bone(f"foot_{n}", (hx, 0.07, 0), (hx, 0.02, -0.14), f"shin_{n}")
bpy.ops.object.mode_set(mode="OBJECT")

PARTS = []  # (object, kind) kind: "auto" (automatic weights) or a bone name (rigid)


def rigid(obj, bone_name):
    PARTS.append((obj, bone_name))
    return obj


def auto(obj):
    PARTS.append((obj, "auto"))
    return obj


# ───────────────────────────── body ─────────────────────────────

def build_body():
    V = []
    E = []

    def v(p, rx, rz):
        V.append((p, rx, rz))
        return len(V) - 1

    pel = v((0, 0.9, 0), 0.15, 0.105)
    waist = v((0, 1.05, 0), 0.145, 0.1)
    chest = v((0, 1.25, 0), 0.18, 0.115)
    upper = v((0, 1.4, 0), 0.19, 0.115)
    neck = v((0, 1.53, 0), 0.052, 0.05)
    ntop = v((0, 1.62, 0.005), 0.046, 0.046)
    E += [(pel, waist), (waist, chest), (chest, upper), (upper, neck), (neck, ntop)]
    for s in (-1, 1):
        clav = v((s * 0.13, 1.44, 0), 0.07, 0.07)
        sh = v((s * 0.235, 1.43, 0), 0.068, 0.066)
        mid = v((s * 0.235, 1.3, 0), 0.058, 0.056)
        el = v((s * 0.235, 1.16, 0), 0.048, 0.046)
        fa = v((s * 0.235, 1.05, 0), 0.047, 0.044)
        wr = v((s * 0.235, 0.92, 0), 0.034, 0.03)
        E += [(upper, clav), (clav, sh), (sh, mid), (mid, el), (el, fa), (fa, wr)]
        hip = v((s * 0.095, 0.86, 0), 0.088, 0.092)
        th = v((s * 0.095, 0.7, 0), 0.078, 0.08)
        kn = v((s * 0.095, 0.5, 0), 0.062, 0.066)
        ca = v((s * 0.095, 0.32, 0.005), 0.06, 0.064)
        an = v((s * 0.095, 0.12, 0), 0.045, 0.05)
        E += [(pel, hip), (hip, th), (th, kn), (kn, ca), (ca, an)]
    body = skin_graph("body", "uniform", V, E, root=pel, subdiv=2, smooth_iter=2)

    # Fuller chest and shoulder blades, flatter belly
    def shape(p):
        q = p.copy()
        if 1.1 < p.y < 1.48 and abs(p.x) < 0.2:
            k = math.sin((p.y - 1.1) / 0.38 * math.pi)
            if p.z < 0:
                q.z -= 0.012 * k
            else:
                q.z += 0.008 * k
        return q

    deform(body, shape)
    paint(body, "skin", lambda x, y, z: y > 1.535 and abs(x) < 0.07)
    paint(body, "forearm", lambda x, y, z: abs(x) > 0.17 and 0.9 < y < 1.12)
    return auto(body)


def build_hand(s, n):
    """Relaxed hand: palm, four fingers and a thumb, palm facing the leg."""
    x = s * 0.235
    V = [((x, 0.905, 0), 0.03, 0.038), ((x, 0.86, -0.004), 0.019, 0.042)]
    E = [(0, 1)]
    for f in range(4):
        z = -0.027 + f * 0.018
        ln = 1.0 if f in (1, 2) else 0.85
        a = len(V)
        V += [((x, 0.83, z), 0.0095, 0.0095),
              ((x - s * 0.006, 0.83 - 0.034 * ln, z), 0.0088, 0.0088),
              ((x - s * 0.02, 0.83 - 0.055 * ln, z), 0.0075, 0.0075)]
        E += [(1, a), (a, a + 1), (a + 1, a + 2)]
    a = len(V)
    V += [((x - s * 0.018, 0.885, -0.03), 0.012, 0.012), ((x - s * 0.03, 0.855, -0.045), 0.01, 0.01),
          ((x - s * 0.036, 0.832, -0.045), 0.008, 0.008)]
    E += [(0, a), (a, a + 1), (a + 1, a + 2)]
    h = skin_graph(f"hand_{n}", "hand", V, E, root=0, subdiv=1)
    return rigid(h, f"forearm_{n}")


def build_boot(s, n):
    x = s * 0.095
    V = [((x, 0.27, 0.0), 0.058, 0.062), ((x, 0.13, 0.0), 0.056, 0.064), ((x, 0.05, 0.03), 0.055, 0.055),
         ((x, 0.045, -0.06), 0.052, 0.045), ((x, 0.04, -0.13), 0.045, 0.035)]
    E = [(0, 1), (1, 2), (1, 3), (3, 4)]
    b = skin_graph(f"boot_{n}", "boot", V, E, root=0, subdiv=2, k=1.25)
    deform(b, lambda p: Vector((p.x, max(p.y, 0.012), p.z)))
    paint(b, "rubber", lambda X, Y, Z: Y < 0.03)
    # laces
    for k in range(5):
        y = 0.24 - k * 0.03
        lace = box(f"lace_{n}_{k}", "dark", (x, y, -0.066 - k * 0.006), (0.05, 0.007, 0.01))
        b = join([b, lace], f"boot_{n}")
    return rigid(b, f"shin_{n}")


def build_head():
    hx, hy, hz = HEAD_PIVOT
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=16, radius=1.0)
    o = new_obj("head", bm, "face")

    def shape(p):
        # unit sphere -> skull; y up, face toward -z
        x, y, z = p.x, p.y, p.z
        q = Vector((x * 0.092, y * 0.118, z * 0.104))
        if y < 0:  # jaw narrows and comes forward
            t = -y
            q.x *= 1 - 0.2 * t * t
            q.z = q.z * (1 - 0.25 * t * t) - 0.012 * t
        if z < -0.3 and -0.1 < y < 0.45:  # flatter face plane
            q.z *= 0.93
        if z < -0.2 and 0.18 < y < 0.32:  # brow ridge
            q.z -= 0.006 * math.exp(-((abs(x) - 0.35) / 0.25) ** 2)
        if z < -0.5 and 0.0 < y < 0.22 and abs(x) < 0.55:  # eye sockets
            q.z += 0.009 * math.exp(-((abs(x) - 0.36) / 0.13) ** 2 - ((y - 0.12) / 0.08) ** 2)
        if z < -0.4 and -0.45 < y < -0.05:  # cheeks
            q.x *= 1 + 0.06 * math.exp(-((y + 0.12) / 0.12) ** 2)
        return q + Vector((hx, hy + 0.14, hz + 0.004))

    deform(o, shape)
    parts = [o]
    face = lambda *a: a  # noqa: E731

    # Nose: bridge and tip
    parts.append(tube("nose", "face", (0, hy + 0.166, -0.098), (0, hy + 0.122, -0.119), 0.011, 0.016, 10))
    parts.append(ellipsoid("nose_tip", "face", (0, hy + 0.119, -0.116), (0.014, 0.012, 0.012), 10, 6))
    for s in (-1, 1):
        parts.append(ellipsoid("nostril", "face", (s * 0.012, hy + 0.116, -0.11), (0.009, 0.007, 0.008), 8, 5))
        parts.append(ellipsoid("ear", "face", (s * 0.093, hy + 0.14, 0.005), (0.012, 0.027, 0.018), 10, 6))
        parts.append(ellipsoid("cheekbone", "face", (s * 0.05, hy + 0.128, -0.075), (0.022, 0.012, 0.012), 10, 6))
        e = (s * 0.033, hy + 0.152, -0.088)
        parts.append(ellipsoid("eye", "eye_white", e, (0.014, 0.009, 0.009), 12, 8))
        parts.append(ellipsoid("iris", "iris", (e[0], e[1], e[2] - 0.0075), (0.0055, 0.0055, 0.003), 10, 6))
        parts.append(ellipsoid("lid", "face", (e[0], e[1] + 0.006, e[2] + 0.001), (0.016, 0.006, 0.0105), 12, 6))
        parts.append(box("brow", "hair", (s * 0.035, hy + 0.172, -0.1), (0.034, 0.008, 0.012), 0.003))
        parts.append(box("sideburn", "hair", (s * 0.089, hy + 0.165, -0.02), (0.012, 0.04, 0.03), 0.004))
    parts.append(ellipsoid("lip_top", "lips", (0, hy + 0.097, -0.097), (0.017, 0.0035, 0.006), 12, 6))
    parts.append(ellipsoid("lip_bottom", "lips", (0, hy + 0.0895, -0.095), (0.015, 0.0045, 0.0065), 12, 6))
    parts.append(ellipsoid("chin", "face", (0, hy + 0.07, -0.062), (0.034, 0.026, 0.024), 12, 8))
    head = join(parts, "head")
    return rigid(head, "head")


def head_piece(name, objs):
    o = join(objs, name) if len(objs) > 1 else objs[0]
    o.name = name
    return rigid(o, "head")


def build_headgear():
    hx, hy, hz = HEAD_PIVOT
    out = []
    # Short hair (always on; hats cover it)
    hair = ellipsoid("hair_short", "hair", (0, hy + 0.168, 0.024), (0.099, 0.09, 0.101), 20, 12)
    deform(hair, lambda p: p if p.y > hy + 0.13 or p.z > 0 else Vector((p.x, max(p.y, hy + 0.13), p.z)))
    out.append(head_piece("hair_short", [hair]))

    # Helmet shell
    def helmet_shell():
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=28, v_segments=16, radius=1.0)
        # Cut higher at the brow than at the back and sides, so the eyes stay clear
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < (0.02 if v.co.y > 0.55 else -0.3)], context="VERTS")
        o = new_obj("helmet", bm, "helmet")
        deform(o, lambda p: Vector((p.x * 0.127, hy + 0.165 + p.y * 0.13, p.z * 0.137 + 0.004)))
        sol = o.modifiers.new("solid", "SOLIDIFY")
        sol.thickness = 0.008
        bev = o.modifiers.new("subd", "SUBSURF")
        bev.levels = 1
        apply_mods(o)
        smooth(o)
        return o

    parts = [helmet_shell(),
             ring("band", "cloth", hy + 0.195, 0.127, 0.137, 0.016, 0.003),
             box("shroud", "metal_dark", (0, hy + 0.255, -0.115), (0.05, 0.032, 0.02), 0.004),
             box("counterweight", "gear", (0, hy + 0.24, 0.12), (0.07, 0.05, 0.03), 0.006),
             box("ir_patch", "cloth", (0, hy + 0.29, 0.06), (0.04, 0.004, 0.03))]
    for s in (-1, 1):
        parts.append(box("rail", "metal_dark", (s * 0.124, hy + 0.205, 0.005), (0.012, 0.018, 0.13), 0.003))
        parts.append(tube("strap", "gear", (s * 0.112, hy + 0.15, 0.01), (s * 0.05, hy + 0.05, -0.06), 0.006, 0.006, 6))
    out.append(head_piece("hg_helmet", parts))

    parts = [ring("goggle_strap", "gear", hy + 0.224, 0.12, 0.13, 0.018, 0.004)]
    for s in (-1, 1):
        parts.append(tube("goggle", "metal_dark", (s * 0.04, hy + 0.225, -0.125), (s * 0.04, hy + 0.228, -0.146), 0.024, 0.022, 14))
        parts.append(tube("goggle_lens", "lens", (s * 0.04, hy + 0.228, -0.146), (s * 0.04, hy + 0.2285, -0.149), 0.019, 0.019, 14))
    out.append(head_piece("acc_goggles", parts))

    parts = []
    for s in (-1, 1):
        parts.append(tube("cup", "gear2", (s * 0.094, hy + 0.14, 0.005), (s * 0.126, hy + 0.14, 0.005), 0.042, 0.038, 16))
        parts.append(tube("cup_cap", "dark", (s * 0.126, hy + 0.14, 0.005), (s * 0.131, hy + 0.14, 0.005), 0.03, 0.026, 16))
    parts.append(tube("mic", "dark", (-0.115, hy + 0.12, -0.02), (-0.07, hy + 0.095, -0.095), 0.004, 0.004, 6))
    parts.append(ellipsoid("mic_head", "dark", (-0.065, hy + 0.094, -0.1), (0.01, 0.01, 0.012), 8, 6))
    out.append(head_piece("acc_headset", parts))

    # Beanie
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=14, radius=1.0)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.1], context="VERTS")
    b = new_obj("beanie", bm, "beanie")
    deform(b, lambda p: Vector((p.x * 0.106, hy + 0.16 + max(p.y, -0.1) * 0.13, p.z * 0.116 + 0.006)))
    smooth(b)
    out.append(head_piece("hg_beanie", [b, ring("fold", "beanie", hy + 0.165, 0.108, 0.118, 0.04, 0.006, dz=0.006)]))

    # Boonie hat: crown, band and a soft brim
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=24, radius1=1.0, radius2=0.86, depth=1.0)
    c = new_obj("crown", bm, "boonie")
    deform(c, lambda p: Vector((p.x * 0.106, hy + 0.225 + p.y * 0.09, p.z * 0.116 + 0.005)))
    bev = c.modifiers.new("subd", "SUBSURF")
    bev.levels = 1
    apply_mods(c)
    smooth(c)
    bm = bmesh.new()
    rows = []
    for k, (r, yy) in enumerate([(1.0, 0.0), (1.65, -0.018)]):
        rows.append([bm.verts.new(G(math.cos(t) * 0.106 * r, hy + 0.18 + yy, math.sin(t) * 0.116 * r + 0.005))
                     for t in (2 * math.pi * i / 32 for i in range(32))])
    for i in range(32):
        j = (i + 1) % 32
        bm.faces.new((rows[0][i], rows[0][j], rows[1][j], rows[1][i]))
    brim = new_obj("brim", bm, "boonie")
    sol = brim.modifiers.new("solid", "SOLIDIFY")
    sol.thickness = 0.006
    apply_mods(brim)
    smooth(brim)
    out.append(head_piece("hg_boonie", [c, brim, ring("band", "cloth", hy + 0.19, 0.107, 0.117, 0.016, 0.003, dz=0.005)]))

    # Hard hat
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=28, v_segments=14, radius=1.0)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < -0.05], context="VERTS")
    hh = new_obj("hardhat", bm, "hardhat")
    deform(hh, lambda p: Vector((p.x * 0.12, hy + 0.17 + max(p.y, -0.05) * 0.13, p.z * 0.13)))
    sol = hh.modifiers.new("solid", "SOLIDIFY")
    sol.thickness = 0.006
    apply_mods(hh)
    smooth(hh)
    parts = [hh, ring("rim", "hardhat", hy + 0.163, 0.13, 0.142, 0.01, 0.006, dz=-0.008),
             box("ridge", "hardhat", (0, hy + 0.292, 0), (0.03, 0.02, 0.22), 0.008),
             box("peak", "hardhat", (0, hy + 0.168, -0.15), (0.17, 0.012, 0.06), 0.005),
             ring("stripe", "cloth", hy + 0.18, 0.121, 0.131, 0.014, 0.003)]
    for s in (-1, 1):
        parts.append(box("ridge_side", "hardhat", (s * 0.045, hy + 0.28, 0), (0.012, 0.018, 0.2), 0.005))
    out.append(head_piece("hg_hardhat", parts))

    # Glasses
    parts = [box("frame", "metal_dark", (0, hy + 0.162, -0.11), (0.12, 0.006, 0.008), 0.002)]
    for s in (-1, 1):
        parts.append(ellipsoid("lens", "lens", (s * 0.034, hy + 0.152, -0.11), (0.025, 0.012, 0.004), 12, 6))
        parts.append(tube("temple", "metal_dark", (s * 0.06, hy + 0.16, -0.106), (s * 0.095, hy + 0.155, -0.01), 0.003, 0.003, 5))
    out.append(head_piece("acc_glasses", parts))

    # Facial hair
    out.append(head_piece("fh_moustache", [ellipsoid("moustache", "hair", (0, hy + 0.104, -0.106), (0.03, 0.007, 0.009), 12, 6)]))
    out.append(head_piece("fh_beard", [ellipsoid("moustache", "hair", (0, hy + 0.104, -0.106), (0.031, 0.007, 0.009), 12, 6),
                                       ellipsoid("tuft", "hair", (0, hy + 0.064, -0.08), (0.028, 0.024, 0.016), 12, 8)]))
    return out


# ───────────────────────────── kit ─────────────────────────────

def build_soldier_kit():
    out = []
    # Plate carrier: front and back plates, cummerbund, shoulder straps, pouches
    parts = [box("front_plate", "gear", (0, 1.29, -0.128), (0.32, 0.33, 0.05), 0.015),
             box("back_plate", "gear", (0, 1.3, 0.126), (0.32, 0.36, 0.05), 0.015),
             ring("cummerbund", "gear", 1.19, 0.205, 0.14, 0.15, 0.01)]
    for s in (-1, 1):
        parts.append(box("strap", "gear", (s * 0.105, 1.47, 0), (0.07, 0.035, 0.27), 0.012))
        parts.append(box("buckle", "metal_dark", (s * 0.15, 1.38, -0.155), (0.022, 0.03, 0.012), 0.003))
    for k in (-1, 0, 1):
        parts.append(box("mag_pouch", "gear2", (k * 0.098, 1.18, -0.172), (0.082, 0.13, 0.045), 0.012))
        parts.append(box("pouch_top", "gear", (k * 0.098, 1.25, -0.172), (0.086, 0.018, 0.05), 0.006))
    parts += [box("admin", "gear2", (0, 1.37, -0.162), (0.2, 0.075, 0.03), 0.01),
              box("patch", "cloth", (-0.07, 1.39, -0.179), (0.07, 0.045, 0.004)),
              box("name_tape", "gear2", (0.06, 1.4, -0.178), (0.08, 0.02, 0.004)),
              tube("tourniquet", "dark", (0.14, 1.42, -0.16), (0.14, 1.28, -0.17), 0.016, 0.016, 10),
              box("tq_tab", "tourniquet", (0.14, 1.43, -0.163), (0.03, 0.02, 0.012), 0.003),
              box("hydration", "gear2", (0, 1.3, 0.17), (0.25, 0.3, 0.06), 0.02),
              box("radio", "gear2", (-0.205, 1.28, -0.02), (0.05, 0.14, 0.07), 0.008),
              tube("antenna", "metal_dark", (-0.205, 1.35, -0.02), (-0.215, 1.72, 0.02), 0.005, 0.003, 6),
              tube("ptt", "dark", (-0.2, 1.32, -0.05), (-0.09, 1.46, -0.12), 0.006, 0.006, 6)]
    out.append(auto(join(parts, "kit_carrier")))

    # Belt with pouches and a canteen
    parts = [ring("belt", "gear", 1.0, 0.162, 0.115, 0.06, 0.012),
             box("buckle", "metal", (0, 1.0, -0.13), (0.05, 0.042, 0.012), 0.003),
             tube("canteen", "gear2", (0.12, 0.88, 0.11), (0.12, 1.02, 0.11), 0.04, 0.04, 14),
             box("dump", "gear2", (-0.1, 0.94, 0.125), (0.1, 0.12, 0.05), 0.015),
             box("ifak", "tourniquet", (-0.175, 0.96, 0.0), (0.03, 0.09, 0.035), 0.005)]
    for s in (-1, 1):
        parts.append(box("pistol_mag", "gear2", (s * 0.13, 0.96, -0.11), (0.06, 0.1, 0.045), 0.01))
    out.append(auto(join(parts, "kit_belt")))

    # Knee and elbow pads (rigid to shins / forearms)
    for s, n in ((-1, "l"), (1, "r")):
        out.append(rigid(join([ellipsoid("knee", "gear2", (s * 0.095, 0.5, -0.06), (0.058, 0.07, 0.03), 14, 10),
                               ring("knee_strap", "gear", 0.47, 0.066, 0.068, 0.014, 0.004)], f"kit_knee_{n}"), f"shin_{n}"))
        out.append(rigid(ellipsoid(f"kit_elbow_{n}", "gear2", (s * 0.235, 1.15, 0.042), (0.045, 0.055, 0.025), 12, 8), f"forearm_{n}"))
        out.append(rigid(box(f"kit_thigh_{n}", "gear2", (s * 0.175, 0.72, -0.005), (0.04, 0.13, 0.12), 0.012), f"thigh_{n}"))
        out.append(rigid(box(f"kit_patch_{n}", "cloth", (s * 0.302, 1.37, 0), (0.008, 0.05, 0.07)), f"upper_arm_{n}"))
    out.append(rigid(ring("kit_armband", "cloth", 1.29, 0.065, 0.063, 0.05, 0.004), "upper_arm_l"))
    # The ring above is centred on x=0; move it onto the left arm
    arm = COL.objects["kit_armband"]
    for v in arm.data.vertices:
        v.co.x -= 0.235

    # Shemagh round the neck with the knot in front
    parts = [ring("wrap", "shemagh", 1.555, 0.098, 0.088, 0.05, 0.018),
             ring("wrap2", "shemagh", 1.59, 0.088, 0.08, 0.03, 0.014, dz=-0.004),
             ellipsoid("knot", "shemagh", (0.02, 1.5, -0.1), (0.05, 0.04, 0.03), 12, 8),
             box("tail", "shemagh", (0.02, 1.43, -0.11), (0.07, 0.12, 0.02), 0.008)]
    out.append(auto(join(parts, "acc_scarf")))

    # Rolled sleeve cuffs (shown with bare forearms)
    for s, n in ((-1, "l"), (1, "r")):
        c = ring(f"acc_cuff_{n}", "uniform", 1.1, 0.054, 0.052, 0.06, 0.01)
        for v in c.data.vertices:
            v.co.x += s * 0.235
        out.append(rigid(c, f"forearm_{n}"))
    return out


def build_builder_kit():
    out = []
    # Hi-vis vest: a shell round the chest, reflective bands, pockets, zip
    parts = [ring("vest", "hivis", 1.3, 0.193, 0.132, 0.36, 0.01)]
    for y in (1.18, 1.32):
        parts.append(ring("stripe", "reflect", y, 0.205, 0.143, 0.035, 0.004))
    for s in (-1, 1):
        parts.append(box("shoulder", "hivis", (s * 0.115, 1.47, 0), (0.08, 0.025, 0.26), 0.008))
        parts.append(box("pocket", "hivis", (s * 0.1, 1.17, -0.148), (0.09, 0.08, 0.014), 0.004))
    parts += [box("zip", "metal_dark", (0, 1.3, -0.146), (0.008, 0.36, 0.006)),
              box("badge", "cloth", (-0.09, 1.39, -0.148), (0.07, 0.04, 0.004)),
              box("chest_pocket", "dark", (0.09, 1.37, -0.146), (0.07, 0.07, 0.008)),
              tube("pencil", "metal", (0.11, 1.39, -0.152), (0.11, 1.45, -0.152), 0.006, 0.006, 6)]
    out.append(auto(join(parts, "kit_vest")))

    # Tool belt: leather, pouches with nails, tape measure, hammer loop
    parts = [ring("belt", "leather", 1.0, 0.163, 0.116, 0.07, 0.012)]
    for s in (-1, 1):
        parts.append(box("pouch", "leather", (s * 0.165, 0.93, -0.05), (0.06, 0.15, 0.12), 0.015))
        for k in range(4):
            parts.append(tube("nail", "steel", (s * (0.16 + 0.01 * (k % 2)), 1.0, -0.075 + k * 0.018),
                              (s * (0.165 + 0.01 * (k % 2)), 1.05, -0.073 + k * 0.018), 0.003, 0.003, 4))
    parts += [tube("tape", "hardhat", (0.12, 0.96, 0.1), (0.12, 1.02, 0.1), 0.035, 0.035, 14),
              tube("loop", "metal_dark", (-0.15, 0.98, 0.09), (-0.15, 1.0, 0.09), 0.03, 0.03, 12)]
    out.append(auto(join(parts, "kit_toolbelt")))
    for s, n in ((-1, "l"), (1, "r")):
        out.append(rigid(ellipsoid(f"kit_bknee_{n}", "leather", (s * 0.095, 0.5, -0.06), (0.058, 0.07, 0.03), 14, 10), f"shin_{n}"))
        out.append(rigid(ring(f"kit_glovecuff_{n}", "hivis", 0.915, 0.05, 0.046, 0.025, 0.004), f"forearm_{n}"))
        cuff = COL.objects[f"kit_glovecuff_{n}"]
        for v in cuff.data.vertices:
            v.co.x += s * 0.235
    out.append(rigid(ring("kit_reflect_arm", "reflect", 1.25, 0.058, 0.056, 0.03, 0.004), "upper_arm_r"))
    arm = COL.objects["kit_reflect_arm"]
    for v in arm.data.vertices:
        v.co.x += 0.235
    return out


# ───────────────────────────── build ─────────────────────────────

build_body()
for s, n in ((-1, "l"), (1, "r")):
    build_hand(s, n)
    build_boot(s, n)
build_head()
build_headgear()
build_soldier_kit()
build_builder_kit()


def store_rest_position(obj, offset):
    """UV0 = (x, y), UV1 = (z, 0) of the rest position in Godot space (minus offset)."""
    me = obj.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    uv0 = me.uv_layers.new(name="rest_xy")
    uv1 = me.uv_layers.new(name="rest_z")
    for loop in me.loops:
        co = obj.matrix_world @ me.vertices[loop.vertex_index].co
        gx, gy, gz = co.x - offset[0], co.z - offset[1], -co.y - offset[2]
        uv0.data[loop.index].uv = (gx, gy)
        uv1.data[loop.index].uv = (gz, 0.0)


# Skin everything to the rig
for obj, kind in PARTS:
    store_rest_position(obj, HEAD_PIVOT if kind == "head" else (0, 0, 0))
    activate(obj)
    rig.select_set(True)
    bpy.context.view_layer.objects.active = rig
    if kind == "auto":
        bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    else:
        bpy.ops.object.parent_set(type="ARMATURE_NAME")
        for vg in obj.vertex_groups:
            if vg.name != kind:
                obj.vertex_groups.remove(vg)
        obj.vertex_groups[kind].add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")

tris = sum(len(o.data.polygons) for o, _ in PARTS)
print(f"figure: {len(PARTS)} parts, {tris} faces")

bpy.ops.export_scene.gltf(
    filepath=OUT, export_format="GLB", use_selection=False, export_apply=False,
    export_texcoords=True, export_normals=True, export_materials="PLACEHOLDER" if False else "EXPORT",
    export_skins=True, export_animations=False, export_yup=True,
)
print("exported", OUT)
