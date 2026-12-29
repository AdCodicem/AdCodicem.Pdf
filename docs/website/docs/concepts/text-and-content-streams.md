---
title: Text and content streams
sidebar_position: 14
description: What a content stream is, why the writer of one holds a caller to PDF's order of operators, how it names resources, what it leaves the caller to know, what drawing costs, and what becomes of a text drawn on a page.
---

# Text and content streams

What a PDF page shows is written in a small language of its own: a sequence of operators, each after its operands, that a
viewer runs from the first to the last. `0.9 0.9 1 rg` picks a color, `0 0 200 40 re` outlines a rectangle, `f` fills it.
[`PdfContentWriter`](../reference/api/AdCodicem.Pdf.Content.PdfContentWriter.md) writes that language with a verb for each
operator, named for what it does rather than for its letters:

```csharp
content.Save()
    .Transform(1, 0, 0, 1, 72, 720)
    .SetFillColor(new PdfRgbColor(0.9, 0.9, 1))
    .Rectangle(0, 0, 200, 40)
    .Fill()
    .Restore();
```

It stays that close to the format on purpose. A layer that placed boxes and broke lines would decide for the caller what a
table or a letterhead is; this one is what such a layer is written with.

## Why the order is checked

PDF gives each operator a place. A path is begun, then painted, and nothing comes between; text is shown between the two
operators that open and close a text object, in a font chosen before; the coordinates are never transformed inside a text
object; every graphics state saved is restored. A viewer that meets an operator out of place may skip it, stop there, or
draw something else, and two viewers seldom do the same: the mistake shows on the reader's screen, not on the author's.

So the writer knows where it stands, and refuses a verb out of place with an `InvalidOperationException` that says what is
open, at the call that is wrong. Nothing of a refused call is written: a caller who catches the exception goes on from a
sound stream. `Finish` refuses likewise while a path, a text object, a saved state or a marked-content sequence is open.
What the writer lets through reads back as the same operations, in this library and in others, but for an inline image whose data
holds an `EI` between white space: some readers take it for the image's end, whatever length is written.

An `ET` closes what `BT` opened, and a `Q` what `q` did, but a font does not follow that rule as one might expect: it is part
of the graphics state, so one set after a `Save` is gone after its `Restore`. The writer keeps account of that too, and
refuses text no font is in force for, as it refuses the components of a color no color space is in force for.

## Names are the writer's business

An operator cannot hold a font or an image. It names one, and a dictionary beside the content, its *resources*, says which
object the name stands for. The writer takes the object's reference and makes the name: the first font is `F1`, the first
image or form `X1`, and the same object asked for twice keeps its name. `Finish` gives the resources, for whatever holds the
content — a page, a form, a pattern — to carry.

A [`PdfGraphicsState`](../reference/api/AdCodicem.Pdf.Content.PdfGraphicsState.md) — opacity, blend mode, line style set
together — is a value rather than an object: two that say the same are written once.

Content that several pages repeat, a letterhead or a watermark, is better written once, as a *form*:
[`PdfFormWriter`](../reference/api/AdCodicem.Pdf.Content.PdfFormWriter.md) holds its own content writer and resources, and
each page draws it with one operator. A form can also be a transparency group, painted as a whole and then blended, where
its parts would otherwise show through one another. A form starts from what is set where it is drawn, colors and text settings
included. The text a new document's form is given with `DrawText` sets its own colors and text settings; opacity and clipping stay those of
the place.

## What the writer does not know

The writer checks the order of what it is told, not its meaning. Three things remain the caller's:

- **What a reference leads to.** The writer sees a number. A font given where an image is expected is written, and draws
  nothing.
- **How a font encodes text.** `ShowText` takes the codes of the font in force, which are not characters: `ShowText` with one
  byte a code is right for a simple font, and with two for a composite one.
- **What is marked.** Marked content is what ties what is drawn to a document's structure, so that a screen reader follows
  it. The writer balances the marks; what they say is the caller's.

## What drawing costs

An operator allocates nothing, but the first time an object is named and where a buffer has to grow, and what it writes goes straight to the buffer the
writer was given. A page of ten thousand operators costs the garbage collector what a page of ten does.

Coordinates and lengths keep four decimals at most: at a point's scale, a ten-thousandth is some 35 nanometers, and more
digits only make a file larger. What multiplies them, the first four elements of a matrix, keeps ten below 100,000, since its error grows
with what it scales: with four, a drawing in hundredths of a millimeter would miss the corner of an A4 page by a point. PDF knows no exponent notation, so a number too large to be written without one is refused.

## From a text to a page

A page of a [document being generated](../guides/generating-a-document.md) draws a text by itself: `DrawText` finds the glyph of
each character and writes the operators. It is a simple path, made for the text a library writes on pages — a heading, a page
number, a letter — rather than for typography: one character is one glyph, in the order they are written, with neither kerning nor
ligatures. What it makes sure of is that a reader finds the text again:

- **Every space is drawn.** A gap would look the same, and an extractor would have to guess whether it is a space. The narrow
  no-break space French sets before a colon is drawn as a space of its own width and says which character it is: in the font
  embedded, or, with a standard font, in an `/ActualText`, which extractors read in place of what is shown.
- **A character no font has is a box**, never nothing and never another letter. One the font lacks is looked for in the
  [others registered](fonts.md#a-font-for-each-character) first. The box says which character it stands for in the
  same way, so that a search still finds it, and the report of the document lists what was missing.
- **What shows nothing is not drawn**: a soft hyphen, a joiner or a direction mark, for nothing here breaks a word or shapes a script. With
  a registered font, the text extracted still has it, after the character before it; at the start of a line, or with a standard font, it
  leaves no trace.

An accent written as a character of its own is drawn with its letter where the font has the two as one, as `é` is, and over it otherwise. Scripts whose
letters change with their neighbors, or that run from right to left, need a shaper, which this path is not.

A text drawn leaves the graphics state as it found it. It keeps the transformation, the clipping and the opacity the caller set
around it, since those place it, and sets everything else its style says.

## Glyphs a shaper placed

A shaper, as HarfBuzz is, takes a text and a font and gives glyphs: which ones, in what order, how far each moves the pen and how far
it is drawn from it. A [`PdfGlyphRun`](../reference/api/AdCodicem.Pdf.Content.PdfGlyphRun.md) holds that answer with the text it was made from, and
`DrawGlyphs` draws it as it is. The library changes nothing of it, and shapes nothing itself.

The text stays with the glyphs because a PDF needs both. A ligature is one glyph for several characters, and an accent placed by the
shaper is two glyphs for one: each glyph says which characters it comes from, its *cluster*. Where one glyph stands for the cluster, the
font says what it means; where several do, the page says it, in an `/ActualText`. Either way a reader who searches or copies finds
the text that was given, but where a cluster of several characters is written from right to left, whose characters
[many readers turn round](../guides/generating-a-document.md#draw-a-text-your-shaper-shaped).

The library declares the widths of a font in whole thousandths of its size, which not every font's are. What the rounding leaves is carried from a glyph
to the next, so that a line ends where the shaper put its end.
