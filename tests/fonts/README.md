# Test fonts

The fonts the unit and integration tests read (`TestFonts` in `tests/AdCodicem.Pdf.TestSupport`). None ships in a package.
They are under the SIL Open Font License 1.1, whose text and the fonts' copyright notices are in [`OFL.txt`](OFL.txt).

| File | What it is | What it covers |
|---|---|---|
| `NotoSans-Regular.ttf` | Noto Sans 2.004, as published | TrueType outlines, `cmap` format 4, 3,317 glyphs |
| `NotoSans-Latin.ttf` | A subset of it: Latin letters, punctuation | A small seed for the mutation campaign |
| `NotoSans-Collection.ttc` | That subset and a Cyrillic one, in one collection | Two faces that share tables |
| `NotoSansCJKjp-Sample.otf` | A subset of Noto Sans CJK JP 2.004: the ideographs the script lists, kana, ASCII | CFF keyed by CID, `cmap` formats 4, 12 and 14, two characters past the first plane |
| `STIX-Regular.otf` | STIX 1.1.1, as published | CFF keyed by name, `cmap` formats 4, 6 and 12, mathematical letters past the first plane |

[`build/build_fonts.py`](build/build_fonts.py) makes them from three packages of Ubuntu 24.04, and gives the same bytes each time; its
first lines say how to run it. Neither Noto font has a reserved name, so a subset may keep it; STIX's terms ask that a
modified copy change its name, so it is used unmodified.
