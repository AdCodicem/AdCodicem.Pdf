"""Makes the web fonts of tests/fonts from its other fonts.

    pip install fonttools==4.69.1 brotli==1.2.1
    apt-get install woff2=1.0.2-2build1
    python build_web_fonts.py tests/fonts

fontTools writes WOFF 1.0; Google's woff2_compress writes WOFF 2.0, collections included, with the outlines transformed. It leaves
hmtx as it is, so fontTools writes one more WOFF 2.0, whose metrics are transformed too.
A web font holds the font's own data, so the license's terms for a font without a reserved name are met as they are for the
subsets. The same inputs give the same bytes.
"""

import os
import shutil
import subprocess
import sys
import tempfile

from fontTools.ttLib import TTFont
from fontTools.ttLib.woff2 import WOFF2FlavorData


def main(fonts):
    font = TTFont(os.path.join(fonts, "NotoSans-Latin.ttf"), recalcTimestamp=False, recalcBBoxes=False)
    font.flavor = "woff"
    font.save(os.path.join(fonts, "NotoSans-Latin.woff"))

    font = TTFont(os.path.join(fonts, "NotoSans-Latin.ttf"), recalcTimestamp=False, recalcBBoxes=False)
    font.flavor = "woff2"
    font.flavorData = WOFF2FlavorData(transformedTables={"glyf", "loca", "hmtx"})
    font.save(os.path.join(fonts, "NotoSans-Latin-Metrics.woff2"))

    with tempfile.TemporaryDirectory() as directory:
        for name in ("NotoSans-Latin.ttf", "NotoSans-Collection.ttc", "NotoSansCJKjp-Sample.otf"):
            source = shutil.copy(os.path.join(fonts, name), directory)
            subprocess.run(["woff2_compress", source], check=True, capture_output=True)
            made = os.path.splitext(name)[0] + ".woff2"
            shutil.copyfile(os.path.join(directory, made), os.path.join(fonts, made))


if __name__ == "__main__":
    main(*sys.argv[1:])
