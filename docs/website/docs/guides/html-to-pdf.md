---
title: Render HTML as PDF
description: Turn an HTML text, file or stream into a PDF, render a long document section by section, choose its pages and its fonts, and read what was drawn otherwise than written.
---

# Render HTML as PDF

:::warning In progress

The engine is being built, and its previews follow it. Today it lays out a document as **blocks, lines and tables**, on the pages its `@page` rules ask for: margins, borders, background colors, lists, counters, generated
text, and the text itself with what stylesheets say of it, floats, and positioned elements, the fixed ones on every page. Flexible boxes, grids and columns are laid out as blocks, one under the other, and
[reported](../reference/diagnostics.md#codes-the-pagination-reports). [Headers and footers](page-headers-and-footers.md) are drawn in the margins. Images and links are **not drawn yet**.
The [roadmap](/project/roadmap) says what comes when, and [CSS support](../reference/css-support.md) what of CSS is read and what is applied.

:::

Install `AdCodicem.Pdf.Html`, then give `PdfRenderer` the HTML and a stream:

```csharp
using AdCodicem.Pdf.Html;

var renderer = new PdfRenderer();

await using var output = File.Create("invoice.pdf");
var result = await renderer.RenderAsync(HtmlSource.FromText("<h1>Invoice 42</h1><p>Total: €1,200.00</p>"), output);
```

There is no browser behind it and no other process. One renderer serves every thread: keep it, or [register it](register-the-services.md#register-one-service).

The stream is written as the pages are made, with asynchronous writes alone, so an HTTP response can be given; it is left open. A file is written again in its place where the text says
[how many pages there are](../reference/paged-media.md#the-number-of-pages-in-the-text). A render that fails or is canceled leaves in it
what was written so far, which is no PDF: discard it.

## Give the document another way

```csharp
HtmlSource.FromFile("invoice.html");
HtmlSource.FromStream(() => File.OpenRead("invoice.html"), Encoding.Latin1);
HtmlSource.FromStream(cancellation => http.GetStreamAsync("https://example.com/invoice.html", cancellation));
```

What is opened far away is given by a function that takes a token, as the last one: the render holds no thread while it opens, and gives up with it when canceled. It is called again each time the
document is laid out.

A file or a stream is read in the encoding it says, in a byte order mark or a `<meta charset>`; name one where you know better, which a byte order mark alone wins over. One that says none is read as UTF-8.

Start a document, or the head of one in sections, with `<!doctype html>`. Without it the document is in quirks mode, as in a browser: the text of its tables, for one, does not take the
size you gave the body.

A document too long to hold in memory is given in sections, each made, laid out and let go before the next:

```csharp
var source = HtmlSource.FromSections("<!doctype html><html lang=\"en\"><title>Ledger</title>", entries.Select(entry => $"<p>{WebUtility.HtmlEncode(entry.Label)}</p>"));
```

The stylesheets of the head hold for every section, and are loaded once: put there what the sections share. Those a
section has hold for it alone, and cost more than their own length, since the rules of the head are read again with them: give a section a
stylesheet only where its elements cannot do with classes of the head's.

Which to give depends on how long the document is:

| The document | Give | What is held |
|---|---|---|
| Up to some hundred pages | A text, a file or a stream | The elements read, all of them before the first page is written: about 25 KB for each page of a report of text. They are let go as the pages with them are written |
| Longer, or as long as its data | Sections | A section at a time: a report of 1,000 pages holds no more on its last page than on its tenth |

A section is read alone. Selectors see what is in it, and not the sections around it: `p:last-child` of what is right in the body is true at the end of each section, and `h1 + p` is not where a section starts with the `p`. Each such
selector is reported as [`css.streamed-selector-approximated`](../reference/diagnostics.md#codes-a-render-reports); an element around what a section has, or a class, says the same without a doubt.

Encode what you put in a template, as here: it is HTML like any other, and what a person typed can hold markup.

## Let it load what the document names

```csharp
var renderer = new PdfRenderer(options => options.LoadResources(resources => resources.AllowFolder("templates")));
```

Without that line nothing is loaded, not even what is beside the document: see [Allow the resources of a template](allowing-resources.md).

## Add your own stylesheets

```csharp
var renderer = new PdfRenderer(options => options
    .AddStylesheetFile("styles/house.css")
    .AddStylesheet("h1 { color: #1f4e79 }"));
```

They apply to every document, before its own, which win where both have as much weight. Naming the file allows it; what it imports is to be [allowed](allowing-resources.md) like any other resource.

Media queries are answered for a printer of 300 dots per inch; say otherwise with `AssumeResolution((PdfResolution)600)`.

## Choose the pages

```csharp
var renderer = new PdfRenderer(options => options
    .OnPagesOf(PdfPageSize.Letter)
    .KeepMargins(72));
```

Pages are A4 with margins of 2 cm unless you say otherwise. An `@page` rule of the document that gives a `size` or a `margin` wins over the options, without a word in the report: the document knows its own pages.

## Choose the fonts

[Register fonts](registering-fonts.md) and give the registry to the renderer. Say which of them stand for the families HTML falls back to, `serif` above all, which a document that names
none is drawn with:

```csharp
var fonts = new PdfFontRegistry(fonts => fonts.AddFolder("fonts").UseForSerif((PdfFontFamily)"Source Serif 4"));
var renderer = new PdfRenderer(fonts);
```

Given none, it draws with the Liberation fonts.

Thai, Lao, Khmer and Burmese write no space between words, and finding where one ends takes a dictionary, which the engine has not: a line of them may end between any two clusters, in the middle of a word.
Give a word that must stay whole an element of its own with `white-space: nowrap`.

## Choose how the PDF is written

```csharp
var renderer = new PdfRenderer(options => options.GenerateWith(pdf => pdf.WritePdf20()));
```

`GenerateWith` takes the options of any [generated document](generating-a-document.md): its version, its properties, its language and its identifier.

## Read what was found

```csharp
foreach (var finding in result.Report.Findings)
{
    Console.WriteLine(finding);
}
```

The report says what of the document was left out, and where: today the scripts, the resources that do not come, the CSS that does not read or [is not supported](../reference/css-support.md), what is past a limit, the layouts it does not have, the pages that could not end where the document asks, and the characters no font has. The images and the links it does not draw yet, text that goes past the edge of the sheet, what is in the fields of a form (`<input>`) and borders drawn `solid` whatever their style
are **not reported**: an empty report does not say that the PDF looks as the document asks. [Diagnostics](../reference/diagnostics.md#codes-a-render-reports) lists the codes;
`result.Report.ToJson()` gives the report as JSON, with how many findings it did not keep. `result.PageCount` is how many pages the PDF has.

A report keeps the first 1,000 findings, or as many as `KeepFindings` says; `Contains` and `Count` answer for the others too, so a limit reached is never hidden.

Scripts are never run, and each is reported: give the renderer the HTML as it is once your page is made.

A document longer than [the limits](../reference/render-limits.md) allow is cut and reported; ask for an exception with `ThrowOnLimit()` where half a document is worse than none.
