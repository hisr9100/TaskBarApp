"""TaskBarApp のアプリアイコンを生成するスクリプト。

使い方（リポジトリルートで実行）:
    py assets\\icon\\build-icon.py

出力:
    src/TaskBarApp/Resources/app.ico   (16/20/24/32/40/48/64/256px のマルチサイズ ICO)
    assets/icon/app-icon-256.png        (256px プレビュー)

必要環境: Python 3 + Pillow
デザイン: 濃紺の角丸四角に白いヘッドホン、中央に緑の電池。
小サイズ (24px 以下) は線を太くし、電池の細部を省いた簡略版を描く。
"""

import io
import struct
from pathlib import Path

from PIL import Image, ImageDraw

SCRIPT_DIR = Path(__file__).resolve().parent
REPO_ROOT = SCRIPT_DIR.parent.parent
ICO_PATH = REPO_ROOT / "src" / "TaskBarApp" / "Resources" / "app.ico"
PREVIEW_PATH = SCRIPT_DIR / "app-icon-256.png"

SIZES = [16, 20, 24, 32, 40, 48, 64, 256]  # 20/40 は 125%/250% DPI のトレイ用
SUPERSAMPLE = 8

BG = (0x1E, 0x2B, 0x3C, 255)      # 濃紺
FG = (0xFF, 0xFF, 0xFF, 255)      # 白（ヘッドホン）
BATTERY = (0x3D, 0xDC, 0x84, 255)  # 緑（電池）


def draw_icon(size: int) -> Image.Image:
    """指定サイズのアイコンを描画する（高解像度で描いて縮小）。"""
    simple = size <= 24
    s = size * SUPERSAMPLE
    img = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    def px(v: float) -> int:
        return round(v * s)

    def box(x0, y0, x1, y1):
        return [px(x0), px(y0), px(x1), px(y1)]

    # 背景: 角丸四角（小サイズは余白なしで面積を稼ぐ）
    margin = 0.0 if simple else 0.03
    d.rounded_rectangle(box(margin, margin, 1 - margin, 1 - margin),
                        radius=px(0.20), fill=BG)

    # ヘッドホンのバンド（上半分の円弧）
    # 小サイズは 1/16 グリッドに揃えて、カップと電池の間に必ず隙間が出るようにする
    if simple:
        band_w = 0.125
        cx, cy, r = 0.5, 0.5, 0.375
    else:
        band_w = 0.075
        cx, cy, r = 0.5, 0.56, 0.33
    d.arc(box(cx - r, cy - r, cx + r, cy + r), start=180, end=360,
          fill=FG, width=px(band_w))
    # 円弧の両端からイヤーカップまで縦に伸ばす
    d.rectangle(box(cx - r, cy - 0.01, cx - r + band_w, cy + 0.06), fill=FG)
    d.rectangle(box(cx + r - band_w, cy - 0.01, cx + r, cy + 0.06), fill=FG)

    # イヤーカップ
    if simple:
        cup_l = box(0.125, 0.5, 0.3125, 0.875)
        cup_r = box(0.6875, 0.5, 0.875, 0.875)
    else:
        cup_l = box(0.14, 0.52, 0.31, 0.84)
        cup_r = box(0.69, 0.52, 0.86, 0.84)
    for cup in (cup_l, cup_r):
        d.rounded_rectangle(cup, radius=px(0.03 if simple else 0.06), fill=FG)

    # 電池（縦向き、イヤーカップの間）
    if simple:
        # 簡略版: 塗りつぶしの電池本体＋端子
        d.rectangle(box(0.4375, 0.375, 0.5625, 0.4375), fill=BATTERY)
        d.rectangle(box(0.375, 0.4375, 0.625, 0.875), fill=BATTERY)
    else:
        bx0, by0, bx1, by1 = 0.395, 0.43, 0.605, 0.84
        stroke = 0.035
        # 端子
        d.rounded_rectangle(box(0.455, 0.385, 0.545, by0 + 0.01),
                            radius=px(0.012), fill=BATTERY)
        # 外枠
        d.rounded_rectangle(box(bx0, by0, bx1, by1), radius=px(0.03),
                            outline=BATTERY, width=px(stroke))
        # 残量（約75%）
        gap = stroke + 0.02
        inner_top = by0 + gap
        inner_bot = by1 - gap
        level_top = inner_bot - (inner_bot - inner_top) * 0.75
        d.rectangle(box(bx0 + gap, level_top, bx1 - gap, inner_bot),
                    fill=BATTERY)

    return img.resize((size, size), Image.LANCZOS)


def to_dib(img: Image.Image) -> bytes:
    """32bit BGRA の DIB（ICO 用 BITMAPINFOHEADER + XOR + AND マスク）に変換する。"""
    w, h = img.size
    header = struct.pack("<IiiHHIIiiII", 40, w, h * 2, 1, 32, 0, 0, 0, 0, 0, 0)
    pixels = img.convert("RGBA").load()
    xor = bytearray()
    for y in range(h - 1, -1, -1):  # ボトムアップ
        for x in range(w):
            r, g, b, a = pixels[x, y]
            xor += bytes((b, g, r, a))
    # AND マスク（全0 = アルファで透過を表現）。各行は4バイト境界に揃える
    mask_row = ((w + 31) // 32) * 4
    and_mask = bytes(mask_row * h)
    return header + bytes(xor) + and_mask


def to_png(img: Image.Image) -> bytes:
    buf = io.BytesIO()
    img.save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def write_ico(path: Path, images: list) -> None:
    """ICO を書き出す。256px は PNG、それ以外は 32bit DIB で格納する。"""
    entries = []
    for img in images:
        w = img.size[0]
        data = to_png(img) if w >= 256 else to_dib(img)
        entries.append((w, data))

    out = bytearray(struct.pack("<HHH", 0, 1, len(entries)))
    offset = 6 + 16 * len(entries)
    for w, data in entries:
        dim = 0 if w >= 256 else w
        out += struct.pack("<BBBBHHII", dim, dim, 0, 0, 1, 32, len(data), offset)
        offset += len(data)
    for _, data in entries:
        out += data

    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_bytes(bytes(out))


def main() -> None:
    images = [draw_icon(size) for size in SIZES]
    write_ico(ICO_PATH, images)
    images[-1].save(PREVIEW_PATH, format="PNG", optimize=True)
    print(f"wrote {ICO_PATH}")
    print(f"wrote {PREVIEW_PATH}")


if __name__ == "__main__":
    main()
