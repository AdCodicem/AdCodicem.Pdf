"""PyMuPDF as a referee: what MuPDF, an engine that shares nothing with ours nor with poppler, reads on each page.

Run inside the Python referee container (PythonRefereeContainer.cs); every answer is one JSON document on standard output.

    words PATH...      for each document, the words of each page, in MuPDF's order
    layout PATH...     for each document, each page as its reader sees it, in points from its upper-left corner: its size, its words
                       with their boxes, the boxes of its links and those of its fields
    flatten IN OUT     has qpdf, through pikepdf, write IN to OUT with --flatten-rotation
    compare LIST       for each line of LIST - two documents, what the second is scaled by, and whether to draw their annotations, 0 or 1,
                       parted by tabs -, each page of the two drawn at the same size, the first at DPI scaled alike: the share of the pixels that differ, and how many the
                       largest region of touching ones holds. The cross-engine threshold of docs/milestones/M09.md: a pixel differs
                       when a channel does by more than FAR, and none within a pixel of it in the other drawing matches it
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
    }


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


def main(arguments):
    command, paths = arguments[0], arguments[1:]

    if command == "words":
        answer = [words_of(path) for path in paths]
    elif command == "layout":
        answer = [layout_of(path) for path in paths]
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
