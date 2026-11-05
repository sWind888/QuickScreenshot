# -*- coding: utf-8 -*-
"""
QuickScreenshot 应用图标生成器
------------------------------------------------
纯矢量精确绘制（无 AI 生成感），逐尺寸重绘 + 超采样抗锯齿：
  - squircle 底板 + 三色斜向渐变
  - 顶部高光 / 径向微光 / 底部内阴影 / 内缘玻璃描边
  - 前景：四角取景框 + 中心镜头圆（小尺寸自动简化）
输出：
  assets/app.ico            多尺寸（16/20/24/32/40/48/64/96/128/256）
  assets/icon-256.png       256 预览
  assets/icon-preview.png   各尺寸实拍对比图
"""
import math
import os
import struct
import io

import numpy as np
from PIL import Image, ImageDraw, ImageChops, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
ASSETS = os.path.join(ROOT, "assets")
os.makedirs(ASSETS, exist_ok=True)

# 渐变三停：深蓝 → 亮蓝 → 紫
C1 = (0x1B, 0x57, 0xE2)
CM = (0x2E, 0x6B, 0xF6)
C2 = (0x7A, 0x4B, 0xF2)

SIZES = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]


# ---------------------------------------------------------------- 基础工具
def squircle_points(size, margin, n=4.3, steps=1440):
    """超级椭圆（squircle）顶点，n 越接近 4 越方，越大越圆"""
    a = (size - 2.0 * margin) / 2.0
    c = size / 2.0
    pts = []
    for i in range(steps):
        t = 2.0 * math.pi * i / steps
        ct, st = math.cos(t), math.sin(t)
        x = c + a * math.copysign(abs(ct) ** (2.0 / n), ct)
        y = c + a * math.copysign(abs(st) ** (2.0 / n), st)
        pts.append((x, y))
    return pts


def diagonal_gradient(w, angle=38.0):
    """沿对角线方向的三色线性渐变（RGBA）"""
    d = int(w * 1.55)
    g = Image.linear_gradient("L").resize((d, d), Image.BICUBIC)
    g = g.rotate(angle, resample=Image.BICUBIC, expand=True)
    gw, gh = g.size
    l, t = (gw - w) // 2, (gh - w) // 2
    g = g.crop((l, t, l + w, t + w))

    # 三停渐变：用 numpy 手算，避免 colorize 只支持三段线性造成的生硬
    v = np.asarray(g).astype(np.float32) / 255.0
    out = np.zeros((w, w, 3), dtype=np.float32)
    lo = v < 0.5
    k = (v * 2.0)
    for ch in range(3):
        out[..., ch] = np.where(
            lo, C1[ch] + (CM[ch] - C1[ch]) * k, CM[ch] + (C2[ch] - CM[ch]) * (k - 1.0)
        )
    out = np.clip(out, 0, 255).astype(np.uint8)
    return Image.fromarray(out, "RGB").convert("RGBA")


def radial_alpha(w, cx, cy, r, max_a, power=1.7):
    ys, xs = np.mgrid[0:w, 0:w].astype(np.float32)
    d = np.sqrt((xs - cx) ** 2 + (ys - cy) ** 2) / r
    a = np.clip(1.0 - d, 0.0, 1.0) ** power * max_a
    return Image.fromarray(a.astype(np.uint8), "L")


def vertical_alpha(w, stops):
    """stops: [(frac, alpha), ...] 从上到下的 alpha 曲线"""
    strip = Image.new("L", (1, w), 0)
    px = strip.load()
    for y in range(w):
        f = y / float(w - 1)
        for i in range(len(stops) - 1):
            f0, a0 = stops[i]
            f1, a1 = stops[i + 1]
            if f0 <= f <= f1:
                k = 0.0 if f1 == f0 else (f - f0) / (f1 - f0)
                px[0, y] = int(round(a0 + (a1 - a0) * k))
                break
        else:
            px[0, y] = int(stops[-1][1])
    return strip.resize((w, w), Image.BICUBIC)


def resize_premult(img, size):
    """预乘 alpha 缩放，避免透明边缘出现黑边"""
    arr = np.asarray(img.convert("RGBA")).astype(np.float32) / 255.0
    a = arr[..., 3:4]
    arr[..., :3] *= a
    pre = Image.fromarray((arr * 255.0 + 0.5).astype(np.uint8))
    pre = pre.resize((size, size), Image.LANCZOS)
    arr2 = np.asarray(pre).astype(np.float32) / 255.0
    aa = arr2[..., 3:4]
    arr2[..., :3] = np.where(aa > 1e-4, arr2[..., :3] / np.maximum(aa, 1e-4), 0.0)
    return Image.fromarray((np.clip(arr2, 0, 1) * 255.0 + 0.5).astype(np.uint8))


def tint_alpha(color, alpha_img):
    """把 L 通道 alpha 贴到纯色上，返回 RGBA"""
    layer = Image.new("RGBA", alpha_img.size, color + (0,))
    layer.putalpha(alpha_img)
    return layer


# ---------------------------------------------------------------- 前景图形
def cap_line(d, p1, p2, lw, color):
    d.line([p1, p2], fill=color, width=int(round(lw)))
    r = lw / 2.0
    for p in (p1, p2):
        d.ellipse([p[0] - r, p[1] - r, p[0] + r, p[1] + r], fill=color)


def glyph_mask(w, size):
    """相机造型的 alpha 蒙版：机身 + 顶部取景凸起 + 镜头
    大尺寸用线稿（带镜头环，细节足）；小尺寸退化为实心剪影（保证可读）"""
    gm = Image.new("L", (w, w), 0)
    g = ImageDraw.Draw(gm)

    cx, cy = 0.5 * w, 0.532 * w

    if size >= 48:
        body = [0.178 * w, 0.308 * w, 0.822 * w, 0.752 * w]
        body_r = 0.110 * w
        bump = [0.340 * w, 0.243 * w, 0.660 * w, 0.322 * w]
        bump_r = 0.040 * w
        lw = int(round(0.046 * w))
        g.rounded_rectangle(body, radius=body_r, outline=255, width=lw)
        g.rounded_rectangle(bump, radius=bump_r, fill=255)
        ro = 0.107 * w
        g.ellipse([cx - ro, cy - ro, cx + ro, cy + ro], outline=255, width=lw)

    elif size >= 28:
        body = [0.180 * w, 0.310 * w, 0.820 * w, 0.750 * w]
        body_r = 0.108 * w
        bump = [0.342 * w, 0.245 * w, 0.658 * w, 0.322 * w]
        bump_r = 0.040 * w
        lw = int(round(0.058 * w))
        g.rounded_rectangle(body, radius=body_r, outline=255, width=lw)
        g.rounded_rectangle(bump, radius=bump_r, fill=255)
        ro = 0.092 * w
        g.ellipse([cx - ro, cy - ro, cx + ro, cy + ro], fill=255)

    else:
        # 28px 以下统一走实心剪影：白块 + 镜头洞，比细线条更抗糊
        if size >= 24:
            inset, top, bottom, hole = 0.222, 0.320, 0.744, 0.106
        else:
            inset, top, bottom, hole = 0.248, 0.324, 0.740, 0.118
        body = [inset * w, top * w, (1.0 - inset) * w, bottom * w]
        bump = [(0.5 - 0.104) * w, 0.246 * w, (0.5 + 0.104) * w, 0.332 * w]
        g.rounded_rectangle(body, radius=0.118 * w, fill=255)
        g.rounded_rectangle(bump, radius=0.040 * w, fill=255)
        ro = hole * w
        g.ellipse([cx - ro, cy - ro, cx + ro, cy + ro], fill=0)

    return gm


def apply_glyph(img, w, size):
    gm = glyph_mask(w, size)
    return Image.alpha_composite(img, tint_alpha((255, 255, 255), gm))


# ---------------------------------------------------------------- 单尺寸渲染
def render(size):
    ss = 8 if size <= 64 else 4
    w = size * ss

    margin = w * 0.045
    mask = Image.new("L", (w, w), 0)
    ImageDraw.Draw(mask).polygon(squircle_points(w, margin), fill=255)

    # 底板渐变
    img = diagonal_gradient(w)
    base = Image.new("RGBA", (w, w), (0, 0, 0, 0))
    base.paste(img, (0, 0), mask)

    if size >= 32:
        # 中心径向微光，让中部不至于发闷
        glow = tint_alpha((255, 255, 255), radial_alpha(w, w * 0.5, w * 0.46, w * 0.72, 26))
        base = Image.alpha_composite(base, Image.composite(glow, Image.new("RGBA", (w, w), (0, 0, 0, 0)), mask))

        # 顶部高光
        hi = tint_alpha((255, 255, 255), vertical_alpha(w, [(0.0, 40), (0.18, 26), (0.52, 7), (1.0, 0)]))
        base = Image.alpha_composite(base, Image.composite(hi, Image.new("RGBA", (w, w), (0, 0, 0, 0)), mask))

        # 底部内阴影
        sh = tint_alpha((8, 14, 42), vertical_alpha(w, [(0.0, 0), (0.58, 0), (1.0, 40)]))
        base = Image.alpha_composite(base, Image.composite(sh, Image.new("RGBA", (w, w), (0, 0, 0, 0)), mask))

    # 内缘玻璃描边
    if size >= 48:
        ring = Image.new("RGBA", (w, w), (0, 0, 0, 0))
        rd = ImageDraw.Draw(ring)
        pts = squircle_points(w, margin + max(1.0, w * 0.006))
        rd.line(pts + [pts[0]], fill=(255, 255, 255, 30), width=max(1, int(w * 0.007)), joint="curve")
        ring = Image.composite(ring, Image.new("RGBA", (w, w), (0, 0, 0, 0)), mask)
        base = Image.alpha_composite(base, ring)

    base = apply_glyph(base, w, size)

    out = resize_premult(base, size)
    return out


# ---------------------------------------------------------------- ICO 打包
def png_bytes(im):
    buf = io.BytesIO()
    im.save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def bmp_entry(im):
    """传统 32bpp DIB 条目（小尺寸用，兼容所有 .NET / Windows 版本）"""
    w, h = im.size
    px = np.asarray(im.convert("RGBA"))
    # BGRA、自下而上
    flip = px[::-1]
    bgra = np.stack([flip[..., 2], flip[..., 1], flip[..., 0], flip[..., 3]], axis=-1)
    xor = bgra.astype(np.uint8).tobytes()
    stride = ((w + 31) // 32) * 4          # AND 掩码每行按 4 字节对齐
    andmask = b"\x00" * (stride * h)
    hdr = struct.pack(
        "<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, len(xor) + len(andmask), 0, 0, 0, 0
    )
    return hdr + xor + andmask


def pack_ico(items):
    """items: [(size, png_bytes)] → ICO 二进制（PNG 压缩条目，Vista+ 原生支持）"""
    n = len(items)
    header = struct.pack("<HHH", 0, 1, n)
    offset = 6 + 16 * n
    entries = b""
    blob = b""
    for size, data in items:
        dim = 0 if size >= 256 else size
        entries += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
        blob += data
    return header + entries + blob


# ---------------------------------------------------------------- 预览图
def lighten_bg(w, h):
    bg = Image.new("RGB", (w, h), (23, 23, 28))
    d = ImageDraw.Draw(bg)
    for y in range(h):
        f = y / float(h - 1)
        v = int(23 + 10 * (1 - f))
        d.line([(0, y), (w, y)], fill=(v, v, v + 4))
    return bg


def build_preview(icons):
    W, H = 1180, 520
    bg = lighten_bg(W, H).convert("RGBA")
    d = ImageDraw.Draw(bg)

    try:
        f_big = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 22)
        f_sm = ImageFont.truetype("C:/Windows/Fonts/msyh.ttc", 15)
    except Exception:
        f_big = f_sm = ImageFont.load_default()

    def label(xy, text, font, color=(168, 172, 186)):
        d.text(xy, text, font=font, fill=color)

    # 主图
    big = icons[256]
    bg.alpha_composite(big, (52, 132))

    label((52, 78), "QuickScreenshot  应用图标", f_big, (236, 238, 244))
    label((52, 110), "矢量精确绘制 · 多尺寸优化", f_sm)

    # 右侧：大尺寸展示（浅底 + 深底各一行）
    label((392, 74), "标准尺寸预览 / 浅色与深色背景", f_sm)

    light_panel = Image.new("RGBA", (740, 168), (246, 247, 250, 255))
    dark_panel = Image.new("RGBA", (740, 168), (32, 33, 40, 255))
    bg.alpha_composite(light_panel, (392, 100))
    bg.alpha_composite(dark_panel, (392, 282))

    row = [128, 96, 64, 48, 32, 24, 20, 16]
    x = 412
    for s in row:
        ic = icons[s]
        yl = 100 + (168 - s) // 2
        bg.alpha_composite(ic, (x, yl))
        yd = 282 + (168 - s) // 2
        bg.alpha_composite(ic, (x, yd))
        label((x, 272), "%d" % s, f_sm, (120, 124, 136))
        x += s + 26

    # 底部 1:1 实际像素
    label((52, 424), "1:1 实际像素（任务栏 / 托盘真实观感）", f_sm)
    x = 52
    for s in [16, 24, 32, 48]:
        bg.alpha_composite(icons[s], (x, 452))
        x += s + 16

    return bg.convert("RGB")


def main():
    icons = {}
    for s in SIZES:
        icons[s] = render(s)
        print("rendered %dx%d" % (s, s))

    icons[256].save(os.path.join(ASSETS, "icon-256.png"))
    items = [(s, bmp_entry(icons[s]) if s <= 64 else png_bytes(icons[s])) for s in SIZES]
    ico = pack_ico(items)
    with open(os.path.join(ASSETS, "app.ico"), "wb") as f:
        f.write(ico)
    print("ico bytes:", len(ico))

    preview = build_preview(icons)
    preview.save(os.path.join(ASSETS, "icon-preview.png"))
    print("done")


if __name__ == "__main__":
    main()
