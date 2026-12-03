#!/usr/bin/env python3
"""Prepare Miku Combat HUD assets (upright leek arrow + 14 chibi melody avatars) for Godot."""

from __future__ import annotations

import json
import math
import shutil
from collections import deque
from pathlib import Path
from PIL import Image

SCRIPT_DIR = Path(__file__).resolve().parent
PROJECT_ROOT = SCRIPT_DIR.parent
GODOT_DIR = PROJECT_ROOT / "Godot"
ASSETS_DIR = GODOT_DIR / "Miku_Hcxmmx" / "Assets" / "CombatHud"
PREVIEW_DIR = GODOT_DIR / "Preview" / "CombatHud"

LEEK_SOURCE = Path(r"D:\Projects\STS2\MIKU\00_用户素材\界面替换\葱_透明.png")
AVATAR_SOURCE = Path(r"D:\Projects\STS2\MIKU\头像")
VANILLA_BOW_SOURCE = Path(
    r"C:\Users\xmmx\.gemini\antigravity\brain\13fbd00b-b929-4e02-8e83-8fc8952076a4\scratch\fool_textures_png\images\packed\fool\bow.png"
)
CONTACT_SHEET_OUT = Path(
    r"C:\Users\xmmx\.gemini\antigravity\brain\13fbd00b-b929-4e02-8e83-8fc8952076a4\scratch\hud_assets_check.png"
)

AVATAR_CANVAS_SIZE = 256
AVATAR_PADDING = 14
LEEK_CANVAS_SIZE = (160, 640)
LEEK_MARGIN_Y = 20
LEEK_MARGIN_X = 12


def trim_and_fit(img: Image.Image, canvas_size: tuple[int, int], pad_x: int, pad_y: int, alpha_thresh: int = 10) -> Image.Image:
    rgba = img.convert("RGBA")
    alpha = rgba.getchannel("A")
    mask = alpha.point(lambda a: 255 if a > alpha_thresh else 0)
    bbox = mask.getbbox()
    if bbox is None:
        raise ValueError("Image has no visible pixels above alpha threshold")
    cropped = rgba.crop(bbox)
    cw, ch = cropped.size
    target_w = max(1, canvas_size[0] - pad_x * 2)
    target_h = max(1, canvas_size[1] - pad_y * 2)
    scale = min(target_w / cw, target_h / ch)
    new_w = max(1, int(round(cw * scale)))
    new_h = max(1, int(round(ch * scale)))
    resized = cropped.resize((new_w, new_h), Image.Resampling.LANCZOS)
    out = Image.new("RGBA", canvas_size, (0, 0, 0, 0))
    ox = (canvas_size[0] - new_w) // 2
    oy = (canvas_size[1] - new_h) // 2
    out.paste(resized, (ox, oy))
    return out


def make_upright_leek(src_path: Path, dst_path: Path) -> None:
    im = Image.open(src_path).convert("RGBA")
    w, h = im.size
    alpha = im.getchannel("A").tobytes()

    # PCA of opaque coordinates to find major elongation axis.
    n = 0
    sx = 0.0
    sy = 0.0
    for idx, a in enumerate(alpha):
        if a > 32:
            y, x = divmod(idx, w)
            sx += x
            sy += y
            n += 1
    if n == 0:
        raise ValueError(f"Empty leek image: {src_path}")
    mx = sx / n
    my = sy / n

    cxx = 0.0
    cyy = 0.0
    cxy = 0.0
    for idx, a in enumerate(alpha):
        if a > 32:
            y, x = divmod(idx, w)
            dx = x - mx
            dy = y - my
            cxx += dx * dx
            cyy += dy * dy
            cxy += dx * dy

    # Eigenvector corresponding to largest eigenvalue of [[cxx, cxy], [cxy, cyy]]
    theta = 0.5 * math.atan2(2.0 * cxy, cxx - cyy)
    vx = math.cos(theta)
    vy = math.sin(theta)
    # PIL Image.rotate(deg) rotates counter-clockwise on screen (+x right, +y down).
    # Rotate (vx, vy) onto vertical (0, +/-1).
    ccw_rad = math.atan2(vx, -vy)
    ccw_deg = math.degrees(ccw_rad)

    rotated = im.rotate(ccw_deg, resample=Image.Resampling.BICUBIC, expand=True)

    # Ensure green leaves are at TOP and white bulb at BOTTOM.
    rw, rh = rotated.size
    r_bytes = rotated.tobytes()
    half_y = rh // 2
    top_green = 0.0
    bot_green = 0.0
    for y in range(rh):
        row_off = y * rw * 4
        acc = 0.0
        for x in range(rw):
            p = row_off + x * 4
            a = r_bytes[p + 3]
            if a > 32:
                r = r_bytes[p]
                g = r_bytes[p + 1]
                b = r_bytes[p + 2]
                # Green leaf dominance score
                acc += max(0, g - r) + max(0, g - b)
        if y < half_y:
            top_green += acc
        else:
            bot_green += acc
    if bot_green > top_green:
        rotated = rotated.rotate(180, resample=Image.Resampling.BICUBIC, expand=True)

    final_leek = trim_and_fit(rotated, LEEK_CANVAS_SIZE, LEEK_MARGIN_X, LEEK_MARGIN_Y, alpha_thresh=10)
    dst_path.parent.mkdir(parents=True, exist_ok=True)
    final_leek.save(dst_path, "PNG")
    print(f"[leek] angle_ccw={ccw_deg:.2f}deg top_green={top_green:.0f} bot_green={bot_green:.0f} -> {dst_path}")


def split_vsinger(sheet_path: Path) -> list[Image.Image]:
    im = Image.open(sheet_path).convert("RGBA")
    w, h = im.size
    total = w * h
    alpha = im.getchannel("A").tobytes()
    rgba_bytes = im.tobytes()

    comp_id = [-1] * total
    components: list[tuple[int, float, float, list[int]]] = []

    for start in range(total):
        if alpha[start] <= 32 or comp_id[start] != -1:
            continue
        q = deque([start])
        comp_id[start] = len(components)
        pixels = [start]
        sx = 0.0
        sy = 0.0
        while q:
            cur = q.popleft()
            cy, cx = divmod(cur, w)
            sx += cx
            sy += cy
            if cx > 0 and alpha[cur - 1] > 32 and comp_id[cur - 1] == -1:
                comp_id[cur - 1] = comp_id[start]
                pixels.append(cur - 1)
                q.append(cur - 1)
            if cx + 1 < w and alpha[cur + 1] > 32 and comp_id[cur + 1] == -1:
                comp_id[cur + 1] = comp_id[start]
                pixels.append(cur + 1)
                q.append(cur + 1)
            if cy > 0 and alpha[cur - w] > 32 and comp_id[cur - w] == -1:
                comp_id[cur - w] = comp_id[start]
                pixels.append(cur - w)
                q.append(cur - w)
            if cy + 1 < h and alpha[cur + w] > 32 and comp_id[cur + w] == -1:
                comp_id[cur + w] = comp_id[start]
                pixels.append(cur + w)
                q.append(cur + w)
        if len(pixels) > 5000:
            cid = len(components)
            components.append((cid, sx / len(pixels), sy / len(pixels), pixels))

    if len(components) != 6:
        raise RuntimeError(f"Expected 6 Vsinger heads, found {len(components)}")

    # Reindex only the 6 major components 0..5 sorted row-major (top row, left-to-right).
    components.sort(key=lambda c: (int(c[2] // 400), c[1]))
    owner = [-1] * total
    centroids: list[tuple[float, float]] = []
    bfs = deque()
    for new_id, (_, mx, my, pixels) in enumerate(components):
        centroids.append((mx, my))
        for idx in pixels:
            owner[idx] = new_id
            bfs.append((idx, 0))

    # Multi-source BFS (up to 18px) so anti-aliased fringes & tiny disconnected tassels attach to their head.
    max_dist = 18
    while bfs:
        cur, dist = bfs.popleft()
        if dist >= max_dist:
            continue
        oid = owner[cur]
        cy, cx = divmod(cur, w)
        for nxt in (
            cur - 1 if cx > 0 else -1,
            cur + 1 if cx + 1 < w else -1,
            cur - w if cy > 0 else -1,
            cur + w if cy + 1 < h else -1,
        ):
            if nxt >= 0 and owner[nxt] == -1:
                owner[nxt] = oid
                bfs.append((nxt, dist + 1))

    # Fallback for any residual pixel outside 18px radius (assign to nearest centroid).
    for idx, a in enumerate(alpha):
        if a > 0 and owner[idx] == -1:
            y, x = divmod(idx, w)
            owner[idx] = min(
                range(6),
                key=lambda k: (x - centroids[k][0]) ** 2 + (y - centroids[k][1]) ** 2,
            )

    buffers = [bytearray(total * 4) for _ in range(6)]
    for idx, a in enumerate(alpha):
        if a > 0:
            oid = owner[idx]
            p = idx * 4
            buffers[oid][p : p + 4] = rgba_bytes[p : p + 4]

    results: list[Image.Image] = []
    for k in range(6):
        part = Image.frombytes("RGBA", (w, h), bytes(buffers[k]))
        results.append(trim_and_fit(part, (AVATAR_CANVAS_SIZE, AVATAR_CANVAS_SIZE), AVATAR_PADDING, AVATAR_PADDING, alpha_thresh=8))
    return results


def build_contact_sheet(manifest: dict, leek_path: Path, out_path: Path) -> None:
    tile = 160
    pad = 12
    items: list[tuple[str, str, Path]] = [("leek", "#39C5BB", leek_path)]
    for key in ("wah", "cho", "ki"):
        for entry in manifest["melodies"][key]:
            rel = entry["texture"].replace("res://", "")
            items.append((f"{key}:{entry['id']}", entry["color"], GODOT_DIR / rel))

    cols = 5
    rows = math.ceil(len(items) / cols)
    sheet = Image.new("RGBA", (cols * tile + (cols + 1) * pad, rows * tile + (rows + 1) * pad), (22, 30, 38, 255))
    for idx, (label, hex_color, p) in enumerate(items):
        r, c = divmod(idx, cols)
        x0 = pad + c * (tile + pad)
        y0 = pad + r * (tile + pad)
        rgb = tuple(int(hex_color.lstrip("#")[i : i + 2], 16) for i in (0, 2, 4))
        swatch = Image.new("RGBA", (tile, tile), (rgb[0] // 4 + 14, rgb[1] // 4 + 18, rgb[2] // 4 + 22, 255))
        sheet.paste(swatch, (x0, y0))
        im = Image.open(p).convert("RGBA")
        im.thumbnail((tile - 12, tile - 12), Image.Resampling.LANCZOS)
        ox = x0 + (tile - im.width) // 2
        oy = y0 + (tile - im.height) // 2
        sheet.paste(im, (ox, oy), im)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path, "PNG")
    print(f"[qa] contact sheet written -> {out_path}")


def main() -> None:
    # 1. Preview-only vanilla bow reference
    if VANILLA_BOW_SOURCE.exists():
        PREVIEW_DIR.mkdir(parents=True, exist_ok=True)
        shutil.copy2(VANILLA_BOW_SOURCE, PREVIEW_DIR / "vanilla_bow_ref.png")
        print(f"[ref] copied vanilla bow ref -> {PREVIEW_DIR / 'vanilla_bow_ref.png'}")

    # 2. Upright Leek Arrow
    leek_out = ASSETS_DIR / "leek_arrow.png"
    make_upright_leek(LEEK_SOURCE, leek_out)

    # 3. Melody avatars
    wah_specs = [
        ("miku_v4", "初音未来 V4", "#39C5BB", AVATAR_SOURCE / "初音" / "初音未来V4萌系头像 sticker.png"),
        ("miku_snow", "雪初音", "#7AD7FF", AVATAR_SOURCE / "初音" / "雪初音冰雪双马尾头像-1.png"),
        ("miku_sakura", "樱初音", "#FF8EC4", AVATAR_SOURCE / "初音" / "樱花双马尾Q版头像-2.png"),
    ]
    cho_specs = [
        ("luka", "巡音流歌", "#FF82B2", AVATAR_SOURCE / "小伙伴" / "巡音.png"),
        ("rin", "镜音铃", "#FFE211", AVATAR_SOURCE / "小伙伴" / "铃.png"),
        ("len", "镜音连", "#FFA500", AVATAR_SOURCE / "小伙伴" / "连.png"),
        ("kaito", "KAITO", "#3366FF", AVATAR_SOURCE / "小伙伴" / "kaito.png"),
        ("meiko", "MEIKO", "#E5283B", AVATAR_SOURCE / "小伙伴" / "meiko.png"),
    ]
    ki_specs = [
        ("luotianyi", "洛天依", "#66CCFF"),
        ("yuezhengling", "乐正绫", "#EE0000"),
        ("yanhe", "言和", "#00FFCC"),
        ("yuezhenglongya", "乐正龙牙", "#009E8B"),
        ("moqingxian", "墨清弦", "#FFFF00"),
        ("zhiyumoke", "徵羽摩柯", "#0080FF"),
    ]

    melodies: dict[str, list[dict[str, str]]] = {"wah": [], "cho": [], "ki": []}

    for cid, cname, color, src in wah_specs:
        out_file = ASSETS_DIR / "Melodies" / "Wah" / f"{cid}.png"
        out_file.parent.mkdir(parents=True, exist_ok=True)
        img = trim_and_fit(Image.open(src), (AVATAR_CANVAS_SIZE, AVATAR_CANVAS_SIZE), AVATAR_PADDING, AVATAR_PADDING)
        img.save(out_file, "PNG")
        melodies["wah"].append(
            {
                "id": cid,
                "name": cname,
                "texture": f"res://Miku_Hcxmmx/Assets/CombatHud/Melodies/Wah/{cid}.png",
                "color": color,
            }
        )

    for cid, cname, color, src in cho_specs:
        out_file = ASSETS_DIR / "Melodies" / "Cho" / f"{cid}.png"
        out_file.parent.mkdir(parents=True, exist_ok=True)
        img = trim_and_fit(Image.open(src), (AVATAR_CANVAS_SIZE, AVATAR_CANVAS_SIZE), AVATAR_PADDING, AVATAR_PADDING)
        img.save(out_file, "PNG")
        melodies["cho"].append(
            {
                "id": cid,
                "name": cname,
                "texture": f"res://Miku_Hcxmmx/Assets/CombatHud/Melodies/Cho/{cid}.png",
                "color": color,
            }
        )

    vsinger_parts = split_vsinger(AVATAR_SOURCE / "Vsinger.png")
    for (cid, cname, color), part in zip(ki_specs, vsinger_parts):
        out_file = ASSETS_DIR / "Melodies" / "Ki" / f"{cid}.png"
        out_file.parent.mkdir(parents=True, exist_ok=True)
        part.save(out_file, "PNG")
        melodies["ki"].append(
            {
                "id": cid,
                "name": cname,
                "texture": f"res://Miku_Hcxmmx/Assets/CombatHud/Melodies/Ki/{cid}.png",
                "color": color,
            }
        )

    manifest = {
        "leek_texture": "res://Miku_Hcxmmx/Assets/CombatHud/leek_arrow.png",
        "fallback_colors": {
            "wah": "#39C5BB",
            "cho": "#FF82B2",
            "ki": "#66CCFF",
        },
        "melodies": melodies,
    }
    manifest_path = ASSETS_DIR / "combat_hud.json"
    manifest_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"[manifest] wrote {manifest_path}")

    build_contact_sheet(manifest, leek_out, CONTACT_SHEET_OUT)


if __name__ == "__main__":
    main()
