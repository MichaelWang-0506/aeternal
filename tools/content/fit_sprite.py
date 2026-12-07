"""Key the green backdrop out of generated sprites and fit them to the game's 1024x1536 sprite canvas."""
import sys
import numpy as np
from PIL import Image

W, H = 1024, 1536

def key(path):
    a = np.asarray(Image.open(path).convert('RGB')).astype(np.int32)
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    other = np.maximum(r, b)
    green = (g > 80) & (g > other * 1.35 + 20)
    alpha = np.where(green, 0, 255).astype(np.uint8)
    # Despill: what is left may not be greener than its strongest other channel.
    g2 = np.where((alpha > 0) & (g > other), other, g)
    out = np.dstack([r, g2, b, alpha]).astype(np.uint8)
    return Image.fromarray(out, 'RGBA')

def fit(sprite, box):
    """Scale to fill the old sprite's bounding box (bottom-centred), so in-game size and feet stay put."""
    sprite = sprite.crop(sprite.getbbox())
    x0, y0, x1, y1 = box
    scale = min((x1 - x0) / sprite.width, (y1 - y0) / sprite.height)
    size = (max(1, round(sprite.width * scale)), max(1, round(sprite.height * scale)))
    sprite = sprite.resize(size, Image.NEAREST)
    canvas = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    canvas.paste(sprite, ((x0 + x1 - size[0]) // 2, y1 - size[1]), sprite)
    return canvas

if __name__ == '__main__':
    raw, out, old = sys.argv[1], sys.argv[2], sys.argv[3]
    names = {'hephaestus': 'Hephaestia', 'fire_slime': 'Hephaestia', 'fire_knight': 'Hephaestia', 'fire_sorcerer': 'Hephaestia',
             'forge_guardian': 'Hephaestia', 'shade': 'Abyss', 'wraith': 'Abyss', 'reapers_herald': 'Abyss', 'banshee': 'Abyss'}
    sheet = Image.new('RGB', (len(names) * 330, 520), (28, 24, 34))
    for i, (name, region) in enumerate(names.items()):
        box = Image.open(f'{old}/{region}/Characters/{name}.png').getbbox()
        img = fit(key(f'{raw}/{name}.png'), box)
        img.save(f'{out}/{name}.png')
        thumb = img.resize((330, 495), Image.NEAREST)
        sheet.paste(thumb, (i * 330, 12), thumb)
        green = np.asarray(img)
        left = ((green[..., 3] > 0) & (green[..., 1].astype(int) > np.maximum(green[..., 0], green[..., 2]).astype(int) + 40)).sum()
        print(name, img.getbbox(), 'greenish pixels left:', int(left))
    sheet.save(f'{out}/_sheet.png')
