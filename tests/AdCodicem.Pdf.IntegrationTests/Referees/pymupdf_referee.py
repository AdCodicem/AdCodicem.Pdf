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
    images LIST        for each line of LIST - two images of one page, parted by a tab -, how they differ, as compare says it
    uncut PATH...      for each document, how many pixels of its first page change where each annotation's rectangle and its appearance's box
                       are grown alike by 40 points, which draws what they cut, and how many of each annotation's do where they are two points smaller,
                       which cuts it; and the text each draws
    flattened LIST     for each line of LIST - a document, what its annotations were flattened to, and one of qpdf's modes, all, print or
                       screen, parted by tabs -, how each page differs, as compare says it, from the document's own and from the
                       page qpdf flattens in that mode, its annotations left out of both; and the subtypes of the annotations left
    marks PATH WORD... for each page, its size as it is shown, where each word is on it and whether it reads level from left to
                       right, and what is painted magenta: boxes in points, from the top left corner of the page as it is shown
    found LIST         for each line of LIST - a document and texts, parted by tabs -, the first page that has each text, and where it is, as
                       the corners of its quads in default user space: upper left, upper right, lower left, lower right
    covered LIST       for each line of LIST - a document, a page, and drawings of it at DPI without its highlights and with them, parted
                       by tabs -, the least share of a highlighted word that changed, of the pixels a highlight can change, and how many
                       pixels changed farther than one from every quad
    trace PATH...      for each document, the characters of each page but its spaces, in the order MuPDF draws them
    replies PATH...    for each document, every note of every page as pdfjs_referee.mjs gives them
    picture IN OUT...  draws the first page of each IN into the OUT after it, a pixel a point
    painted PATH PAGE...  for each of the pages, counted from 0, the share of the square of 40 points in the lower left corner of the
                       page as it is shown that is painted magenta
    visual LIST        for each document of LIST, a JSON array, its pages drawn at DPI and held to the references approved for them, under the
                       regression threshold (SHARE, REGION): what is wrong, a sentence a page, none where all match. An entry gives the
                       "document", the "approved" images in the order of the pages, the "other" documents to show beside it, as a label and
                       a path each, or null for none, and where to write, as what the names begin with: "pages", the pages as references,
                       and "report", the pages side by side; null writes the first nowhere, and "always" asks for the second where
                       nothing is wrong too
"""

import collections
import contextlib
import itertools
import json
import re
import sys

import numpy
import pymupdf
from PIL import Image, ImageDraw

DPI, FAR = 150, 24

# The regression threshold: a page matches its reference when no more than SHARE of its pixels differ, a channel by more than SHADE, and no
# region of touching ones holds more than REGION. The reference is our own page drawn by this same MuPDF, so an unchanged page differs by
# none. A period of 6 points that went leaves a region of 4, and the palest shade a table's rows are told apart by is 5 from white.
SHADE, SHARE, REGION = 2, 0.0001, 3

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

            pages.append(apart(drawn, redrawn))

    return pages


def apart(drawn, redrawn):
    height, width = min(drawn.shape[0], redrawn.shape[0]), min(drawn.shape[1], redrawn.shape[1])
    drawn, redrawn = drawn[:height, :width], redrawn[:height, :width]
    differs = unmatched(drawn, redrawn) | unmatched(redrawn, drawn)
    return {"share": float(differs.mean()), "region": largest_region(differs), "blank": bool((drawn == 255).all())}


def images(line):
    first, second = (image_of(path) for path in line.split("\t"))
    return apart(first, second) if first.shape == second.shape else None


def corners_of(document, number, key):
    return [float(corner) for corner in document.xref_get_key(number, key)[1].strip("[]").split()]


def boxes_of(document, form):
    """Gives a form and those its resources name, whose boxes cut what it draws."""
    named = re.findall(r"(\d+) 0 R", document.xref_get_key(form, "Resources/XObject")[1])
    return [form] + [box for inner in named for box in boxes_of(document, int(inner))]


def resized(path, by):
    """Draws a page with each annotation's rectangle, and its appearance's boxes, larger by so many points on each side."""
    with pymupdf.open(path) as document:
        for annotation in list(document[0].annots()):
            form = int(document.xref_get_key(annotation.xref, "AP/N")[1].split()[0])

            for number, key in [(annotation.xref, "Rect")] + [(box, "BBox") for box in boxes_of(document, form)]:
                left, bottom, right, top = corners_of(document, number, key)
                document.xref_set_key(number, key, f"[{left - by} {bottom - by} {right + by} {top + by}]")

        return drawing(document.reload_page(document[0]), DPI / 72, True)


def uncut(path):
    before = resized(path, 0)
    grown_by, cut = (numpy.abs(before - resized(path, by)).max(axis=2) > FAR for by in (40, -2))

    with pymupdf.open(path) as document:
        page = document[0]
        texts = [" ".join(annotation.get_text().split()) for annotation in page.annots()]
        areas = [(annotation.rect * page.rotation_matrix).normalize() * (DPI / 72) for annotation in page.annots()]

    return {"grown": int(grown_by.sum()), "cut": [int(cut[int(area.y0) : int(area.y1) + 1, int(area.x0) : int(area.x1) + 1].sum()) for area in areas], "texts": texts}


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


def flattened(line):
    import pikepdf

    source, target, mode = line.split("\t")
    theirs = f"{target}.qpdf"
    job = pikepdf.Job(["pikepdf", f"--flatten-annotations={mode}", "--deterministic-id", source, theirs])
    job.run()

    with pikepdf.open(target) as document:
        left = [str(annotation.get("/Subtype")) for page in document.pages for annotation in page.get("/Annots", [])]

    return {
        "shown": compare(f"{source}\t{target}\t1\t1"),
        "qpdf": compare(f"{theirs}\t{target}\t1\t0"),
        "left": left,
    }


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
    # The square the test paints in the middle of the page, two pixels a point. It is the page's content, which annotations are drawn over.
    middle = pymupdf.Point(page.rect.width / 2, page.rect.height / 2)
    pixels = page.get_pixmap(matrix=pymupdf.Matrix(2, 2), clip=pymupdf.Rect(middle, middle) + (-20, -20, 20, 20), alpha=False, annots=False)
    rows, columns = collections.Counter(), collections.Counter()

    for y in range(pixels.height):
        for x in range(pixels.width):
            red, green, blue = pixels.pixel(x, y)

            # By its hue: a page whose transparency group is in CMYK shows every color as its inks do.
            if min(red, blue) - green >= 64:
                rows[y + pixels.y] += 1
                columns[x + pixels.x] += 1

    # A blue line that crosses a red one blends into a pixel of that hue: a row or a column of the square holds more.
    rows, columns = [[at for at, held in line.items() if held > 2] for line in (rows, columns)]
    return [min(columns) / 2, min(rows) / 2, (max(columns) + 1) / 2, (max(rows) + 1) / 2] if rows and columns else None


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


def visual(entry):
    """Holds the pages of a document to the images approved for them."""
    faults = []

    with pymupdf.open(entry["document"]) as document, contextlib.ExitStack() as opened:
        others = [(label, opened.enter_context(pymupdf.open(path)) if path else None) for label, path in entry["other"]]

        for number, (page, approved) in enumerate(itertools.zip_longest(document, entry["approved"]), start=1):
            drawn = drawing(page, DPI / 72, True) if page else None
            reference = reference_of(approved) if approved else None
            fault, differs = against(drawn, reference)

            if fault:
                faults.append(f"page {number}: {fault}")

            if drawn is not None and entry["pages"]:
                save_reference(drawn, f"{entry['pages']}{number:03}.png")

            if fault or entry["always"]:
                beside = [(label, drawing(other[number - 1], DPI / 72, True) if other and number <= len(other) else None) for label, other in others]
                side_by_side([("ours", drawn), ("approved", reference), ("difference", differs), *beside]).save(f"{entry['report']}{number:03}.png")

    return faults


def against(drawn, reference):
    """Gives what is wrong between a page and its reference, and a picture of where they differ: what both show in light gray, the rest in red."""
    if drawn is None:
        return "approved, and the document has no such page", None

    if reference is None:
        return "no reference is approved for it", None

    if drawn.shape != reference.shape:
        return "{} by {} pixels, where the reference is {} by {}".format(*drawn.shape[1::-1], *reference.shape[1::-1]), None

    differs = numpy.abs(drawn - reference).max(axis=2) > SHADE
    share = float(differs.mean())
    picture = numpy.repeat(192 + drawn.min(axis=2, keepdims=True) // 4, 3, axis=2)
    picture[differs] = (255, 0, 0)

    # Counted only among the few pixels left by the share: a page drawn anew has a million of them.
    if share > SHARE:
        return f"{share:.4%} of its pixels differ", picture

    region = largest_region(differs)
    return f"{region} pixels that touch one another differ" if region > REGION else None, picture


def reference_of(path):
    with Image.open(path) as image:
        return numpy.asarray(image.convert("RGB")).astype(numpy.int16)


def save_reference(drawn, path):
    """Writes a page as the smallest PNG that loses none of its colors: in gray, in a palette of the 256 it has at most, or as it is."""
    pixels = drawn.astype(numpy.uint8)

    if (pixels == pixels[:, :, :1]).all():
        image = Image.fromarray(pixels[:, :, 0])
    else:
        packed = pixels.astype(numpy.uint32) @ numpy.array([1 << 16, 1 << 8, 1], numpy.uint32)
        colors, places = numpy.unique(packed, return_inverse=True)

        if len(colors) <= 256:
            image = Image.fromarray(places.reshape(packed.shape).astype(numpy.uint8), "P")
            image.putpalette([int(color) >> shift & 255 for color in colors for shift in (16, 8, 0)])
        else:
            image = Image.fromarray(pixels)

    image.save(path, optimize=True)


def side_by_side(columns, above=24, between=8):
    """Draws the pages from left to right, each under its name; one there is none of leaves its place, and says so."""
    sizes = [pixels.shape[1::-1] for _, pixels in columns if pixels is not None]
    width, height = (max(axis) for axis in zip(*sizes))
    sheet = Image.new("RGB", ((width + between) * len(columns) - between, height + above), (96, 96, 96))
    pen = ImageDraw.Draw(sheet)

    for place, (label, pixels) in enumerate(columns):
        left = place * (width + between)
        pen.text((left + 4, 6), label if pixels is not None else f"{label}: none", fill=(255, 255, 255))

        if pixels is not None:
            sheet.paste(Image.fromarray(pixels.astype(numpy.uint8)), (left, above))

    return sheet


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
    elif command == "uncut":
        answer = [uncut(path) for path in paths]
    elif command == "replies":
        answer = [replies_of(path) for path in paths]
    elif command == "picture":
        answer = picture(paths)
    elif command == "flatten":
        answer = flatten(*paths)
    elif command in ("compare", "images", "found", "covered"):
        with open(paths[0], encoding="utf-8") as lines:
            answer = [{"compare": compare, "images": images, "found": found, "covered": covered}[command](line) for line in lines.read().splitlines()]
    elif command == "flattened":
        with open(paths[0], encoding="utf-8") as lines:
            answer = [flattened(line) for line in lines.read().splitlines()]
    elif command == "visual":
        with open(paths[0], encoding="utf-8") as entries:
            answer = [visual(entry) for entry in json.load(entries)]
    else:
        raise SystemExit(f"unknown command: {command}")

    print(json.dumps(answer))


if __name__ == "__main__":
    main(sys.argv[1:])
