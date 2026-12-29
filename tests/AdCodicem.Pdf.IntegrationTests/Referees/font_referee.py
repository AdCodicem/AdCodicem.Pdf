"""FreeType, fontTools and the OpenType Sanitizer as referees of font programs, for FontReferee.cs.

    font_referee.py read <list>
    font_referee.py subset <list>
    font_referee.py embedded <list>

Of "read", the list is a file of one font a line, a face's index after a tab. The answer is a JSON array, an object a font:

- "advances": every glyph's advance as FreeType reads it, unscaled; "refused": why it opens no face, null where it does.
- "boxes": the box of every glyph, four numbers, null for one without outline: as glyf states it, read by fontTools, or, of a CFF font, the
  box around the points FreeType draws, those that bend its curves among them, unscaled; null as well for a glyph FreeType refuses. Empty
  where fontTools reads no glyf, one glyph of which is misplaced, say.
- "drawn": the box of every glyph as FreeType measures it, null for one it draws nothing of: what "boxes" lacks of a damaged font.
- "components": the glyphs each glyph of glyf is made of, as fontTools reads them; empty for a font without glyf.
- "maps": the subtables of cmap in the order of its directory, as fontTools reads them: their platform, encoding, format and
  mapping, a flat list of codes and glyphs in the order of the codes; null, with "problem", where fontTools reads no cmap.
- "unicode": what FreeType's own Unicode charmap maps, a flat list as well; null for a face without one.
- "face": the numbers and the names of the face as fontTools reads them, null for a table the font lacks.

Of "subset", the list is a file of one subset a line, after a tab each: the source, its face's index, the subset, and the glyph of the source
each of its glyphs is, separated by commas. The answer is a JSON array of what is wrong with each, a list of sentences, empty where nothing is:
the sanitizer refuses it, a glyph is not drawn as the source's is, by fontTools without hints and by FreeType at 1,000 pixels an em, nor, where it has any, as its
instructions have it at 16, its em has not the units of the source's, or a glyph
of a CFF font has not its number as its CID. A bare CFF font is given to the sanitizer in an sfnt made around it here.

Of "embedded", the list is a file of one document a line. The answer is a JSON array, an object a document: its composite fonts by their
names, each with what is wrong with the program it embeds, a list of sentences: the sanitizer refuses it, a code the document draws is past its
last glyph, or it holds a glyph that is neither drawn, nor a part of one drawn, nor .notdef, nor blank in a font of ten glyphs at most.
pikepdf reads which codes the pages and the forms they show draw in each font.
"""

import io
import json
import re
import sys
import tempfile

import freetype
import ots
import pikepdf
from fontTools.cffLib import CFFFontSet, cffISOAdobeStrings
from fontTools.fontBuilder import FontBuilder
from fontTools.pens.basePen import NullPen
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.ttLib.tables.DefaultTable import DefaultTable
from fontTools.ttLib import TTFont


def bare_cff(path):
    """The font of a file that is a CFF font alone; None for an sfnt."""
    data = open(path, "rb").read()
    if data[:1] != b"\x01":
        return None
    fonts = CFFFontSet()
    fonts.decompile(io.BytesIO(data), None)
    return fonts[0]


def numbers_of(face, path):
    """What FreeType calls each glyph, in their order: its place, but its CID in a CFF font alone that is keyed by CIDs."""
    font = bare_cff(path)
    if font is None or not hasattr(font, "ROS"):
        return range(face.num_glyphs)
    return [0 if name == ".notdef" else int(name[3:]) for name in font.charset]


def freetype_answer(path, index):
    try:
        face = freetype.Face(path, index)
    except freetype.FT_Exception as error:
        return {"advances": [], "boxes": [], "components": [], "drawn": [], "refused": str(error), "unicode": None}

    numbers = numbers_of(face, path)
    advances = []
    for glyph in numbers:
        advance = freetype.FT_Fixed()
        error = freetype.FT_Get_Advance(face._FT_Face, glyph, freetype.FT_LOAD_NO_SCALE, freetype.byref(advance))
        advances.append(None if error else advance.value)

    boxes, drawn = [], []
    for glyph in numbers:
        error = freetype.FT_Load_Glyph(face._FT_Face, glyph, freetype.FT_LOAD_NO_SCALE)
        outline = None if error else face.glyph.outline
        boxes.append(box_of(outline.points) if outline and outline.n_points else None)
        drawn.append(measured(face._FT_Face.contents.glyph.contents.metrics) if boxes[-1] else None)

    unicode = None
    if face._FT_Face.contents.charmap and face.charmap.encoding == freetype.FT_ENCODING_UNICODE:
        unicode = [number for code, glyph in face.get_chars() if glyph for number in (code, glyph)]
    return {"advances": advances, "boxes": boxes, "components": [], "drawn": drawn, "refused": None, "unicode": unicode}


def box_of(points):
    across, up = [x for x, _ in points], [y for _, y in points]
    return min(across), min(up), max(across), max(up)


def measured(metrics):
    return metrics.horiBearingX, metrics.horiBearingY - metrics.height, metrics.horiBearingX + metrics.width, metrics.horiBearingY


def outlines_of(font):
    """The box and the components of every glyph of glyf."""
    boxes, components = [], []
    for name in font.getGlyphOrder():
        glyph = font["glyf"][name]
        boxes.append([glyph.xMin, glyph.yMin, glyph.xMax, glyph.yMax] if glyph.numberOfContours else None)
        components.append([font.getGlyphID(part) for part in glyph.getComponentNames(font["glyf"])])
    return {"boxes": boxes, "components": components}


def maps_of(font):
    # A code whose glyph is .notdef or past the font's last says nothing, and fontTools names it or leaves it out as it likes.
    glyphs = font["maxp"].numGlyphs
    maps = []
    for table in font["cmap"].tables:
        if table.format == 14:
            mapping = []
        else:
            pairs = sorted((code, font.getGlyphID(name)) for code, name in table.cmap.items())
            mapping = [number for code, glyph in pairs if 0 < glyph < glyphs for number in (code, glyph)]
        maps.append({"platform": table.platformID, "encoding": table.platEncID, "format": table.format, "mapping": mapping})
    return maps


def variations_of(font):
    """Every pair of a character and a selector of format 14, with its glyph; 0 for the one the character has alone."""
    return [
        number
        for table in font["cmap"].tables if table.format == 14
        for selector, pairs in sorted(table.uvsDict.items())
        for code, name in pairs
        for number in (code, selector, 0 if name is None else font.getGlyphID(name))
    ]


def face_of(font):
    head, hhea, maxp = font["head"], font["hhea"], font["maxp"]
    os2, post, name = font.get("OS/2"), font.get("post"), font.get("name")
    names = lambda number: sorted({str(record).strip() for record in name.names if record.nameID == number}) if name else []
    return {
        "unitsPerEm": head.unitsPerEm,
        "box": [head.xMin, head.yMin, head.xMax, head.yMax],
        "glyphCount": maxp.numGlyphs,
        "line": [os2.sTypoAscender, os2.sTypoDescender, os2.sTypoLineGap] if os2 and os2.fsSelection & 0x80
        else [hhea.ascent, hhea.descent, hhea.lineGap],
        "weight": os2.usWeightClass if os2 else None,
        "type": os2.fsType if os2 else None,
        "strikeout": [os2.yStrikeoutPosition, os2.yStrikeoutSize] if os2 else None,
        "heights": [os2.sxHeight, os2.sCapHeight] if os2 and os2.version >= 2 else None,
        "underline": [post.underlinePosition, post.underlineThickness] if post else None,
        "angle": post.italicAngle if post else None,
        "families": names(16) + names(1),
        "styles": names(17) + names(2),
        "postScript": names(6),
    }


def fonttools_answer(path, index):
    answer = {"maps": None, "problem": None, "variations": [], "face": None}
    try:
        if bare := bare_cff(path):
            for name in bare.charset:
                bare.CharStrings[name].draw(NullPen())
            return answer
        font = TTFont(path, fontNumber=index, lazy=True)
        answer["face"] = face_of(font)
        if "cmap" in font:
            answer["maps"] = maps_of(font)
            answer["variations"] = variations_of(font)
        else:
            answer["maps"] = []
    except Exception as error:  # What fontTools raises on a damaged font is of any type, an assertion's included.
        answer["problem"] = f"{type(error).__name__}: {error}"
    return answer


def outline_answer(path, index):
    """The boxes and the components of a font of glyf, whose own boxes FreeType moves by each glyph's bearing; none where they cannot be read."""
    if bare_cff(path):
        return {}
    try:
        font = TTFont(path, fontNumber=index, lazy=True)
        if "glyf" not in font:
            return {}
        # The glyphs are numbered here: their names are in post or cmap, whose damage is no matter of theirs.
        font.setGlyphOrder([f"glyph{number:05d}" for number in range(font["maxp"].numGlyphs)])
        return outlines_of(font)
    except Exception:
        return {"boxes": [], "components": []}


def drawings_of(path, index):
    """What gives the drawing of a glyph by its number, the glyphs it is made of drawn in their places."""
    font = bare_cff(path)
    if font is not None:
        if "charset" not in font.rawDict:
            # It means the predefined one, ISOAdobe, for which fontTools looks for the entry.
            font.charset = cffISOAdobeStrings
        charstrings = font.CharStrings
        names = list(font.charset)
    else:
        font = TTFont(path, fontNumber=index, lazy=True)
        names = [f"glyph{number:05d}" for number in range(font["maxp"].numGlyphs)]
        if "glyf" in font:
            font.setGlyphOrder(names)
        else:
            names = font.getGlyphOrder()
        charstrings = font.getGlyphSet() if "glyf" in font else font["CFF "].cff[0].CharStrings

    class Glyphs(dict):
        def __missing__(self, name):
            return charstrings[name]

    def draw(number):
        pen = DecomposingRecordingPen(Glyphs())
        charstrings[names[number]].draw(pen)
        # A charstring rounds off what it does not write as an integer.
        return [(name, tuple(tuple(round(value, 2) for value in point) for point in points)) for name, points in pen.value]

    return draw


def rendered(face, glyph, hinting=freetype.FT_LOAD_NO_HINTING):
    """The advance and the contours of a glyph at the size set, in 64ths, the contours in an order of their own."""
    if freetype.FT_Load_Glyph(face._FT_Face, glyph, hinting | freetype.FT_LOAD_NO_BITMAP):
        return None
    outline, contours, start = face.glyph.outline, [], 0
    for end in outline.contours:
        contours.append([(*point, tag & 3) for point, tag in zip(outline.points[start:end + 1], outline.tags[start:end + 1])])
        start = end + 1
    return face.glyph.metrics.horiAdvance, sorted(contours)


def alike(one, other, bare=False):
    """Whether two renderings are the same but for what a scale rounds off, two 64ths of a pixel in 1,000."""
    if one is None or other is None:
        return one is other
    if bare and one == (0, []) and not other[1]:
        # A glyph emptied in an OpenType font: hmtx gives it no width, and its charstring, all that the other, a CFF font alone, has, keeps one (#1293).
        return True
    points = [point for contour in one[1] for point in contour], [point for contour in other[1] for point in contour]
    return abs(one[0] - other[0]) <= 2 and len(points[0]) == len(points[1]) and all(
        abs(a[0] - b[0]) <= 2 and abs(a[1] - b[1]) <= 2 and a[2] == b[2] for a, b in zip(*points))


def sanitized(path, data):
    """What the sanitizer refuses in a font; None where it takes it."""
    with tempfile.NamedTemporaryFile(suffix=".otf") as file:
        if data[:1] == b"\x01":
            face = freetype.Face(path)
            names = [".notdef"] + [f"cid{number:05d}" for number in range(1, face.num_glyphs)]
            builder = FontBuilder(1000, isTTF=False)
            builder.setupGlyphOrder(names)
            builder.setupCharacterMap({})
            builder.font["CFF "] = DefaultTable("CFF ")
            builder.font["CFF "].data = data
            builder.setupHorizontalMetrics({name: (500, 0) for name in names})
            builder.setupHorizontalHeader()
            builder.setupNameTable({"familyName": "Test", "styleName": "Regular"})
            builder.setupOS2()
            builder.setupPost(keepGlyphNames=False)
            builder.font.recalcBBoxes = False
            builder.font.save(file.name)
        else:
            file.write(data)
            file.flush()
        result = ots.sanitize(file.name, capture_output=True)
        return result.stderr.decode() if result.returncode else None


def subset_answer(source, index, subset, glyphs):
    wrong = []
    data = open(subset, "rb").read()
    if refused := sanitized(subset, data):
        wrong.append(f"the sanitizer refuses it: {refused}")
    if bare := bare_cff(subset):
        numbers = [0 if name == ".notdef" else int(name[3:]) for name in bare.charset]
        if numbers != list(range(len(glyphs))):
            wrong.append("a glyph has not its number as its CID")
    try:
        before, after = drawings_of(source, index), drawings_of(subset, 0)
        wrong += [f"fontTools draws glyph {number} otherwise than glyph {glyph} of the source" for number, glyph in enumerate(glyphs) if before(glyph) != after(number)]
    except Exception as error:
        wrong.append(f"fontTools: {type(error).__name__}: {error}")
    before, after = freetype.Face(source, index), freetype.Face(subset)
    if before.units_per_EM != after.units_per_EM:
        wrong.append(f"its em has {after.units_per_EM} units, and the source's {before.units_per_EM}")
    before.set_char_size(1000 * 64)
    after.set_char_size(1000 * 64)
    numbers = numbers_of(before, source)
    wrong += [
        f"FreeType draws glyph {number} otherwise than glyph {glyph} of the source"
        for number, glyph in enumerate(glyphs) if not alike(rendered(before, numbers[glyph]), rendered(after, number), bare is not None)]
    if bare or not {"fpgm", "prep"} & set(TTFont(subset, lazy=True).keys()):
        # FreeType hints a font without instructions by what its glyphs have in common, which a subset changes.
        return wrong
    before.set_pixel_sizes(0, 16)
    after.set_pixel_sizes(0, 16)
    return wrong + [
        f"FreeType hints glyph {number} otherwise than glyph {glyph} of the source"
        for number, glyph in enumerate(glyphs)
        if not alike(rendered(before, numbers[glyph], freetype.FT_LOAD_TARGET_MONO), rendered(after, number, freetype.FT_LOAD_TARGET_MONO))]


def codes_of(holder, content, drawn, met):
    """
    Adds the codes of two bytes a content draws in each font it names, and those of the forms it shows, each form once: a form names
    its fonts itself, as the library's do, and fails here where it takes its caller's.
    """
    resources, font, saved = holder.get("/Resources", {}), None, []
    for operands, operator in pikepdf.parse_content_stream(content):
        operator = str(operator)
        if operator == "q":
            saved.append(font)
        elif operator == "Q":
            font = saved.pop()
        elif operator == "Tf":
            font = resources["/Font"][str(operands[0])]
        elif operator in ("Tj", "TJ", "'", '"'):
            strings = operands[0] if operator == "TJ" else operands[-1:]
            shown = b"".join(bytes(item) for item in strings if isinstance(item, pikepdf.String))
            if font["/Subtype"] == "/Type0":
                _, codes = drawn.setdefault(font.objgen, (font, set()))
                codes.update(int.from_bytes(shown[at:at + 2], "big") for at in range(0, len(shown), 2))
        elif operator == "Do":
            shown = resources["/XObject"][str(operands[0])]
            if shown["/Subtype"] == "/Form" and shown.objgen not in met:
                met.add(shown.objgen)
                codes_of(shown, shown, drawn, met)


def meanings_of(font):
    """The text of each code of two bytes a font's ToUnicode gives one, a code at a time."""
    text = lambda written: bytes.fromhex(written).decode("utf-16-be")
    cmap, meanings = bytes(font["/ToUnicode"].read_bytes()).decode("latin-1"), {}
    for kind, block in re.findall(r"beginbf(char|range)(.*?)endbf", cmap, re.DOTALL):
        if kind == "char":
            meanings.update((int(code, 16), text(written)) for code, written in re.findall(r"<(\w+)>\s*<(\w+)>", block))
            continue
        for first, last, written in re.findall(r"<(\w+)>\s*<(\w+)>\s*<(\w+)>", block):
            start = text(written)
            meanings.update((int(first, 16) + step, start[:-1] + chr(ord(start[-1]) + step)) for step in range(int(last, 16) - int(first, 16) + 1))
    return meanings


def program_answer(font, codes):
    """What is wrong with the program of a composite font, of which a document draws the codes."""
    descendant = font["/DescendantFonts"][0]
    if font["/Encoding"] != "/Identity-H" or descendant.get("/CIDToGIDMap", "/Identity") != "/Identity":
        return ["its codes are not the numbers of its glyphs"]
    descriptor = descendant["/FontDescriptor"]
    data = bytes((descriptor.get("/FontFile2") or descriptor["/FontFile3"]).read_bytes())
    wrong = []
    with tempfile.NamedTemporaryFile() as file:
        file.write(data)
        file.flush()
        if refused := sanitized(file.name, data):
            wrong.append(f"the sanitizer refuses it: {refused}")
        draw, count, parts = drawings_of(file.name, 0), freetype.Face(file.name).num_glyphs, {}
        bare, hinted = bare_cff(file.name), False
        if bare and [0 if name == ".notdef" else int(name[3:]) for name in bare.charset] != list(range(count)):
            wrong.append("a glyph has not its number as its CID")
        if bare is None and "glyf" in (sfnt := TTFont(file.name)):
            order, hinted = sfnt.getGlyphOrder(), bool({"fpgm", "prep"} & set(sfnt.keys()))
            parts = {number: [sfnt.getGlyphID(part) for part in sfnt["glyf"][name].getComponentNames(sfnt["glyf"])] for number, name in enumerate(order)}
        wrong += [f"the document draws glyph {code}, and it has {count}" for code in sorted(codes) if code >= count]
        held, waiting = set(), [0, *(code for code in codes if code < count)]
        while waiting:
            number = waiting.pop()
            if number not in held:
                held.add(number)
                waiting += parts.get(number, [])
        wrong += [f"nothing draws its glyph {number}" for number in range(count) if number not in held and (count > 10 or not hinted or draw(number))]
        meanings = meanings_of(font)
        wrong += [
            f"glyph {code}, drawn for {meanings[code]!r}, shows nothing"
            for code in sorted(codes) if code < count and meanings.get(code, "").strip() and not draw(code)]
    return wrong


def embedded_answer(path):
    drawn, met = {}, set()
    with pikepdf.open(path) as document:
        for page in document.pages:
            codes_of(page.obj, page, drawn, met)
        answers = {str(font["/BaseFont"])[1:]: program_answer(font, codes) for font, codes in drawn.values()}
        for font in document.objects:
            if isinstance(font, pikepdf.Dictionary) and font.get("/Subtype") == "/Type0" and font.objgen not in drawn:
                answers[str(font["/BaseFont"])[1:]] = ["nothing draws with it"]
        return answers


def main(command, listed):
    assert command in ("read", "subset", "embedded")
    answers = []
    for line in open(listed, encoding="utf-8").read().splitlines():
        if command == "subset":
            source, index, subset, glyphs = line.split("\t")
            answers.append(subset_answer(source, int(index), subset, [int(glyph) for glyph in glyphs.split(",")]))
            continue
        if command == "embedded":
            answers.append(embedded_answer(line))
            continue
        path, index = line.split("\t")
        answers.append(freetype_answer(path, int(index)) | fonttools_answer(path, int(index)) | outline_answer(path, int(index)))
    json.dump(answers, sys.stdout)


if __name__ == "__main__":
    main(*sys.argv[1:])
