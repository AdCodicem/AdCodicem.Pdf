"""Builds the test fonts of tests/fonts from three packages of the Ubuntu 24.04 archive.

    apt-get download fonts-noto-core=20201225-2 fonts-stix=1.1.1-5 fonts-noto-cjk=1:20230817+repack1-3
    for package in *.deb; do dpkg-deb -x "$package" fonts; done
    pip install fonttools==4.69.1
    python build_fonts.py fonts tests/fonts

Two files are the packages' own, copied as they are. The others are subsets and a collection fontTools makes of them, which
the license allows of a font without a reserved name: none of the Noto fonts has one, and STIX, whose license
asks a changed font to change its name, is left as it is. The same inputs give the same bytes.
"""

import os
import shutil
import sys

from fontTools import subset
from fontTools.ttLib import TTCollection, TTFont

NOTO = "usr/share/fonts/truetype/noto/NotoSans-Regular.ttf"
ARABIC_FONT = "usr/share/fonts/truetype/noto/NotoSansArabic-Regular.ttf"
STIX = "usr/share/fonts/opentype/stix-word/STIX-Regular.otf"
CJK = "usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc"

LATIN = [*range(0x20, 0x7F), *range(0xA0, 0x180), *range(0x2010, 0x2023), 0x2026, 0x202F, 0x2039, 0x203A, 0x20AC, 0x2116, 0x2122]
CYRILLIC = [0x20, *range(0x400, 0x460)]

# The letters, the marks and the digits of Arabic itself, the comma, and what joins or parts two letters.
ARABIC = [0x20, 0x60C, *range(0x621, 0x653), *range(0x660, 0x66A), 0x200C, 0x200D]

# The ideographs of the sample M08 draws and of the first lines of the thousand characters, kana, and two characters of
# the supplementary planes. U+845B and U+8FBB have forms variation selectors choose.
IDEOGRAPHS = "東京都渋谷区請求書契約書合計金額日本語中文漢字葛辻天地玄黃宇宙洪荒日月盈昃辰宿列張寒來暑往秋收冬藏閏餘成歲律呂調陽"
CJK_CHARACTERS = [*map(ord, IDEOGRAPHS), *range(0x20, 0x7F), *range(0x3000, 0x3100), 0x20BB7, 0x2000B, *range(0xE0100, 0xE0104)]


def subsetted(source, characters, number=-1, features=("liga", "ccmp", "mark", "kern")):
    font = TTFont(source, fontNumber=number, recalcTimestamp=False)
    options = subset.Options()
    options.hinting = True
    options.name_IDs = ["*"]
    options.name_languages = ["*"]
    options.name_legacy = True
    options.notdef_outline = True
    options.layout_features = list(features)
    options.drop_tables += ["BASE", "VORG", "vhea", "vmtx"]
    options.legacy_cmap = True
    options.symbol_cmap = True
    subsetter = subset.Subsetter(options)
    subsetter.populate(unicodes=characters)
    subsetter.subset(font)
    return font


def main(packages, output):
    find = lambda path: os.path.join(packages, path)
    into = lambda name: os.path.join(output, name)
    shutil.copyfile(find(NOTO), into("NotoSans-Regular.ttf"))
    shutil.copyfile(find(STIX), into("STIX-Regular.otf"))

    latin, cyrillic = subsetted(find(NOTO), LATIN), subsetted(find(NOTO), CYRILLIC)
    latin.save(into("NotoSans-Latin.ttf"))
    arabic = ("ccmp", "isol", "init", "medi", "fina", "rlig", "liga", "mark", "mkmk", "kern")
    subsetted(find(ARABIC_FONT), ARABIC, features=arabic).save(into("NotoSansArabic-Sample.ttf"))
    subsetted(find(CJK), CJK_CHARACTERS, number=0).save(into("NotoSansCJKjp-Sample.otf"))

    collection = TTCollection()
    collection.fonts = [latin, cyrillic]
    collection.save(into("NotoSans-Collection.ttc"), shareTables=True)


if __name__ == "__main__":
    main(*sys.argv[1:])
