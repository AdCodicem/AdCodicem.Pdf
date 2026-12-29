---
title: Generate a document
description: Make a PDF page by page, draw lines, blocks of text and shapes on it, repeat a letterhead, send it as it is written, and read what was drawn otherwise than asked.
---

# Generate a document

`PdfGenerator` writes a new document to a stream, a page after another:

```csharp
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

var generator = new PdfGenerator(options => options.DescribedBy(information => information.Titled("Statement")));
var heading = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.HelveticaBold).OfSize(18).Build();
var body = PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.Helvetica).OfSize(11).Build();

using var output = File.Create("statement.pdf");
var document = generator.Begin(output);

var page = document.AddPage(PdfPageSize.A4);
page.DrawText("Statement", 72, 760, heading);
page.DrawText("Nothing is owed.", 72, 730, body);

var report = document.Finish();
```

Coordinates are in points, seventy-two to an inch, from the page's bottom left corner, upward. A document that is not finished is
none: discard what the stream was given if an exception comes before `Finish` returns.

This text is drawn with two of the 14 fonts every PDF reader has, which the document names and does not embed.
[Fonts](../concepts/fonts.md) says what that costs.

## Draw with your own fonts

[Register the fonts](registering-fonts.md), give the registry to the generator, and name a family in the style:

```csharp
var fonts = new PdfFontRegistry(options => options.AddFolder("fonts").UseForSansSerif((PdfFontFamily)"Inter"));
var generator = new PdfGenerator(options => options.InLanguage("en"), fonts);
var body = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Inter", PdfFontFamily.SansSerif).OfSize(11).Build();
```

Each font drawn with is embedded, with the glyphs the document shows and no more. A character the style's families lack is drawn in another
font registered, and so is one a standard font lacks; `Finish` reports it under `text.fallback-used`. A generator given no registry has
Liberation Sans alone, which the library carries.

A text is drawn a glyph a character, in the order it is written. That suits Latin, Greek, Cyrillic, Chinese, Japanese and Korean, though lines
break at spaces alone: a block of Chinese or Japanese, which has none, breaks wherever its width ends, before a full stop too. Arabic,
Hebrew, the scripts of India and Thai need a shaper: `Finish` reports `text.shaping-required` for them. Shape them yourself, and give
`DrawGlyphs` the glyphs:

```csharp
var run = new PdfGlyphRun(face, "ﬁn", new PdfGlyph(Id: 1284, Cluster: 0, Advance: 602), new PdfGlyph(Id: 81, Cluster: 1, Advance: 618));
page.DrawGlyphs(run, 72, 700, body);
```

The face is one of the registry's, and `Cluster` is where in the text the glyph's characters start.

## Lay a text over several pages

`DrawText` with a rectangle breaks the text into lines, and gives back what did not fit. Draw that on the next page:

```csharp
var area = new PdfRectangle(72, 72, 523, 720);

for (var left = text.AsMemory(); !left.IsEmpty;)
{
    left = document.AddPage(PdfPageSize.A4).DrawText(left, area, body, block => block.SpaceLinesBy(1.4)).Remaining;
}
```

Give a rectangle at least a line high, or no line is ever drawn. To place something under the text, take the `Height` of what it
returns off the rectangle's top.

## Draw lines and areas

`Content` writes the page's own operators ([Text and content streams](../concepts/text-and-content-streams.md)):

```csharp
page.Content.SetStrokeColor(new PdfGrayColor(0.6)).SetLineWidth(0.5).MoveTo(72, 750).LineTo(523, 750).Stroke();
```

## Repeat a letterhead

What several pages repeat is written once, as a form, and drawn by each. A form is drawn as a page is, text included:

```csharp
var letterhead = document.AddForm(new PdfRectangle(0, 0, 595, 60), form =>
{
    form.Content.SetFillColor(new PdfRgbColor(0.1, 0.2, 0.5)).Rectangle(0, 0, 595, 2).Fill();
    form.DrawText("ACME", 40, 24, heading);
});

page.Content.Save().Transform(1, 0, 0, 1, 0, 782).DrawForm(letterhead).Restore();
```

The rectangle is what the form shows, in its own coordinates, which `Transform` places on the page. The form is finished when the
lambda returns, so an `async` lambda does not compile: await the data before the call. The form belongs to the document it was
added to: another document refuses it.

For a form with a matrix or a transparency group, a translucent watermark for instance, give `AddForm` a
[`PdfFormWriter`](../reference/api/AdCodicem.Pdf.Content.PdfFormWriter.md) whose `Content` draws the form that holds the text.

## Say the language of the document

A screen reader reads a text aloud in the language it is told. Give the document's to the generator, as a BCP 47 tag, and a
text's own to its style where it differs:

```csharp
var generator = new PdfGenerator(options => options.InLanguage("fr-FR"));
var english = body.ToBuilder().InLanguage("en").Build();
```

## Send the document as it is written

A page is given to the stream when the next one is added, so memory follows the heaviest page, not their number. Where the stream
takes asynchronous writes only, as an ASP.NET Core response does, add the pages and finish the document with the asynchronous
methods, which write the same bytes:

```csharp
var document = generator.Begin(response.Body);

foreach (var line in lines)
{
    var page = await document.AddPageAsync(PdfPageSize.A4, cancellationToken);
    page.DrawText(line, 72, 760, body);
}

await document.FinishAsync(cancellationToken: cancellationToken);
```

## Decide what becomes of a missing character

A character neither the font nor one registered has is drawn as a box, and `Finish` reports it under
[`text.code-point-not-covered`](../reference/diagnostics.md#codes-a-generated-document-reports), with the code points and how many
times each was drawn:

```csharp
foreach (var diagnostic in report.Diagnostics)
{
    logger.LogWarning("{Code}: {Message}", diagnostic.Diagnostic.Code, diagnostic.Diagnostic.Message);
}
```

To refuse such a text instead, build the generator with `RefuseMissingCharacters`: `DrawText` throws, names the characters, and
leaves the page as it was.

## Get the same file twice

Two documents drawn by the same calls under the same options have the same bytes. No date is the clock's: give one with
`DescribedBy(information => information.CreatedOn(…))` if you want one. `SetDocumentId` gives the file's identifier where it must not
follow from its content.
