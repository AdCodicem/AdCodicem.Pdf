"""FreeType and fontTools as referees of font programs, for FontReferee.cs.

    font_referee.py read <list>

The list is a file of one font a line, a face's index after a tab. The answer is a JSON array, an object a font:

- "advances": every glyph's advance as FreeType reads it, unscaled; "refused": why it opens no face, null where it does.
- "maps": the subtables of cmap in the order of its directory, as fontTools reads them: their platform, encoding, format and
  mapping, a flat list of codes and glyphs in the order of the codes; null, with "problem", where fontTools reads no cmap.
- "unicode": what FreeType's own Unicode charmap maps, a flat list as well; null for a face without one.
- "face": the numbers and the names of the face as fontTools reads them, null for a table the font lacks.
"""

import json
import sys

import freetype
from fontTools.ttLib import TTFont


def freetype_answer(path, index):
    try:
        face = freetype.Face(path, index)
    except freetype.FT_Exception as error:
        return {"advances": [], "refused": str(error), "unicode": None}

    advances = []
    for glyph in range(face.num_glyphs):
        advance = freetype.FT_Fixed()
        error = freetype.FT_Get_Advance(face._FT_Face, glyph, freetype.FT_LOAD_NO_SCALE, freetype.byref(advance))
        advances.append(None if error else advance.value)

    unicode = None
    if face._FT_Face.contents.charmap and face.charmap.encoding == freetype.FT_ENCODING_UNICODE:
        unicode = [number for code, glyph in face.get_chars() if glyph for number in (code, glyph)]
    return {"advances": advances, "refused": None, "unicode": unicode}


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


def main(command, listed):
    assert command == "read"
    answers = []
    for line in open(listed, encoding="utf-8").read().splitlines():
        path, index = line.split("\t")
        answers.append(freetype_answer(path, int(index)) | fonttools_answer(path, int(index)))
    json.dump(answers, sys.stdout)


if __name__ == "__main__":
    main(*sys.argv[1:])
