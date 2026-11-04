"""最终 9 张状态动画（480x128 GIF）：Claude / Codex / DeepSeek Harness × 工作中 / 等待确认 / 本轮完成。

三路统一 9 色（显卡屏、SignalRGB、点阵屏共用）：
  Claude Code       工作 #E8622C  等待 #FFD21F  完成 #5BD44A   （沿用 make_claude_anims.py 的设计，只换颜色）
  Codex             工作 #00C8F0  等待 #FF3DA8  完成 #C6F01E   （扫描线：</> 图标 + 光束 + 底部进度条）
  DeepSeek Harness  工作 #4D6BFE  等待 #A24DFF  完成 #10D9A0   （鲸鱼浮在三层波浪上）

用法：
  python tools/make_brand_anims.py [--check FFMPEG] [--old OLD_DIR]
    生成 anims/{cc,ds}{work,ask,done}.gif、integration/anims/cx{work,ask,done}.gif
    和 anim-candidates/final-overview.png。
    --check：用屏幕转换链同款 ffmpeg 滤镜在 %TEMP% 重编码，逐帧对比色差（不上传、不连屏幕）。
    --old：旧版动画目录，用来在总览图左侧放旧版帧（默认是 1.0.7 之前的备份目录）。
所有运动都按 t = f / N 周期取值，首尾帧自然衔接；结果确定，可重复生成。
"""
import math
import os
import subprocess
import sys
import tempfile

from PIL import Image, ImageDraw, ImageFont, ImageSequence

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import make_work_candidates as wc  # noqa: E402  复用画布、文字、鲸鱼与色差工具
from make_work_candidates import S, W, H, FONT_B, FONT_R, lerp, canvas, finish, text, text_w, border, whale  # noqa: E402

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ANIMS = os.path.join(REPO, "anims")                      # cc*/ds* 的来源目录（package.ps1:71）
CX_ANIMS = os.path.join(REPO, "integration", "anims")   # cx* 的来源目录（package.ps1:84、README）


def out_path(name):
    return os.path.join(CX_ANIMS if name.startswith("cx") else ANIMS, name + ".gif")
OLD_DEFAULT = r"C:\Users\Sun_Local\tools\GpuLcd\backups\anims-before-1.0.7"
WHITE = (255, 255, 255)


def hexrgb(h):
    return tuple(int(h[i:i + 2], 16) for i in (1, 3, 5))


COLORS = {
    "cc": {"work": "#E8622C", "ask": "#FFD21F", "done": "#5BD44A"},
    "cx": {"work": "#00C8F0", "ask": "#FF3DA8", "done": "#C6F01E"},
    "ds": {"work": "#4D6BFE", "ask": "#A24DFF", "done": "#10D9A0"},
}
BRAND = {"cc": "Claude Code", "cx": "Codex", "ds": "DeepSeek Harness"}
STATE = {"work": "工作中", "ask": "等待确认", "done": "本轮完成"}


def fit(d, x, y, s, path, size, fill, right=456):
    """文字超出右边界就逐级缩小字号。"""
    while size > 18 and x + text_w(d, s, path, size) > right:
        size -= 1
    text(d, x, y, s, path, size, fill)


def breath(t, cycles):
    """0..1 的平滑呼吸，t=0 与 t=1 相等。"""
    return 0.5 - 0.5 * math.cos(math.tau * cycles * t)


def check_mark(d, cx, cy, r, col, width):
    a, b, c = (cx - 0.50 * r, cy + 0.02 * r), (cx - 0.12 * r, cy + 0.40 * r), (cx + 0.55 * r, cy - 0.38 * r)
    d.line([(a[0] * S, a[1] * S), (b[0] * S, b[1] * S), (c[0] * S, c[1] * S)], fill=col, width=int(width * S), joint="curve")


# =====================================================================
# Codex：扫描线视觉语言（cx-c）
# =====================================================================
CX_BG = (10, 14, 24)
CX_TILE = (14, 22, 40)
CX_TEXT = (232, 238, 248)
CX_SUB = (140, 158, 185)
CX_DIM = (30, 40, 60)


def cx_beam(d, col, t, strength):
    bx = -70 + t * (W + 140)  # 光束在可视区外首尾衔接
    for dx in range(-35, 36):
        k = strength * (1 - abs(dx) / 35) ** 2
        x = bx + dx
        if 0 <= x < W and k > 0.004:
            d.rectangle([int(x * S), 0, int(x * S) + S - 1, H * S], fill=lerp(CX_BG, col, k))


def cx_frame(state, f, N):
    col = hexrgb(COLORS["cx"][state])
    light = lerp(col, WHITE, 0.40)
    t = f / N
    im, d = canvas(CX_BG)
    x0, y0, x1, y1 = 26, 26, 102, 102
    tx0, tx1, ty = 128, 452, 98
    if state == "work":
        cx_beam(d, col, t, 0.16)
        border(d, lerp(CX_BG, col, 0.30))
        d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], radius=16 * S, fill=CX_TILE, outline=col, width=3 * S)
        sp = (t * 2) % 1
        sy = y0 + 6 + sp * (y1 - y0 - 12)
        amp = math.sin(math.pi * sp)
        for j in range(6):
            yy = sy - j * 3
            if yy > y0 + 4:
                d.line([((x0 + 6) * S, yy * S), ((x1 - 6) * S, yy * S)],
                       fill=lerp(CX_TILE, light, amp * (0.75 if j == 0 else 0.22 * (1 - j / 6))), width=2 * S)
        g = lerp(col, light, 0.4)
        d.line([((x0 + 26) * S, 50 * S), ((x0 + 14) * S, 64 * S), ((x0 + 26) * S, 78 * S)], fill=g, width=5 * S, joint="curve")
        d.line([((x1 - 26) * S, 50 * S), ((x1 - 14) * S, 64 * S), ((x1 - 26) * S, 78 * S)], fill=g, width=5 * S, joint="curve")
        d.line([((x0 + 43) * S, 48 * S), ((x0 + 33) * S, 80 * S)], fill=CX_TEXT, width=4 * S)
        fit(d, 126, 16, "Codex 正在工作", FONT_B, 32, CX_TEXT)
        text(d, 128, 64, "处理任务中", FONT_R, 16, CX_SUB)
        d.rounded_rectangle([tx0 * S, ty * S, tx1 * S, (ty + 5) * S], radius=3 * S, fill=CX_DIM)
        seg = 90
        p = tx0 - seg + t * (tx1 - tx0 + seg)
        a, b = max(tx0, p), min(tx1, p + seg)
        steps = 24
        for i in range(steps):
            u0, u1 = max(a, p + seg * i / steps), min(b, p + seg * (i + 1) / steps)
            if u1 > u0:
                d.rectangle([u0 * S, ty * S, u1 * S, (ty + 5) * S], fill=lerp(col, light, i / steps))
    elif state == "ask":
        k = breath(t, 2)  # 一个循环两次呼吸（约 1.1 秒一次）
        border(d, lerp(CX_BG, col, 0.30 + 0.60 * k), width=3)
        d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], radius=16 * S, fill=lerp(CX_TILE, col, 0.06 + 0.14 * k),
                            outline=lerp(CX_BG, col, 0.55 + 0.45 * k), width=3 * S)
        g = lerp(col, light, 0.3 * k)
        d.rounded_rectangle([59 * S, 40 * S, 69 * S, 74 * S], radius=4 * S, fill=g)
        d.ellipse([58 * S, 80 * S, 70 * S, 92 * S], fill=g)
        fit(d, 126, 16, "Codex 等待你确认", FONT_B, 32, CX_TEXT)
        text(d, 128, 64, "请回到任务窗口确认", FONT_R, 16, CX_SUB)
        d.rounded_rectangle([tx0 * S, ty * S, tx1 * S, (ty + 5) * S], radius=3 * S,
                            fill=lerp(CX_DIM, col, 0.30 + 0.60 * k))
    else:  # done
        k = breath(t, 1)  # 慢速柔光：始终保持高亮，只做小幅明暗
        cx_beam(d, col, t, 0.07)
        border(d, lerp(CX_BG, col, 0.45 + 0.15 * k))
        d.rounded_rectangle([x0 * S, y0 * S, x1 * S, y1 * S], radius=16 * S, fill=lerp(CX_TILE, col, 0.06 + 0.06 * k),
                            outline=col, width=3 * S)
        check_mark(d, 64, 65, 30, lerp(col, light, 0.35 * k), 7)
        fit(d, 126, 16, "Codex 本轮完成", FONT_B, 32, CX_TEXT)
        text(d, 128, 64, "请查看结果与待办", FONT_R, 16, CX_SUB)
        d.rounded_rectangle([tx0 * S, ty * S, tx1 * S, (ty + 5) * S], radius=3 * S,
                            fill=lerp(CX_DIM, col, 0.80 + 0.20 * k))
    return finish(im)


# =====================================================================
# DeepSeek Harness：三层波浪 + 浮在前浪上的鲸鱼
# =====================================================================
DS_BG = (14, 17, 32)
DS_TEXT = (238, 241, 250)
DS_SUB = (150, 158, 184)


def ds_frame(state, f, N):
    col = hexrgb(COLORS["ds"][state])
    light = lerp(col, WHITE, 0.40)
    t = f / N
    calm = 0.6 if state == "done" else 1.0
    speeds = (1, -1, 2) if state == "work" else (1, -1, 1)
    layers = [  # 基线, 振幅, 波数(整周期), 每循环移动的波长数, 颜色
        (100, 4.0 * calm, 3, speeds[0], lerp(DS_BG, col, 0.26)),
        (106, 3.5 * calm, 4, speeds[1], lerp(DS_BG, col, 0.50)),
        (113, 3.0 * calm, 5, speeds[2], lerp(DS_BG, col, 0.80)),
    ]

    def wave_y(layer, x):
        base, amp, n, m, _ = layer
        return base + amp * math.sin(math.tau * (x * n / W + m * t))

    k = breath(t, 2) if state == "ask" else breath(t, 1)
    im, d = canvas(DS_BG)
    if state == "ask":
        border(d, lerp(DS_BG, col, 0.30 + 0.60 * k), width=3)
    hole = None
    wx = 70
    for li, layer in enumerate(layers):
        pts = [(x * S, wave_y(layer, x) * S) for x in range(0, W + 1, 3)]
        d.polygon(pts + [(W * S, H * S), (0, H * S)], fill=layer[4])
        if li == 1:  # 鲸鱼夹在中层与前层之间
            y0 = wave_y(layers[2], wx)
            slope = (wave_y(layers[2], wx + 6) - wave_y(layers[2], wx - 6)) / 12
            body = col if state != "ask" else lerp(col, light, 0.35 * k)
            hole = whale(d, wx, y0 - 36, 72, flap=math.sin(t * math.tau * (2 if state == "work" else 1)) * (1 if state == "work" else 0.4),
                         rot=math.atan(slope) * 1.6, color=body, eye=DS_BG, belly=lerp(body, WHITE, 0.22))
    pts = [(x * S, wave_y(layers[2], x) * S) for x in range(0, W + 1, 3)]
    d.line(pts, fill=lerp(col, light, 0.5), width=2 * S)
    hx, hy = hole
    if state == "work":  # 喷水（ds-b）
        for j in range(18):
            ph = j / 18
            spread = math.sin(j * 2.399) * 1.0
            v = 0.78 + 0.22 * ((j * 7) % 5) / 4
            r = 1.3 + 1.2 * ((j * 3) % 4) / 3
            p = (ph + t) % 1
            x = hx + spread * 18 * p
            y = hy - 2 - (62 * v) * p + 42 * v * p * p
            kk = (1 - p) ** 0.7 * min(1.0, p * 8)
            rr = r * (1 - 0.4 * p)
            if y > 8:
                d.ellipse([(x - rr) * S, (y - rr) * S, (x + rr) * S, (y + rr) * S], fill=lerp(DS_BG, light, 0.95 * kk))
        h = 13 + 3 * math.sin(t * math.tau * 2)
        d.polygon([((hx - 2) * S, hy * S), ((hx + 2) * S, hy * S), ((hx + 1) * S, (hy - h) * S), ((hx - 1) * S, (hy - h) * S)],
                  fill=lerp(DS_BG, light, 0.8))
        dots = "." * (1 + (f * 3 // N) % 3)
        fit(d, 148, 22, "DeepSeek 正在工作" + dots, FONT_B, 30, DS_TEXT)
        text(d, 150, 64, "DeepSeek Harness · working", FONT_R, 16, DS_SUB)
    elif state == "ask":  # 头顶感叹号气泡随呼吸放大
        bx, by = hx - 2, hy - 22
        r = 11 + 2 * k
        d.ellipse([(bx - r) * S, (by - r) * S, (bx + r) * S, (by + r) * S], fill=lerp(DS_BG, col, 0.55 + 0.45 * k))
        d.rounded_rectangle([(bx - 2) * S, (by - 7) * S, (bx + 2) * S, (by + 2) * S], radius=S, fill=DS_BG)
        d.ellipse([(bx - 2.2) * S, (by + 4) * S, (bx + 2.2) * S, (by + 8.4) * S], fill=DS_BG)
        fit(d, 148, 22, "DeepSeek 等待你确认", FONT_B, 30, DS_TEXT)
        text(d, 150, 64, "DeepSeek Harness · waiting for you", FONT_R, 16, DS_SUB)
    else:  # 完成：头顶对勾徽章，慢速柔光
        bx, by = hx + 2, hy - 24
        r = 13
        glow = lerp(DS_BG, col, 0.18 + 0.12 * k)
        d.ellipse([(bx - r - 4) * S, (by - r - 4) * S, (bx + r + 4) * S, (by + r + 4) * S], fill=glow)
        d.ellipse([(bx - r) * S, (by - r) * S, (bx + r) * S, (by + r) * S], fill=lerp(col, light, 0.25 * k))
        check_mark(d, bx, by, r * 0.85, DS_BG, 3.2)
        fit(d, 148, 22, "DeepSeek 本轮完成", FONT_B, 30, DS_TEXT)
        text(d, 150, 64, "DeepSeek Harness · done", FONT_R, 16, DS_SUB)
    return finish(im)


SPECS = {  # 名字: (帧函数, 状态, 帧数, 帧间隔ms)
    "cxwork": (cx_frame, "work", 40, 70),
    "cxask": (cx_frame, "ask", 32, 70),
    "cxdone": (cx_frame, "done", 36, 80),
    "dswork": (ds_frame, "work", 36, 70),   # 波浪层色块多，帧数取 36/30 以把体积压在 600 KB 内
    "dsask": (ds_frame, "ask", 30, 70),
    "dsdone": (ds_frame, "done", 32, 80),
}
ORDER = [b + s for b in ("cc", "cx", "ds") for s in ("work", "ask", "done")]


def save_gif(frames, path, ms):
    assert ms % 10 == 0 and 60 <= ms <= 90 and len(frames) <= 40
    frames[0].save(path, save_all=True, append_images=frames[1:], duration=ms, loop=0, optimize=False, disposal=2)


def inspect(path):
    fr = wc.gif_frames(path)
    ds = [ms for _, ms in fr]
    ok = (fr[0][0].size == (W, H) and len(fr) <= 40 and all(60 <= m <= 90 and m % 10 == 0 for m in ds)
          and os.path.getsize(path) <= 600 * 1000)
    seam = wc.diff(fr[-1][0], fr[0][0])[0]
    step = sum(wc.diff(fr[i][0], fr[i + 1][0])[0] for i in range(len(fr) - 1)) / max(1, len(fr) - 1)
    return fr, ds, ok, seam, step


def sample(frames, k):
    """按播放时间均匀取 k 帧。"""
    total = sum(ms for _, ms in frames)
    out = []
    for i in range(k):
        tm, acc = (i + 0.5) / k * total, 0
        for img, ms in frames:
            if acc + ms > tm:
                out.append(img)
                break
            acc += ms
    return out


def overview(old_dir, path):
    gap, label_h = 10, 30
    cols_old, cols_new = 2, 4
    ow = (cols_old + cols_new) * W + (cols_old + cols_new + 1) * gap + 20
    oh = len(ORDER) * (label_h + H + gap) + gap + 30
    im = Image.new("RGB", (ow, oh), (24, 24, 26))
    d = ImageDraw.Draw(im)
    fb = ImageFont.truetype(FONT_B, 18)
    fr = ImageFont.truetype(FONT_R, 16)
    split = gap + cols_old * (W + gap) + 5
    d.text((gap, 8), "旧版（2 帧）", font=fb, fill=(150, 150, 155))
    d.text((split + 15, 8), "新版（4 帧，按播放时间均匀取样）", font=fb, fill=(240, 240, 240))
    y = gap + 30
    for name in ORDER:
        brand, state = name[:2], name[2:]
        hx = COLORS[brand][state]
        head = f"{BRAND[brand]} · {STATE[state]}  {name}.gif"
        d.rectangle([gap, y + 6, gap + 18, y + 24], fill=hexrgb(hx))
        d.text((gap + 26, y + 4), head, font=fb, fill=(240, 240, 240))
        d.text((gap + 36 + d.textlength(head, font=fb), y + 6), hx, font=fr, fill=hexrgb(hx))
        y += label_h
        old = os.path.join(old_dir, name + ".gif")
        if os.path.exists(old):
            for i, img in enumerate(sample(wc.gif_frames(old), cols_old)):
                im.paste(img, (gap + i * (W + gap), y))
        for i, img in enumerate(sample(wc.gif_frames(out_path(name)), cols_new)):
            im.paste(img, (split + 15 + i * (W + gap), y))
        y += H + gap
    d.line([(split + 4, 36), (split + 4, oh - 6)], fill=(90, 90, 95), width=2)
    im.save(path)


def check(ffmpeg):
    tmp = os.path.join(tempfile.gettempdir(), "gpulcd-anim-check")
    os.makedirs(tmp, exist_ok=True)
    vf = ("fps=30,scale=480:128:force_original_aspect_ratio=decrease,pad=480:128:(ow-iw)/2:(oh-ih)/2:black,"
          "split[a][b];[a]palettegen[p];[b][p]paletteuse")
    ok = True
    for name in ORDER:
        src = out_path(name)
        dst = os.path.join(tmp, name + "-ffmpeg.gif")
        rc = subprocess.run([ffmpeg, "-y", "-loglevel", "error", "-i", src, "-vf", vf, dst], capture_output=True, text=True)
        a, b = wc.gif_frames(src), wc.gif_frames(dst)
        starts, acc = [], 0
        for _, ms in a:
            starts.append(acc)
            acc += ms
        means, tb = [], 0
        for img, ms in b:  # 按时间把重编码帧对回源帧
            mid = (tb + ms / 2) % acc
            idx = max(i for i, s in enumerate(starts) if s <= mid)
            means.append(wc.diff(a[idx][0], img)[0])
            tb += ms
        good = rc.returncode == 0 and max(means) < 6 and b[0][0].size == (W, H)
        ok &= good
        print(f"check {name}: ffmpeg exit={rc.returncode} out={os.path.getsize(dst)}B frames={len(b)} "
              f"meanDelta avg={sum(means) / len(means):.2f} max={max(means):.2f} {'OK' if good else 'FAIL'} {rc.stderr.strip()}")
    print("ffmpeg -y -loglevel error -i <name.gif> -vf \"" + vf + "\" " + os.path.join(tmp, "<name>-ffmpeg.gif"))
    return ok


def main(argv):
    ffmpeg, old_dir = None, OLD_DEFAULT
    while argv:
        if argv[0] == "--check":
            ffmpeg, argv = argv[1], argv[2:]
        elif argv[0] == "--old":
            old_dir, argv = argv[1], argv[2:]
        else:
            raise SystemExit("unknown argument: " + argv[0])
    os.makedirs(ANIMS, exist_ok=True)
    # Claude：沿用原设计，颜色已在 make_claude_anims.py 里换成统一 9 色
    subprocess.run([sys.executable, os.path.join(REPO, "make_claude_anims.py"), ANIMS], check=True, capture_output=True)
    for name, (fn, state, n, ms) in SPECS.items():
        save_gif([fn(state, f, n) for f in range(n)], out_path(name), ms)
    spec_ok = True
    for name in ORDER:
        path = out_path(name)
        fr, ds, ok, seam, step = inspect(path)
        spec_ok &= ok or name == "ccdone"  # ccdone 末帧停留 3220ms 是 Claude 原设计，按要求保留
        print(f"{name}: {fr[0][0].size[0]}x{fr[0][0].size[1]} frames={len(fr)} durations={sorted(set(ds))}ms "
              f"total={sum(ds)}ms bytes={os.path.getsize(path)} seamDelta={seam:.2f} avgStepDelta={step:.2f} "
              f"{'SPEC-OK' if ok else 'SPEC-EXCEPTION'}")
    out = os.path.join(REPO, "anim-candidates", "final-overview.png")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    overview(old_dir, out)
    print("overview:", out)
    if ffmpeg and not check(ffmpeg):
        return 1
    return 0 if spec_ok else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
