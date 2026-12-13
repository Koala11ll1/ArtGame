"""
Small modelling kit for the headless Blender scripts that build hard-surface props (weapons, castle details).

Coordinates are written in Godot space (Y up, forward is -Z); G() converts to Blender. Material names are
slots: the game swaps them for its own materials (Materials.All). UVs are box-projected in metres, like the
game's MeshBuilder, so the plank, stone and worn-paint shaders keep their scale.
"""
import math

import bmesh
import bpy
from mathutils import Matrix, Vector

PLACEHOLDER = {
    "metal": (0.2, 0.23, 0.15), "metal_dark": (0.08, 0.08, 0.08), "metal_tan": (0.33, 0.3, 0.2), "steel": (0.45, 0.45, 0.46),
    "rubber": (0.04, 0.04, 0.04), "wood": (0.26, 0.17, 0.1), "wood_dark": (0.15, 0.1, 0.06), "brass": (0.55, 0.42, 0.18),
    "dark": (0.01, 0.01, 0.01), "rocket_tip": (0.45, 0.08, 0.05), "sandbag": (0.36, 0.31, 0.21), "lens": (0.02, 0.02, 0.03),
    "canvas": (0.3, 0.28, 0.19), "rope": (0.4, 0.33, 0.2),
}
_mats = {}


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _mats.clear()


def G(x, y, z):
    """Godot (x, y, z) -> Blender (x, -z, y)."""
    return Vector((x, -z, y))


def mat(name):
    if name not in _mats:
        m = bpy.data.materials.get(name) or bpy.data.materials.new(name)
        c = PLACEHOLDER.get(name, (0.5, 0.5, 0.5))
        m.diffuse_color = (*c, 1.0)
        _mats[name] = m
    return _mats[name]


def activate(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj


def new_obj(name, bm, material):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(obj)
    obj.data.materials.append(mat(material))
    return obj


def apply_mods(obj):
    activate(obj)
    for m in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=m.name)


def shade(obj, angle=35):
    """Smooth shading with hard edges above `angle` degrees (hard-surface look)."""
    for p in obj.data.polygons:
        p.use_smooth = True
    me = obj.data
    if hasattr(me, "use_auto_smooth"):
        me.use_auto_smooth = True
        me.auto_smooth_angle = math.radians(angle)
    else:  # Blender 4.1+
        activate(obj)
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(angle))
    return obj


def bevel(obj, width, segments=2, angle=40):
    b = obj.modifiers.new("bevel", "BEVEL")
    b.width = width
    b.segments = segments
    b.limit_method = "ANGLE"
    b.angle_limit = math.radians(angle)
    apply_mods(obj)
    return obj


def _transform(bm, m):
    bmesh.ops.transform(bm, matrix=m, verts=bm.verts)


def _godot_frame(center, yaw=0.0, pitch=0.0, roll=0.0):
    """Matrix placing a Godot-space local frame (rotations in radians: Y, then X, then Z) into Blender space."""
    to_b = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))
    rot = Matrix.Rotation(yaw, 4, "Y") @ Matrix.Rotation(pitch, 4, "X") @ Matrix.Rotation(roll, 4, "Z")
    return Matrix.Translation(G(*center)) @ to_b @ rot @ to_b.inverted()


def box(name, material, c, size, bev=0.0, yaw=0.0, pitch=0.0, roll=0.0, seg=2):
    """Box centred at c with size (x, y, z), optionally rotated (Godot axes) and bevelled."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector((size[0], size[2], size[1])), verts=bm.verts)
    _transform(bm, _godot_frame(c, yaw, pitch, roll))
    o = new_obj(name, bm, material)
    if bev > 0:
        bevel(o, bev, seg)
    return shade(o)


def tube(name, material, a, b, r0, r1=None, seg=16, caps=True):
    """Cylinder (or cone) from Godot point a to b."""
    r1 = r0 if r1 is None else r1
    pa, pb = G(*a), G(*b)
    d = pb - pa
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=seg, radius1=r0, radius2=r1, depth=d.length)
    rot = d.to_track_quat("Z", "Y").to_matrix().to_4x4()
    _transform(bm, Matrix.Translation((pa + pb) / 2) @ rot)
    return shade(new_obj(name, bm, material))


def lathe(name, material, profile, center=(0, 0, 0), axis=(0, 0, -1), seg=24, close=True, loop=False, angle=40):
    """
    Surface of revolution. profile: [(r, h), ...] where h runs along `axis` from `center` (Godot space).
    loop joins the last point back to the first (a closed cross-section such as a tyre or a hollow tube);
    otherwise ends with r > 0 are capped when close is set. Points with r = 0 collapse onto the axis.
    """
    c = Vector(center)
    d = Vector(axis).normalized()
    u = d.cross(Vector((0, 1, 0)) if abs(d.y) < 0.9 else Vector((1, 0, 0))).normalized()
    v = d.cross(u).normalized()
    bm = bmesh.new()
    rings = []
    for r, h in profile:
        ring = []
        for i in range(seg):
            t = 2 * math.pi * i / seg
            p = c + d * h + (u * math.cos(t) + v * math.sin(t)) * r
            ring.append(bm.verts.new(G(p.x, p.y, p.z)))
        rings.append(ring)
    pairs = list(zip(rings, rings[1:]))
    if loop:
        pairs.append((rings[-1], rings[0]))
    for a, b in pairs:
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((a[i], a[j], b[j], b[i]))
    if close and not loop:
        for ring, (r, _) in ((rings[0], profile[0]), (rings[-1], profile[-1])):
            if r > 1e-6:
                bm.faces.new(ring)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return shade(new_obj(name, bm, material), angle)


def torus(name, material, center, axis, R, r, seg=24, sides=8):
    """Ring around `axis` through `center` (Godot space)."""
    prof = [(R + r * math.cos(t), r * math.sin(t)) for t in (2 * math.pi * k / sides for k in range(sides))]
    return lathe(name, material, prof, center, axis, seg, loop=True)


def join(objs, name):
    objs = [o for o in objs if o is not None]
    activate(objs[0])
    for o in objs[1:]:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = name
    o.data.name = name
    return o


def mirror_x(objs):
    """Copies of objects mirrored across x = 0 (Godot), for symmetric parts."""
    out = []
    for o in objs:
        c = o.copy()
        c.data = o.data.copy()
        bpy.context.scene.collection.objects.link(c)
        bm = bmesh.new()
        bm.from_mesh(c.data)
        for vtx in bm.verts:
            vtx.co.x = -vtx.co.x
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
        bm.to_mesh(c.data)
        bm.free()
        out.append(c)
    return out


def box_uv(obj, scale=1.0):
    """UVs in metres by box projection along each face's dominant axis (matches MeshBuilder)."""
    me = obj.data
    while me.uv_layers:
        me.uv_layers.remove(me.uv_layers[0])
    uv = me.uv_layers.new(name="uv")
    for p in me.polygons:
        n = p.normal
        ax = max(range(3), key=lambda k: abs(n[k]))
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            # Blender axes: x, y (= -Godot z), z (= Godot y)
            if ax == 0:
                uv.data[li].uv = (co.y * scale, co.z * scale)
            elif ax == 1:
                uv.data[li].uv = (co.x * scale, co.z * scale)
            else:
                uv.data[li].uv = (co.x * scale, co.y * scale)


def export(path, names):
    """Exports the named objects, each with UVs and normals; nothing else."""
    bpy.ops.object.select_all(action="DESELECT")
    for n in names:
        o = bpy.data.objects[n]
        box_uv(o)
        o.select_set(True)
    bpy.ops.export_scene.gltf(
        filepath=path, export_format="GLB", use_selection=True, export_apply=True,
        export_texcoords=True, export_normals=True, export_materials="EXPORT", export_yup=True,
    )
    tris = sum(len(bpy.data.objects[n].data.polygons) for n in names)
    print(f"exported {path}: {', '.join(names)} ({tris} faces)")
