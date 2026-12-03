#!/usr/bin/env python3
"""重切清洁鱼（60x32 与 98x52）的 Body / Head / Jaw 部件并更新 manifest.json。

只用 Python 标准库，不进游戏运行时。在仓库根目录执行：

    python samples/CutoutSkeletonDemo/Art/Cleaner/slice_cleaner.py

改进目标：
1. 喉部与橙红喉鳍留在 Head 上，Jaw 仅保留嘴角前方的可动下颌，轴点放在下颌后端口角，
   并在 Head 口裂内侧补深色口腔底，解决 bite / lunge 下巴向上插进腮盖的问题。
2. Body 向鳃线右侧（Head 背面）延伸 4~7px 弧形颈部冗余，且在各鳍根与尾柄处向内补齐 2~3px
   （严格藏在前景部件之下），清理孤立噪点，消除 recoil 断头及游动/甩尾时的接缝空洞。
"""

from __future__ import annotations

import json
import struct
import zlib
from collections import deque
from pathlib import Path

ROOT = Path(__file__).resolve().parent
LEGACY_COLORS = {(0x5E, 0x8C, 0x7A), (0xA8, 0x74, 0x3A)}


def read_png(path: Path) -> tuple[int, int, list[list[tuple[int, int, int, int]]]]:
    data = path.read_bytes()
    if data[:8] != b"\x89PNG\r\n\x1a\n":
        raise SystemExit(f"{path} 不是 PNG。")
    pos = 8
    width = height = 0
    compressed = bytearray()
    while pos < len(data):
        length = struct.unpack(">I", data[pos : pos + 4])[0]
        kind = data[pos + 4 : pos + 8]
        chunk = data[pos + 8 : pos + 8 + length]
        pos += 12 + length
        if kind == b"IHDR":
            width, height, bit_depth, color_type = struct.unpack(">IIBB", chunk[:10])
            if bit_depth != 8 or color_type != 6:
                raise SystemExit(f"{path} 需要 8 位 RGBA。")
        elif kind == b"IDAT":
            compressed.extend(chunk)
        elif kind == b"IEND":
            break
    raw = zlib.decompress(bytes(compressed))
    stride = width * 4
    rows_raw: list[bytearray] = []
    i = 0
    prev = bytearray(stride)
    for _ in range(height):
        filt = raw[i]
        i += 1
        row = bytearray(raw[i : i + stride])
        i += stride
        if filt == 1:
            for x in range(stride):
                left = row[x - 4] if x >= 4 else 0
                row[x] = (row[x] + left) & 255
        elif filt == 2:
            for x in range(stride):
                row[x] = (row[x] + prev[x]) & 255
        elif filt == 3:
            for x in range(stride):
                left = row[x - 4] if x >= 4 else 0
                row[x] = (row[x] + ((left + prev[x]) // 2)) & 255
        elif filt == 4:
            for x in range(stride):
                left = row[x - 4] if x >= 4 else 0
                up = prev[x]
                ul = prev[x - 4] if x >= 4 else 0
                p = left + up - ul
                pa, pb, pc = abs(p - left), abs(p - up), abs(p - ul)
                pred = left if pa <= pb and pa <= pc else up if pb <= pc else ul
                row[x] = (row[x] + pred) & 255
        rows_raw.append(row)
        prev = row

    grid: list[list[tuple[int, int, int, int]]] = []
    for r in rows_raw:
        grid.append([(r[x * 4], r[x * 4 + 1], r[x * 4 + 2], r[x * 4 + 3]) for x in range(width)])
    return width, height, grid


def write_png(path: Path, grid: list[list[tuple[int, int, int, int]]]) -> None:
    height = len(grid)
    width = len(grid[0])
    raw = bytearray()
    for row in grid:
        raw.append(0)
        for r, g, b, a in row:
            if a > 16 and (r, g, b) in LEGACY_COLORS:
                raise SystemExit(f"{path} 含旧色 {(r, g, b)}")
            raw.extend((r, g, b, a))

    def chunk(tag: bytes, payload: bytes) -> bytes:
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)
    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) + chunk(b"IDAT", zlib.compress(bytes(raw), 9)) + chunk(b"IEND", b"")
    path.write_bytes(png)


def empty_grid(w: int, h: int) -> list[list[tuple[int, int, int, int]]]:
    return [[(0, 0, 0, 0) for _ in range(w)] for _ in range(h)]


def opaque_mask(grid: list[list[tuple[int, int, int, int]]]) -> set[tuple[int, int]]:
    out = set()
    for y, row in enumerate(grid):
        for x, p in enumerate(row):
            if p[3] > 16:
                out.add((x, y))
    return out


def remove_small_components(grid: list[list[tuple[int, int, int, int]]], min_size: int = 8) -> None:
    h, w = len(grid), len(grid[0])
    seen: set[tuple[int, int]] = set()
    for y in range(h):
        for x in range(w):
            if grid[y][x][3] <= 16 or (x, y) in seen:
                continue
            comp = []
            q = deque([(x, y)])
            seen.add((x, y))
            while q:
                cx, cy = q.popleft()
                comp.append((cx, cy))
                for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
                    if 0 <= nx < w and 0 <= ny < h and (nx, ny) not in seen and grid[ny][nx][3] > 16:
                        seen.add((nx, ny))
                        q.append((nx, ny))
            if len(comp) < min_size:
                for cx, cy in comp:
                    grid[cy][cx] = (0, 0, 0, 0)


def crop_with_1px_border(
    full: list[list[tuple[int, int, int, int]]],
    force_min_x: int | None = None,
    force_max_x: int | None = None,
) -> tuple[list[list[tuple[int, int, int, int]]], list[int], list[int]]:
    h, w = len(full), len(full[0])
    xs = [x for y in range(h) for x in range(w) if full[y][x][3] > 16]
    ys = [y for y in range(h) for x in range(w) if full[y][x][3] > 16]
    min_x = min(xs) if force_min_x is None else min(min(xs), force_min_x)
    max_x = max(xs) if force_max_x is None else max(max(xs), force_max_x)
    min_y, max_y = min(ys), max(ys)
    cw = max_x - min_x + 1
    ch = max_y - min_y + 1
    out = empty_grid(cw + 2, ch + 2)
    for y in range(min_y, max_y + 1):
        for x in range(min_x, max_x + 1):
            out[y - min_y + 1][x - min_x + 1] = full[y][x]
    return out, [min_x, min_y, cw, ch], [min_x - 1, min_y - 1]


def place_part_on_canvas(path: Path, png_origin: list[int], sw: int, sh: int) -> list[list[tuple[int, int, int, int]]]:
    pw, ph, pgrid = read_png(path)
    canvas = empty_grid(sw, sh)
    ox, oy = png_origin
    for y in range(ph):
        for x in range(pw):
            sx, sy = ox + x, oy + y
            if 0 <= sx < sw and 0 <= sy < sh and pgrid[y][x][3] > 16:
                canvas[sy][sx] = pgrid[y][x]
    return canvas


def nearest_body_color(
    body: list[list[tuple[int, int, int, int]]],
    x: int,
    y: int,
    max_r: int = 5,
) -> tuple[int, int, int, int] | None:
    h, w = len(body), len(body[0])
    for r in range(1, max_r + 1):
        # Prefer interior fill (non-dark-outline) if available
        fallback = None
        for dy in range(-r, r + 1):
            for dx in range(-r, r + 1):
                if max(abs(dx), abs(dy)) != r:
                    continue
                nx, ny = x + dx, y + dy
                if 0 <= nx < w and 0 <= ny < h:
                    c = body[ny][nx]
                    if c[3] > 200:
                        # Avoid dark outline when filling interior overlap
                        if c[0] > 35 or c[1] > 80:
                            return c
                        if fallback is None:
                            fallback = c
        if fallback is not None:
            return fallback
    return None


def rebuild_sheet(
    sheet_id: str,
    gill_x: int,
    neck_extend: int,
    fin_tuck: int,
    jaw_x_min: int,
    jaw_y_min: int,
    jaw_pivot: list[int],
    jaw_hinge_tuck: int,
    mouth_back_rect: tuple[int, int, int, int],
    oral_color: tuple[int, int, int, int],
) -> None:
    sdir = ROOT / sheet_id
    manifest_path = sdir / "manifest.json"
    doc = json.loads(manifest_path.read_text(encoding="utf-8"))
    sw, sh, src = read_png(ROOT / doc["source"])
    parts = doc["parts"]

    # Load existing parts onto full source canvas
    fin_names = ["Tail", "Anal", "Pectoral", "Dorsal", "Finlet"]
    fin_canvases = {
        name: place_part_on_canvas(sdir / parts[name]["file"], parts[name]["pngOrigin"], sw, sh)
        for name in fin_names
    }
    fin_union: set[tuple[int, int]] = set()
    for fc in fin_canvases.values():
        fin_union |= opaque_mask(fc)

    # 1. Build Head & Jaw cleanly from source (x >= gill_x)
    head_full = empty_grid(sw, sh)
    jaw_full = empty_grid(sw, sh)

    # Detect mouth cleft / lower jaw region:
    # Everything at x >= gill_x belongs to Head initially; lower jaw is x >= jaw_x_min, y >= jaw_y_min.
    # Also exclude any upper-lip pixels above the mouth cleft if needed (jaw_y_min is at/below cleft).
    for y in range(sh):
        for x in range(gill_x, sw):
            c = src[y][x]
            if c[3] <= 16:
                continue
            if x >= jaw_x_min and y >= jaw_y_min:
                jaw_full[y][x] = c
            else:
                head_full[y][x] = c

    # Add a small hinge tab on the left of Jaw (tucked behind Head's cheek, ZIndex Jaw=6 < Head=7)
    for y in range(jaw_y_min, sh):
        # Only add tab on rows where jaw has pixels near jaw_x_min
        if jaw_full[y][jaw_x_min][3] > 16:
            for dx in range(1, jaw_hinge_tuck + 1):
                tx = jaw_x_min - dx
                if tx >= gill_x and src[y][tx][3] > 16:
                    jaw_full[y][tx] = src[y][tx]

    # Add dark oral cavity backing on Head behind the mouth cleft (strictly inside source silhouette)
    mb_x0, mb_y0, mb_x1, mb_y1 = mouth_back_rect
    for y in range(mb_y0, mb_y1 + 1):
        for x in range(mb_x0, mb_x1 + 1):
            if 0 <= x < sw and 0 <= y < sh and src[y][x][3] > 16:
                # Only paint where Head is currently transparent (behind Jaw)
                if head_full[y][x][3] <= 16:
                    head_full[y][x] = oral_color

    # 2. Rebuild Body from existing body.png, clean stray pixels, fill fin roots & extend neck behind Head
    body_full = place_part_on_canvas(sdir / parts["Body"]["file"], parts["Body"]["pngOrigin"], sw, sh)
    remove_small_components(body_full, min_size=10)

    # Fill fin roots tucked behind fins (strictly inside fin opaque area, adjacent to body)
    # Run fin_tuck dilation passes restricted to fin_union & source opaque silhouette
    for _ in range(fin_tuck):
        to_add: list[tuple[int, int, tuple[int, int, int, int]]] = []
        for y in range(1, sh - 1):
            for x in range(1, sw - 1):
                if body_full[y][x][3] > 16:
                    continue
                if (x, y) not in fin_union:
                    continue
                # Must be interior to source silhouette (avoid poking out of silhouette)
                if src[y][x][3] <= 16:
                    continue
                # Must be adjacent to current body
                if any(
                    body_full[ny][nx][3] > 16
                    for nx, ny in ((x - 1, y), (x + 1, y), (x, y - 1), (x, y + 1))
                ):
                    col = nearest_body_color(body_full, x, y, max_r=3)
                    if col is not None:
                        to_add.append((x, y, col))
        for x, y, col in to_add:
            body_full[y][x] = col

    # Extend Body rightward behind Head (neck overlap to prevent recoil/lunge decapitation)
    # Stay strictly inside Head's interior (eroded by 1px vertically so it never peeks outside at rest)
    head_mask = opaque_mask(head_full)
    for y in range(1, sh - 1):
        # Find rightmost body pixel at or just left of gill_x on this row
        anchor_col = None
        for probe_x in range(gill_x, max(0, gill_x - 3) - 1, -1):
            if body_full[y][probe_x][3] > 16:
                anchor_col = body_full[y][probe_x]
                break
        if anchor_col is None:
            continue
        # Prefer interior fill color over dark outline when extending under head
        if anchor_col[0] < 35 and anchor_col[1] < 80:
            inner = nearest_body_color(body_full, gill_x - 1, y, max_r=3)
            if inner is not None:
                anchor_col = inner
        for dx in range(0, neck_extend + 1):
            nx = gill_x + dx
            if nx >= sw:
                break
            # Must be strictly inside Head (and its vertical neighbors inside Head/source so it won't peek)
            if (nx, y) in head_mask and (nx, y - 1) in head_mask and (nx, y + 1) in head_mask:
                body_full[y][nx] = anchor_col

    # Save Body, Head, Jaw with 1px transparent border
    body_png, body_crop, body_orig = crop_with_1px_border(body_full)
    head_png, head_crop, head_orig = crop_with_1px_border(
        head_full, force_min_x=gill_x, force_max_x=sw - 1
    )
    jaw_png, jaw_crop, jaw_orig = crop_with_1px_border(jaw_full)

    write_png(sdir / "body.png", body_png)
    write_png(sdir / "head.png", head_png)
    write_png(sdir / "jaw.png", jaw_png)

    parts["Body"]["crop"] = body_crop
    parts["Body"]["pngOrigin"] = body_orig
    parts["Head"]["crop"] = head_crop
    parts["Head"]["pngOrigin"] = head_orig
    parts["Jaw"]["crop"] = jaw_crop
    parts["Jaw"]["pngOrigin"] = jaw_orig
    parts["Jaw"]["pivot"] = jaw_pivot

    manifest_path.write_text(json.dumps(doc, indent=2) + "\n", encoding="utf-8")
    print(f"[{sheet_id}] updated:")
    print(f"  Body: crop={body_crop} pngOrigin={body_orig} pivot={parts['Body']['pivot']}")
    print(f"  Head: crop={head_crop} pngOrigin={head_orig} pivot={parts['Head']['pivot']}")
    print(f"  Jaw : crop={jaw_crop} pngOrigin={jaw_orig} pivot={parts['Jaw']['pivot']}")


def main() -> None:
    oral = (8, 52, 66, 255)
    rebuild_sheet(
        sheet_id="60x32",
        gill_x=40,
        neck_extend=4,
        fin_tuck=2,
        jaw_x_min=51,
        jaw_y_min=20,
        jaw_pivot=[51, 20],
        jaw_hinge_tuck=2,
        mouth_back_rect=(51, 19, 57, 21),
        oral_color=oral,
    )
    rebuild_sheet(
        sheet_id="98x52",
        gill_x=66,
        neck_extend=7,
        fin_tuck=3,
        jaw_x_min=82,
        jaw_y_min=33,
        jaw_pivot=[82, 33],
        jaw_hinge_tuck=3,
        mouth_back_rect=(82, 32, 93, 35),
        oral_color=oral,
    )


if __name__ == "__main__":
    main()
