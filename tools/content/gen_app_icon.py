"""Draws the application icon: a brass clock face whose hands form the A of Aeternal.

Usage: python gen_app_icon.py   (needs Pillow; writes Assets/Branding/AppIcon.png, 1024x1024)
A 64x64 pixel drawing scaled up without smoothing, to match the game's pixel art.
"""
import math
import os
from PIL import Image, ImageDraw

GRID, SCALE = 64, 16
NIGHT, NIGHT_EDGE = (22, 18, 34), (12, 10, 20)
BRASS, BRASS_DARK, BRASS_LIGHT = (201, 152, 62), (120, 84, 34), (247, 214, 122)
FACE, FACE_DARK = (58, 46, 40), (40, 31, 28)
BOLT = (255, 236, 150)


def main():
    img = Image.new('RGBA', (GRID, GRID), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # Rounded night-sky tile.
    d.rounded_rectangle((0, 0, GRID - 1, GRID - 1), radius=12, fill=NIGHT_EDGE)
    d.rounded_rectangle((2, 2, GRID - 3, GRID - 3), radius=10, fill=NIGHT)
    c = (GRID - 1) / 2
    # Brass rim, then the face.
    d.ellipse((6, 6, GRID - 7, GRID - 7), fill=BRASS_DARK)
    d.ellipse((7, 7, GRID - 8, GRID - 8), fill=BRASS)
    d.ellipse((11, 11, GRID - 12, GRID - 12), fill=FACE_DARK)
    d.ellipse((12, 12, GRID - 13, GRID - 13), fill=FACE)
    # Twelve hour marks; the four quarters are longer and brighter.
    for hour in range(12):
        a = math.radians(hour * 30)
        long = hour % 3 == 0
        for r in range(16 if long else 18, 20):
            x, y = round(c + math.sin(a) * r), round(c - math.cos(a) * r)
            img.putpixel((x, y), BRASS_LIGHT if long else BRASS)
    # The hands: two legs from twelve o'clock down to seven and five, and a crossbar: an A.
    apex, left, right = (c, 15), (c - 11, 46), (c + 11, 46)
    d.line((apex, left), fill=BRASS_LIGHT, width=3)
    d.line((apex, right), fill=BRASS_LIGHT, width=3)
    d.line(((c - 6, 36), (c + 6, 36)), fill=BOLT, width=2)
    d.rectangle((c - 1, 13, c + 1, 16), fill=BOLT)
    out = os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', 'Branding', 'AppIcon.png')
    img.resize((GRID * SCALE, GRID * SCALE), Image.NEAREST).save(out)
    print('wrote', os.path.normpath(out))


if __name__ == '__main__':
    main()
