# Wide 1920 x 1200 version of the square preview for the first screenshot on Paradox Mods:
# the square image in the middle, left and right continued with the colour of its edge (row by row).
import sys
from PIL import Image
src, dst = sys.argv[1], sys.argv[2]
sq = Image.open(src).convert('RGB').resize((1200, 1200), Image.LANCZOS)
out = Image.new('RGB', (1920, 1200))
side = (1920 - 1200) // 2
px = sq.load()
for y in range(1200):
    for x0, xs in ((0, range(0, 8)), (side + 1200, range(1192, 1200))):
        c = tuple(sum(px[x, y][i] for x in xs) // len(xs) for i in range(3))
        out.paste(c, (x0, y, x0 + side, y + 1))
out.paste(sq, (side, 0))
out.save(dst, quality=92)
