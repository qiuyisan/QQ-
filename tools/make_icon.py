"""Generates the QQLightNotify application icon (no third-party assets)."""
from PIL import Image, ImageDraw, ImageFilter
from pathlib import Path
import math

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "src" / "app.ico"
PREVIEW = ROOT / "docs" / "icon.png"
S = 1024  # supersampled drawing canvas


def lerp(a, b, t):
    return int(round(a + (b - a) * t))


img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
px = img.load()
# Diagonal blue -> indigo gradient, rounded square tile.
radius = int(S * 0.225)
for y in range(S):
    for x in range(S):
        t = (x / S + y / S) / 2.0
        r = lerp(32, 79, t)
        g = lerp(198, 108, t)
        b = lerp(255, 255, t)
        px[x, y] = (r, g, b, 255)

mask = Image.new("L", (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=radius, fill=255)
img.putalpha(mask)

# Soft top-left highlight.
sheen = Image.new("RGBA", (S, S), (0, 0, 0, 0))
sd = ImageDraw.Draw(sheen)
sd.ellipse((-S * 0.35, -S * 0.55, S * 0.95, S * 0.55), fill=(255, 255, 255, 40))
sheen.putalpha(Image.composite(sheen.getchannel("A"), Image.new("L", (S, S), 0), mask))
img = Image.alpha_composite(img, sheen)

# White speech bubble.
bubble = Image.new("RGBA", (S, S), (0, 0, 0, 0))
bd = ImageDraw.Draw(bubble)
box = (int(S * 0.205), int(S * 0.235), int(S * 0.795), int(S * 0.685))
bd.rounded_rectangle(box, radius=int(S * 0.135), fill=(255, 255, 255, 255))
# Tail at bottom-left.
bd.polygon(
    [(int(S * 0.295), int(S * 0.625)), (int(S * 0.255), int(S * 0.835)),
     (int(S * 0.445), int(S * 0.675))],
    fill=(255, 255, 255, 255),
)

# Three blue dots.
for i, cx in enumerate((0.365, 0.50, 0.635)):
    r = int(S * 0.046)
    cy = int(S * 0.462)
    bd.ellipse((int(S * cx) - r, cy - r, int(S * cx) + r, cy + r),
               fill=(30, 132, 250, 255) if i != 1 else (60, 108, 255, 255))

# Small warm notification pin at upper-right.
pin = Image.new("RGBA", (S, S), (0, 0, 0, 0))
pd = ImageDraw.Draw(pin)
cx, cy, r = int(S * 0.785), int(S * 0.205), int(S * 0.130)
pd.ellipse((cx - r, cy - r, cx + r, cy + r), fill=(255, 255, 255, 255))
r2 = int(r * 0.63)
pd.ellipse((cx - r2, cy - r2, cx + r2, cy + r2), fill=(255, 140, 66, 255))

# Drop shadows for bubble and pin.
shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
sh = bubble.filter(ImageFilter.GaussianBlur(S * 0.028))
shadow.paste((8, 38, 100, 85), (0, int(S * 0.035)), sh)
img = Image.alpha_composite(img, shadow)
img = Image.alpha_composite(img, bubble)
shadow2 = pin.filter(ImageFilter.GaussianBlur(S * 0.016))
shadow2.putalpha(shadow2.getchannel("A").point(lambda a: int(a * 0.35)))
img = Image.alpha_composite(img, shadow2)
img = Image.alpha_composite(img, pin)

# Trim to rounded tile mask so shadows stay inside the tile silhouette.
tile = Image.new("RGBA", (S, S), (0, 0, 0, 0))
tile.paste(img, (0, 0), Image.composite(img.getchannel("A"), Image.new("L", (S, S), 0), mask))
# The previous line would clip transparency incorrectly; instead just apply the mask directly.
tile = img
tile.putalpha(mask)

OUT.parent.mkdir(parents=True, exist_ok=True)
PREVIEW.parent.mkdir(parents=True, exist_ok=True)
tile.resize((256, 256), Image.Resampling.LANCZOS).save(PREVIEW)
tile.resize((256, 256), Image.Resampling.LANCZOS).save(
    OUT, format="ICO", sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (24, 24), (16, 16)]
)
print(f"Wrote {OUT} and {PREVIEW}")
