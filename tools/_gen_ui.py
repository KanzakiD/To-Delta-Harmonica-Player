"""生成 docs/images/ui.png —— 界面截图 + 区域标注。

坐标基于 1276x839 的界面截图（140% DPI）。
改了 MainForm 布局后：先用 --shot 重新截图并覆盖 docs/images/ui_raw.png，
再跑本脚本，然后人工核对框位与徽章位置。

用法（在仓库根目录）：
    python tools/_gen_ui.py
"""
from PIL import Image, ImageDraw, ImageFont

SRC = "docs/images/ui_raw.png"
OUT = "docs/images/ui.png"

MSYHB = "C:/Windows/Fonts/msyhbd.ttc"

def f(size):
    return ImageFont.truetype(MSYHB, size)

base = Image.open(SRC).convert("RGBA")
W, H = base.size

overlay = Image.new("RGBA", (W, H), (0, 0, 0, 0))
d = ImageDraw.Draw(overlay)

ACCENT = (255, 122, 61)
R = 13

# (编号, 区域框, 徽章中心) —— 徽章位置是人工对准的，避开文字与按钮
regions = [
    (1, (24, 100, 296, 734), (150, 112)),
    (2, (306, 86, 946, 140), (900, 100)),
    (3, (268, 172, 946, 572), (284, 192)),
    (4, (268, 618, 946, 720), (284, 632)),
    (5, (952, 130, 1262, 700), (1240, 686)),
    (6, (268, 724, 946, 800), (920, 740)),
]

for num, (x0, y0, x1, y1), (cx, cy) in regions:
    d.rounded_rectangle([x0, y0, x1, y1], radius=10, outline=ACCENT + (225,), width=3)
    d.ellipse([cx - R, cy - R, cx + R, cy + R], fill=(230, 78, 40, 255),
              outline=(255, 255, 255, 240), width=2)
    b = d.textbbox((0, 0), str(num), font=f(15))
    d.text((cx - (b[2] - b[0]) / 2, cy - (b[3] - b[1]) / 2 - 4), str(num),
           font=f(15), fill=(255, 255, 255, 255))

out = Image.alpha_composite(base, overlay).convert("RGB")
out.save(OUT, quality=95)
print("ui.png", out.size)
