# Test fonts

The fonts the unit and integration tests read (`TestFonts` in `tests/AdCodicem.Pdf.TestSupport`). None ships in a package.
They are under the SIL Open Font License 1.1, whose text and the fonts' copyright notices are in [`OFL.txt`](OFL.txt).

| File | What it is | What it covers |
|---|---|---|
| `NotoSans-Regular.ttf` | Noto Sans 2.004, as published | TrueType outlines, `cmap` format 4, 3,317 glyphs |
| `NotoSans-Latin.ttf` | A subset of it: Latin letters, punctuation | A small seed for the mutation campaign |
| `NotoSans-Collection.ttc` | That subset and a Cyrillic one, in one collection | Two faces that share tables |
| `NotoSansCJKjp-Sample.otf` | A subset of Noto Sans CJK JP 2.004: the ideographs the script lists, kana, ASCII | CFF keyed by CID, `cmap` formats 4, 12 and 14, two characters past the first plane |
| `NotoSansArabic-Sample.ttf` | A subset of Noto Sans Arabic: the letters, the marks and the digits of Arabic | Letters that join, ligatures a script requires, marks placed on marks |
| `STIX-Regular.otf` | STIX 1.1.1, as published | CFF keyed by name, `cmap` formats 4, 6 and 12, mathematical letters past the first plane |
| `NotoSans-Latin.woff`, `.woff2` | The Latin subset as a web font | WOFF 1.0; WOFF 2.0 with `glyf` and `loca` transformed |
| `NotoSans-Latin-Metrics.woff2` | The same, written by fontTools | WOFF 2.0 with `hmtx` transformed as well, which `woff2_compress` leaves as it is |
| `NotoSans-Collection.woff2` | The collection as a web font | WOFF 2.0's directory of fonts, tables two fonts share |
| `NotoSansCJKjp-Sample.woff2` | The CJK subset as a web font | WOFF 2.0 around CFF outlines, no transform |

[`build/build_fonts.py`](build/build_fonts.py) makes them from three packages of Ubuntu 24.04, and gives the same bytes each time; its
first lines say how to run it. No Noto font has a reserved name, so a subset may keep it; STIX's terms ask that a
modified copy change its name, so it is used unmodified.

[`build/shape_runs.py`](build/shape_runs.py) makes `shaped-runs.json`: the glyphs HarfBuzz gives for a few texts with these fonts, each font named with
its checksum. The core draws such glyphs and shapes none, and the runs are
committed so that its tests take no native dependency; those of `AdCodicem.Pdf.Html`, which shapes with HarfBuzz through another binding, hold it to them.

[`build/build_web_fonts.py`](build/build_web_fonts.py) makes the web fonts from the files beside it, with fontTools and Google's `woff2_compress`.
