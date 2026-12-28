# AdCodicem.Pdf.StandardFonts

The generator of what the library knows of the standard 14 fonts: their metrics, the encodings a simple font names, and the
Adobe Glyph List. It writes `StandardFontData.g.cs` and `AdobeGlyphList.g.cs` in `src/AdCodicem.Pdf/Fonts/Standard`, which are
committed. Not packed, and never run by the build: `StandardFontsGeneratorTests` generates both in memory on every run of the
unit suite, and fails unless they are the committed files.

```bash
dotnet run --project tools/AdCodicem.Pdf.StandardFonts -- generate
dotnet run --project tools/AdCodicem.Pdf.StandardFonts -- verify
```

| Path | What it is |
|---|---|
| `source/*.afm`, `source/MustRead.txt` | Adobe's metrics of the 14 fonts, and the notice they are distributed with, as matplotlib 3.10.8 carries them, whose maintainers added a title and a paragraph to the notice |
| `source/glyphlist.txt` | The Adobe Glyph List 2.0 (BSD 3-Clause), as fontTools 4.69.1 carries it |
| `encodings.tsv` | The glyph names `WinAnsiEncoding` and `MacRomanEncoding` give each code (ISO 32000-1, Annex D.2), checked against Windows's code page 1252 and Mac OS Roman |
| `zapfdingbats.tsv` | The character of each glyph of ITC Zapf Dingbats, as Adobe's list for that font gives it |

The metrics files hold kerning pairs too, which the tables leave out: nothing the library writes or reads uses them yet.
Their licenses are carried in the root `NOTICE`.
