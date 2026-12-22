# Draws blue "only" signs over the red prohibition signs of the preview picture and turns the signals green.
# Input: Artwork/RR.png (square picture by Microsoft Copilot, 21.12.2026).
# The version for the older 3:2 picture is in the git history (bdc75c8).
# Usage: python make-sign.py <source.png> <out.png>
import sys
from PIL import Image, ImageDraw

S = 4                                    # supersampling
BLUE = (18, 86, 176, 255); WHITE = (255, 255, 255, 255); EDGE = (20, 30, 50, 255)

# (centre x, centre y, radius x, radius y, pictogram)
SIGNS = [
    (546, 328, 74, 79, "coach"),         # gear, left
    (702, 328, 74, 79, "freight"),       # gear, right
    (138.5, 376, 47, 49, "coach"),       # signal at the passenger train
    (1112.5, 376, 47, 49, "freight"),    # signal at the freight train
]

# Signal housings (x0, y0, x1, y1): red light and its glow become green, grey parts stay.
SIGNALS = [(114, 238, 168, 325), (1086, 238, 1140, 325)]

def green_signals(im):
    px = im.load()
    for x0, y0, x1, y1 in SIGNALS:
        for y in range(y0, y1):
            for x in range(x0, x1):
                r, g, b, a = px[x, y]
                t = min(1.0, max(0.0, (r - b - 12) / 40))
                new = (b * 0.8, r * 0.95, (g + b) / 2 * 0.9)
                px[x, y] = tuple(round(o + (n - o) * t) for o, n in zip((r, g, b), new)) + (a,)

def draw_all(im):
    w, h = im.size
    lay = Image.new("RGBA", (w * S, h * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    for cx, cy, rx, ry, kind in SIGNS:
        k = rx / 90 * 1.22                # pictogram scale (1.22 for the gear signs)
        def P(u, v):                      # local pictogram units -> supersampled pixels
            return ((cx + u * k) * S, (cy + (v - 5) * k + 3 * rx / 90) * S)
        def box(u0, v0, u1, v1): return [*P(u0, v0), *P(u1, v1)]
        def E(x0, y0, x1, y1): return [x0 * S, y0 * S, x1 * S, y1 * S]
        b = 7 * rx / 90
        d.ellipse(E(cx - rx - 2, cy - ry - 2, cx + rx + 2, cy + ry + 2), fill=EDGE)
        d.ellipse(E(cx - rx, cy - ry, cx + rx, cy + ry), fill=WHITE)
        d.ellipse(E(cx - rx + b, cy - ry + b, cx + rx - b, cy + ry - b), fill=BLUE)
        def rail():
            d.rectangle(box(-58, 34, 58, 38), fill=WHITE)
            for i in range(-50, 51, 20): d.rectangle(box(i - 3, 38, i + 3, 44), fill=WHITE)
        def wheels():
            for x in (-36, -20, 20, 36): d.ellipse(box(x - 7, 18, x + 7, 32), fill=WHITE)
        if kind == "coach":               # passenger coach, side view
            d.rounded_rectangle(box(-52, -28, 52, 18), radius=int(12 * S * k), fill=WHITE)
            for i in range(4):
                x = -42 + i * 22
                d.rounded_rectangle(box(x, -18, x + 15, -4), radius=int(3 * S * k), fill=BLUE)
            d.rectangle(box(-52, 4, 52, 7), fill=BLUE)
        else:                             # container wagon, side view
            d.rectangle(box(-52, 10, 52, 18), fill=WHITE)
            d.rectangle(box(-48, -32, 48, 6), fill=WHITE)
            for i in range(1, 8):
                x = -48 + i * 12
                d.rectangle(box(x - 1, -27, x + 1, 1), fill=BLUE)
        wheels(); rail()
    lay = lay.resize((w, h), Image.LANCZOS)
    im.alpha_composite(lay)
    return im

if __name__ == "__main__":
    im = Image.open(sys.argv[1]).convert("RGBA")
    green_signals(im)
    draw_all(im).convert("RGB").save(sys.argv[2])
