"""PyMuPDF as a referee: what MuPDF, an engine that shares nothing with ours nor with poppler, reads on each page.

Run inside the Python referee container (PythonRefereeContainer.cs); every answer is one JSON document on standard output.

    words PATH...      for each document, the words of each page, in MuPDF's order
    layout PATH...     for each document, each page as its reader sees it, in points from its upper-left corner: its size, its words
                       with their boxes, the boxes of its links, those of its fields, and those of the areas its highlights
                       and other markups of text cover
    phrase PATH TEXT   where the text is on the first page that has it, a line break where it has a space: the page, and the corners of
                       each piece, upper left, upper right, lower left and lower right, in points of the page's own space
    flatten IN OUT     has qpdf, through pikepdf, write IN to OUT with --flatten-rotation
    compare LIST       for each line of LIST - two documents, what the second is scaled by, and whether to draw their annotations, 0 or 1,
                       parted by tabs -, each page of the two drawn at the same size, the first at DPI scaled alike: the share of the pixels that differ, and how many the
                       largest region of touching ones holds. The cross-engine threshold of docs/milestones/M09.md: a pixel differs
                       when a channel does by more than FAR, and none within a pixel of it in the other drawing matches it
    marks PATH WORD... for each page, its size as it is shown, where each word is on it and whether it reads level from left to
                       right, and what is painted magenta: boxes in points, from the top left corner of the page as it is shown
    found LIST         for each line of LIST - a document and texts, parted by tabs -, the first page that has each text, and where it is, as
                       the corners of its quads in default user space: upper left, upper right, lower left, lower right
    alike LIST         for each line of LIST - a document, a page, and another engine's drawing of it at DPI, parted by tabs -, for each
                       markup of the page, what compare says of its rectangle, grown by two pixels
    covered LIST       for each line of LIST - a document, a page, and drawings of it at DPI without its highlights and with them, parted
                       by tabs -, the least share of a highlighted word that changed, of the pixels a highlight can change, and how many
                       pixels changed farther than one from every quad
    trace PATH...      for each document, the characters of each page but its spaces, in the order MuPDF draws them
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


def phrase_of(path, text):
    with pymupdf.open(path) as document:
        for page in document:
            quads = [quad * page.derotation_matrix * ~page.transformation_matrix for quad in page.search_for(text, quads=True)]
            if quads:
                return {"page": page.number, "quads": [[value for corner in quad for value in corner] for quad in quads]}
    return None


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


def found(line):
    path, *texts = line.split("\t")

    with pymupdf.open(path) as document:
        return [found_in(document, text) for text in texts]


def found_in(document, text):
    for page in document:
        quads = page.search_for(text, quads=True)

        if quads:
            back = ~page.transformation_matrix
            return {"page": page.number, "quads": [[list(pymupdf.Point(corner) * back) for corner in quad] for quad in quads]}

    return None


def image_of(path):
    pixels = pymupdf.Pixmap(path)
    pixels = pymupdf.Pixmap(pixels, 0) if pixels.alpha else pixels
    return numpy.frombuffer(pixels.samples, numpy.uint8).reshape(pixels.h, pixels.w, pixels.n).astype(numpy.int16)


def around_of(image):
    padded = numpy.pad(image, ((1, 1), (1, 1), (0, 0)), mode="edge")
    height, width = image.shape[:2]
    return numpy.stack([padded[y:y + height, x:x + width] for y in range(3) for x in range(3)])


def beyond(image, other):
    # Where the mean of the nine pixels around one is farther than FAR from every color between those of the nine there in the other drawing: an
    # edge or a thin line that falls between pixels is spread by each engine over them in its own measure, the same ink in all.
    image, around = around_of(image).mean(axis=0), around_of(around_of(other).mean(axis=0))
    return ((image < around.min(axis=0) - FAR) | (image > around.max(axis=0) + FAR)).any(axis=2)


def alike(line):
    path, number, other = line.split("\t")
    answer = []

    with pymupdf.open(path) as document:
        page = document[int(number)]
        drawn, redrawn = drawing(page, DPI / 72, True), image_of(other)

        if max(abs(drawn.shape[0] - redrawn.shape[0]), abs(drawn.shape[1] - redrawn.shape[1])) > 1:
            return None

        height, width = min(drawn.shape[0], redrawn.shape[0]), min(drawn.shape[1], redrawn.shape[1])
        drawn, redrawn = drawn[:height, :width], redrawn[:height, :width]
        differs = beyond(drawn, redrawn) | beyond(redrawn, drawn)
        blank = page.get_pixmap(matrix=pymupdf.Matrix(DPI / 72, DPI / 72), alpha=False, annots=False)
        blank = numpy.frombuffer(blank.samples, numpy.uint8).reshape(blank.h, blank.w, blank.n).astype(numpy.int16)[:height, :width]

        for annotation in page.annots():
            box = pymupdf.Rect(annotation.rect * page.rotation_matrix).normalize() * (DPI / 72)
            region = slice(max(0, int(box.y0) - 2), int(box.y1) + 3), slice(max(0, int(box.x0) - 2), int(box.x1) + 3)
            answer.append({
                "subtype": annotation.type[1], "share": float(differs[region].mean()), "region": largest_region(differs[region]),
                "drawn": int((numpy.abs(drawn[region] - blank[region]).max(axis=2) > FAR).sum()),
            })

    return answer


def covered(line):
    path, number, bare, marked = line.split("\t")
    before, after = image_of(bare), image_of(marked)
    changed = numpy.abs(before - after).max(axis=2) > 8

    # Yellow multiplied takes the blue out: what has none is left as it is, whatever covers it.
    changeable = before[:, :, 2] > 32
    near = numpy.zeros(changed.shape, bool)
    least = 1.0

    with pymupdf.open(path) as document:
        page = document[int(number)]
        areas = [pymupdf.Rect(area) for area in areas_of(page)]

        def pixels(box, grown):
            shown = pymupdf.Rect(box * page.rotation_matrix).normalize() * (DPI / 72)
            return slice(max(0, round(shown.y0) - grown), round(shown.y1) + grown), slice(max(0, round(shown.x0) - grown), round(shown.x1) + grown)

        for area in areas:
            near[pixels(area, 1)] = True

        words = [pymupdf.Rect(word[:4]) for word in page.get_text("words")]

        # A text found may end within a word, before its comma for one: what is asked is the part named.
        words = [word & area for word in words for area in areas if area.contains((word.tl + word.br) / 2)]

        for word in words:
            region = pixels(word, 0)
            asked = changeable[region]
            least = min(least, float((changed[region] & asked).sum() / max(1, asked.sum())))

    return {"words": len(words), "least": least, "outside": int((changed & ~near).sum())}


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
    elif command == "phrase":
        answer = phrase_of(*paths)
    elif command == "trace":
        answer = [trace_of(path) for path in paths]
    elif command == "flatten":
        answer = flatten(*paths)
    elif command in ("compare", "found", "alike", "covered"):
        with open(paths[0], encoding="utf-8") as lines:
            answer = [{"compare": compare, "found": found, "alike": alike, "covered": covered}[command](line) for line in lines.read().splitlines()]
    else:
        raise SystemExit(f"unknown command: {command}")

    print(json.dumps(answer))


if __name__ == "__main__":
    main(sys.argv[1:])
