import sys
from PIL import Image, ImageDraw, ImageFilter
out_ico, out_png = sys.argv[1], sys.argv[2]
S = 1024
img = Image.new('RGBA', (S, S), (0, 0, 0, 0))
# background: rounded square, vertical blue gradient
grad = Image.new('RGBA', (S, S))
gd = ImageDraw.Draw(grad)
for y in range(S):
    t = y / S
    gd.line([(0, y), (S, y)], fill=(int(18 + 20 * t), int(58 - 20 * t), int(150 - 40 * t), 255))
mask = Image.new('L', (S, S), 0)
ImageDraw.Draw(mask).rounded_rectangle([24, 24, S - 24, S - 24], radius=210, fill=255)
img.paste(grad, (0, 0), mask)
d = ImageDraw.Draw(img)
W = (255, 255, 255, 255)
# controller body: centre bar + two grips (generic gamepad silhouette)
cx, cy = S // 2, 600
d.rounded_rectangle([cx - 250, cy - 120, cx + 250, cy + 95], radius=90, fill=W)
for sx in (-1, 1):
    gx = cx + sx * 215
    d.ellipse([gx - 120, cy - 120, gx + 120, cy + 120], fill=W)
    d.rounded_rectangle([gx - 105 + sx * 20, cy - 20, gx + 105 + sx * 20, cy + 230], radius=100, fill=W)
# triggers on top (accent)
A = (255, 196, 64, 255)
for sx in (-1, 1):
    tx = cx + sx * 215
    d.rounded_rectangle([tx - 85, cy - 185, tx + 85, cy - 125], radius=28, fill=A)
# inner details in background colour
B = (22, 52, 140, 255)
d.ellipse([cx - 235 - 45, cy - 75, cx - 235 + 45, cy + 15], fill=B)  # left stick-ish d-pad area
d.ellipse([cx + 235 - 45, cy - 75, cx + 235 + 45, cy + 15], fill=B)
d.ellipse([cx - 115, cy - 10, cx - 45, cy + 60], fill=B)
d.ellipse([cx + 45, cy - 10, cx + 115, cy + 60], fill=B)
# vibration arcs above
for i, r in enumerate((110, 185, 260)):
    w = 40 - i * 4
    box = [cx - r, 400 - r, cx + r, 400 + r]
    d.arc(box, start=205, end=250, fill=W, width=w)
    d.arc(box, start=290, end=335, fill=W, width=w)
img = img.filter(ImageFilter.SMOOTH)
img.save(out_png)
img.save(out_ico, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
print('ok')
