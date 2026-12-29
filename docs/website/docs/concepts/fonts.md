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
  out of their reach. The library draws those
  characters with a font registered that has them, its own where you gave none, and embeds it.
- **Archiving and accessibility forbid them.** PDF/A and PDF/UA ask that every font be embedded, and PDF 2.0 deprecates those that are
  not, which the library reports as
  [`text.standard-font-not-embedded`](../reference/diagnostics.md#codes-a-generated-document-reports).

That is why no text is drawn with one unless its style asks for it, with `UseStandardFont`. They suit a stamp, a cover sheet, a
document read once and thrown away.

A standard font has its weight and its slope in its name. `UseStandardFont` therefore names the whole font, whatever was said before it,
and `Bold()`, `Italic()` and their like, said after it, take the font of its family that is so: Helvetica, then bold, is
Helvetica-Bold. What none of the 14 is, a semi-bold, a condensed face or a bold Symbol, is refused.

## Fonts chosen by family

A style that asks for no standard font names families, the preferred one first, with a weight, a width and a slope, as a style sheet
does. The fonts are those the application gives an [`IPdfFontRegistry`](../reference/api/AdCodicem.Pdf.Fonts.IPdfFontRegistry.md), and
no other: a registry that read the machine's would draw one document on a desktop and another in a container.
[Register fonts](../guides/registering-fonts.md) builds one.

The registry says which font draws what, and how wide a text is. A generator given one embeds the fonts it draws with, each [cut down to the
glyphs shown](#what-a-document-embeds-of-a-font) where its license allows it.

### The nearest face

A family is a set of faces, and a style asks for one that may not be there. The nearest is taken by the rules of CSS: the width first, then
the slope, then the weight. A text asked in 600 where the family has 400 and 700 is drawn in 700.

Where only an upright regular face is left for a bold or an italic, the style says whether its letters may be thickened or slanted, with
`SynthesizeStyles`. A face so made is a poor one, and is no substitute for the real: the document reports each
([`text.style-synthesized`](../reference/diagnostics.md#codes-a-generated-document-reports)).

### The fonts the library carries

A container has no fonts, so the library carries some, the Liberation fonts: one in the core, for a registry given none, and twelve in
the `AdCodicem.Pdf.Fonts` package. They were drawn to the widths of Arial, Times New Roman and Courier New, so that a line ends at the
same word in either. That is why a style that asks for one of the three, or for Helvetica, Times or Courier, gets the Liberation font where
the application registered none of that name. Adobe's own Helvetica and Times are not quite Arial and Times New Roman: `¯`, `±`,
`µ`, `·` and `÷` have another width in them.

Unlike the standard fonts of the same names, these are embedded: the page looks the same everywhere.

### A font for each character

Few fonts have every character, so the choice is made for each one, as a reader sees it: a letter with its accents, or an emoji with its
modifiers, comes from one font whole. A letter and its accents written apart, as macOS writes the names of files, are the one character
they make where the font has it. The style's families are asked first, then those the options name for the character's script,
then every font registered, in order: of each family, the face nearest to the style first, so that a bold text falls back on a bold
face. Where none has a letter with its accents whole, the first that has them apart draws them so, each
accent where the font puts it, or over the middle of the letter where that would be beside it. An accent on a letter takes no room of its own, even
in a font of fixed width that gives each a cell: `x̂` is as wide as `x`. The signs that the scripts of India and its neighbors write after a letter
keep the place and the width the font gives them.

A space, a digit or a comma belongs to every script. It stays in the font of the last letter before it where that has it, so that a
sentence in Greek does not change font at each word. A check mark taken from a font of signs takes nothing after it along.

A character no font has is drawn as the box that the first of the style's fonts has for that, or as one the library draws where that
font has none, or where the document is meant for a standard that forbids its use. A font of symbols, whose letters are signs, is never fallen back
on for a letter: only a style that names it gets them.

### What a font allows

A font states whether it may be embedded. That is a license, not a lock: the file can be read either way. The registry leaves out one that
says it may not, unless the application says it has the right.
One that forbids a subset is embedded whole, under its own name.

## What a document embeds of a font

A font holds thousands of glyphs, and a letter uses sixty. The library embeds a *subset*: the glyphs the document draws, those they are
made of, and the box a font has for a missing character. Its name starts with six letters that differ from one subset to another, as in
`KQZTFB+NotoSans`, so that no reader takes one for the other. A TrueType subset of few glyphs has blank ones up to ten, without which some
readers execute the font's instructions badly.

A glyph has a number in the subset for each text it stands for. Fonts draw a Latin `A` and a Greek `Α` with the same glyph: numbered twice,
each is copied and searched as the letter it was.

## From a character to a glyph

A code is not a character. In a standard font it is a byte, whose meaning an encoding fixes: `é` is 233 in the Latin fonts, and a check
mark is 51 in ZapfDingbats. The library takes characters and finds the codes, so that a caller never handles one, but through
[`PdfContentWriter`](text-and-content-streams.md), which writes what it is told.

Extracting a text goes the other way, from codes to characters, and fails where nothing says what a code meant. The library draws so
that it can be done: a character that has no code of its own in the font is written beside what is drawn for it.
