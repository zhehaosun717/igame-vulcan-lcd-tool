"""「工作中」动画候选（480x128 GIF）：Codex 3 个 + DeepSeek Harness 3 个，外加总览图。

用法：
  python tools/make_work_candidates.py              生成到 <仓库>/anim-candidates/
  python tools/make_work_candidates.py OUT_DIR      生成到指定目录
  python tools/make_work_candidates.py --check FFMPEG [OUT_DIR]
      生成后再用屏幕转换链同款 ffmpeg 滤镜在 %TEMP% 重编码，逐帧对比色差（不上传、不连屏幕）。

所有运动都按 t = f / N 周期取值，首尾帧自然衔接；随机数固定种子，结果可重复。
"""
import math
import os
import random
import subprocess
import sys
import tempfile

from PIL import Image, ImageDraw, ImageFont, ImageSequence

W, H = 480, 128
S = 3  # 超采样倍数，画完缩小
FONT_B = r"C:\Windows\Fonts\msyhbd.ttc"
FONT_R = r"C:\Windows\Fonts\msyh.ttc"
_font_cache = {}


def font(path, size):
    key = (path, size)
    if key not in _font_cache:
        _font_cache[key] = ImageFont.truetype(path, int(size * S))
    return _font_cache[key]


def lerp(a, b, k):
    k = max(0.0, min(1.0, k))
    return tuple(int(round(a[i] + (b[i] - a[i]) * k)) for i in range(3))


def canvas(bg):
    im = Image.new("RGB", (W * S, H * S), bg)
    return im, ImageDraw.Draw(im)


def finish(im):
    return im.resize((W, H), Image.LANCZOS)


def text(d, x, y, s, path, size, fill):
    d.text((x * S, y * S), s, font=font(path, size), fill=fill)


def text_w(d, s, path, size):
    return d.textlength(s, font=font(path, size)) / S


def border(d, col, width=2, inset=6, radius=12):
    d.rounded_rectangle([inset * S, inset * S, (W - 1 - inset) * S, (H - 1 - inset) * S],
                        radius=radius * S, outline=col, width=width * S)


# =====================================================================
# Codex：冷色系，终端 / 代码 / 扫描
# =====================================================================
CX_BG = (10, 14, 24)
CX_BLUE = (60, 130, 255)
CX_CYAN = (96, 200, 255)
CX_TEXT = (232, 238, 248)
CX_SUB = (140, 158, 185)
CX_DIM = (30, 44, 70)
CX_TITLE = "Codex 正在工作"


def cx_a():
    """终端光标：终端窗口图标 + 副标题逐字打出、停留、淡出，块状光标慢速闪烁。"""
    N, frames = 40, []
    sub = "读代码 · 改代码 · 跑测试"
    for f in range(N):
        im, d = canvas(CX_BG)
        # 边框缓慢呼吸：保证每帧都不同，避免 Pillow 合并相同帧导致单帧时长超标
        border(d, lerp(CX_BG, CX_BLUE, 0.24 + 0.10 * math.sin(f / N * math.tau)))
        x0, y0, x1, y1 = 22, 28, 108, 100
        d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], radius=9 * S, fill=(14, 22, 38),
                            outline=CX_BLUE, width=3 * S)
        d.line([(x0 * S, (y0 + 15) * S), (x1 * S, (y0 + 15) * S)], fill=lerp(CX_BG, CX_BLUE, 0.5), width=2 * S)
        for i, c in enumerate([(255, 110, 100), (255, 190, 80), (90, 210, 130)]):
            cx, cy = (x0 + 11 + i * 10) * S, (y0 + 8) * S
            d.ellipse([cx - 3 * S, cy - 3 * S, cx + 3 * S, cy + 3 * S], fill=lerp(CX_BG, c, 0.55))
        d.line([((x0 + 16) * S, (y0 + 30) * S), ((x0 + 30) * S, (y0 + 42) * S), ((x0 + 16) * S, (y0 + 54) * S)],
               fill=CX_CYAN, width=5 * S, joint="curve")
        if (f // 10) % 2 == 0:  # 750ms 亮 / 750ms 灭
            d.rectangle([(x0 + 38) * S, (y0 + 48) * S, (x0 + 60) * S, (y0 + 54) * S], fill=CX_CYAN)
        text(d, 128, 20, CX_TITLE, FONT_B, 32, CX_TEXT)
        n = min(len(sub), f)
        k = 1.0 if f < 31 else 1.0 - (f - 31) / 9  # 末 9 帧淡出，回到第 0 帧的空行
        typed = sub[:n]
        text(d, 130, 74, "›", FONT_B, 17, CX_BLUE)
        text(d, 146, 74, typed, FONT_R, 17, lerp(CX_BG, CX_SUB, k))
        cxp = 146 + text_w(d, typed, FONT_R, 17) + 3
        if n < len(sub) or (f // 5) % 2 == 0:
            d.rectangle([cxp * S, 78 * S, (cxp + 9) * S, 96 * S], fill=lerp(CX_BG, CX_BLUE, 0.9 * max(k, 0.35)))
        frames.append(finish(im))
    return frames, 80


def cx_b():
    """代码流：左侧代码行持续上滚，经过中线时被点亮；副标题三个阶段词依次高亮。"""
    N, frames = 36, []
    rng = random.Random(7)
    lines = []
    for _ in range(16):
        indent = rng.choice([0, 0, 1, 1, 2])
        segs, x = [], 4 + indent * 9
        for _ in range(rng.choice([1, 2, 2, 3])):
            ln = rng.randint(8, 26)
            col = rng.choice(["blue", "cyan", "dim", "dim"])
            segs.append((x, ln, col))
            x += ln + 4
            if x > 82:
                break
        lines.append(segs)
    pitch, period = 11, 16 * 11
    px0, py0, px1, py1 = 20, 18, 112, 110
    mid = (py0 + py1) / 2
    words = ["读取", "编辑", "测试"]
    for f in range(N):
        im, d = canvas(CX_BG)
        border(d, lerp(CX_BG, CX_BLUE, 0.28))
        d.rounded_rectangle([px0 * S, py0 * S, px1 * S, py1 * S], radius=8 * S, fill=(13, 20, 34),
                            outline=lerp(CX_BG, CX_BLUE, 0.45), width=2 * S)
        d.rectangle([(px0 + 2) * S, (mid - 6) * S, (px1 - 2) * S, (mid + 6) * S], fill=(18, 32, 58))
        off = f / N * period
        for i, segs in enumerate(lines):
            for rep in (0, 1):
                y = py0 + 8 + i * pitch - off + rep * period
                if y < py0 + 4 or y > py1 - 8:
                    continue
                edge = min(y - (py0 + 4), (py1 - 8) - y) / 14  # 上下边缘渐隐
                near = max(0.0, 1 - abs(y + 2.5 - mid) / 10)
                for sx, ln, col in segs:
                    base = {"blue": CX_BLUE, "cyan": CX_CYAN, "dim": (70, 92, 130)}[col]
                    c = lerp(base, (200, 230, 255), 0.45 * near) if near > 0 else base
                    c = lerp((13, 20, 34), c, min(1.0, edge) * (0.55 + 0.45 * near))
                    d.rounded_rectangle([(px0 + sx) * S, y * S, (px0 + sx + ln) * S, (y + 5) * S],
                                        radius=2 * S, fill=c)
        text(d, 130, 20, CX_TITLE, FONT_B, 32, CX_TEXT)
        cur = (f * 3) // N
        x = 132
        for i, w in enumerate(words):
            col = CX_CYAN if i == cur else CX_SUB
            text(d, x, 74, w, FONT_B if i == cur else FONT_R, 17, col)
            x += text_w(d, w, FONT_B, 17) + 8
            if i < 2:
                text(d, x, 74, "→", FONT_R, 17, lerp(CX_BG, CX_SUB, 0.6))
                x += text_w(d, "→", FONT_R, 17) + 8
        frames.append(finish(im))
    return frames, 80


def cx_c():
    """扫描线：</> 图标内横向扫描线 + 整卡淡蓝光束横扫 + 底部不定进度条。"""
    N, frames = 40, []
    for f in range(N):
        t = f / N
        im, d = canvas(CX_BG)
        bx = -70 + t * (W + 140)  # 光束在可视区外首尾衔接
        for dx in range(-35, 36):
            k = 0.16 * (1 - abs(dx) / 35) ** 2
            x = bx + dx
            if 0 <= x < W and k > 0.004:
                d.rectangle([int(x * S), 0, int(x * S) + S - 1, H * S], fill=lerp(CX_BG, CX_BLUE, k))
        border(d, lerp(CX_BG, CX_BLUE, 0.3))
        x0, y0, x1, y1 = 26, 26, 102, 102
        d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], radius=16 * S, fill=(14, 24, 44),
                            outline=CX_BLUE, width=3 * S)
        sp = (t * 2) % 1
        sy = y0 + 6 + sp * (y1 - y0 - 12)
        amp = math.sin(math.pi * sp)
        for j in range(6):
            yy = sy - j * 3
            if yy > y0 + 4:
                d.line([((x0 + 6) * S, yy * S), ((x1 - 6) * S, yy * S)],
                       fill=lerp((14, 24, 44), CX_CYAN, amp * (0.75 if j == 0 else 0.22 * (1 - j / 6))), width=2 * S)
        g = lerp(CX_BLUE, CX_CYAN, 0.4)
        d.line([((x0 + 26) * S, 50 * S), ((x0 + 14) * S, 64 * S), ((x0 + 26) * S, 78 * S)], fill=g, width=5 * S, joint="curve")
        d.line([((x1 - 26) * S, 50 * S), ((x1 - 14) * S, 64 * S), ((x1 - 26) * S, 78 * S)], fill=g, width=5 * S, joint="curve")
        d.line([((x0 + 43) * S, 48 * S), ((x0 + 33) * S, 80 * S)], fill=CX_TEXT, width=4 * S)
        text(d, 126, 16, CX_TITLE, FONT_B, 32, CX_TEXT)
        text(d, 128, 64, "处理任务中", FONT_R, 16, CX_SUB)
        tx0, tx1, ty = 128, 452, 98
        d.rounded_rectangle([tx0 * S, ty * S, tx1 * S, (ty + 5) * S], radius=3 * S, fill=CX_DIM)
        seg = 90
        p = tx0 - seg + t * (tx1 - tx0 + seg)
        a, b = max(tx0, p), min(tx1, p + seg)
        if b > a:
            steps = 24
            for i in range(steps):
                u0, u1 = max(a, p + seg * i / steps), min(b, p + seg * (i + 1) / steps)
                if u1 > u0:
                    d.rectangle([u0 * S, ty * S, u1 * S, (ty + 5) * S], fill=lerp(CX_BLUE, CX_CYAN, i / steps))
        frames.append(finish(im))
    return frames, 70


# =====================================================================
# DeepSeek Harness：品牌主色（取自 palette.json 的 dsh.working），鲸鱼
# =====================================================================
DS_BG = (14, 17, 32)
from palette_generated import CLIENT_RGB as _CLIENT_RGB
DS_BLUE = _CLIENT_RGB["dsh"]["working"]  # 来自 integration/palette.json
DS_LIGHT = (150, 172, 255)
DS_BELLY = (108, 134, 255)
DS_TEXT = (238, 241, 250)
DS_SUB = (150, 158, 184)
DS_TITLE = "DeepSeek 正在工作"
DS_SUBT = "DeepSeek Harness · working"


def _rot(p, c, a):
    x, y = p[0] - c[0], p[1] - c[1]
    ca, sa = math.cos(a), math.sin(a)
    return (c[0] + x * ca - y * sa, c[1] + x * sa + y * ca)


def _leaf(P, ang, ln, wd, n=14):
    top, bot = [], []
    dx, dy = math.cos(ang), math.sin(ang)
    nx, ny = -dy, dx
    for i in range(n + 1):
        s = i / n
        cx, cy = P[0] + dx * s * ln, P[1] + dy * s * ln
        w = wd * math.sin(math.pi * min(s, 0.999)) ** 0.8
        top.append((cx + nx * w, cy + ny * w))
        bot.append((cx - nx * w * 0.55, cy - ny * w * 0.55))
    return top + bot[::-1]


def _thick(L, u):
    return 0.23 * L * math.sqrt(u) * (1 - u) ** 0.9 / 0.402


def whale(d, cx, cy, L, flap=0.0, rot=0.0, color=DS_BLUE, eye=DS_BG, belly=None):
    """朝左的鲸鱼：圆钝的头、渐细并上翘的尾柄、两片尾鳍。坐标单位为基准像素。
    返回喷气孔位置（基准像素）。"""
    R = L * (0.16 + 0.07 * flap)  # 尾巴上翘量，随 flap 摆动
    top, bot, n = [], [], 48
    for i in range(n + 1):
        u = i / n
        x = cx - L / 2 + u * L
        yc = cy - R * u ** 3
        th = _thick(L, u)
        top.append((x, yc - th))
        bot.append((x, yc + th * 0.82))
    P = (cx + L / 2, cy - R)
    a = math.atan2(-3 * R, L)
    up = _leaf(P, a - 0.95 - 0.12 * flap, 0.30 * L, 0.10 * L)
    dn = _leaf(P, a + 0.55 + 0.10 * flap, 0.24 * L, 0.085 * L)
    c = (cx, cy)
    for poly in (up, dn, top + bot[::-1]):
        d.polygon([(x * S, y * S) for x, y in (_rot(p, c, rot) for p in poly)], fill=color)
    if belly:
        outer, inner = [], []
        for i in range(4, 30):
            u = i / n
            x = cx - L / 2 + u * L
            yc = cy - R * u ** 3
            outer.append((x, yc + _thick(L, u) * 0.82))
            inner.append((x, yc + _thick(L, u) * 0.40))
        d.polygon([(x * S, y * S) for x, y in (_rot(p, c, rot) for p in outer + inner[::-1])], fill=belly)
    ex, ey = _rot((cx - L * 0.30, cy - L * 0.03), c, rot)
    er = L * 0.036
    d.ellipse([(ex - er) * S, (ey - er) * S, (ex + er) * S, (ey + er) * S], fill=eye)
    u = 0.24
    hx = cx - L / 2 + u * L
    hy = cy - R * u ** 3 - _thick(L, u)
    return _rot((hx, hy), c, rot)


def ds_title(d, f, N, x=148):
    # 30px：带三个点时右侧仍留出边框余量
    dots = "." * (1 + (f * 3 // N) % 3)
    text(d, x, 22, DS_TITLE + dots, FONT_B, 30, DS_TEXT)


def ds_a():
    """游动：鲸鱼原地向左游，身体起伏、尾鳍摆动；水流细线向后掠过，气泡上浮。"""
    N, frames = 36, []
    rng = random.Random(11)
    streaks = [(rng.uniform(0, 1), rng.uniform(26, 104), rng.uniform(8, 18)) for _ in range(9)]
    bubbles = [(rng.uniform(0, 1), rng.uniform(-6, 6), rng.uniform(1.6, 3.2)) for _ in range(5)]
    for f in range(N):
        t = f / N
        im, d = canvas(DS_BG)
        border(d, lerp(DS_BG, DS_BLUE, 0.30))
        for ph, y, ln in streaks:
            x = 8 + ((ph + t * 2) % 1) * 128  # 向右掠过（鲸鱼朝左游）
            k = math.sin(math.pi * (x - 8) / 128) * 0.35
            d.rounded_rectangle([x * S, y * S, (x + ln) * S, (y + 1.6) * S], radius=S, fill=lerp(DS_BG, DS_LIGHT, k))
        flap = math.sin(t * math.tau * 2)
        bob = 2.2 * math.sin(t * math.tau)
        hole = whale(d, 70, 66 + bob, 88, flap=flap, rot=0.04 * math.cos(t * math.tau), belly=DS_BELLY)
        for ph, dx, r in bubbles:
            p = (ph + t) % 1
            bx = hole[0] - 14 + dx + 3 * math.sin(p * math.tau * 1.5)
            by = hole[1] - 2 - p * 34
            k = math.sin(math.pi * p)
            if by > 10:
                d.ellipse([(bx - r) * S, (by - r) * S, (bx + r) * S, (by + r) * S],
                          outline=lerp(DS_BG, DS_LIGHT, k), width=S)
        ds_title(d, f, N)
        text(d, 150, 74, DS_SUBT, FONT_R, 16, DS_SUB)
        frames.append(finish(im))
    return frames, 70


def ds_b():
    """喷水：鲸鱼浮在水面轻轻起伏，头顶喷出一簇持续的水花，水面有细波纹。"""
    N, frames = 36, []
    rng = random.Random(23)
    drops = [(j / 22, rng.uniform(-1, 1), rng.uniform(0.75, 1.0), rng.uniform(1.4, 2.8)) for j in range(22)]
    for f in range(N):
        t = f / N
        im, d = canvas(DS_BG)
        border(d, lerp(DS_BG, DS_BLUE, 0.30))
        wy = 96
        # 水面铺满整卡底部（在边框内），波纹按整周期滚动
        pts = [(x * S, (wy + 1.6 * math.sin(math.tau * (x * 8 / 460 + t))) * S) for x in range(9, 472, 2)]
        water = pts + [(471 * S, 114 * S), (9 * S, 114 * S)]
        bob = 1.5 * math.sin(t * math.tau)
        hole = whale(d, 66, 82 + bob, 84, flap=0.3 * math.sin(t * math.tau), belly=DS_BELLY)
        d.polygon(water, fill=(22, 30, 64))  # 水面遮住鲸鱼下半身
        d.line(pts, fill=lerp(DS_BG, DS_BLUE, 0.7), width=2 * S)
        border(d, lerp(DS_BG, DS_BLUE, 0.30))
        hx, hy = hole
        for ph, spread, v, r in drops:
            p = (ph + t) % 1
            x = hx + spread * 22 * p
            y = hy - 2 - (78 * v) * p + 52 * v * p * p
            if y < 8:
                continue
            k = (1 - p) ** 0.7 * min(1.0, p * 8)
            rr = r * (1 - 0.4 * p)
            d.ellipse([(x - rr) * S, (y - rr) * S, (x + rr) * S, (y + rr) * S], fill=lerp(DS_BG, DS_LIGHT, 0.95 * k))
        h = 16 + 3 * math.sin(t * math.tau * 2)
        d.polygon([((hx - 2) * S, hy * S), ((hx + 2) * S, hy * S), ((hx + 1) * S, (hy - h) * S), ((hx - 1) * S, (hy - h) * S)],
                  fill=lerp(DS_BG, DS_LIGHT, 0.8))
        ds_title(d, f, N)
        text(d, 150, 64, DS_SUBT, FONT_R, 16, DS_SUB)  # 放在水面线之上
        frames.append(finish(im))
    return frames, 80


def ds_c():
    """深海波浪：整卡底部三层波浪以不同速度流动，小鲸鱼随前浪起伏倾斜。"""
    N, frames = 40, []
    bgimg = Image.new("RGB", (W * S, H * S), DS_BG)  # 纯色底：渐变底会让 GIF 超过 600 KB
    layers = [  # 基线, 振幅, 波数(整周期), 每循环移动的波长数, 颜色
        (100, 4.0, 3, 1, (30, 42, 100)),
        (106, 3.5, 4, -1, (44, 62, 160)),
        (113, 3.0, 5, 2, (66, 94, 230)),
    ]

    def wave_y(layer, x, t):
        base, amp, n, m, _ = layer
        return base + amp * math.sin(math.tau * (x * n / W + m * t))

    for f in range(N):
        t = f / N
        im = bgimg.copy()
        d = ImageDraw.Draw(im)
        for li, layer in enumerate(layers):
            pts = [(x * S, wave_y(layer, x, t) * S) for x in range(0, W + 1, 3)]
            d.polygon(pts + [(W * S, H * S), (0, H * S)], fill=layer[4])
            if li == 1:  # 鲸鱼夹在中层与前层之间
                wx = 70
                y0 = wave_y(layers[2], wx, t)
                slope = (wave_y(layers[2], wx + 6, t) - wave_y(layers[2], wx - 6, t)) / 12
                whale(d, wx, y0 - 36, 72, flap=math.sin(t * math.tau * 2), rot=math.atan(slope) * 1.6,
                      belly=(110, 136, 255))
        pts = [(x * S, wave_y(layers[2], x, t) * S) for x in range(0, W + 1, 3)]
        d.line(pts, fill=lerp(DS_BLUE, DS_LIGHT, 0.5), width=2 * S)
        ds_title(d, f, N)
        text(d, 150, 64, DS_SUBT, FONT_R, 16, DS_SUB)
        frames.append(finish(im))
    return frames, 70


CANDIDATES = [
    ("cx-a", "终端光标", "终端窗口图标 + 副标题逐字打出后淡出，块状光标慢闪", cx_a),
    ("cx-b", "代码流", "左侧代码行持续上滚、过中线被点亮，读取→编辑→测试轮流高亮", cx_b),
    ("cx-c", "扫描线", "</> 图标内扫描线 + 整卡淡蓝光束横扫 + 底部不定进度条", cx_c),
    ("ds-a", "游动", "鲸鱼原地向左游、尾鳍摆动，水流细线后掠，气泡上浮", ds_a),
    ("ds-b", "喷水", "鲸鱼浮在水面轻轻起伏，头顶持续喷出水花", ds_b),
    ("ds-c", "深海波浪", "整卡底部三层波浪不同速流动，小鲸鱼随前浪起伏倾斜", ds_c),
]


def save_gif(frames, path, ms):
    # GIF 时长单位是 10ms，帧间隔必须是 10 的倍数，否则会被截断
    assert ms % 10 == 0 and 60 <= ms <= 90 and len(frames) <= 40
    frames[0].save(path, save_all=True, append_images=frames[1:], duration=ms, loop=0, optimize=False, disposal=2)


def overview(results, path):
    gap, label_h, cols = 10, 30, 4
    ow = cols * W + (cols + 1) * gap
    oh = len(results) * (label_h + H + gap) + gap
    im = Image.new("RGB", (ow, oh), (24, 24, 26))
    d = ImageDraw.Draw(im)
    fb = ImageFont.truetype(FONT_B, 18)
    fr = ImageFont.truetype(FONT_R, 16)
    y = gap
    for name, style, desc, frames, ms in results:
        head = f"{name}  {style}"
        d.text((gap, y + 4), head, font=fb, fill=(240, 240, 240))
        x = gap + d.textlength(head, font=fb) + 16
        d.text((x, y + 6), f"{desc}   ({len(frames)} 帧 × {ms}ms)", font=fr, fill=(170, 170, 175))
        y += label_h
        n = len(frames)
        for i in range(cols):
            im.paste(frames[(i * n) // cols], (gap + i * (W + gap), y))
        y += H + gap
    im.save(path)


def gif_frames(path):
    im = Image.open(path)
    return [(fr.convert("RGB").copy(), fr.info.get("duration", 0)) for fr in ImageSequence.Iterator(im)]


def diff(a, b):
    """平均绝对通道差（0-255）与抽样 99 分位通道差。"""
    pa, pb = a.tobytes(), b.tobytes()
    ds = sorted(abs(x - y) for x, y in zip(pa[::7], pb[::7]))
    mean = sum(abs(x - y) for x, y in zip(pa, pb)) / len(pa)
    return mean, ds[int(len(ds) * 0.99)]


def check(ffmpeg, out_dir):
    tmp = os.path.join(tempfile.gettempdir(), "gpulcd-anim-check")
    os.makedirs(tmp, exist_ok=True)
    vf = ("fps=30,scale=480:128:force_original_aspect_ratio=decrease,pad=480:128:(ow-iw)/2:(oh-ih)/2:black,"
          "split[a][b];[a]palettegen[p];[b][p]paletteuse")
    ok = True
    for name, *_ in CANDIDATES:
        src = os.path.join(out_dir, name + ".gif")
        dst = os.path.join(tmp, name + "-ffmpeg.gif")
        rc = subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", src, "-vf", vf, dst], capture_output=True, text=True)
        a, b = gif_frames(src), gif_frames(dst)
        starts, acc = [], 0
        for _, ms in a:
            starts.append(acc)
            acc += ms
        means, p99s, tb = [], [], 0
        for img, ms in b:  # 按时间把重编码帧对回源帧
            mid = (tb + ms / 2) % acc
            idx = max(i for i, s in enumerate(starts) if s <= mid)
            m, p = diff(a[idx][0], img)
            means.append(m)
            p99s.append(p)
            tb += ms
        good = rc.returncode == 0 and max(means) < 6 and b[0][0].size == (W, H)
        ok &= good
        print(f"{name}: ffmpeg exit={rc.returncode} out={os.path.getsize(dst)}B frames={len(b)} size={b[0][0].size} "
              f"meanDelta avg={sum(means) / len(means):.2f} max={max(means):.2f} p99Delta max={max(p99s)} "
              f"{'OK' if good else 'FAIL'} {rc.stderr.strip()}")
    print("ffmpeg -y -loglevel error -i <src> -vf \"" + vf + "\" " + os.path.join(tmp, "<name>-ffmpeg.gif"))
    return ok


def main(argv):
    ffmpeg = None
    if argv and argv[0] == "--check":
        ffmpeg, argv = argv[1], argv[2:]
    repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
    out_dir = argv[0] if argv else os.path.join(repo, "anim-candidates")
    os.makedirs(out_dir, exist_ok=True)
    results = []
    for name, style, desc, fn in CANDIDATES:
        frames, ms = fn()
        path = os.path.join(out_dir, name + ".gif")
        save_gif(frames, path, ms)
        seam = diff(frames[-1], frames[0])[0]
        step = sum(diff(frames[i], frames[i + 1])[0] for i in range(len(frames) - 1)) / (len(frames) - 1)
        print(f"{name}: {W}x{H} {len(frames)} frames {ms}ms {os.path.getsize(path)}B "
              f"seamDelta={seam:.2f} avgStepDelta={step:.2f}  {style}：{desc}")
        results.append((name, style, desc, frames, ms))
    overview(results, os.path.join(out_dir, "overview.png"))
    print("overview:", os.path.join(out_dir, "overview.png"))
    if ffmpeg:
        return 0 if check(ffmpeg, out_dir) else 1
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
