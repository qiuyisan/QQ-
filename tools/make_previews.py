"""Composites the app's real rendered snapshots onto simple backgrounds for the README."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parents[1]
SNAP = ROOT / "docs" / "snapshots"
DOCS = ROOT / "docs"


def gradient(size, start, end):
    w, h = size
    img = Image.new("RGB", size, start)
    p = img.load()
    for y in range(h):
        for x in range(w):
            t = (x / max(1, w - 1) + y / max(1, h - 1)) / 2.0
            p[x, y] = tuple(int(start[i] + (end[i] - start[i]) * t) for i in range(3))
    return img.convert("RGBA")


def soft_blob(canvas, box, color, blur):
    layer = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    ImageDraw.Draw(layer).ellipse(box, fill=color)
    layer = layer.filter(ImageFilter.GaussianBlur(blur))
    return Image.alpha_composite(canvas, layer)


def font(size, bold=False):
    for name in (("msyhbd.ttc" if bold else "msyh.ttc"), "segoeui.ttf"):
        p = Path("C:/Windows/Fonts") / name
        if p.exists():
            try:
                return ImageFont.truetype(str(p), size)
            except Exception:
                pass
    return ImageFont.load_default()


def overlay_preview():
    w, h = 840, 350
    bg = gradient((w, h), (10, 24, 49), (37, 63, 124))
    bg = soft_blob(bg, (520, -160, 980, 300), (70, 128, 255, 70), 90)
    bg = soft_blob(bg, (-180, 220, 330, 620), (87, 94, 255, 60), 100)
    # A few restrained decorative dots.
    d = ImageDraw.Draw(bg)
    for i in range(15):
        for j in range(4):
            x = 56 + i * 52
            y = 42 + j * 34
            a = 22 + ((i + j) % 4) * 8
            d.ellipse((x, y, x + 2, y + 2), fill=(180, 210, 255, a))
    card = Image.open(SNAP / "overlay-test.png").convert("RGBA")
    x = (w - card.width) // 2
    y = 76
    shadow = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((x + 22, y + 22, x + card.width - 22, y + card.height - 18),
                                             radius=22, fill=(0, 0, 0, 130))
    shadow = shadow.filter(ImageFilter.GaussianBlur(18))
    bg = Image.alpha_composite(bg, shadow)
    bg.alpha_composite(card, (x, y))
    d = ImageDraw.Draw(bg)
    title = "QQ 新消息，不打开聊天窗口也能看见"
    d.text((34, 30), title, font=font(19, True), fill=(233, 242, 255, 240))
    caption = "浮窗只显示：发送者 + 消息前 10 个字 + ..."
    d.text((x + 2, y + card.height + 20), caption, font=font(14), fill=(185, 209, 246, 235))
    bg.convert("RGB").save(DOCS / "preview-overlay.png")


def settings_preview():
    w, h = 1000, 748
    bg = gradient((w, h), (222, 234, 250), (236, 231, 250))
    bg = soft_blob(bg, (600, -220, 1160, 320), (255, 255, 255, 150), 100)
    bg = soft_blob(bg, (-200, 480, 350, 980), (160, 196, 255, 80), 110)
    settings = Image.open(SNAP / "settings.png").convert("RGBA")
    bg.alpha_composite(settings, ((w - settings.width) // 2, 40))
    d = ImageDraw.Draw(bg)
    d.text((54, 700), "一次设置：位置 · 显示时长 · 暂停 · 开机启动", font=font(16), fill=(73, 95, 132))
    bg.convert("RGB").save(DOCS / "preview-settings.png")


if __name__ == "__main__":
    overlay_preview()
    settings_preview()
    print("Preview images written to", DOCS)
