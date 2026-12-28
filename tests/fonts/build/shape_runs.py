"""Shapes the runs of tests/fonts/shaped-runs.json with HarfBuzz.

    pip install uharfbuzz==0.57.0
    python shape_runs.py tests/fonts

The file holds what HarfBuzz makes of each text with a test font: a glyph is its number, the character of the text it draws from,
counted in UTF-16 units, its advance and its offsets, in units of the face. The library draws such glyphs and shapes none, so the
tests read them from the file; an integration test runs this script again and compares. The same inputs give the same bytes.
"""

import hashlib
import json
import os
import sys

import uharfbuzz

TEXTS = {
    "NotoSans-Regular.ttf": [
        "Pièce n° 2 — « Été »",
        "Œuvre reçue\u202f: 1\u00a0234,50 €",
        "office, fluide, affiche",
        "AVATAR To We",
        "x\u0301 e\u0301 a\u0323\u0308 x\u0304\u0301",
        "М. Жуков",
        "Ἀθῆναι",
    ],
    "NotoSans-Latin.ttf": ["Total"],
    "STIX-Regular.otf": ["office, x\u0302", "𝔸𝒳 = 𝑓(𝑥)"],
    "NotoSansCJKjp-Sample.otf": ["東京都渋谷区", "𠮷 葛\U000e0100京"],
}


def shape(face, text):
    # A character past the first plane takes two units of UTF-16, which is what a string counts in .NET.
    places = [0]
    for character in text:
        places.append(places[-1] + len(character.encode("utf-16-le")) // 2)

    buffer = uharfbuzz.Buffer()
    buffer.add_str(text)
    buffer.guess_segment_properties()
    uharfbuzz.shape(uharfbuzz.Font(face), buffer)
    return [
        [info.codepoint, places[info.cluster], position.x_advance, position.x_offset, position.y_offset]
        for info, position in zip(buffer.glyph_infos, buffer.glyph_positions)
    ]


def main(fonts):
    lines = []
    for name, texts in TEXTS.items():
        with open(os.path.join(fonts, name), "rb") as file:
            data = file.read()
        face = uharfbuzz.Face(data)
        runs = ",\n".join(f"      {json.dumps({'text': text, 'glyphs': shape(face, text)}, ensure_ascii=False)}" for text in texts)
        lines.append(f'  {{\n    "font": {json.dumps(name)},\n    "sha256": "{hashlib.sha256(data).hexdigest()}",\n    "runs": [\n{runs}\n    ]\n  }}')
    sys.stdout.buffer.write(("[\n" + ",\n".join(lines) + "\n]\n").encode())


if __name__ == "__main__":
    main(*sys.argv[1:])
