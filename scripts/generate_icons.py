"""Deterministic brand icon generator for Tally.

Generates:
  - assets/tally.svg
  - assets/tally-16.png, 32, 48, 64, 128, 256, 512, 1024
  - assets/tally.ico (multi-resolution 16..256)
"""

from __future__ import annotations

import math
from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
ASSETS_DIR = ROOT / "assets"
SIZES = [16, 32, 48, 64, 128, 256, 512, 1024]
ICO_SIZES = [16, 32, 48, 64, 128, 256]

SVG_CONTENT = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" fill="none">
  <defs>
    <linearGradient id="bg-grad" x1="24" y1="16" x2="232" y2="240" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#161B26"/>
      <stop offset="100%" stop-color="#0B0E14"/>
    </linearGradient>
    <linearGradient id="rim-grad" x1="20" y1="16" x2="236" y2="240" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#364158"/>
      <stop offset="50%" stop-color="#222938"/>
      <stop offset="100%" stop-color="#1A202C"/>
    </linearGradient>
    <linearGradient id="slash-grad" x1="48" y1="184" x2="208" y2="72" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#6366F1"/>
      <stop offset="55%" stop-color="#4F8DF9"/>
      <stop offset="100%" stop-color="#38BDF8"/>
    </linearGradient>
    <linearGradient id="sheen-grad" x1="128" y1="16" x2="128" y2="128" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#FFFFFF" stop-opacity="0.08"/>
      <stop offset="100%" stop-color="#FFFFFF" stop-opacity="0.0"/>
    </linearGradient>
  </defs>

  <!-- Minimalist dark squircle base -->
  <rect x="12" y="12" width="232" height="232" rx="54" fill="url(#bg-grad)" stroke="url(#rim-grad)" stroke-width="3"/>
  <rect x="14" y="14" width="228" height="114" rx="52" fill="url(#sheen-grad)"/>

  <!-- Four crisp vertical tally bars -->
  <rect x="64"  y="62" width="18" height="132" rx="9" fill="#F4F6FA"/>
  <rect x="98"  y="62" width="18" height="132" rx="9" fill="#F4F6FA"/>
  <rect x="132" y="62" width="18" height="132" rx="9" fill="#F4F6FA"/>
  <rect x="166" y="62" width="18" height="132" rx="9" fill="#F4F6FA"/>

  <!-- Subtle dark halo behind diagonal strike for depth -->
  <line x1="46" y1="176" x2="210" y2="80" stroke="#0B0E14" stroke-width="26" stroke-linecap="round" stroke-opacity="0.85"/>

  <!-- Bold indigo-to-cyan completion slash (5-count tally mark) -->
  <line x1="46" y1="176" x2="210" y2="80" stroke="url(#slash-grad)" stroke-width="18" stroke-linecap="round"/>
</svg>
"""


def lerp(a: float, b: float, t: float) -> float:
    return a + (b - a) * t


def lerp_color(c1: tuple[int, int, int], c2: tuple[int, int, int], t: float) -> tuple[int, int, int, int]:
    t = max(0.0, min(1.0, t))
    return (
        int(round(lerp(c1[0], c2[0], t))),
        int(round(lerp(c1[1], c2[1], t))),
        int(round(lerp(c1[2], c2[2], t))),
        255,
    )


def dist_point_to_segment(px: float, py: float, x1: float, y1: float, x2: float, y2: float) -> tuple[float, float]:
    dx = x2 - x1
    dy = y2 - y1
    len_sq = dx * dx + dy * dy
    if len_sq == 0:
        return math.hypot(px - x1, py - y1), 0.0
    t = max(0.0, min(1.0, ((px - x1) * dx + (py - y1) * dy) / len_sq))
    proj_x = x1 + t * dx
    proj_y = y1 + t * dy
    return math.hypot(px - proj_x, py - proj_y), t


def render_master_image(size: int = 1024) -> Image.Image:
    """Render 4x supersampled (1024x1024) master icon with anti-aliased gradients."""
    scale = size / 256.0
    img = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img, "RGBA")

    # 1. Squircle background + rim
    pad = int(round(12 * scale))
    radius = int(round(54 * scale))
    border_w = max(2, int(round(3 * scale)))

    # Outer rim
    draw.rounded_rectangle(
        [pad, pad, size - pad, size - pad],
        radius=radius,
        fill=(38, 45, 61, 255),
    )

    # Inner dark canvas with subtle vertical tone
    inner_pad = pad + border_w
    inner_radius = max(4, radius - border_w)
    draw.rounded_rectangle(
        [inner_pad, inner_pad, size - inner_pad, size - inner_pad],
        radius=inner_radius,
        fill=(14, 17, 23, 255),
    )

    # Subtle top sheen highlight
    sheen_mask = Image.new("L", (size, size), 0)
    sheen_draw = ImageDraw.Draw(sheen_mask)
    sheen_draw.rounded_rectangle(
        [inner_pad, inner_pad, size - inner_pad, size - inner_pad],
        radius=inner_radius,
        fill=255,
    )
    sheen_layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    sheen_px = sheen_layer.load()
    sheen_end = int(size * 0.48)
    for y in range(inner_pad, sheen_end):
        t = 1.0 - (y - inner_pad) / max(1, (sheen_end - inner_pad))
        alpha = int(round(20 * (t * t)))
        if alpha > 0:
            row_col = (255, 255, 255, alpha)
            for x in range(inner_pad, size - inner_pad):
                sheen_px[x, y] = row_col
    sheen_clipped = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    sheen_clipped.paste(sheen_layer, (0, 0), sheen_mask)
    img = Image.alpha_composite(img, sheen_clipped)
    draw = ImageDraw.Draw(img, "RGBA")

    # 2. Four crisp vertical tally bars
    bar_xs = [64, 98, 132, 166]
    bar_w = 18 * scale
    bar_y0 = 62 * scale
    bar_y1 = 194 * scale
    bar_r = int(round(9 * scale))
    for bx in bar_xs:
        x0 = int(round(bx * scale))
        draw.rounded_rectangle(
            [x0, int(round(bar_y0)), int(round(x0 + bar_w)), int(round(bar_y1))],
            radius=bar_r,
            fill=(244, 246, 250, 255),
        )

    # 3. Halo + Indigo-to-Cyan diagonal completion slash
    sx1, sy1 = 46 * scale, 176 * scale
    sx2, sy2 = 210 * scale, 80 * scale
    halo_r = 13.0 * scale
    slash_r = 9.0 * scale

    halo_layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    halo_px = halo_layer.load()
    slash_layer = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    slash_px = slash_layer.load()

    c_start = (99, 102, 241)   # #6366F1 Indigo
    c_mid = (79, 141, 249)     # #4F8DF9 Electric Blue
    c_end = (56, 189, 248)     # #38BDF8 Cyan

    min_x = max(0, int(min(sx1, sx2) - halo_r - 3))
    max_x = min(size - 1, int(max(sx1, sx2) + halo_r + 3))
    min_y = max(0, int(min(sy1, sy2) - halo_r - 3))
    max_y = min(size - 1, int(max(sy1, sy2) + halo_r + 3))

    for y in range(min_y, max_y + 1):
        for x in range(min_x, max_x + 1):
            d, t = dist_point_to_segment(x + 0.5, y + 0.5, sx1, sy1, sx2, sy2)
            if d <= halo_r + 1.5:
                ha = max(0.0, min(1.0, (halo_r + 0.5 - d)))
                if ha > 0:
                    halo_px[x, y] = (11, 14, 20, int(round(220 * ha)))
            if d <= slash_r + 1.5:
                sa = max(0.0, min(1.0, (slash_r + 0.5 - d)))
                if sa > 0:
                    col = lerp_color(c_start, c_mid, t / 0.55) if t < 0.55 else lerp_color(c_mid, c_end, (t - 0.55) / 0.45)
                    slash_px[x, y] = (col[0], col[1], col[2], int(round(255 * sa)))

    img = Image.alpha_composite(img, halo_layer)
    img = Image.alpha_composite(img, slash_layer)
    return img


def main() -> None:
    ASSETS_DIR.mkdir(parents=True, exist_ok=True)
    svg_path = ASSETS_DIR / "tally.svg"
    svg_path.write_text(SVG_CONTENT, encoding="utf-8")

    master = render_master_image(1024)
    ico_images: list[Image.Image] = []
    for s in SIZES:
        resized = master.resize((s, s), Image.Resampling.LANCZOS) if s != 1024 else master
        png_path = ASSETS_DIR / f"tally-{s}.png"
        resized.save(png_path, format="PNG")
        if s in ICO_SIZES:
            ico_images.append(resized)
        print(f"Generated {png_path} ({png_path.stat().st_size} bytes)")

    ico_path = ASSETS_DIR / "tally.ico"
    # Save multi-resolution ICO with 256 as base and append_images for smaller sizes
    ico_images[-1].save(
        ico_path,
        format="ICO",
        sizes=[(s, s) for s in ICO_SIZES],
        append_images=ico_images[:-1],
    )
    print(f"Generated {ico_path} ({ico_path.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
