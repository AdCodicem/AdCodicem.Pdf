"""fontTools and Google's woff2 tools as referees of web fonts, for WebFontRefereeTests.cs.

    woff_referee.py <list> <directory>

The list is a file of one sfnt font or collection a line. Each is written as a web font, into the directory, every way there is: by
fontTools as WOFF and as WOFF 2.0, collections excepted, which it does not write, and by woff2_compress as WOFF 2.0, where that takes it. The answer is a
JSON array, an object a web font: "source", the line it was made from, counted from 0; "maker"; "path", its file's name; and
"decoded", the name of the file that holds what woff2_decompress makes of it, null for WOFF.
"""

import json
import os
import shutil
import subprocess
import sys

from fontTools.ttLib import TTFont


def decoded(path):
    # The tool names its output after its input.
    subprocess.run(["woff2_decompress", path], check=True, capture_output=True)
    return os.path.splitext(os.path.basename(path))[0] + ".ttf"


def main(listed, directory):
    answers = []
    for source, font in enumerate(open(listed, encoding="utf-8").read().splitlines()):
        stem = os.path.join(directory, os.path.basename(font))
        with open(font, "rb") as file:
            is_collection = file.read(4) == b"ttcf"

        for flavor in () if is_collection else ("woff", "woff2"):
            path = f"{stem}-fonttools-{flavor}.{flavor}"
            made = TTFont(font, recalcBBoxes=False, recalcTimestamp=False)
            made.flavor = flavor
            made.save(path)
            answers.append({"source": source, "maker": f"fontTools {flavor}", "path": os.path.basename(path), "decoded": decoded(path) if flavor == "woff2" else None})

        copy = f"{stem}-google.ttf"
        shutil.copyfile(font, copy)
        refused = subprocess.run(["woff2_compress", copy], capture_output=True).returncode != 0
        os.remove(copy)
        if refused:
            continue
        path = f"{stem}-google.woff2"
        answers.append({"source": source, "maker": "woff2_compress", "path": os.path.basename(path), "decoded": decoded(path)})
    json.dump(answers, sys.stdout)


if __name__ == "__main__":
    main(*sys.argv[1:])
