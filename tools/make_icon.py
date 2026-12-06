"""SE_SyncProp-Icon im Solid-Edge-Stil: orangefarbener Kreispfeil (wie Design-Manager), zwei Dokumente oben rechts,
unten links das Eigenschaftenblatt (wie Dateieigenschaften). Ausgabe: .ico mit 9 Größen + Vorschau-PNG."""
import math, sys
from PIL import Image, ImageDraw, ImageFilter

S = 4                      # Überabtastung
W = 256 * S

def P(*v): return [int(round(x * S)) for x in v]

def lerp(a, b, t): return tuple(int(round(a[i] + (b[i] - a[i]) * t)) for i in range(len(a)))

def page(d, x0, y0, x1, y1, fold, outline=(70, 70, 70), top=(255, 255, 255), bottom=(214, 214, 214), lw=3.0):
    # Blatt mit Eselsohr oben rechts, senkrechter Verlauf
    poly = [(x0, y0), (x1 - fold, y0), (x1, y0 + fold), (x1, y1), (x0, y1)]
    mask = Image.new('L', (W, W), 0)
    ImageDraw.Draw(mask).polygon([tuple(P(*p)) for p in poly], fill=255)
    grad = Image.new('RGBA', (W, W))
    gd = ImageDraw.Draw(grad)
    for y in range(P(y0)[0], P(y1)[0] + 1):
        gd.line([(0, y), (W, y)], fill=lerp(top, bottom, (y - y0 * S) / ((y1 - y0) * S)) + (255,))
    d._image.paste(grad, (0, 0), mask)
    d.line([tuple(P(*p)) for p in poly + [poly[0]]], fill=outline, width=int(lw * S), joint='curve')
    # Eselsohr
    ear = [(x1 - fold, y0), (x1 - fold, y0 + fold), (x1, y0 + fold)]
    d.polygon([tuple(P(*p)) for p in ear], fill=(236, 236, 236))
    d.line([tuple(P(*p)) for p in ear], fill=outline, width=int(lw * 0.8 * S), joint='curve')

def arrow(img, cx, cy, rx, ry, a0, a1, w0, w1, head_len, head_w):
    # verjüngter Bogen von a0 nach a1 (Grad, Bildschirmkoordinaten) mit Pfeilspitze am Ende
    n = 160
    outer, inner = [], []
    for i in range(n + 1):
        t = i / n
        a = math.radians(a0 + (a1 - a0) * t)
        x, y = cx + rx * math.cos(a), cy + ry * math.sin(a)
        # Normale der Ellipse
        nx, ny = math.cos(a) / rx, math.sin(a) / ry
        l = math.hypot(nx, ny); nx, ny = nx / l, ny / l
        w = (w0 + (w1 - w0) * t ** 0.8) / 2
        outer.append((x + nx * w, y + ny * w)); inner.append((x - nx * w, y - ny * w))
    a = math.radians(a1)
    x, y = cx + rx * math.cos(a), cy + ry * math.sin(a)
    # Tangente in Laufrichtung
    sgn = 1 if a1 > a0 else -1
    tx, ty = -rx * math.sin(a) * sgn, ry * math.cos(a) * sgn
    l = math.hypot(tx, ty); tx, ty = tx / l, ty / l
    nx, ny = -ty, tx
    head = [(x + nx * head_w / 2, y + ny * head_w / 2), (x + tx * head_len, y + ty * head_len), (x - nx * head_w / 2, y - ny * head_w / 2)]
    shape = outer + [head[0] if (head[0][0] - outer[-1][0]) ** 2 + (head[0][1] - outer[-1][1]) ** 2 < (head[2][0] - outer[-1][0]) ** 2 + (head[2][1] - outer[-1][1]) ** 2 else head[2],
                     head[1],
                     head[2] if (head[0][0] - outer[-1][0]) ** 2 + (head[0][1] - outer[-1][1]) ** 2 < (head[2][0] - outer[-1][0]) ** 2 + (head[2][1] - outer[-1][1]) ** 2 else head[0]] + inner[::-1]
    mask = Image.new('L', (W, W), 0)
    ImageDraw.Draw(mask).polygon([tuple(P(*p)) for p in shape], fill=255)
    # Farbverlauf entlang der Diagonale: hell-gelborange oben, kräftig orange unten
    grad = Image.new('RGBA', (W, W))
    gd = ImageDraw.Draw(grad)
    for y in range(0, W, 2):
        gd.line([(0, y), (W, y)], fill=lerp((255, 196, 64), (232, 96, 8), y / W) + (255,), width=2)
    img.paste(grad, (0, 0), mask)
    # dunklere Kontur
    edge = mask.filter(ImageFilter.FIND_EDGES).filter(ImageFilter.MaxFilter(5))
    ImageDraw.Draw(img)  # noop
    img.paste(Image.new('RGBA', (W, W), (190, 80, 0, 255)), (0, 0), edge.point(lambda v: 150 if v else 0))

def hand(img, ox, oy, scale, rot):
    # vereinfachte Zeigehand mit petrolfarbener Manschette, lokal 100x60, Zeigefinger nach links
    L = Image.new('RGBA', (100 * S, 70 * S), (0, 0, 0, 0))
    d = ImageDraw.Draw(L)
    q = lambda *v: [int(x * S) for x in v]
    ol, fill, lw = (70, 70, 70), (255, 255, 255), int(2.6 * S)
    # Zeigefinger
    d.rounded_rectangle(q(2, 8, 54, 22), radius=7 * S, fill=fill, outline=ol, width=lw)
    # Handballen
    d.rounded_rectangle(q(34, 6, 80, 58), radius=12 * S, fill=fill, outline=ol, width=lw)
    d.rectangle(q(36, 9, 52, 20), fill=fill)  # Übergang Finger/Ballen
    # eingeklappte Finger
    for y in (28, 38, 48):
        d.rounded_rectangle(q(30, y - 4, 50, y + 5), radius=4 * S, fill=fill, outline=ol, width=lw)
    # Manschette
    d.rectangle(q(80, 0, 96, 66), fill=(30, 120, 140), outline=(20, 70, 85), width=lw)
    d.rectangle(q(84, 3, 88, 63), fill=(120, 190, 205))
    L = L.resize((int(L.width * scale), int(L.height * scale)), Image.LANCZOS).rotate(rot, expand=True, resample=Image.BICUBIC)
    img.alpha_composite(L, (int(ox * S), int(oy * S)))

def draw(detail):
    img = Image.new('RGBA', (W, W), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)
    # Kreispfeil: beginnt dünn oben rechts hinter den Dokumenten, läuft links herum, Spitze unten links zeigt aufs Eigenschaftenblatt
    arrow(img, 124, 118, 106, 100, -50, -212, 7, 32, 36, 58)
    # zwei Dokumente oben rechts
    lw = 3.0 if detail else 6.0
    page(d, 172, 8, 240, 92, 22, lw=lw)
    page(d, 146, 32, 214, 116, 22, lw=lw)
    # Eigenschaftenblatt unten links
    page(d, 62, 112, 180, 250, 0, lw=3.5 if detail else 7.0)
    rows = (150, 186, 222) if detail else (160, 214)
    for y in rows:
        r = 9 if detail else 13
        d.ellipse(P(84 - r, y - r, 84 + r, y + r), fill=(250, 250, 250), outline=(70, 70, 70), width=int((3.5 if detail else 5) * S))
        d.line(P(102, y, 162, y), fill=(70, 70, 70), width=int((4.5 if detail else 7) * S))
    if detail:
        hand(img, 112, 96, 0.9, 18)
    return img

def build(out_ico, out_png):
    big = draw(True)
    small = draw(False)
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    frames = []
    for s in sizes:
        src = big if s >= 40 else small
        frames.append(src.resize((s, s), Image.LANCZOS))
    frames[-1].save(out_ico, format='ICO', sizes=[(s, s) for s in sizes], append_images=frames[:-1])
    # Vorschau
    prev = Image.new('RGBA', (sum(sizes) + 10 * len(sizes) + 10, 266), (255, 255, 255, 255))
    x = 10
    for f in frames:
        prev.alpha_composite(f, (x, 266 - f.height - 5)); x += f.width + 10
    prev.save(out_png)

if __name__ == '__main__':
    build(sys.argv[1], sys.argv[2])
    print('ok')
