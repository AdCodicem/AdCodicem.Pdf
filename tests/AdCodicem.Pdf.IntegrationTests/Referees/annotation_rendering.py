"""Compares how pdf.js and MuPDF draw annotations.

Run inside the Python referee container, after pdfjs_draw.mjs drew the pages (AnnotationRendering.cs):

    annotation_rendering.py REQUEST
    annotation_rendering.py farthest IMAGE OTHER

REQUEST is a JSON array: of each item, `mupdf` is the document, `page` its page from 0, `drawing` what pdf.js's two images are named by, and
`areas` the rectangles of the annotations compared, each left, bottom, right and top in the page's own space. The answer, one JSON line, gives for
each item, for each area grown by two points, how many of the pixels the annotations change in each engine and in either, how many of the last are
compared, and how many the largest region of touching pixels drawn otherwise holds.

What is compared is what the annotations change in either engine, where the page alone is drawn alike by both. Two engines blend the edge of a
line each in its own way, a pixel of it dark in one and two of them gray in the other: each pixel is taken as the mean of itself and of the eight
around it, which makes of the two the same, and it differs when a channel of that mean does by more than FAR.

The second gives how far apart a channel of a pixel of the two images is at most.
"""

import json
import sys

import numpy
import pymupdf
from PIL import Image

DPI = 150
FAR = 24
GROWN = 2


def drawn_by_mupdf(page, annotations):
    pixels = page.get_pixmap(matrix=pymupdf.Matrix(DPI / 72, DPI / 72), alpha=False, annots=annotations)
    return numpy.frombuffer(pixels.samples, numpy.uint8).reshape(pixels.h, pixels.w, 3).astype(numpy.int32)


def drawn_by_pdfjs(name):
    with Image.open(name) as image:
        return numpy.asarray(image.convert("RGB")).astype(numpy.int32)


def differs(one, other):
    return numpy.abs(blended(one) - blended(other)).max(axis=2) > FAR * 9


def blended(image):
    """Gives the sum of each pixel and of the eight around it."""
    height, width = image.shape[:2]
    around = numpy.pad(image, ((1, 1), (1, 1), (0, 0)), mode="edge")
    return sum(around[down : down + height, right : right + width] for down in range(3) for right in range(3))


def largest_region(marked):
    left = set(zip(*(axis.tolist() for axis in numpy.nonzero(marked))))
    largest = 0

    while left:
        pending, size = [left.pop()], 0

        while pending:
            row, column = pending.pop()
            size += 1

            for near in ((row + down, column + right) for down in (-1, 0, 1) for right in (-1, 0, 1)):
                if near in left:
                    left.remove(near)
                    pending.append(near)

        largest = max(largest, size)

    return largest


def place(page, left, bottom, right, top):
    """Gives where a rectangle of the page's own space is on the page as it is shown, in points from its upper left corner."""
    # Not transformation_matrix, which leaves out where a crop box is on a turned page; nor is the user unit in what PyMuPDF gives of a page but its size.
    box = page.cropbox
    ceiling = page.mediabox.y1 - box.y0
    placed = pymupdf.Rect(left - box.x0, ceiling - top, right - box.x0, ceiling - bottom) * page.rotation_matrix
    unit = page.rect.width / (box.height if page.rotation % 180 else box.width)
    return pymupdf.Rect(*(edge * unit for edge in placed.normalize()))


def compare(item):
    with pymupdf.open(item["mupdf"]) as document:
        page = document[item["page"]]
        ours = [drawn_by_mupdf(page, annotations) for annotations in (False, True)]
        shown = [place(page, *area) for area in item["areas"]]

    theirs = [drawn_by_pdfjs(f"{item['drawing']}-{name}.png") for name in ("plain", "drawn")]

    # A size in points that is no whole number of pixels may round to one more.
    height, width = (min(ours[0].shape[axis], theirs[0].shape[axis]) for axis in (0, 1))
    assert all(abs(image.shape[0] - height) <= 1 and abs(image.shape[1] - width) <= 1 for image in ours + theirs), "the pages are of one size"
    (plain, drawn), (their_plain, their_drawn) = ([image[:height, :width] for image in images] for images in (ours, theirs))

    in_mupdf, in_pdfjs = (drawn != plain).any(axis=2), (their_drawn != their_plain).any(axis=2)
    changed = in_mupdf | in_pdfjs
    compared = changed & ~differs(plain, their_plain)
    otherwise = compared & differs(drawn, their_drawn)
    answer = []

    for area in shown:
        left, top, right, bottom = (edge * DPI / 72 for edge in area + (-GROWN, -GROWN, GROWN, GROWN))
        within = slice(max(0, int(top)), int(bottom) + 1), slice(max(0, int(left)), int(right) + 1)
        answer.append({
            "inPdfJs": int(in_pdfjs[within].sum()),
            "inMuPdf": int(in_mupdf[within].sum()),
            "changed": int(changed[within].sum()),
            "compared": int(compared[within].sum()),
            "region": largest_region(otherwise[within]),
        })

    return answer


def farthest(name, other):
    return int(numpy.abs(drawn_by_pdfjs(name) - drawn_by_pdfjs(other)).max())


if __name__ == "__main__":
    if sys.argv[1] == "farthest":
        print(farthest(*sys.argv[2:]))
        sys.exit()

    # What MuPDF says of a damaged file goes to standard output otherwise, which carries the answer alone.
    pymupdf.TOOLS.mupdf_display_errors(False)
    pymupdf.TOOLS.mupdf_display_warnings(False)

    with open(sys.argv[1], encoding="utf-8") as request:
        print(json.dumps([compare(item) for item in json.load(request)]))
