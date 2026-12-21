"""Flat shaded Y-up geometry. Palette entries are sRGB, GLB colors are linear."""
import json
import struct
from pathlib import Path

import numpy as np
from scipy.spatial import ConvexHull

ROOT = Path(__file__).resolve().parents[1] / "game/assets"
UP = np.array([0., 1., 0.])


def radial(angle):
    return np.array([np.cos(angle), 0., np.sin(angle)])


class Model:
    def __init__(self, seed):
        self.faces = []
        self.rng = np.random.default_rng(seed)

    def face(self, points, color, uv=None, gain=1):
        a, b, c = np.asarray(points)
        normal = np.cross(b-a, c-a)
        normal /= np.linalg.norm(normal)
        rgb = (np.array(list(bytes.fromhex(color))) / 255)**2.2
        shade = gain * self.rng.uniform(.91, 1.08) * (.66 if normal[1] < -.25 else 1)
        if uv is None:
            uv = [(8/256, .5)] * 3
        self.faces.extend((p, normal, rgb * shade, t) for p, t in zip(points, uv))

    def hull(self, points, color, moss=False, wear=False):
        points = np.asarray(points)
        hull = ConvexHull(points)
        for ids, (x, y, z, _) in zip(hull.simplices, hull.equations):
            a, b, c = points[ids]
            if np.cross(b-a, c-a) @ [x, y, z] < 0:
                b, c = c, b
            edge = wear and max(abs(x), abs(y), abs(z)) < .85
            self.face([a, b, c], "667044" if moss and y > .56 else color,
                      gain=1.65 if edge else 1)

    def tube(self, a, b, r, end, color, n=5, bark=False, cut=None):
        axis = np.subtract(b, a)
        length = np.linalg.norm(axis)
        axis = axis / length
        u = np.cross(axis, UP if abs(axis[1]) < .95 else radial(0))
        u /= np.linalg.norm(u)
        angles = np.arange(n)[:, None] * (2*np.pi/n)
        ring = np.cos(angles)*u + np.sin(angles)*np.cross(axis, u)
        lo, hi = a + ring*r, b + ring*end
        for i in range(n):
            j = (i+1) % n
            s, t = .07+.92*i/n, .07+.92*(i+1)/n
            v = length / 2
            self.face([lo[i], lo[j], hi[i]], color, [(s,0),(t,0),(s,v)] if bark else None)
            self.face([hi[i], lo[j], hi[j]], color, [(s,v),(t,0),(t,v)] if bark else None)
        for i in range(1, n-1):
            self.face(lo[[0,i+1,i]], cut or color)
            self.face(hi[[0,i,i+1]], cut or color, gain=1.25)

    def save(self, name, budget, tree=False, height=None, surfaces=None):
        count = len(self.faces)//3
        assert 0 < count <= budget, (name, count, budget)
        pos, normal, colors, uv = map(np.array, zip(*self.faces))
        if height:
            pos *= height / pos[:,1].max()
        data = bytearray()
        views, accessors = [], []

        def view(blob):
            views.append(dict(buffer=0, byteOffset=len(data), byteLength=len(blob)))
            data.extend(blob)
            data.extend(bytes(-len(data) % 4))
            return len(views)-1

        def attr(a):
            assert np.isfinite(a).all()
            accessors.append(dict(bufferView=view(a.astype('<f4').tobytes()), componentType=5126,
                                  count=len(a), type=f"VEC{a.shape[1]}",
                                  min=a.min(0).tolist(), max=a.max(0).tolist()))
            return len(accessors)-1

        attrs = {} if surfaces else dict(POSITION=attr(pos), NORMAL=attr(normal), COLOR_0=attr(colors))
        pbr = dict(roughnessFactor=.94, metallicFactor=0)
        doc = dict(asset=dict(version="2.0"), scene=0, scenes=[dict(nodes=[0])],
                   nodes=[dict(mesh=0, name=name)], accessors=accessors, bufferViews=views,
                   materials=[dict(pbrMetallicRoughness=pbr)],
                   meshes=[dict(name=name, primitives=[dict(attributes=attrs, material=0)])])
        out = ROOT / ("trees" if tree else "props/map")
        out.mkdir(exist_ok=True)
        if surfaces:
            # Base props use named materials and planar UVs for runtime mesh rebuilding.
            out = ROOT / "props"
            doc["materials"] = []
            primitives = doc["meshes"][0]["primitives"] = []
            start = 0
            for key, stop in surfaces:
                span = slice(start, stop)
                axis = np.abs(normal[span]).argmax(1)
                x, y, z = pos[span].T
                uv = np.column_stack((np.where(axis == 0, z, x), np.where(axis == 1, z, y)))
                attrs = dict(POSITION=attr(pos[span]), NORMAL=attr(normal[span]),
                             COLOR_0=attr(colors[span]), TEXCOORD_0=attr(uv))
                primitives.append(dict(attributes=attrs, material=len(primitives)))
                doc["materials"].append(dict(name=key, pbrMetallicRoughness=pbr))
                start = stop
            assert start == len(pos)
        if tree:
            attrs["TEXCOORD_0"] = attr(uv)
            png = view((out / "bark_albedo.png").read_bytes())
            doc.update(images=[dict(bufferView=png, mimeType="image/png")], textures=[dict(source=0)])
            pbr["baseColorTexture"] = dict(index=0)
        doc["buffers"] = [dict(byteLength=len(data))]
        meta = json.dumps(doc, separators=(',', ':')).encode()
        meta += b' ' * (-len(meta) % 4)
        header = struct.pack('<4s4I', b'glTF', 2, 28+len(meta)+len(data), len(meta), 0x4e4f534a)
        (out / (name+'.glb')).write_bytes(header + meta + struct.pack('<I4s', len(data), b'BIN\0') + data)
        print(name, count)
