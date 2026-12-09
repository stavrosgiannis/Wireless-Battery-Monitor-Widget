# App icon sources

The logo is a light-blue rounded tile (`#86C4EC`) with a dark battery drawn like the app's own battery icon (`UI/Controls/BatteryGeometry.cs`): one color, the level touching the outline, square terminal nub, about 70 % charged. From 49 px up a wireless signal sits above the battery; the small icons (<= 48 px, tray) show the battery alone so it stays readable.

| File | Used for |
|---|---|
| `logo.svg` | Tile icon (>= 49 px): Store logo, tiles, splash, README, `AppIcon.ico` |
| `logo-small.svg` | `AppLogo.png` (app window header); tile icon <= 48 px (edge-to-edge tile, larger battery so it stays readable) |
| `glyph-dark.svg` / `glyph-light.svg` | Unplated taskbar/Start icons (`altform-unplated` / `altform-lightunplated`) > 32 px |
| `glyph-small-dark.svg` / `glyph-small-light.svg` | Same, <= 32 px; dark variant also the lock screen badge |

The unplated variants keep the tile, since the light-blue tile reads well on both light and dark taskbars.

Regenerate all PNGs and the `.ico` with `python export.py` (needs `pip install cairosvg pillow`).
