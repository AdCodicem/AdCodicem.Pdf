"""FreeType and fontTools as referees of font programs, for FontReferee.cs.

    font_referee.py read <list>

The list is a file of one font a line, a face's index after a tab. The answer is a JSON array, an object a font:

- "advances": every glyph's advance as FreeType reads it, unscaled; "refused": why it opens no face, null where it does.
- "boxes": the box of every glyph, four numbers, null for one without outline: as glyf states it, read by fontTools, or, of a CFF font, the
  box around the points FreeType draws, those that bend its curves among them, unscaled; null as well for a glyph FreeType refuses.
- "components": the glyphs each glyph of glyf is made of, as fontTools reads them; empty for a font without glyf.
- "maps": the subtables of cmap in the order of its directory, as fontTools reads them: their platform, encoding, format and
  mapping, a flat list of codes and glyphs in the order of the codes; null, with "problem", where fontTools reads no cmap.
- "unicode": what FreeType's own Unicode charmap maps, a flat list as well; null for a face without one.
- "face": the numbers and the names of the face as fontTools reads them, null for a table the font lacks.
"""

import io
import json
import sys

import freetype
from fontTools.cffLib import CFFFontSet
from fontTools.pens.basePen import NullPen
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
        return {"advances": [], "boxes": [], "components": [], "refused": str(error), "unicode": None}

    numbers = numbers_of(face, path)
    advances = []
    for glyph in numbers:
        advance = freetype.FT_Fixed()
        error = freetype.FT_Get_Advance(face._FT_Face, glyph, freetype.FT_LOAD_NO_SCALE, freetype.byref(advance))
        advances.append(None if error else advance.value)

    boxes = []
    for glyph in numbers:
        error = freetype.FT_Load_Glyph(face._FT_Face, glyph, freetype.FT_LOAD_NO_SCALE)
        outline = None if error else face.glyph.outline
        boxes.append(box_of(outline.points) if outline and outline.n_points else None)

    unicode = None
    if face._FT_Face.contents.charmap and face.charmap.encoding == freetype.FT_ENCODING_UNICODE:
        unicode = [number for code, glyph in face.get_chars() if glyph for number in (code, glyph)]
    return {"advances": advances, "boxes": boxes, "components": [], "refused": None, "unicode": unicode}


def box_of(points):
    across, up = [x for x, _ in points], [y for _, y in points]
    return min(across), min(up), max(across), max(up)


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


def main(command, listed):
    assert command == "read"
    answers = []
    for line in open(listed, encoding="utf-8").read().splitlines():
        path, index = line.split("\t")
        answers.append(freetype_answer(path, int(index)) | fonttools_answer(path, int(index)) | outline_answer(path, int(index)))
    json.dump(answers, sys.stdout)


if __name__ == "__main__":
    main(*sys.argv[1:])
