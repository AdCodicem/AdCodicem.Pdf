"""PDFium's answer, through pypdfium2, as a JSON document on stdout.

Usage: pdfium_referee.py painted PATH PAGE...

    painted   for each of the pages, counted from 0, the share of the square of 40 points in the lower left corner of the page as it is
              shown that is painted magenta
"""

import json
import sys

import pypdfium2


def painted(path, pages):
    document = pypdfium2.PdfDocument(path)
    shares = []

    for page in pages:
        # A pixel a point; the square's edges, which the renderer blends, left out.
        pixels = document[int(page)].render(scale=1).to_pil().convert("RGB")
        square = pixels.crop((1, pixels.height - 39, 39, pixels.height - 1)).get_flattened_data()
        shares.append(sum(red > 200 and green < 60 and blue > 200 for red, green, blue in square) / len(square))

    return shares


if __name__ == "__main__":
    if sys.argv[1] != "painted":
        raise SystemExit(f"unknown command: {sys.argv[1]}")

    print(json.dumps(painted(sys.argv[2], sys.argv[3:])))
