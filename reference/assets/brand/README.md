# Memoria Note brand assets

The **Prompt Ledger** mark combines a page silhouette, a terminal prompt, and a continuous
cursor stroke that folds into two data layers. The angled lower-right corner gives the page
its distinctive silhouette. The mark and wordmark can be used independently.

| Color | Value | Role |
| --- | --- | --- |
| Ink | `#18212F` | Page and wordmark |
| Teal | `#2CB7A3` | Prompt and continuous data stroke |
| Paper | `#F4F6F3` | Optional light background |
| White | `#FFFFFF` | Dark-background border and wordmark |

The canonical mark has a 128 × 128 viewBox. The page runs from x=16 to x=112 and y=12 to
y=110, with a diagonal lower-right cut and 8-unit rounded prompt strokes. Keep the full
viewBox as the icon's safe area. The dark variant adds a 4-unit outline; the monochrome
variant cuts the prompt out of the solid page. The same simple geometry is retained at 16px.
Teal against Ink has approximately 6.5:1 relative luminance contrast. The monochrome variant
preserves the shape on a light background independently of color.

## Files

- `memoria-note-mark.svg`, `memoria-note-mark-monochrome.svg`, `memoria-note-mark-dark.svg` — square marks.
- `memoria-note-lockup.svg`, `memoria-note-lockup-monochrome.svg`, `memoria-note-lockup-dark.svg` — horizontal lockups.
- `png/` — transparent square marks in 16, 32, 64, 128, 256, and 512px for each variant.

Use the full-color or monochrome mark on light backgrounds and the dark variant on dark
backgrounds. For small icons, display the square mark at its intended pixel size.

## Source and reproduction

The SVG files are self-contained vector originals with fixed intrinsic dimensions. The
wordmark uses outlined Noto Sans Bold (version 2.015), converted using FontTools 4.59.1.
The source font SHA-256 is `1df075a380fc7cb898acf64c1f7b3b4dd780de3caa860178bf929de35817a913`.
Its [SIL Open Font License](NotoSans-OFL.txt) and attribution are included here. The path-based
wordmark requires no font installation.

PNG exports were generated from the SVG originals with librsvg `rsvg-convert` 2.62.3. From the
source repository, run `python tools/readme-demo/export_brand.py` with that renderer installed
to reproduce all square PNG sizes. Review the marks at 16, 32, and 128px and on both light and
dark backgrounds after visual changes.
