# App icon sources

| File | Used for |
|---|---|
| `logo.svg` | Tile icon (>= 49 px): Store logo, tiles, splash, README, `AppIcon.ico` |
| `logo-small.svg` | Tile icon <= 48 px (one wave, thicker strokes) |
| `glyph-dark.svg` / `glyph-light.svg` | Unplated taskbar/Start icons (`altform-unplated` / `altform-lightunplated`) > 32 px |
| `glyph-small-dark.svg` / `glyph-small-light.svg` | Same, <= 32 px; dark variant also the lock screen badge |

Regenerate all PNGs and the `.ico` with `python export.py` (needs `pip install cairosvg pillow`).
