"""Brand icon generator for Tally.

Generates from assets/tally-master.png:
  - assets/tally.svg (matching Minimal Trophy vector edition)
  - assets/tally-16.png, 32, 48, 64, 128, 256, 512, 1024
  - assets/tally.ico (multi-resolution 16..256)
"""

from __future__ import annotations

from pathlib import Path
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent.parent
ASSETS_DIR = ROOT / "assets"
MASTER_PATH = ASSETS_DIR / "tally-master.png"
SIZES = [16, 32, 48, 64, 128, 256, 512, 1024]
ICO_SIZES = [16, 32, 48, 64, 128, 256]

SVG_CONTENT = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" fill="none">
  <defs>
    <linearGradient id="sq-bg" x1="28" y1="12" x2="228" y2="244" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#1A1F2E"/>
      <stop offset="52%" stop-color="#10131C"/>
      <stop offset="100%" stop-color="#090B10"/>
    </linearGradient>
    <linearGradient id="sq-rim" x1="24" y1="12" x2="232" y2="244" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#7B89AD" stop-opacity="0.85"/>
      <stop offset="45%" stop-color="#4A5575" stop-opacity="0.45"/>
      <stop offset="100%" stop-color="#1A2030" stop-opacity="0.75"/>
    </linearGradient>
    <linearGradient id="sq-sheen" x1="128" y1="12" x2="128" y2="124" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#FFFFFF" stop-opacity="0.09"/>
      <stop offset="100%" stop-color="#FFFFFF" stop-opacity="0.0"/>
    </linearGradient>
    <radialGradient id="sq-glow" cx="50%" cy="50%" r="48%">
      <stop offset="0%" stop-color="#6366F1" stop-opacity="0.22"/>
      <stop offset="65%" stop-color="#6366F1" stop-opacity="0.06"/>
      <stop offset="100%" stop-color="#6366F1" stop-opacity="0.0"/>
    </radialGradient>
    <linearGradient id="trophy-fill" x1="128" y1="88" x2="128" y2="192" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#F8FAFC"/>
      <stop offset="55%" stop-color="#C7D2FE"/>
      <stop offset="100%" stop-color="#818CF8"/>
    </linearGradient>
    <linearGradient id="handle-grad" x1="128" y1="96" x2="128" y2="140" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#E2E8F0"/>
      <stop offset="100%" stop-color="#818CF8"/>
    </linearGradient>
    <linearGradient id="emerald-spark" x1="128" y1="50" x2="128" y2="80" gradientUnits="userSpaceOnUse">
      <stop offset="0%" stop-color="#6EE7B7"/>
      <stop offset="100%" stop-color="#10B981"/>
    </linearGradient>
    <radialGradient id="emerald-halo" cx="50%" cy="50%" r="50%">
      <stop offset="0%" stop-color="#34D399" stop-opacity="0.45"/>
      <stop offset="100%" stop-color="#10B981" stop-opacity="0.0"/>
    </radialGradient>
  </defs>
  <rect x="12" y="12" width="232" height="232" rx="56" fill="url(#sq-bg)"/>
  <rect x="12" y="12" width="232" height="232" rx="56" fill="url(#sq-glow)"/>
  <rect x="14" y="14" width="228" height="114" rx="54" fill="url(#sq-sheen)"/>
  <rect x="12.75" y="12.75" width="230.5" height="230.5" rx="55.25" stroke="url(#sq-rim)" stroke-width="1.5"/>
  <!-- Minimalist geometric handles -->
  <path d="M 92 98 H 79 C 72 98 68 103 68 111 C 68 123 76 131 90 132" stroke="url(#handle-grad)" stroke-width="8.5" stroke-linecap="round" stroke-linejoin="round"/>
  <path d="M 164 98 H 177 C 184 98 188 103 188 111 C 188 123 180 131 166 132" stroke="url(#handle-grad)" stroke-width="8.5" stroke-linecap="round" stroke-linejoin="round"/>
  <!-- Smooth geometric chalice + stem + rounded pill base -->
  <path d="M 95 90 H 161 C 163.5 90 165 91.5 165 94 V 121 C 165 144 149 158 128 158 C 107 158 91 144 91 121 V 94 C 91 91.5 92.5 90 95 90 Z" fill="url(#trophy-fill)"/>
  <rect x="121" y="155" width="14" height="25" rx="4" fill="url(#trophy-fill)"/>
  <rect x="97" y="177" width="62" height="12" rx="6" fill="url(#trophy-fill)"/>
  <!-- Subtle halo + crisp 4-point emerald spark -->
  <circle cx="128" cy="65" r="22" fill="url(#emerald-halo)"/>
  <path d="M 128 50 Q 128 65 143 65 Q 128 65 128 80 Q 128 65 113 65 Q 128 65 128 50 Z" fill="url(#emerald-spark)"/>
</svg>
"""


def find_squircle_bounds(img: Image.Image) -> tuple[int, int, int, int]:
    """Locate the dark squircle bounding box inside an opaque white backdrop."""
    w, h = img.size
    px = img.load()
    mid_y = h // 2
    mid_x = w // 2
    xs = [x for x in range(w) if (px[x, mid_y][0] + px[x, mid_y][1] + px[x, mid_y][2]) < 540]
    ys = [y for y in range(h) if (px[mid_x, y][0] + px[mid_x, y][1] + px[mid_x, y][2]) < 540]
    if not xs or not ys:
        return (0, 0, w, h)
    return (xs[0], ys[0], xs[-1] + 1, ys[-1] + 1)


def render_master_image(size: int = 1024) -> Image.Image:
    """Load assets/tally-master.png, preserving transparent squircle corners when already alpha-masked."""
    if not MASTER_PATH.exists():
        raise FileNotFoundError(f"Master icon not found at {MASTER_PATH}")

    src = Image.open(MASTER_PATH).convert("RGBA")
    if src.getpixel((0, 0))[3] == 0:
        return src.resize((size, size), Image.Resampling.LANCZOS) if src.size != (size, size) else src

    left, top, right, bottom = find_squircle_bounds(src)
    inset = 2
    crop_box = (left + inset, top + inset, right - inset, bottom - inset)
    cropped = src.crop(crop_box)
    cw, ch = cropped.size

    ss = 4
    radius = int(round(cw * (178.0 / 824.0)))
    mask_hi = Image.new("L", (cw * ss, ch * ss), 0)
    mask_draw = ImageDraw.Draw(mask_hi)
    mask_draw.rounded_rectangle(
        [0, 0, cw * ss - 1, ch * ss - 1],
        radius=radius * ss,
        fill=255,
    )
    mask = mask_hi.resize((cw, ch), Image.Resampling.LANCZOS)
    cropped.putalpha(mask)

    pad = int(round(size * (12.0 / 256.0)))
    target_w = size - 2 * pad
    scaled = cropped.resize((target_w, target_w), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    canvas.paste(scaled, (pad, pad), scaled)
    return canvas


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
    ico_images[-1].save(
        ico_path,
        format="ICO",
        sizes=[(s, s) for s in ICO_SIZES],
        append_images=ico_images[:-1],
    )
    print(f"Generated {ico_path} ({ico_path.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
