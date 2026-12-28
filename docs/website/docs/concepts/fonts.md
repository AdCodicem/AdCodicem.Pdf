---
title: Fonts
sidebar_position: 15
description: What a PDF font is, why the 14 standard ones are not embedded and what that costs, and how a character is matched to a glyph.
---

# Fonts

A PDF page does not hold letters. It holds codes, and names a font that says which glyph each code draws and how wide it is. Where
the glyphs come from is the choice behind every font of a document: the file carries them, or it counts on its reader to have them.

## The fonts every reader has

PDF was born with fourteen fonts that a reader must have: Helvetica, Times and Courier, each regular, bold, slanted and both, and
two of symbols. A document that uses one names it and nothing more.
[`PdfStandardFont`](../reference/api/AdCodicem.Pdf.Fonts.PdfStandardFont.md) lists them.

They make small files, and cost three things:

- **The page is not the same everywhere.** Few readers have Adobe's Helvetica: they draw a font of the same widths in its place. Lines
  break and align as they were laid, since the library writes the widths Adobe published for these fonts, but the letters are the
  reader's.
- **They have few characters**, those of Western European languages, in the encoding Windows gave them. A Polish or a Greek name is
  out of their reach.
- **Archiving and accessibility forbid them.** PDF/A and PDF/UA ask that every font be embedded, and PDF 2.0 deprecates those that are
  not, which the library reports as
  [`text.standard-font-not-embedded`](../reference/diagnostics.md#codes-a-generated-document-reports).

That is why no text is drawn with one unless its style asks for it, with `UseStandardFont`. They suit a stamp, a cover sheet, a
document read once and thrown away.

## Fonts chosen by family

A style that asks for no standard font names families, the preferred one first, with a weight, a width and a slope, as a style sheet
does. Such a font is one the application registers, and the document embeds it. That is not built yet: a text whose style names a
family is refused, rather than drawn in a font nobody chose.

## From a character to a glyph

A code is not a character. In a standard font it is a byte, whose meaning an encoding fixes: `é` is 233 in the Latin fonts, and a check
mark is 51 in ZapfDingbats. The library takes characters and finds the codes, so that a caller never handles one, but through
[`PdfContentWriter`](text-and-content-streams.md), which writes what it is told.

Extracting a text goes the other way, from codes to characters, and fails where nothing says what a code meant. The library draws so
that it can be done: a character that has no code of its own in the font is written beside what is drawn for it.
