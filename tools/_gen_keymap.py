"""生成 docs/images/keymap.png —— 游戏内口琴键位与音阶图。"""
from PIL import Image, ImageDraw, ImageFont

W, H = 1240, 820
BG = (247, 249, 251)
INK = (26, 32, 40)
DIM = (110, 122, 134)
ACCENT = (214, 88, 60)
BLUE = (44, 106, 168)
CARD = (255, 255, 255)
LINE = (219, 226, 233)

MSYH = "C:/Windows/Fonts/msyh.ttc"
MSYHB = "C:/Windows/Fonts/msyhbd.ttc"
MONO = "C:/Windows/Fonts/consola.ttf"

def f(size, bold=False):
    return ImageFont.truetype(MSYHB if bold else MSYH, size)

def mono(size):
    return ImageFont.truetype(MONO, size)

img = Image.new("RGB", (W, H), BG)
d = ImageDraw.Draw(img)

def center(text, cx, y, font, fill=INK):
    box = d.textbbox((0, 0), text, font=font)
    d.text((cx - (box[2] - box[0]) / 2, y), text, font=font, fill=fill)

def card(x0, y0, x1, y1, radius=14, fill=CARD, outline=LINE):
    d.rounded_rectangle([x0, y0, x1, y1], radius=radius, fill=fill, outline=outline, width=1)

# ── 标题 ────────────────────────────────────────────────
d.text((48, 34), "游戏内口琴：8 个音符键 + 3 个鼠标修饰键", font=f(30, True), fill=INK)
d.text((48, 80), "按住修饰键再按音符键，就得到那个音。修饰键可以同时按住（最多 +13 个半音）。",
       font=f(15), fill=DIM)

# ── 键盘区 ──────────────────────────────────────────────
card(40, 122, 1200, 356)
d.text((64, 140), "音符键 → 简谱", font=f(15, True), fill=BLUE)

keys = [("Z", "1"), ("X", "2"), ("C", "3"), ("V", "4"), ("B", "5"), ("N", "6"), ("M", "7"), (",", "1")]
kw, gap = 118, 22
startX = 64
for i, (k, jp) in enumerate(keys):
    x = startX + i * (kw + gap)
    # 键帽
    d.rounded_rectangle([x, 176, x + kw, 276], radius=12, fill=(233, 238, 244), outline=(203, 213, 224), width=2)
    d.rounded_rectangle([x, 176, x + kw, 268], radius=12, fill=(255, 255, 255), outline=(203, 213, 224), width=2)
    kb = d.textbbox((0, 0), k, font=mono(38))
    d.text((x + (kw - (kb[2] - kb[0])) / 2, 186), k, font=mono(38), fill=INK)
    # 简谱
    center(jp, x + kw / 2, 284, f(22, True), ACCENT if i == 7 else BLUE)
    if i == 7:
        # 简谱高音记号：数字上方一个实心点（不依赖组合字符，避免缺字）
        d.ellipse([x + kw / 2 - 3.5, 279, x + kw / 2 + 3.5, 286], fill=ACCENT)

d.text((64, 324), "逗号键是「该音区的高音 do」，不是第 8 个音级。音域到 C#6 封顶，所以高两个八度的 2–7 不存在。",
       font=f(13), fill=DIM)

# ── 修饰键区 ────────────────────────────────────────────
card(40, 380, 1200, 596)
d.text((64, 398), "鼠标修饰键（按住生效）", font=f(15, True), fill=BLUE)

mods = [
    ("鼠标左键", "降一个八度", "−12", (44, 106, 168)),
    ("鼠标中键", "升半音 #", "+1", (214, 88, 60)),
    ("鼠标右键", "升一个八度", "+12", (44, 106, 168)),
]
mw = 340
for i, (name, desc, delta, col) in enumerate(mods):
    x = 64 + i * (mw + 40)
    d.rounded_rectangle([x, 434, x + mw, 552], radius=12, fill=(250, 251, 253), outline=LINE, width=1)
    d.ellipse([x + 18, 456, x + 60, 498], fill=col)
    if i == 0:
        d.text((x + 30, 464), "L", font=f(18, True), fill=(255, 255, 255))
    elif i == 1:
        d.text((x + 31, 464), "M", font=f(18, True), fill=(255, 255, 255))
    else:
        d.text((x + 31, 464), "R", font=f(18, True), fill=(255, 255, 255))
    d.text((x + 74, 456), name, font=f(17, True), fill=INK)
    d.text((x + 74, 486), desc, font=f(14), fill=DIM)
    db = d.textbbox((0, 0), delta, font=mono(24))
    d.text((x + mw - 24 - (db[2] - db[0]), 458), delta, font=mono(24), fill=col)

d.text((64, 566), "三个一起按 = 升半音 + 升八度；左键 + 中键 = 降八度再升半音。",
       font=f(13), fill=DIM)

# ── 音域条 ──────────────────────────────────────────────
card(40, 620, 1200, 786)
d.text((64, 638), "实际可吹音域", font=f(15, True), fill=BLUE)
d.text((64, 668), "C3", font=mono(18), fill=DIM)
d.text((1120, 668), "C#6", font=mono(18), fill=DIM)

barX0, barX1, barY = 96, 1100, 700
d.rounded_rectangle([barX0, barY, barX1, barY + 26], radius=13, fill=(226, 232, 239))
segs = [
    (0.00, 0.32, "低音区（左键）", (222, 106, 78)),
    (0.32, 0.68, "中音区（不按）", (74, 144, 196)),
    (0.68, 1.00, "高音区（右键）", (86, 158, 120)),
]
for a, b, label, col in segs:
    x0 = barX0 + (barX1 - barX0) * a
    x1 = barX0 + (barX1 - barX0) * b
    d.rounded_rectangle([x0 + 2, barY, x1 - 2, barY + 26], radius=11, fill=col)
    center(label, (x0 + x1) / 2, barY + 4, f(13, True), (255, 255, 255))

# 中音 1 刻度
c4 = barX0 + (barX1 - barX0) * 0.32
d.line([c4, barY - 6, c4, barY + 34], fill=INK, width=2)
d.text((c4 - 26, barY - 28), "中音 1", font=f(12, True), fill=INK)

d.text((64, 754), "共 38 个半音，每个都有实体按键组合，没有省略。半音键只能升不能降，降到 b7 会自动换成 #6（同音）。",
       font=f(13), fill=DIM)

img.save("docs/images/keymap.png", quality=95)
print("keymap.png", img.size)
