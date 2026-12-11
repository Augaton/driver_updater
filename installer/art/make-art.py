"""Draws the app icon, so it can be redrawn.

    python3 installer/art/make-art.py

Writes src/DriverUpdater/app.ico and docs/logo.png. Needs Pillow. The installer (src/DriverUpdater.Setup) draws
its own window and reuses this icon.

The look follows Windows 11, as the app does: a flat tile in Windows' default blue, a white
lightning bolt, no gradient and no glow.
"""
import os

from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
BLUE = (0, 103, 192)  # Windows 11's default accent, as its own buttons draw it
WHITE = (255, 255, 255)
BOLT = [(0.57, 0.12), (0.27, 0.55), (0.47, 0.55), (0.40, 0.88), (0.74, 0.42), (0.54, 0.42), (0.63, 0.12)]


def icon(size):
    """The tile and its bolt, drawn four times larger, then scaled down for clean edges."""
    s = size * 4
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    draw.rounded_rectangle((0, 0, s - 1, s - 1), radius=s * 0.22, fill=(*BLUE, 255))
    # The bolt a little smaller than its box, centered: it keeps a margin of blue at 16 pixels.
    x0, y0, side = s * 0.12, s * 0.10, s * 0.78
    draw.polygon([(x0 + px * side, y0 + py * side) for px, py in BOLT], fill=(*WHITE, 255))
    return img.resize((size, size), Image.LANCZOS)


if __name__ == "__main__":
    big = icon(256)
    big.save(os.path.join(ROOT, "src", "DriverUpdater", "app.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
    big.save(os.path.join(ROOT, "docs", "logo.png"))  # the README's
    print("art written")
