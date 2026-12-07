"""Paints the battle backdrops of Atlantis, Hephaestia and the Abyss as pixel art.

Each is drawn at 480x270 and saved four times larger (1920x1080). The middle is kept dark
and plain: the enemy, the four squares and the player stand there. The bottom third is
under the hand of cards. Zeusonia keeps its hand-made city backdrop.

Needs Pillow and numpy. Deterministic: the same image every run.
    python tools/content/backgrounds.py <out folder>     # paint all three, for a look
"""
import math
import sys

import numpy as np
from PIL import Image

W, H, SCALE = 480, 270, 4
BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 - 0.5


def rgb(hex_color):
    return np.array([int(hex_color[i:i + 2], 16) for i in (1, 3, 5)], dtype=np.float32)


def gradient(stops):
    """Vertical gradient through (row fraction, colour) stops."""
    rows = np.linspace(0, 1, H)
    out = np.zeros((H, W, 3), np.float32)
    for c in range(3):
        out[:, :, c] = np.interp(rows, [s[0] for s in stops], [rgb(s[1])[c] for s in stops])[:, None]
    return out


def noise(rng, cell, octaves=3):
    """Smooth value noise in 0..1, coarsest feature about `cell` pixels wide."""
    total, weight, amp = np.zeros((H, W), np.float32), 0.0, 1.0
    for _ in range(octaves):
        small = rng.random((max(2, H // cell + 2), max(2, W // cell + 2))).astype(np.float32)
        big = Image.fromarray((small * 255).astype(np.uint8)).resize((W, H), Image.BICUBIC)
        total += np.asarray(big, np.float32) / 255 * amp
        weight += amp
        amp *= 0.5
        cell = max(2, cell // 2)
    return total / weight


def ridge(rng, base, rough, cell):
    """A skyline: for each column, the row where a silhouette starts."""
    small = rng.random(W // cell + 3)
    line = np.interp(np.arange(W), np.arange(len(small)) * cell, small)
    fine = rng.random(W)
    return (base + (line - 0.5) * rough + (fine - 0.5) * rough * 0.15).astype(int)


def fill_below(img, line, colour, blend=1.0):
    rows = np.arange(H)[:, None]
    mask = rows >= line[None, :]
    img[mask] = img[mask] * (1 - blend) + rgb(colour) * blend
    return mask


def fill_above(img, line, colour):
    rows = np.arange(H)[:, None]
    mask = rows <= line[None, :]
    img[mask] = rgb(colour)
    return mask


def rect(img, x0, y0, x1, y1, colour):
    x0, x1, y0, y1 = max(0, x0), min(W, x1), max(0, y0), min(H, y1)
    if x1 > x0 and y1 > y0:
        img[y0:y1, x0:x1] = rgb(colour)


def column(img, rng, x, top, bottom, width, body, light, dark, broken=True):
    """A fluted Greek column, lit from the left, its top broken off."""
    for i in range(width):
        shade = light if i < width * 0.25 else dark if i > width * 0.7 else body
        if i % 3 == 2:
            shade = dark
        cut = top + (int(rng.integers(0, 7)) if broken else 0)
        rect(img, x + i, cut, x + i + 1, bottom, shade)
    rect(img, x - 3, bottom - 5, x + width + 3, bottom, body)       # base
    rect(img, x - 3, bottom - 5, x + width + 3, bottom - 4, light)
    if not broken:
        rect(img, x - 3, top - 4, x + width + 3, top, body)         # capital
        rect(img, x - 3, top - 4, x + width + 3, top - 3, light)


def glow(img, cx, cy, radius, colour, strength):
    ys, xs = np.mgrid[0:H, 0:W]
    d = np.sqrt((xs - cx) ** 2 + ((ys - cy) * 1.6) ** 2) / radius
    a = np.clip(1 - d, 0, 1) ** 2 * strength
    img += rgb(colour)[None, None, :] * a[:, :, None]


def darken_stage(img, strength=0.5):
    """Dims the middle, where the fight is drawn, and the bottom, under the cards."""
    ys, xs = np.mgrid[0:H, 0:W]
    centre = np.exp(-(((xs - W / 2) / (W * 0.30)) ** 2 + ((ys - H * 0.42) / (H * 0.36)) ** 2))
    bottom = np.clip((ys - H * 0.62) / (H * 0.38), 0, 1)
    img *= (1 - strength * centre - 0.55 * bottom)[:, :, None]


def finish(img, levels=20):
    """Ordered dither to a small palette, then enlarge with hard pixels."""
    img = np.clip(img, 0, 255)
    step = 255.0 / (levels - 1)
    tile = np.tile(BAYER, (H // 4 + 1, W // 4 + 1))[:H, :W]
    img = np.round(img / step + tile[:, :, None]) * step
    out = Image.fromarray(np.clip(img, 0, 255).astype(np.uint8), 'RGB')
    return out.resize((W * SCALE, H * SCALE), Image.NEAREST)


def atlantis():
    rng = np.random.default_rng(11)
    img = gradient([(0, '#1f5a66'), (0.45, '#12383f'), (1, '#07181c')])
    # Light falling from the surface.
    ys, xs = np.mgrid[0:H, 0:W]
    for x0, width, power in [(70, 26, 0.20), (150, 14, 0.12), (300, 34, 0.18), (395, 12, 0.10)]:
        band = np.clip(1 - np.abs(xs - (x0 + ys * 0.35)) / width, 0, 1) * np.clip(1 - ys / (H * 0.75), 0, 1)
        img += rgb('#7fd6c8')[None, None, :] * (band * power)[:, :, None]
    # The drowned city, far off: domes and colonnades.
    far = ridge(rng, 150, 26, 40)
    for cx, r in [(110, 26), (215, 18), (345, 30), (430, 20)]:
        dome = (150 - np.sqrt(np.clip(r * r - (np.arange(W) - cx) ** 2, 0, None)) * 0.8).astype(int)
        far = np.minimum(far, np.where(np.abs(np.arange(W) - cx) < r, dome, 999))
    fill_below(img, far, '#0f3138', 0.85)
    for x in range(20, W, 37):
        rect(img, x, int(far[x]) - 18, x + 4, int(far[x]) + 2, '#12393f')
    # Sea floor.
    floor = ridge(rng, 196, 10, 60)
    fill_below(img, floor, '#0a2327')
    img[np.arange(H)[:, None] >= floor[None, :]] += (noise(rng, 24)[np.arange(H)[:, None] >= floor[None, :]] - 0.5)[:, None] * 14
    # Ruins at the edges.
    for x, top, width in [(18, 60, 20), (58, 104, 16), (410, 78, 20), (448, 40, 22)]:
        column(img, rng, x, top, 204, width, '#2c6a6c', '#4a9a92', '#163f44')
    rect(img, 10, 52, 86, 62, '#2c6a6c')                 # a fallen lintel, still resting on two columns
    rect(img, 10, 52, 86, 54, '#4a9a92')
    # Coral and kelp.
    for cx, colour, tall in [(96, '#b4586a', 26), (118, '#c9774f', 18), (380, '#b4586a', 30), (360, '#8d4a78', 16), (34, '#c9774f', 14)]:
        for branch in range(7):
            x, y = cx + int(rng.integers(-8, 9)), 205
            for _ in range(int(tall * rng.uniform(0.5, 1))):
                rect(img, x, y, x + 2, y + 1, colour)
                y -= 1
                x += int(rng.integers(-1, 2))
    for x in list(range(132, 150, 6)) + list(range(328, 346, 6)):
        for y in range(206, 150 + int(rng.integers(0, 20)), -1):
            sway = int(math.sin(y * 0.22 + x) * 2)
            rect(img, x + sway, y, x + sway + 2, y + 1, '#1f6b4f')
    darken_stage(img, 0.45)
    return finish(img)


def hephaestia():
    rng = np.random.default_rng(23)
    img = gradient([(0, '#170c0b'), (0.45, '#3a1610'), (0.62, '#6b2412'), (1, '#0e0706')])
    # Heat rising from the lava far below.
    glow(img, W * 0.5, H * 0.60, 260, '#ff7a1e', 0.42)
    smoke = noise(rng, 60)
    img *= (0.72 + smoke * 0.5)[:, :, None]
    # The far wall of the crater, with lava running down it.
    far = ridge(rng, 128, 44, 46)
    fill_below(img, far, '#2a100c', 0.9)
    for x in [86, 171, 262, 318, 402]:
        y = int(far[x]) + 2
        while y < 178:
            rect(img, x, y, x + 2, y + 1, '#ffb347' if rng.random() < 0.25 else '#f0601a')
            y += 1
            x += int(rng.integers(-1, 2))
    # The lava lake.
    lake = np.full(W, 168)
    fill_below(img, lake, '#d9480f')
    for y in range(169, 190):
        for x in range(0, W, 2):
            if rng.random() < 0.20:
                rect(img, x, y, x + int(rng.integers(2, 9)), y + 1, '#ffb347' if rng.random() < 0.4 else '#8f2a0c')
    img[168:192] *= 0.62                                           # the fight stands in front of it
    # The basalt floor of the forge, in front of the lake.
    floor = ridge(rng, 190, 6, 50)
    fill_below(img, floor, '#150b0a')
    rows = np.arange(H)[:, None] >= floor[None, :]
    img[rows] += (noise(rng, 20)[rows] - 0.5)[:, None] * 12
    for x in range(8, W, 46):                                     # cracks with a little fire in them
        y = int(floor[x]) + 6 + int(rng.integers(0, 30))
        for _ in range(int(rng.integers(8, 26))):
            rect(img, x, y, x + 1, y + 1, '#8f2a0c')
            x += 1
            y += int(rng.integers(-1, 2))
    # Rock walls and stalactites.
    ceiling = ridge(rng, 18, 30, 30)
    fill_above(img, ceiling, '#0d0706')
    xs = np.arange(W)
    left = (150 - xs * 2.2 + (rng.random(W) - 0.5) * 6).astype(int)
    right = (150 - (W - 1 - xs) * 2.2 + (rng.random(W) - 0.5) * 6).astype(int)
    fill_above(img, np.maximum(left, right), '#0d0706')
    # The forge: chains, an anvil, a great gear.
    for x, length in [(96, 92), (112, 60), (372, 74), (390, 108)]:
        for y in range(0, length, 4):
            rect(img, x, y, x + 2, y + 3, '#5a4632')
            rect(img, x + 1, y + 3, x + 2, y + 4, '#2c2118')
    ax, ay = 62, 172                                               # anvil
    rect(img, ax, ay, ax + 46, ay + 9, '#4b423d'); rect(img, ax, ay, ax + 46, ay + 2, '#8a7a6c')
    rect(img, ax - 14, ay + 2, ax, ay + 6, '#4b423d')
    rect(img, ax + 12, ay + 9, ax + 34, ay + 20, '#322b28'); rect(img, ax + 4, ay + 20, ax + 42, ay + 27, '#4b423d')
    cx, cy = 418, 150                                              # gear
    ys, xs2 = np.mgrid[0:H, 0:W]
    d = np.sqrt((xs2 - cx) ** 2 + (ys - cy) ** 2)
    ang = np.arctan2(ys - cy, xs2 - cx)
    teeth = 34 + 5 * (np.cos(ang * 10) > 0.2)
    gear = (d < teeth) & (d > 9)
    img[gear] = rgb('#6b4a22')
    img[gear & (d > teeth - 3)] = rgb('#9a7436')
    img[(d < 24) & (d > 20)] = rgb('#3d2a14')
    # Embers.
    for _ in range(90):
        x, y = int(rng.integers(0, W)), int(rng.integers(20, 190))
        rect(img, x, y, x + 1, y + 1, '#ffb347' if rng.random() < 0.5 else '#f0601a')
    darken_stage(img, 0.5)
    return finish(img)


def abyss():
    rng = np.random.default_rng(37)
    img = gradient([(0, '#05040b'), (0.5, '#140d2a'), (0.72, '#221642'), (1, '#07050f')])
    # Mist.
    mist = noise(rng, 90)
    img += rgb('#6a4fb0')[None, None, :] * (np.clip(mist - 0.45, 0, 1) * 0.55)[:, :, None]
    # Stars: there is no ground down here, only stars.
    for _ in range(260):
        x, y = int(rng.integers(0, W)), int(rng.integers(0, 150))
        bright = rng.random()
        rect(img, x, y, x + 1, y + 1, '#f1ecff' if bright > 0.85 else '#8f84c4' if bright > 0.4 else '#4b4380')
        if bright > 0.96:
            rect(img, x - 1, y, x + 2, y + 1, '#8f84c4'); rect(img, x, y - 1, x + 1, y + 2, '#8f84c4')
    glow(img, W * 0.60, 30, 70, '#b9a8ff', 0.30)                   # a dead moon
    ys, xs = np.mgrid[0:H, 0:W]
    moon = np.sqrt((xs - W * 0.60) ** 2 + (ys - 30) ** 2)
    img[moon < 15] = rgb('#cfc6ef')
    img[(moon < 15) & (np.sqrt((xs - W * 0.60 - 5) ** 2 + (ys - 27) ** 2) < 12)] = rgb('#191233')
    # Far cliffs, and the river of the dead under them.
    far = ridge(rng, 150, 30, 50)
    fill_below(img, far, '#0d0920', 0.92)
    for y in range(172, 186):
        centre = W / 2 + math.sin(y * 0.5) * 60
        half = 150 - (y - 172) * 3
        for x in range(int(centre - half), int(centre + half)):
            if 0 <= x < W and rng.random() < 0.8:
                rect(img, x, y, x + 1, y + 1, '#9c93c9' if rng.random() < 0.25 else '#4d4484')
    floor = ridge(rng, 192, 8, 55)
    fill_below(img, floor, '#0b0818')
    rows = np.arange(H)[:, None] >= floor[None, :]
    img[rows] += (noise(rng, 22)[rows] - 0.5)[:, None] * 10
    # Funeral columns, bones, a dead tree.
    for x, top, width in [(22, 70, 18), (66, 128, 14), (402, 96, 18), (444, 54, 20)]:
        column(img, rng, x, top, 202, width, '#3a2f5c', '#6f63a0', '#1a1430')
    for cx in [52, 104, 384, 430, 462]:
        for _ in range(26):
            x, y = cx + int(rng.normal(0, 9)), 204 - abs(int(rng.normal(0, 4)))
            rect(img, x, y, x + int(rng.integers(2, 5)), y + 1, '#d8d2c0' if rng.random() < 0.5 else '#8f8a84')
        rect(img, cx - 2, 196, cx + 3, 200, '#d8d2c0'); rect(img, cx - 1, 198, cx, 199, '#0b0818'); rect(img, cx + 1, 198, cx + 2, 199, '#0b0818')

    def branch(x, y, angle, length, thick):
        for i in range(int(length)):
            rect(img, int(x), int(y), int(x) + max(1, int(thick)), int(y) + 1, '#07050f')
            x += math.cos(angle)
            y -= math.sin(angle)
            angle += rng.normal(0, 0.06)
        if length > 9:
            branch(x, y, angle + rng.uniform(0.3, 0.8), length * 0.62, thick * 0.7)
            branch(x, y, angle - rng.uniform(0.3, 0.8), length * 0.62, thick * 0.7)
    branch(140, 200, math.pi / 2 + 0.15, 46, 5)
    darken_stage(img, 0.4)
    return finish(img)


PAINTERS = {'atlantis': atlantis, 'hephaestia': hephaestia, 'abyss': abyss}

if __name__ == '__main__':
    out = sys.argv[1]
    for name, paint in PAINTERS.items():
        paint().save(f'{out}/{name}.png')
        print('painted', name)
