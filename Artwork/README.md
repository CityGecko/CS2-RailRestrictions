# Artwork

Source pictures and scripts for the mod's preview picture. They are not part of the mod build.

| File | What it is |
|---|---|
| `RR.png` | Original preview picture, created with Microsoft Copilot (1254x1254). |
| `make-sign.py` | Draws the four blue signs and turns both signals green. Writes the picture used by the mod. |
| `thumbnail-sign-variant.png` | Before/after comparison: red prohibition signs replaced by blue signs (older 3:2 picture). |
| `warning-icon-preview.png` | Preview of the red warning icon shown on the map. |
| `make-wide.py` | Makes the wide 1920x1200 preview (first screenshot on Paradox Mods) from the square preview picture. |
| `Screenshots/00-preview.jpg` | Wide preview picture, made with `python -I Artwork/make-wide.py RailRestrictions/Properties/Thumbnail.png Artwork/Screenshots/00-preview.jpg`. |
| `Screenshots/01-track-markings.jpg` | Paradox Mods screenshot: one stretch shown as Both, Passenger only and Cargo only (three game shots joined, labels added). |
| `Screenshots/02-options.jpg` | Paradox Mods screenshot: General tab of the mod options with notes. |

Build the preview picture (Python 3 with Pillow):

```
python Artwork/make-sign.py Artwork/RR.png RailRestrictions/Properties/Thumbnail.png
```

The preview picture was created with Microsoft Copilot and adjusted with the help of Anthropic Claude.
