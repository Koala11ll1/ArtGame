"""
Generates the tileable terrain textures: python3 tools/textures/terrain_textures.py [OUT_DIR]

For each ground type (grass, dirt, rock, forest floor) writes {name}_albedo.png (sRGB) and {name}_normal.png
(OpenGL convention, as Godot expects). Everything is built on a periodic canvas, so the textures tile without seams.
Deterministic: the same script gives the same pixels.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

N = 512
rng = np.random.default_rng(1944)


def spectral(beta, lo=1.0, hi=None):
    """Periodic noise with a 1/f^beta spectrum, normalised to 0..1."""
    fx = np.fft.fftfreq(N)[:, None] * N
    fy = np.fft.fftfreq(N)[None, :] * N
    f = np.sqrt(fx * fx + fy * fy)
    f[0, 0] = 1
    amp = 1.0 / f ** beta
    amp[f < lo] = 0
    if hi is not None:
        amp[f > hi] = 0
    phase = rng.uniform(0, 2 * np.pi, (N, N))
    field = np.real(np.fft.ifft2(amp * np.exp(1j * phase)))
    field -= field.min()
    return field / field.max()


def blur(a, r):
    """Periodic Gaussian blur through the FFT."""
    fx = np.fft.fftfreq(N)[:, None]
    fy = np.fft.fftfreq(N)[None, :]
    k = np.exp(-2 * (np.pi * r) ** 2 * (fx * fx + fy * fy))
    if a.ndim == 3:
        return np.stack([np.real(np.fft.ifft2(np.fft.fft2(a[..., c]) * k)) for c in range(a.shape[2])], -1)
    return np.real(np.fft.ifft2(np.fft.fft2(a) * k))


def wrapped_draw(fn):
    """Calls fn(draw, dx, dy) for the 9 offsets so shapes crossing an edge reappear on the other side."""
    def run(draw):
        for dx in (-N, 0, N):
            for dy in (-N, 0, N):
                fn(draw, dx, dy)
    return run


def layer(shapes, mode="L", fill_bg=0):
    """Draws shapes = [(kind, coords, value)] on a periodic canvas; returns a float array 0..1 (or RGB)."""
    img = Image.new(mode, (N, N), fill_bg)
    d = ImageDraw.Draw(img)
    for kind, pts, val, width in shapes:
        for dx in (-N, 0, N):
            for dy in (-N, 0, N):
                moved = [(x + dx, y + dy) for x, y in pts]
                if kind == "line":
                    d.line(moved, fill=val, width=width)
                elif kind == "ellipse":
                    d.ellipse([moved[0], moved[1]], fill=val)
                elif kind == "poly":
                    d.polygon(moved, fill=val)
    return np.asarray(img, dtype=np.float32) / 255.0


def normal_map(height, strength):
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * 0.5 * strength
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) * 0.5 * strength
    n = np.stack([-dx, dy, np.ones_like(height)], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    return n * 0.5 + 0.5


def save(out, name, albedo, height, strength):
    a = np.clip(albedo, 0, 1)
    Image.fromarray((a * 255 + 0.5).astype(np.uint8), "RGB").save(os.path.join(out, f"{name}_albedo.png"), optimize=True)
    n = normal_map(height, strength)
    Image.fromarray((n * 255 + 0.5).astype(np.uint8), "RGB").save(os.path.join(out, f"{name}_normal.png"), optimize=True)
    print(f"{name}: mean albedo {a.reshape(-1, 3).mean(0).round(3)}")


def mix(a, b, t):
    t = t[..., None] if t.ndim == 2 else t
    return a * (1 - t) + b * t


def col(rgb):
    return np.array(rgb, dtype=np.float32)[None, None, :]


# ─────────────── grass: 4 m tile, dense blades over dark soil ───────────────

def grass(out):
    soil = spectral(1.6)
    base = mix(col([0.14, 0.12, 0.08]), col([0.2, 0.17, 0.11]), soil)
    blades = []
    tones = []
    for _ in range(9000):
        x, y = rng.uniform(0, N, 2)
        ang = rng.normal(-np.pi / 2, 0.55)
        length = rng.uniform(6, 20)
        bend = rng.normal(0, 0.25)
        pts = [(x, y)]
        for k in range(1, 4):
            a = ang + bend * k / 3
            px, py = pts[-1]
            pts.append((px + np.cos(a) * length / 3, py + np.sin(a) * length / 3))
        v = int(rng.uniform(90, 255))
        blades.append(("line", pts, v, int(rng.choice([1, 1, 2]))))
        tones.append(v)
    h = layer(blades)
    patch = spectral(1.8)
    dry = spectral(1.4)
    green = mix(col([0.2, 0.3, 0.1]), col([0.3, 0.38, 0.14]), patch)
    green = mix(green, col([0.42, 0.4, 0.2]), np.clip((dry - 0.55) * 2.5, 0, 1))
    shade = (0.55 + 0.45 * h)[..., None]
    albedo = mix(base, green * shade, np.clip(h * 1.6, 0, 1))
    # Tiny flowers and seed heads
    dots = [("ellipse", [(x - 1, y - 1), (x + 1, y + 1)], 255, 0) for x, y in rng.uniform(0, N, (90, 2))]
    flowers = layer(dots)
    albedo = mix(albedo, col([0.6, 0.58, 0.42]), flowers * 0.7)
    height = blur(h, 0.7) + soil * 0.3
    save(out, "grass", albedo, height, 6.0)


# ─────────────── dirt: 3 m tile, pebbles, ruts and cracks ───────────────

def dirt(out):
    base_n = spectral(1.5)
    fine = spectral(0.9, lo=20)
    albedo = mix(col([0.3, 0.24, 0.17]), col([0.42, 0.34, 0.25]), base_n) * (0.85 + 0.3 * fine)[..., None]
    pebbles = []
    for _ in range(380):
        x, y = rng.uniform(0, N, 2)
        r = rng.uniform(1.5, 6) * (rng.random() ** 1.5 * 1.6 + 0.4)
        k = rng.integers(6, 10)
        pts = [(x + np.cos(t) * r * rng.uniform(0.7, 1.2), y + np.sin(t) * r * rng.uniform(0.7, 1.2))
               for t in np.linspace(0, 2 * np.pi, k, endpoint=False)]
        pebbles.append(("poly", pts, int(rng.uniform(120, 255)), 0))
    p = layer(pebbles)
    pmask = (p > 0).astype(np.float32)
    pcol = mix(col([0.3, 0.27, 0.22]), col([0.46, 0.42, 0.36]), p)
    albedo = mix(albedo, pcol * (0.8 + 0.3 * fine)[..., None], pmask)
    # Dry cracks along ridges of a noise field
    ridge = 1 - np.abs(spectral(1.3, lo=3) * 2 - 1)
    crack = np.clip((ridge - 0.95) * 18, 0, 1) * blur((spectral(1.2) > 0.5).astype(np.float32), 3)
    albedo *= (1 - 0.55 * crack)[..., None]
    height = base_n * 0.6 + fine * 0.25 + blur(pmask * (0.5 + 0.5 * p), 1.2) * 1.2 - crack * 0.4
    save(out, "dirt", albedo, height, 9.0)


# ─────────────── rock: 6 m tile, layered stone with fractures and lichen ───────────────

def rock(out):
    big = spectral(2.0)
    mid = spectral(1.4, lo=4)
    fine = spectral(0.8, lo=30)
    yy = np.arange(N)[:, None] / N
    strata = np.sin((yy * 9 + big * 2.2) * 2 * np.pi) * 0.5 + 0.5
    tone = 0.55 * big + 0.25 * strata + 0.2 * mid
    albedo = mix(col([0.3, 0.3, 0.3]), col([0.55, 0.53, 0.5]), tone) * (0.85 + 0.25 * fine)[..., None]
    ridge = 1 - np.abs(blur(spectral(1.6, lo=2), 1.5) * 2 - 1)
    crack = np.clip((ridge - 0.95) * 14, 0, 1)
    ridge2 = 1 - np.abs(blur(spectral(1.4, lo=6), 1.0) * 2 - 1)
    crack2 = np.clip((ridge2 - 0.975) * 20, 0, 1) * 0.5
    cracks = np.maximum(crack, crack2)
    albedo *= (1 - 0.6 * cracks)[..., None]
    lichen = np.clip((spectral(1.6) - 0.62) * 6, 0, 1) * np.clip((fine - 0.35) * 4, 0, 1)
    albedo = mix(albedo, col([0.5, 0.52, 0.36]), lichen * 0.6)
    moss = np.clip((spectral(1.8) - 0.7) * 5, 0, 1)
    albedo = mix(albedo, col([0.16, 0.22, 0.09]), moss * 0.7)
    height = big * 1.6 + strata * 0.4 + mid * 0.6 + fine * 0.2 - cracks * 0.9
    save(out, "rock", albedo, height, 7.0)


# ─────────────── forest floor: 3 m tile, fallen leaves, needles and twigs ───────────────

def forest(out):
    soil = spectral(1.5)
    albedo = mix(col([0.13, 0.1, 0.07]), col([0.2, 0.15, 0.1]), soil)
    height = soil * 0.3
    leaf_cols = [[0.36, 0.22, 0.1], [0.3, 0.2, 0.1], [0.42, 0.3, 0.13], [0.24, 0.16, 0.09], [0.3, 0.27, 0.12]]
    for layer_i in range(3):
        img = Image.new("RGB", (N, N), (0, 0, 0))
        mask = Image.new("L", (N, N), 0)
        d, dm = ImageDraw.Draw(img), ImageDraw.Draw(mask)
        for _ in range(700):
            x, y = rng.uniform(0, N, 2)
            r = rng.uniform(5, 11)
            a = rng.uniform(0, np.pi)
            w = r * rng.uniform(0.4, 0.6)
            pts = []
            for t in np.linspace(0, 2 * np.pi, 10, endpoint=False):
                ex, ey = np.cos(t) * r, np.sin(t) * w * (1 - 0.3 * np.cos(t))
                pts.append((x + ex * np.cos(a) - ey * np.sin(a), y + ex * np.sin(a) + ey * np.cos(a)))
            c = np.array(leaf_cols[rng.integers(len(leaf_cols))]) * rng.uniform(0.75, 1.15)
            fill = tuple(int(v * 255) for v in np.clip(c, 0, 1))
            for dx in (-N, 0, N):
                for dy in (-N, 0, N):
                    moved = [(px + dx, py + dy) for px, py in pts]
                    d.polygon(moved, fill=fill)
                    dm.polygon(moved, fill=255)
        lc = np.asarray(img, dtype=np.float32) / 255
        lm = np.asarray(mask, dtype=np.float32) / 255
        albedo = mix(albedo * (1 - 0.35 * blur(lm, 2.0))[..., None], lc, lm)
        height = np.where(lm > 0, height * 0.3 + 0.4 + layer_i * 0.25, height)
    needles = []
    for _ in range(1600):
        x, y = rng.uniform(0, N, 2)
        a = rng.uniform(0, np.pi)
        ln = rng.uniform(5, 12)
        needles.append(("line", [(x, y), (x + np.cos(a) * ln, y + np.sin(a) * ln)], int(rng.uniform(140, 255)), 1))
    for _ in range(40):
        x, y = rng.uniform(0, N, 2)
        a = rng.uniform(0, np.pi)
        ln = rng.uniform(25, 70)
        needles.append(("line", [(x, y), (x + np.cos(a) * ln, y + np.sin(a) * ln)], 255, int(rng.integers(2, 4))))
    nd = layer(needles)
    albedo = mix(albedo, col([0.34, 0.25, 0.14]) * (0.7 + 0.3 * nd)[..., None], np.clip(nd * 1.5, 0, 1))
    height = height + nd * 0.5
    save(out, "forest", albedo, blur(height, 0.6), 7.0)


# ─────────────── sand: 4 m tile, wind ripples, grains and a few pebbles ───────────────

def sand(out):
    yy, xx = np.mgrid[0:N, 0:N] / N
    warp = spectral(1.8) * 1.6 + spectral(1.4, lo=3) * 0.4
    # Ripples: 23 crests across the tile, bent by the warp field; asymmetric profile (gentle windward, steep lee).
    phase = (yy * 23 + xx * 4 + warp * 3.0) % 1.0
    ripple = np.where(phase < 0.75, phase / 0.75, (1 - phase) / 0.25)
    ripple = blur(ripple, 0.8)
    big = spectral(1.7)
    grains = spectral(0.3, lo=60)
    albedo = mix(col([0.62, 0.5, 0.33]), col([0.74, 0.62, 0.43]), big)
    albedo *= (0.9 + 0.12 * ripple + 0.08 * grains)[..., None]
    dark = np.clip((spectral(1.5) - 0.6) * 3, 0, 1)
    albedo = mix(albedo, albedo * col([0.8, 0.72, 0.62]), dark * 0.6)
    pebbles = []
    for _ in range(60):
        x, y = rng.uniform(0, N, 2)
        r = rng.uniform(1.2, 3.5)
        pebbles.append(("ellipse", [(x - r, y - r * 0.8), (x + r, y + r * 0.8)], int(rng.uniform(140, 255)), 0))
    p = layer(pebbles)
    albedo = mix(albedo, col([0.4, 0.33, 0.25]) * (0.8 + 0.4 * p)[..., None], (p > 0).astype(np.float32))
    height = ripple * 0.8 + big * 0.5 + grains * 0.1 + blur(p, 1.0) * 0.8
    save(out, "sand", albedo, height, 6.0)


def cliff(out):
    # Warped bedding planes intersect a finer network of angular fractures.
    noise = np.random.default_rng(311)
    y, x = np.indices((N, N)) / N
    warp = blur(noise.normal(size=x.shape), 14) * 9
    grit = blur(noise.normal(size=x.shape), 1.2)
    beds = np.abs(np.sin(np.pi * (9*y + 2*x + warp + .1*grit)))
    seams = np.abs(np.sin(np.pi * (7*x - 3*y - warp*1.6)))
    cracks = np.exp(-10*np.minimum(beds, seams))
    chips = np.round(blur(noise.normal(size=x.shape), 5)*24)/5
    h = .46*beds + .24*seams - .44*cracks + .28*chips + .17*grit
    albedo = col([.51,.49,.46]) * (.72 + .72*h)[..., None]
    save(out, "cliff", albedo, blur(h, .85), 8.5)


if __name__ == "__main__":
    out = sys.argv[1] if len(sys.argv) > 1 else "game/assets/textures/terrain"
    os.makedirs(out, exist_ok=True)
    grass(out)
    dirt(out)
    rock(out)
    forest(out)
    sand(out)
    cliff(out)
