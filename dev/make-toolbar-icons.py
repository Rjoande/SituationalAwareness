"""Draws SA's toolbar icon from scratch: a ring of segments (day amber, night
blue, white index) like the panel's orbit ring. No font, no outside artwork.
Usage: python make-toolbar-icons.py   -> SA_38.png and SA_24.png next to this script, to be
copied to GameData/SituationalAwareness/Textures/. Needs Pillow."""
import math, os
from PIL import Image, ImageDraw
HERE = os.path.dirname(os.path.abspath(__file__))
SS = 32                                   # supersampling
AMBER, BLUE, WHITE, GLASS = '#ffb000', '#4a74bf', '#f4f8f9', '#0f1517'
GLASS_UP = '#243138'                      # upper half, split like KSP's stock button

def pt(c, r, deg):                        # 0 deg = top, clockwise
    a = math.radians(deg); return (c + r*math.sin(a), c - r*math.cos(a))

def stroke(d, pts, w, col):
    d.line(pts, fill=col, width=round(w), joint='curve')
    for x, y in (pts[0], pts[-1]): d.ellipse((x-w/2, y-w/2, x+w/2, y+w/2), fill=col)

def arc(cx, cy, rx, ry, a0, a1, n=40):    # degrees, 0 = right, clockwise (y down)
    return [(cx+rx*math.cos(math.radians(a0+(a1-a0)*i/n)), cy+ry*math.sin(math.radians(a0+(a1-a0)*i/n))) for i in range(n+1)]

def letters(d, c, h, w, gap, t, col):     # "SA" as plain strokes, h/w between stroke centres
    top, bot, x0 = c-h/2, c+h/2, c-gap/2-w; r = h/4; k = w/2
    s = arc(x0+k, top+r, k, r, -25, -180) + arc(x0+k, top+r, k, r, 180, 90)[1:] + arc(x0+k, bot-r, k, r, -90, 155)[1:]
    stroke(d, s, t, col)
    x1 = c+gap/2
    stroke(d, [(x1, bot), (x1+w/2, top), (x1+w, bot)], t, col)
    y = bot-h*.3; f = (bot-y)/h*w/2
    d.line([(x1+f, y), (x1+w-f, y)], fill=col, width=round(t*.85))

def icon(size, n, thick, gapdeg, centre, index=1, night=None, margin=.5, up=None, text=None):
    S = size*SS; c = S/2; im = Image.new('RGBA', (S, S), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    ro = c-SS*margin; ri = ro-thick*SS
    d.ellipse((c-ro, c-ro, c+ro, c+ro), fill=GLASS)
    if up: d.pieslice((c-ro, c-ro, c+ro, c+ro), 180, 360, fill=up)
    step = 360/n; night = night or n*4//10
    for i in range(n):
        mid = i*step; off = abs((mid-180+180) % 360-180)      # night centred at the bottom
        col = WHITE if i == index else BLUE if off <= night*step/2 else AMBER
        a0, a1 = mid-step/2+gapdeg/2, mid+step/2-gapdeg/2; m = 8
        out = [pt(c, ro, a0+(a1-a0)*j/m) for j in range(m+1)]; inn = [pt(c, ri, a1-(a1-a0)*j/m) for j in range(m+1)]
        d.polygon(out+inn, fill=col)
    if centre == 'SA':
        h, w, g, t = text or ((10.5, 6.2, 3.8, 2.3) if size == 38 else (6.8, 4.1, 2.9, 1.65)); letters(d, c, h*SS, w*SS, g*SS, t*SS, AMBER)
    if not up: return im.resize((size, size), Image.LANCZOS)
    im = im.convert('RGBa').resize((size, size), Image.LANCZOS).convert('RGBA')
    im.putdata([p if p[3] > 8 else (0, 0, 0, 0) for p in im.getdata()])      # drop resampling residue in the margin
    return im

# Per size, 38 px then 24 px.
SIZES = {
    38: dict(n=16, thick=4.2, gapdeg=7, index=2, margin=2, text=(9.8, 5.8, 3.6, 2.25)),
    24: dict(n=12, thick=3.0, gapdeg=9, index=1, margin=1.25, text=(6.4, 3.9, 2.8, 1.6)),
}
if __name__ == '__main__':
    for size, v in SIZES.items():
        icon(size, centre='SA', up=GLASS_UP, **v).save(os.path.join(HERE, f'SA_{size}.png'))
