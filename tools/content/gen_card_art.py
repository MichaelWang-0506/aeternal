"""Card art for the cards that used to share another card's picture (roadmap 1.6, issue 2).

Each new picture is the base card's printed face with its art window repainted: the window is
found by flood-filling its background colour, cleared, and a small pixel drawing (48 x 36 cells,
drawn below with plain shapes, outlined, scaled up without smoothing) is put in its place. The
.meta is the base's with a new guid, so the sprite keeps its fileID. The card assets are then
pointed at the new picture.

Run from the repo root with a Python that has Pillow:  python tools/content/gen_card_art.py
Safe to run again: pictures are rebuilt from the base faces every time.
"""
import math
import os
import re
import uuid
from collections import deque
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
NS = uuid.UUID('6f1c3d1e-8a55-4c5b-9a4e-1e2a3b4c5d6e')
W, H = 48, 36          # drawing size in cells
INK = (38, 24, 18, 255)

GREY, GREY_D = (58, 58, 62, 255), (40, 40, 44, 255)
BLUE, BLUE_L, BLUE_D = (72, 150, 235, 255), (150, 210, 255, 255), (40, 90, 170, 255)
BRASS, BRASS_L, BRASS_D = (205, 150, 60, 255), (245, 205, 110, 255), (140, 95, 35, 255)
STEEL, STEEL_L, STEEL_D = (150, 158, 170, 255), (210, 216, 226, 255), (92, 98, 110, 255)
RED, RED_L, RED_D = (200, 40, 45, 255), (245, 110, 100, 255), (125, 20, 30, 255)
GREEN, GREEN_L = (70, 185, 90, 255), (160, 235, 150, 255)
BOLT, BOLT_L = (255, 220, 70, 255), (255, 250, 200, 255)
STORM, STORM_L, STORM_D = (110, 120, 200, 255), (170, 180, 245, 255), (60, 66, 130, 255)
WHITE = (245, 245, 240, 255)
COPPER, COPPER_L, COPPER_D = (190, 105, 60, 255), (235, 160, 105, 255), (120, 62, 35, 255)


def canvas():
    img = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    return img, ImageDraw.Draw(img)


def bolt(d, points, colour=BOLT, core=BOLT_L, width=3):
    d.line(points, fill=colour, width=width, joint='curve')
    d.line(points, fill=core, width=1)


def arc_arrow(d, cx, cy, r, start, end, colour, width, clockwise):
    """An arc from start to end degrees (PIL: clockwise from 3 o'clock) with a head on one end."""
    d.arc([cx - r, cy - r, cx + r, cy + r], start, end, fill=colour, width=width)
    a = math.radians(end if clockwise else start)
    x, y = cx + r * math.cos(a), cy + r * math.sin(a)
    # Tangent direction of travel at the head.
    t = a + (math.pi / 2 if clockwise else -math.pi / 2)
    tip = (x + 5 * math.cos(t), y + 5 * math.sin(t))
    n = (math.cos(a), math.sin(a))
    d.polygon([tip, (x + 5 * n[0], y + 5 * n[1]), (x - 5 * n[0], y - 5 * n[1])], fill=colour)


def shield(d, cx, cy, s, colour=BLUE, light=BLUE_L, dark=BLUE_D):
    d.polygon([(cx - s, cy - s), (cx + s, cy - s), (cx + s, cy + s * 0.2), (cx, cy + s * 1.3), (cx - s, cy + s * 0.2)], fill=colour)
    d.polygon([(cx - s, cy - s), (cx, cy - s), (cx, cy + s * 1.3), (cx - s, cy + s * 0.2)], fill=light)
    d.line([(cx - s, cy - s), (cx + s, cy - s)], fill=dark, width=1)


def drop(d, cx, cy, s, colour=RED, light=RED_L):
    d.polygon([(cx, cy - s * 1.6), (cx + s, cy), (cx - s, cy)], fill=colour)
    d.ellipse([cx - s, cy - s, cx + s, cy + s], fill=colour)
    d.point([(cx - s * 0.4, cy - s * 0.2), (cx - s * 0.4, cy + 1 - s * 0.2)], fill=light)


def gear(d, cx, cy, r, teeth, colour, light, dark):
    for i in range(teeth):
        a = 2 * math.pi * i / teeth
        x, y = cx + (r + 1.5) * math.cos(a), cy + (r + 1.5) * math.sin(a)
        d.rectangle([x - 1.5, y - 1.5, x + 1.5, y + 1.5], fill=colour)
    d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=colour)
    d.arc([cx - r, cy - r, cx + r, cy + r], 180, 300, fill=light, width=1)
    d.arc([cx - r, cy - r, cx + r, cy + r], 0, 120, fill=dark, width=1)


def sidestep():
    img, d = canvas()
    arc_arrow(d, 24, 18, 13, 250, 200, GREY, 3, clockwise=False)   # open at the top left, running anticlockwise
    shield(d, 24, 17, 5)
    return img


def pressure_valve():
    img, d = canvas()
    d.rectangle([4, 24, 44, 30], fill=BRASS)                         # pipe
    d.line([(4, 24), (44, 24)], fill=BRASS_L)
    d.line([(4, 30), (44, 30)], fill=BRASS_D)
    for x in (10, 38):
        d.rectangle([x - 2, 22, x + 2, 32], fill=BRASS_D)            # flanges
    d.rectangle([22, 15, 26, 24], fill=STEEL_D)                      # stem
    d.ellipse([14, 5, 34, 17], outline=RED, width=2)                 # hand wheel, seen from the side
    d.line([(14, 11), (34, 11)], fill=RED_D)
    d.line([(24, 5), (24, 17)], fill=RED_D)
    for cx, cy, r in ((39, 14, 3), (43, 9, 4), (37, 6, 2)):          # steam leaving the relief
        d.ellipse([cx - r, cy - r, cx + r, cy + r], fill=WHITE)
    return img


def field_repair():
    img, d = canvas()
    d.line([(10, 30), (30, 10)], fill=STEEL, width=4)                # wrench handle
    d.line([(9, 29), (28, 10)], fill=STEEL_L, width=1)
    d.ellipse([26, 3, 38, 15], fill=STEEL)                           # jaw
    d.polygon([(33, 2), (40, 2), (40, 9)], fill=(0, 0, 0, 0))        # the opening
    d.rectangle([33, 3, 39, 8], fill=(0, 0, 0, 0))
    d.ellipse([6, 26, 14, 34], fill=STEEL_D)
    d.rectangle([30, 22, 42, 26], fill=GREEN)                        # plus: repair restores health
    d.rectangle([34, 18, 38, 30], fill=GREEN)
    d.line([(30, 22), (42, 22)], fill=GREEN_L)
    d.line([(34, 18), (38, 18)], fill=GREEN_L)
    return img


def hemorrhage():
    img, d = canvas()
    d.line([(6, 6), (42, 12)], fill=RED_D, width=3)                  # the wound
    d.line([(8, 6), (40, 11)], fill=RED, width=1)
    drop(d, 13, 21, 4)
    drop(d, 25, 27, 5)
    drop(d, 37, 22, 4)
    return img


def rivet_shot():
    img, d = canvas()
    for y, x0 in ((11, 2), (18, 0), (25, 3)):                        # speed lines
        d.line([(x0, y), (x0 + 12, y)], fill=WHITE, width=1)
    d.rectangle([14, 15, 32, 21], fill=STEEL)                        # shank
    d.line([(14, 15), (32, 15)], fill=STEEL_L)
    d.line([(14, 21), (32, 21)], fill=STEEL_D)
    d.ellipse([29, 9, 41, 27], fill=STEEL)                           # domed head, flying right
    d.arc([29, 9, 41, 27], 200, 320, fill=STEEL_L, width=2)
    d.arc([29, 9, 41, 27], 20, 140, fill=STEEL_D, width=1)
    for a in range(-60, 61, 30):                                     # impact sparks ahead of it
        r0, r1 = 3, 6
        x, y = 43, 18
        d.line([(x + r0 * math.cos(math.radians(a)), y + r0 * math.sin(math.radians(a))),
                (x + r1 * math.cos(math.radians(a)), y + r1 * math.sin(math.radians(a)))], fill=BOLT)
    return img


def storm_step():
    img, d = canvas()
    arc_arrow(d, 24, 18, 13, 250, 200, STORM, 3, clockwise=False)
    bolt(d, [(27, 6), (21, 17), (27, 17), (20, 30)])
    return img


def chain_lightning():
    img, d = canvas()
    for cx, cy in ((7, 8), (24, 26), (41, 9)):                       # three struck points
        d.ellipse([cx - 4, cy - 4, cx + 4, cy + 4], fill=STORM)
        d.ellipse([cx - 2, cy - 2, cx + 2, cy + 2], fill=STORM_L)
    bolt(d, [(9, 10), (16, 14), (13, 19), (22, 24)])
    bolt(d, [(26, 24), (34, 19), (31, 14), (39, 11)])
    return img


def overload():
    img, d = canvas()
    gear(d, 24, 18, 9, 8, COPPER, COPPER_L, COPPER_D)
    d.ellipse([20, 14, 28, 22], fill=COPPER_D)
    bolt(d, [(27, 9), (22, 18), (27, 18), (21, 28)], width=3)
    for pts in ([(8, 8), (12, 12)], [(40, 8), (36, 12)], [(6, 26), (11, 23)], [(42, 27), (37, 24)], [(24, 2), (24, 5)]):
        d.line(pts, fill=BOLT, width=1)
    return img


def eye_of_the_storm():
    img, d = canvas()
    for r, colour in ((16, STORM_D), (13, STORM), (10, STORM_L)):    # the storm wall, broken into bands
        d.arc([24 - r * 1.3, 18 - r, 24 + r * 1.3, 18 + r], 20, 160, fill=colour, width=2)
        d.arc([24 - r * 1.3, 18 - r, 24 + r * 1.3, 18 + r], 200, 340, fill=colour, width=2)
    d.polygon([(13, 18), (24, 12), (35, 18), (24, 24)], fill=WHITE)  # the calm eye
    d.ellipse([20, 14, 28, 22], fill=BLUE)
    d.ellipse([22, 16, 26, 20], fill=INK)
    d.point((23, 16), fill=WHITE)
    return img


def static_charge():
    img, d = canvas()
    d.polygon([(24, 4), (32, 15), (24, 32), (16, 15)], fill=BLUE)    # a Divine Focus crystal
    d.polygon([(24, 4), (24, 32), (16, 15)], fill=BLUE_L)
    d.line([(16, 15), (32, 15)], fill=BLUE_D)
    for pts in ([(6, 10), (10, 14), (7, 17), (12, 21)], [(42, 8), (37, 13), (41, 16), (36, 22)], [(8, 28), (13, 26)], [(40, 29), (35, 26)]):
        d.line(pts, fill=BOLT, width=1)
    return img


def outlined(img):
    """A one-cell dark outline around the drawing, the way the hand-drawn faces have."""
    out = img.copy()
    px, src = out.load(), img.load()
    for y in range(H):
        for x in range(W):
            if src[x, y][3]:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if 0 <= nx < W and 0 <= ny < H and src[nx, ny][3]:
                    px[x, y] = INK
                    break
    return out


def window(face):
    """The art window: the largest flat-coloured region in the upper half of the face, and its colour."""
    w, h = face.size
    step = 4
    small = face.convert('RGB').resize((w // step, h // step), Image.NEAREST)
    px = small.load()
    sw, sh = small.size
    seen = [[False] * sw for _ in range(sh)]
    best = None
    for sy in range(sh // 6, sh * 3 // 5, 6):
        for sx in range(sw // 8, sw * 7 // 8, 6):
            if seen[sy][sx]:
                continue
            base = px[sx, sy]
            queue, cells = deque([(sx, sy)]), []
            seen[sy][sx] = True
            while queue:
                x, y = queue.popleft()
                cells.append((x, y))
                for nx, ny in ((x + 1, y), (x - 1, y), (x, y + 1), (x, y - 1)):
                    if 0 <= nx < sw and 0 <= ny < sh and not seen[ny][nx] and sum(abs(a - b) for a, b in zip(px[nx, ny], base)) < 40:
                        seen[ny][nx] = True
                        queue.append((nx, ny))
            # The window is a panel in the upper part of the face, never the face's own body.
            tall = (max(c[1] for c in cells) - min(c[1] for c in cells)) * step
            if tall < h * 0.55 and (best is None or len(cells) > len(best[0])):
                best = (cells, base)
    cells, colour = best
    xs, ys = [c[0] for c in cells], [c[1] for c in cells]
    return (min(xs) * step, min(ys) * step, (max(xs) + 1) * step, (max(ys) + 1) * step), colour, set(cells), step


CARDS = [
    # card asset (under Scriptable Objects/Cards/New Cards), base face, new face, drawing
    ('Steampunk/Sidestep', 'Steampunk/Rotate.png', 'Steampunk/Sidestep.png', sidestep),
    ('Steampunk/Pressure Valve', 'Steampunk/steammist.png', 'Steampunk/PressureValve.png', pressure_valve),
    ('Steampunk/Field Repair', 'Steampunk/Recycle.png', 'Steampunk/FieldRepair.png', field_repair),
    ('Steampunk/Hemorrhage', 'Steampunk/bloodreaper.png', 'Steampunk/Hemorrhage.png', hemorrhage),
    ('Steampunk/Rivet Shot', 'Steampunk/SkullSmash.png', 'Steampunk/RivetShot.png', rivet_shot),
    ('Zeus/Storm Step', 'Thunder/teleport.png', 'Thunder/StormStep.png', storm_step),
    ('Zeus/Chain Lightning', 'Thunder/ThunderStrike.png', 'Thunder/ChainLightning.png', chain_lightning),
    # This face's window is a dark gradient, which the flood fill only half covers: its box is given.
    ('Zeus/Overload', 'Thunder/thundersrage.png', 'Thunder/Overload.png', overload, (88, 332, 944, 912)),
    ('Zeus/Eye of the Storm', 'Thunder/thunderarmor.png', 'Thunder/EyeOfTheStorm.png', eye_of_the_storm),
    ('Zeus/Static Charge', 'Thunder/Extraction.png', 'Thunder/StaticCharge.png', static_charge),
]


def main():
    images = os.path.join(ROOT, 'Assets', 'Images')
    cards = os.path.join(ROOT, 'Assets', 'Scriptable Objects', 'Cards', 'New Cards')
    for card, base_rel, new_rel, draw, *box in CARDS:
        face = Image.open(os.path.join(images, base_rel)).convert('RGBA')
        (x0, y0, x1, y1), colour, cells, step = window(face)
        if box:
            x0, y0, x1, y1 = box[0]
        # Clear the old picture: everything inside the window that is not its background.
        px = face.load()
        for y in range(y0, y1):
            for x in range(x0, x1):
                px[x, y] = colour + (255,)
        scale = min((x1 - x0 - 40) // W, (y1 - y0 - 40) // H)
        art = outlined(draw()).resize((W * scale, H * scale), Image.NEAREST)
        face.alpha_composite(art, ((x0 + x1 - W * scale) // 2, (y0 + y1 - H * scale) // 2))
        face.save(os.path.join(images, new_rel))

        with open(os.path.join(images, base_rel + '.meta')) as f:
            meta = f.read()
        base_guid = re.search(r'^guid: (\w+)', meta, re.M).group(1)
        new_guid = uuid.uuid5(NS, 'Assets/Images/' + new_rel).hex
        with open(os.path.join(images, new_rel + '.meta'), 'w') as f:
            f.write(meta.replace('guid: ' + base_guid, 'guid: ' + new_guid, 1))

        path = os.path.join(cards, card + '.asset')
        with open(path, newline='') as f:
            text = f.read()
        text, n = re.subn(r'(artwork: \{fileID: -?\d+, guid: )\w+', r'\g<1>' + new_guid, text)
        assert n == 1, path
        with open(path, 'w', newline='') as f:
            f.write(text)
        print(f'{card}: window {x0},{y0}-{x1},{y1} x{scale} -> {new_rel}')


if __name__ == '__main__':
    main()
