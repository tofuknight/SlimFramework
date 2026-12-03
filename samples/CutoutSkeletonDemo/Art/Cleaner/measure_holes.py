#!/usr/bin/env python3
"""清洁鱼（60x32 与 98x52）全动作（swim / bite / lunge / tail_swipe / recoil）漏缝审计。

只用 Python 标准库，不进游戏运行时。在仓库根目录执行：

    python samples/CutoutSkeletonDemo/Art/Cleaner/measure_holes.py
"""

from __future__ import annotations

import json
import math
import struct
import sys
import zlib
from pathlib import Path

ROOT = Path(__file__).resolve().parent

SINE_AMPLITUDE = 0.05
SINE_FREQUENCY = 1.35
SINE_PHASE_STEP = 0.72
SINE_BONES = ["Head", "SpineFront", "SpineMid", "SpineTail", "Tail", "Dorsal", "Pectoral"]
SINE_AMPLITUDE_SCALES = [0.0, 0.7, 1.05, 1.45, 1.9, 0.0, 0.0]
SINE_SCALE_X = [0.0, 0.0, 0.06, 0.18, 0.42, 0.0, 0.0]
OVERLAP_TEXELS = 0.35
Z_ORDER = ["Body", "Tail", "Anal", "Pectoral", "Dorsal", "Finlet", "Head", "Jaw"]
MAGENTA = (255, 0, 255, 255)
HOLE_LIMIT = 8

CLIPS = {
    "swim": {
        "Dorsal": [(0.0, 0.0), (0.3, 0.18), (0.6, -0.1), (0.9, 0.16), (1.2, 0.0)],
        "Pectoral": [(0.0, 0.2), (0.3, -0.28), (0.6, 0.32), (0.9, -0.06), (1.2, 0.2)],
    },
    "bite": {
        "Jaw": [(0.0, 0.0), (0.12, 0.46), (0.34, 0.0)],
        "Dorsal": [(0.0, 0.0), (0.12, -0.08), (0.34, 0.0)],
        "Pectoral": [(0.0, 0.08), (0.12, -0.22), (0.34, 0.08)],
    },
    "lunge": {
        "Head": [(0.0, 0.0), (0.14, -0.16), (0.42, 0.0)],
        "Jaw": [(0.0, 0.0), (0.16, 0.55), (0.30, 0.12), (0.42, 0.0)],
        "SpineFront": [(0.0, 0.0), (0.14, -0.14), (0.42, 0.0)],
    },
    "tail_swipe": {
        "Tail": [(0.0, 0.0), (0.14, 0.34), (0.30, -0.30), (0.48, 0.0)],
        "SpineTail": [(0.0, 0.0), (0.14, 0.18), (0.30, -0.16), (0.48, 0.0)],
    },
    "recoil": {
        "Head": [(0.0, 0.0), (0.08, 0.16), (0.28, 0.0)],
        "Jaw": [(0.0, 0.0), (0.10, 0.08), (0.28, 0.0)],
    },
}


def read_png(path: Path) -> tuple[int, int, list[bytearray]]:
    data = path.read_bytes()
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
    rows: list[bytearray] = []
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
        rows.append(row)
        prev = row
    return width, height, rows


def px(rows: list[bytearray], x: int, y: int) -> tuple[int, int, int, int]:
    o = x * 4
    r = rows[y]
    return r[o], r[o + 1], r[o + 2], r[o + 3]


def lerp_keys(keys: list[tuple[float, float]], t: float) -> float:
    if t <= keys[0][0]:
        return keys[0][1]
    if t >= keys[-1][0]:
        return keys[-1][1]
    for (t0, v0), (t1, v1) in zip(keys, keys[1:]):
        if t0 <= t <= t1:
            u = 0.0 if t1 == t0 else (t - t0) / (t1 - t0)
            return v0 + (v1 - v0) * u
    return keys[-1][1]


def xform(rot: float, scale: tuple[float, float], pos: tuple[float, float]) -> tuple[float, ...]:
    c, s = math.cos(rot), math.sin(rot)
    sx, sy = scale
    return (c * sx, s * sx, -s * sy, c * sy, pos[0], pos[1])


def compose(p: tuple[float, ...], c: tuple[float, ...]) -> tuple[float, ...]:
    return (
        p[0] * c[0] + p[2] * c[1],
        p[1] * c[0] + p[3] * c[1],
        p[0] * c[2] + p[2] * c[3],
        p[1] * c[2] + p[3] * c[3],
        p[4] + p[0] * c[4] + p[2] * c[5],
        p[5] + p[1] * c[4] + p[3] * c[5],
    )


def apply_pt(t: tuple[float, ...], x: float, y: float) -> tuple[float, float]:
    return (t[4] + t[0] * x + t[2] * y, t[5] + t[1] * x + t[3] * y)


def inv_pt(t: tuple[float, ...], x: float, y: float) -> tuple[float, float]:
    dx, dy = x - t[4], y - t[5]
    det = t[0] * t[3] - t[2] * t[1]
    return ((t[3] * dx - t[2] * dy) / det, (-t[1] * dx + t[0] * dy) / det)


def smoothstep(edge0: float, edge1: float, x: float) -> float:
    t = max(0.0, min(1.0, (x - edge0) / (edge1 - edge0)))
    return t * t * (3.0 - 2.0 * t)


def band_blend(x: float, mn: float, mx: float, feather: float) -> float:
    if mn <= x <= mx:
        return 1.0
    if x < mn:
        return smoothstep(mn - feather, mn, x)
    return 1.0 - smoothstep(mx, mx + feather, x)


class CleanerSim:
    def __init__(self, slice_dir: Path) -> None:
        self.doc = json.loads((slice_dir / "manifest.json").read_text(encoding="utf-8"))
        self.id = self.doc["id"]
        self.source_size = tuple(self.doc["sourceSize"])
        self.parts = self.doc["parts"]
        self.images = {name: read_png(slice_dir / p["file"]) for name, p in self.parts.items()}
        self.png_origin = {name: tuple(float(v) for v in p["pngOrigin"]) for name, p in self.parts.items()}
        self.pivot = {name: tuple(float(v) for v in p["pivot"]) for name, p in self.parts.items()}

        body_pivot = self.pivot["Body"]
        self.anchor = body_pivot
        self.image_points = {
            "SpineFront": body_pivot,
            "Head": self.pivot["Head"],
            "Jaw": self.pivot["Jaw"],
            "Ridge": self.pivot["Dorsal"],
            "Dorsal": self.pivot["Dorsal"],
            "Pectoral": self.pivot["Pectoral"],
            "SpineMid": ((body_pivot[0] + self.pivot["Anal"][0]) * 0.5, body_pivot[1]),
            "SpineTail": (self.pivot["Anal"][0], body_pivot[1]),
            "Tail": self.pivot["Tail"],
        }
        self.parents = {
            "SpineFront": None,
            "Head": "SpineFront",
            "Jaw": "Head",
            "Ridge": "SpineFront",
            "Dorsal": "SpineFront",
            "Pectoral": "SpineFront",
            "SpineMid": "SpineFront",
            "SpineTail": "SpineMid",
            "Tail": "SpineTail",
        }
        self.part_bones = {
            "Head": "Head",
            "Jaw": "Jaw",
            "Dorsal": "Dorsal",
            "Pectoral": "Pectoral",
            "Tail": "Tail",
            "Anal": "SpineTail",
            "Finlet": "SpineTail",
        }
        self.rest_local = {
            bn: (0.0, 0.0)
            if p is None
            else (self.image_points[bn][0] - self.image_points[p][0], self.image_points[bn][1] - self.image_points[p][1])
            for bn, p in self.parents.items()
        }
        self.slot_pos = {}
        for part, bone in self.part_bones.items():
            w, h, _ = self.images[part]
            orig = self.png_origin[part]
            bp = self.image_points[bone]
            sx = orig[0] - bp[0] + w * 0.5
            sy = orig[1] - bp[1] + h * 0.5
            if part in ("Head", "Jaw"):
                sx -= OVERLAP_TEXELS
            self.slot_pos[part] = (sx, sy)

        bw, bh, _ = self.images["Body"]
        b_orig = self.png_origin["Body"]
        xs = list(range(0, bw + 1, 2))
        if xs[-1] != bw:
            xs.append(bw)
        self.body_verts = []
        self.body_uv = []
        for x in xs:
            self.body_verts.append((b_orig[0] + x - body_pivot[0], b_orig[1] - body_pivot[1]))
            self.body_uv.append((float(x), 0.0))
        for x in reversed(xs):
            self.body_verts.append((b_orig[0] + x - body_pivot[0], b_orig[1] + bh - body_pivot[1]))
            self.body_uv.append((float(x), float(bh)))

        neck_lock_x = self.pivot["Head"][0] - 4.0
        finlet_min_x = self.png_origin["Finlet"][0] - 2.0
        finlet_max_x = self.png_origin["Finlet"][0] + self.images["Finlet"][0] + 2.0
        skin_bones = ["SpineFront", "SpineMid", "SpineTail", "Tail"]
        radius = max(12.0, bw * 0.45)
        self.body_weights: list[dict[str, float]] = []
        for vx, vy in self.body_verts:
            wdict = {}
            total = 0.0
            for bn in skin_bones:
                center = self.image_points[bn][0] - body_pivot[0]
                t = max(0.0, min(1.0, 1.0 - abs(vx - center) / radius))
                wdict[bn] = t * t * (3.0 - 2.0 * t)
                total += wdict[bn]
            if total <= 0.0001:
                wdict = {"SpineFront": 1.0, "SpineMid": 0.0, "SpineTail": 0.0, "Tail": 0.0}
            else:
                wdict = {k: v / total for k, v in wdict.items()}

            src_x = vx + body_pivot[0]
            nb = smoothstep(neck_lock_x - 6.0, neck_lock_x, src_x)
            if nb > 0.0:
                wdict = {k: v * (1.0 - nb) + (nb if k == "SpineFront" else 0.0) for k, v in wdict.items()}
            else:
                fb = band_blend(src_x, finlet_min_x, finlet_max_x, 6.0)
                if fb > 0.0:
                    wdict = {k: v * (1.0 - fb) + (fb if k == "SpineTail" else 0.0) for k, v in wdict.items()}
            self.body_weights.append(wdict)

        for idx in range(len(xs)):
            vx, vy = self.body_verts[idx]
            src_x = vx + body_pivot[0]
            if finlet_min_x <= src_x <= finlet_max_x:
                self.body_verts[idx] = (vx, vy - OVERLAP_TEXELS)

        n = len(self.body_verts)
        half = n // 2
        self.triangles = []
        for i in range(half - 1):
            self.triangles.append((i, n - 1 - i, i + 1))
            self.triangles.append((i + 1, n - 1 - i, n - 2 - i))
        self.rest_globals = self.bone_globals({}, {})

    def bone_globals(self, rots: dict[str, float], scales: dict[str, float]) -> dict[str, tuple[float, ...]]:
        done: dict[str, tuple[float, ...]] = {}

        def build(name: str) -> tuple[float, ...]:
            if name in done:
                return done[name]
            p = self.parents[name]
            pg = (1.0, 0.0, 0.0, 1.0, 0.0, 0.0) if p is None else build(p)
            loc = xform(rots.get(name, 0.0), (scales.get(name, 1.0), 1.0), self.rest_local[name])
            done[name] = compose(pg, loc)
            return done[name]

        for bn in self.parents:
            build(bn)
        return done

    def sine_pose(self, t: float) -> tuple[dict[str, float], dict[str, float]]:
        rots, scales = {}, {}
        for i, bn in enumerate(SINE_BONES):
            phase = (t * SINE_FREQUENCY * math.tau) - (i * SINE_PHASE_STEP)
            s = math.sin(phase)
            if SINE_AMPLITUDE_SCALES[i] != 0.0:
                rots[bn] = SINE_AMPLITUDE * SINE_AMPLITUDE_SCALES[i] * s
            scales[bn] = 1.0 - SINE_SCALE_X[i] * (s * s)
        return rots, scales

    def clip_pose(self, clip: str, clip_t: float, sine_t: float | None) -> tuple[dict[str, float], dict[str, float]]:
        rots, scales = {}, {}
        for bn, keys in CLIPS[clip].items():
            rots[bn] = lerp_keys(keys, clip_t)
        if sine_t is not None:
            sr, ss = self.sine_pose(sine_t)
            rots.update(sr)
            scales.update(ss)
        return rots, scales

    def render(self, rots, scales, cw, ch, scale, origin, bg=MAGENTA) -> bytearray:
        img = bytearray(bytes(bg) * (cw * ch))
        g_skel = self.bone_globals(rots, scales)
        root_x = (scale, 0.0, 0.0, scale, origin[0], origin[1])
        g_screen = {k: compose(root_x, v) for k, v in g_skel.items()}

        bw, bh, brows = self.images["Body"]
        skinned = []
        for idx, (vx, vy) in enumerate(self.body_verts):
            ax = ay = 0.0
            for bn, w in self.body_weights[idx].items():
                if w == 0.0:
                    continue
                lx, ly = inv_pt(self.rest_globals[bn], vx, vy)
                wx, wy = apply_pt(g_screen[bn], lx, ly)
                ax += w * wx
                ay += w * wy
            skinned.append((ax, ay))
        for a, b, c in self.triangles:
            self._paint_tri(img, cw, ch, brows, bw, bh, skinned[a], skinned[b], skinned[c], self.body_uv[a], self.body_uv[b], self.body_uv[c])
        for part in Z_ORDER:
            if part != "Body":
                self._paint_sprite(img, cw, ch, part, g_screen[self.part_bones[part]])
        return img

    def _paint_sprite(self, img, cw, ch, part, bone_xf):
        tw, th, rows = self.images[part]
        sx, sy = self.slot_pos[part]
        placed = compose(bone_xf, (1.0, 0.0, 0.0, 1.0, sx, sy))
        corners = [
            apply_pt(placed, -tw / 2, -th / 2),
            apply_pt(placed, tw / 2, -th / 2),
            apply_pt(placed, tw / 2, th / 2),
            apply_pt(placed, -tw / 2, th / 2),
        ]
        min_x = max(0, int(min(p[0] for p in corners)) - 1)
        max_x = min(cw - 1, int(max(p[0] for p in corners)) + 1)
        min_y = max(0, int(min(p[1] for p in corners)) - 1)
        max_y = min(ch - 1, int(max(p[1] for p in corners)) + 1)
        for y in range(min_y, max_y + 1):
            for x in range(min_x, max_x + 1):
                lx, ly = inv_pt(placed, x + 0.5, y + 0.5)
                tx = math.floor(lx + tw * 0.5)
                ty = math.floor(ly + th * 0.5)
                if 0 <= tx < tw and 0 <= ty < th:
                    c = px(rows, tx, ty)
                    if c[3] > 16:
                        o = (y * cw + x) * 4
                        img[o : o + 4] = bytes(c)

    def _paint_tri(self, img, cw, ch, rows, tw, th, a, b, c, uva, uvb, uvc):
        min_x = max(0, int(min(a[0], b[0], c[0])) - 1)
        max_x = min(cw - 1, int(max(a[0], b[0], c[0])) + 1)
        min_y = max(0, int(min(a[1], b[1], c[1])) - 1)
        max_y = min(ch - 1, int(max(a[1], b[1], c[1])) + 1)
        denom = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
        if abs(denom) < 1e-6:
            return
        for y in range(min_y, max_y + 1):
            for x in range(min_x, max_x + 1):
                px_, py_ = x + 0.5, y + 0.5
                wa = ((b[1] - c[1]) * (px_ - c[0]) + (c[0] - b[0]) * (py_ - c[1])) / denom
                wb = ((c[1] - a[1]) * (px_ - c[0]) + (a[0] - c[0]) * (py_ - c[1])) / denom
                wc = 1.0 - wa - wb
                if wa < -1e-4 or wb < -1e-4 or wc < -1e-4:
                    continue
                tx = math.floor(wa * uva[0] + wb * uvb[0] + wc * uvc[0])
                ty = math.floor(wa * uva[1] + wb * uvb[1] + wc * uvc[1])
                if 0 <= tx < tw and 0 <= ty < th:
                    col = px(rows, tx, ty)
                    if col[3] > 16:
                        o = (y * cw + x) * 4
                        img[o : o + 4] = bytes(col)


def count_holes(img: bytearray, w: int, h: int, bg=MAGENTA) -> int:
    is_bg = [img[i * 4] == bg[0] and img[i * 4 + 1] == bg[1] and img[i * 4 + 2] == bg[2] for i in range(w * h)]
    vis = [False] * (w * h)
    stack = []
    for x in range(w):
        for y in (0, h - 1):
            idx = y * w + x
            if is_bg[idx] and not vis[idx]:
                vis[idx] = True
                stack.append(idx)
    for y in range(h):
        for x in (0, w - 1):
            idx = y * w + x
            if is_bg[idx] and not vis[idx]:
                vis[idx] = True
                stack.append(idx)
    while stack:
        cur = stack.pop()
        cy, cx = divmod(cur, w)
        for nx, ny in ((cx - 1, cy), (cx + 1, cy), (cx, cy - 1), (cx, cy + 1)):
            if 0 <= nx < w and 0 <= ny < h:
                ni = ny * w + nx
                if is_bg[ni] and not vis[ni]:
                    vis[ni] = True
                    stack.append(ni)
    return sum(1 for i in range(w * h) if is_bg[i] and not vis[i])


def audit_sheet(sheet_id: str, scale: float) -> bool:
    sim = CleanerSim(ROOT / sheet_id)
    sw, sh = sim.source_size
    pad = 16
    cw, ch = int((sw + pad * 2) * scale), int((sh + pad * 2) * scale)
    orig = ((pad + sim.anchor[0]) * scale, (pad + sim.anchor[1]) * scale)

    checks: list[tuple[str, float, float | None]] = []
    for k in range(24):
        t = k / 24.0 * 1.2
        checks.append(("swim", t, t))
    for t in (0.06, 0.12, 0.22):
        checks.append(("bite", t, t))
    for t in (0.07, 0.14, 0.16, 0.28):
        checks.append(("lunge", t, None))
    for t in (0.08, 0.14, 0.22, 0.30, 0.38):
        checks.append(("tail_swipe", t, None))
    for t in (0.04, 0.08, 0.14):
        checks.append(("recoil", t, None))

    worst_by_clip: dict[str, tuple[int, float]] = {}
    for clip, ct, st in checks:
        rots, scales = sim.clip_pose(clip, ct, st)
        img = sim.render(rots, scales, cw, ch, scale, orig)
        holes = count_holes(img, cw, ch)
        if clip not in worst_by_clip or holes > worst_by_clip[clip][0]:
            worst_by_clip[clip] = (holes, ct)

    ok = True
    print(f"=== Cleaner {sheet_id} (scale={scale}x) ===")
    for clip, (holes, ct) in worst_by_clip.items():
        flag = "OK" if holes <= HOLE_LIMIT else "FAIL"
        if holes > HOLE_LIMIT:
            ok = False
        print(f"  {clip:11s}: max_holes={holes:3d}px @ t={ct:.2f}s [{flag}]")
    return ok


def main() -> None:
    ok60 = audit_sheet("60x32", 2.0)
    ok98 = audit_sheet("98x52", 2.0)
    if not (ok60 and ok98):
        sys.exit(1)
    print("Cleaner hole audit OK")


if __name__ == "__main__":
    main()
