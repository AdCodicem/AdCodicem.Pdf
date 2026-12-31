"""PyMuPDF as a referee: what MuPDF, an engine that shares nothing with ours nor with poppler, reads on each page.

Run inside the Python referee container (PythonRefereeContainer.cs); every answer is one JSON document on standard output.

    words PATH...      for each document, the words of each page, in MuPDF's order
    layout PATH...     for each document, each page as its reader sees it, in points from its upper-left corner: its size, its words
                       with their boxes, the boxes of its links, those of its fields, and those of the areas its highlights
                       and other markups of text cover
    flatten IN OUT     has qpdf, through pikepdf, write IN to OUT with --flatten-rotation
    compare LIST       for each line of LIST - two documents, what the second is scaled by, and whether to draw their annotations, 0 or 1,
                       parted by tabs -, each page of the two drawn at the same size, the first at DPI scaled alike: the share of the pixels that differ, and how many the
                       largest region of touching ones holds. The cross-engine threshold of docs/milestones/M09.md: a pixel differs
                       when a channel does by more than FAR, and none within a pixel of it in the other drawing matches it
    marks PATH WORD... for each page, its size as it is shown, where each word is on it and whether it reads level from left to
                       right, and what is painted magenta: boxes in points, from the top left corner of the page as it is shown
    trace PATH...      for each document, the characters of each page but its spaces, in the order MuPDF draws them
    replies PATH...    for each document, every note of every page as pdfjs_referee.mjs gives them
    picture IN OUT...  draws the first page of each IN into the OUT after it, a pixel a point
    painted PATH PAGE...  for each of the pages, counted from 0, the share of the square of 40 points in the lower left corner of the
                       page as it is shown that is painted magenta
"""

import json
import sys

import numpy
import pymupdf

DPI, FAR = 150, 24

pymupdf.TOOLS.mupdf_display_errors(False)
pymupdf.TOOLS.mupdf_display_warnings(False)


def words_of(path):
    with pymupdf.open(path) as document:
        return [[word[4] for word in page.get_text("words")] for page in document]


def layout_of(path):
    with pymupdf.open(path) as document:
        return [layout(page) for page in document]


def layout(page):
    def shown(box):
        return [round(value, 4) for value in pymupdf.Rect(box) * page.rotation_matrix]

    return {
        "size": [page.rect.width, page.rect.height],
        "words": [{"text": word[4], "box": shown(word[:4])} for word in page.get_text("words")],
        # MuPDF gives a link where the page shows it, and a word or a field on the page before its rotation.
        "links": [[round(value, 4) for value in link["from"]] for link in page.get_links()],
        "fields": [shown(widget.rect) for widget in page.widgets()],
        "areas": [shown(area) for area in areas_of(page)],
    }


def areas_of(page):
    """Gives the box of each quadrilateral of the markups of text, on the page before its rotation, as its words are."""
    kinds = (pymupdf.PDF_ANNOT_HIGHLIGHT, pymupdf.PDF_ANNOT_UNDERLINE, pymupdf.PDF_ANNOT_SQUIGGLY, pymupdf.PDF_ANNOT_STRIKE_OUT)

    for annotation in page.annots(types=kinds):
        corners = annotation.vertices or []

        for first in range(0, len(corners), 4):
            across, down = zip(*corners[first : first + 4])
            yield min(across), min(down), max(across), max(down)


def flatten(source, target):
    from pikepdf import Job

    job = Job(["pikepdf", "--flatten-rotation", "--deterministic-id", source, target])
    job.run()
    return job.exit_code


def drawing(page, scale, annotations):
    pixels = page.get_pixmap(matrix=pymupdf.Matrix(scale, scale), alpha=False, annots=annotations)
    return numpy.frombuffer(pixels.samples, numpy.uint8).reshape(pixels.h, pixels.w, pixels.n).astype(numpy.int16)


def unmatched(drawn, other):
    """Gives where no pixel of the other drawing, at the same place or beside it, matches."""
    differs = numpy.abs(drawn - other).max(axis=2) > FAR
    around = numpy.pad(other, ((1, 1), (1, 1), (0, 0)), mode="edge")
    rows, columns = numpy.nonzero(differs)
    here = drawn[rows, columns]

    for down in range(3):
        for right in range(3):
            matched = numpy.abs(here - around[rows + down, columns + right]).max(axis=1) <= FAR
            differs[rows[matched], columns[matched]] = False

    return differs


def largest_region(differs):
    left = set(zip(*(axis.tolist() for axis in numpy.nonzero(differs))))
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


def compare(line):
    first, second, scale, annotations = line.split("\t")
    annotated = annotations == "1"
    pages = []

    with pymupdf.open(first) as before, pymupdf.open(second) as after:
        if len(before) != len(after):
            return None

        for one, other in zip(before, after):
            drawn, redrawn = drawing(one, DPI / 72 * float(scale), annotated), drawing(other, DPI / 72, annotated)

            # A size in points that is no whole number of pixels may round to one more.
            if max(abs(drawn.shape[0] - redrawn.shape[0]), abs(drawn.shape[1] - redrawn.shape[1])) > 1:
                return None

            height, width = min(drawn.shape[0], redrawn.shape[0]), min(drawn.shape[1], redrawn.shape[1])
            drawn, redrawn = drawn[:height, :width], redrawn[:height, :width]
            differs = unmatched(drawn, redrawn) | unmatched(redrawn, drawn)
            pages.append({"share": float(differs.mean()), "region": largest_region(differs), "blank": bool((drawn == 255).all())})

    return pages


def marks_of(path, words):
    with pymupdf.open(path) as document:
        return [marks_on(page, words) for page in document]


def marks_on(page, words):
    found = {}

    for block in page.get_text("rawdict")["blocks"]:
        for line in block.get("lines", []):
            for span in line["spans"]:
                said = "".join(character["c"] for character in span["chars"]).strip()

                if said in words:
                    box = pymupdf.Rect(span["bbox"]) * page.rotation_matrix
                    along = pymupdf.Point(line["dir"]) * pymupdf.Matrix(*list(page.rotation_matrix)[:4], 0, 0)
                    found[said] = {"box": list(box.normalize()), "level": abs(along.x - 1) < 1e-3 and abs(along.y) < 1e-3}

    return {"size": [page.rect.width, page.rect.height], "words": found, "magenta": magenta_of(page)}


def magenta_of(page):
    # The square the test paints in the middle of the page, two pixels a point.
    middle = pymupdf.Point(page.rect.width / 2, page.rect.height / 2)
    pixels = page.get_pixmap(matrix=pymupdf.Matrix(2, 2), clip=pymupdf.Rect(middle, middle) + (-20, -20, 20, 20), alpha=False)
    rows, columns = [], []

    for y in range(pixels.height):
        for x in range(pixels.width):
            red, green, blue = pixels.pixel(x, y)

            # By its hue: a page whose transparency group is in CMYK shows every color as its inks do.
            if min(red, blue) - green >= 64:
                rows.append(y + pixels.y)
                columns.append(x + pixels.x)

    return [min(columns) / 2, min(rows) / 2, (max(columns) + 1) / 2, (max(rows) + 1) / 2] if rows else None


def trace_of(path):
    with pymupdf.open(path) as document:
        return [
            "".join(chr(char[0]) for span in page.get_texttrace() for char in span["chars"] if not chr(char[0]).isspace())
            for page in document
        ]


def replies_of(path):
    with pymupdf.open(path) as document:
        def said(annotation, key):
            kind, value = document.xref_get_key(annotation.xref, key)
            return None if kind == "null" else value.lstrip("/")

        return [
            {
                "page": page.number,
                "object": annotation.xref,
                "text": annotation.info["content"],
                "answers": annotation.irt_xref or None,
                "relation": said(annotation, "RT"),
                "state": said(annotation, "State"),
                "model": said(annotation, "StateModel"),
            }
            for page in document
            for annotation in page.annots(types=(pymupdf.PDF_ANNOT_TEXT,))
        ]


def picture(paths):
    for source, target in zip(paths[::2], paths[1::2], strict=True):
        with pymupdf.open(source) as document:
            document[0].get_pixmap(alpha=False).save(target)


def painted(path, pages):
    with pymupdf.open(path) as document:
        return [painted_on(document[int(page)]) for page in pages]


def painted_on(page):
    # A pixel a point; the square's edges, which the renderer blends, left out.
    pixels = page.get_pixmap(alpha=False)
    drawn = numpy.frombuffer(pixels.samples, numpy.uint8).reshape(pixels.height, pixels.width, 3)[-39:-1, 1:39]
    return float(((drawn[:, :, 0] > 200) & (drawn[:, :, 1] < 60) & (drawn[:, :, 2] > 200)).mean())


def main(arguments):
    command, paths = arguments[0], arguments[1:]

    if command == "words":
        answer = [words_of(path) for path in paths]
    elif command == "marks":
        answer = marks_of(paths[0], paths[1:])
    elif command == "painted":
        answer = painted(paths[0], paths[1:])
    elif command == "layout":
        answer = [layout_of(path) for path in paths]
    elif command == "trace":
        answer = [trace_of(path) for path in paths]
    elif command == "replies":
        answer = [replies_of(path) for path in paths]
    elif command == "picture":
        answer = picture(paths)
    elif command == "flatten":
        answer = flatten(*paths)
    elif command == "compare":
        with open(paths[0], encoding="utf-8") as lines:
            answer = [compare(line) for line in lines.read().splitlines()]
    else:
        raise SystemExit(f"unknown command: {command}")

    print(json.dumps(answer))


if __name__ == "__main__":
    main(sys.argv[1:])
