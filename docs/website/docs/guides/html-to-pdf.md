---
title: Render HTML as PDF
description: Turn an HTML text, file or stream into a PDF, render a long document section by section, choose its pages and its fonts, and read what was drawn otherwise than written.
---

# Render HTML as PDF

:::warning In progress

The engine is being built, and its previews follow it. Today it lays out the **text** of a document, in lines that fill its pages, with the fonts and the sizes its
stylesheets say, and without what they do not display. A word wider than the page, such as a long address, runs out of it. Margins, borders, backgrounds,
images, tables, lists and links are **not drawn yet**, and the text is black until backgrounds are: white text on a dark one would not be seen. The [roadmap](/project/roadmap) says what comes when, and
[CSS support](../reference/css-support.md) what of CSS is read and what is applied.

:::

Install `AdCodicem.Pdf.Html`, then give `PdfRenderer` the HTML and a stream:

```csharp
using AdCodicem.Pdf.Html;

var renderer = new PdfRenderer();

await using var output = File.Create("invoice.pdf");
var result = await renderer.RenderAsync(HtmlSource.FromText("<h1>Invoice 42</h1><p>Total: €1,200.00</p>"), output);
```

There is no browser behind it and no other process. One renderer serves every thread: keep it, or [register it](register-the-services.md#register-one-service).

The stream is written as the pages are made, with asynchronous writes alone, so an HTTP response can be given; it is left open. A render that fails or is canceled leaves in it
what was written so far, which is no PDF: discard it.

## Give the document another way

```csharp
HtmlSource.FromFile("invoice.html");
HtmlSource.FromStream(() => blob.OpenRead());
HtmlSource.FromStream(() => blob.OpenRead(), Encoding.Latin1);
```

A file or a stream is read in the encoding it says, in a byte order mark or a `<meta charset>`; name one where you know better, which a byte order mark alone wins over.

A document too long to hold in memory is given in sections, each made, laid out and let go before the next:

```csharp
var source = HtmlSource.FromSections("<html lang=\"en\"><title>Ledger</title>", entries.Select(entry => $"<p>{WebUtility.HtmlEncode(entry.Label)}</p>"));
```

The stylesheets of the head hold for every section, and are loaded once: put there what the sections share. Those a
section has hold for it alone, and cost more than their own length, since the rules of the head are read again with them: give a section a
stylesheet only where its elements cannot do with classes of the head's.

Encode what you put in a template, as here: it is HTML like any other, and what a person typed can hold markup.

## Let it load what the document names

```csharp
var renderer = new PdfRenderer(options => options.LoadResources(resources => resources.AllowFolder("templates")));
```

Without that line nothing is loaded, not even what is beside the document: see [Allow the resources of a template](allowing-resources.md).

## Choose the pages

```csharp
var renderer = new PdfRenderer(options => options
    .OnPagesOf(PdfPageSize.Letter)
    .KeepMargins(72));
```

Pages are A4 with margins of 2 cm unless you say otherwise.

## Choose the fonts

[Register fonts](registering-fonts.md) and give the registry to the renderer. Say which of them stand for the families HTML falls back to, `serif` above all, which a document that names
none is drawn with:

```csharp
var fonts = new PdfFontRegistry(fonts => fonts.AddFolder("fonts").UseForSerif((PdfFontFamily)"Source Serif 4"));
var renderer = new PdfRenderer(fonts);
```

Given none, it draws with the Liberation fonts.

## Read what was found

```csharp
foreach (var finding in result.Report.Findings)
{
    Console.WriteLine(finding);
}
```

The report says what of the document was left out, and where: today the scripts, the resources that do not come, the CSS that does not read or [is not supported](../reference/css-support.md), what is past a limit, and the characters no font has. The styles, the images and the links the engine does not draw yet
are **not reported**: an empty report does not say that the PDF looks as the document asks. [Diagnostics](../reference/diagnostics.md#codes-a-render-reports) lists the codes;
`result.Report.ToJson()` gives the report as JSON, with how many findings it did not keep. `result.PageCount` is how many pages the PDF has.

A report keeps the first 1,000 findings, or as many as `KeepFindings` says; `Contains` and `Count` answer for the others too, so a limit reached is never hidden.

Scripts are never run, and each is reported: give the renderer the HTML as it is once your page is made.

A document longer than [the limits](../reference/render-limits.md) allow is cut and reported; ask for an exception with `ThrowOnLimit()` where half a document is worse than none.
