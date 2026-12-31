---
title: Lay pages on sheets
description: Put several pages of a PDF on each sheet, or make a booklet to fold and staple, with the links still working.
---

# Lay pages on sheets

`IPdfImposer` makes a new document whose sheets hold the pages of another: two pages side by side, four on a sheet, or a booklet
to print, fold and staple. It works in two steps: `Analyze` says what each sheet holds, without writing a byte; `Write`
writes the sheets. `PdfImposer` implements it, built with its options; register it as a singleton
([Register the services](register-the-services.md)).

```csharp
using var report = new PdfReader().Open("report.pdf");
var imposer = new PdfImposer(imposition => imposition.AsGrid(2, 1));

var plan = imposer.Analyze(report);
Console.WriteLine($"{plan.Sheets.Count} sheets of {plan.Sheets[0].Size.Width} by {plan.Sheets[0].Size.Height} points");

using var output = File.Create("report-two-up.pdf");
var result = imposer.Write(plan, output);
```

Keep the document open until the plan is written, and do not edit it: the write refuses a plan whose document changed.

## Choose how the pages follow each other

| To lay the pages | Call |
|---|---|
| In a grid, along each row | `AsGrid(columns, rows)`; two pages side by side by default |
| In a grid, down each column | `AsGridReadDown(columns, rows)` |
| As a booklet, stapled at the fold | `AsBooklet()` |

A booklet has two pages on each side of a sheet, ordered so that the pages follow once the sheets are folded into each
other. Print it on both sides, turned on the short edge. Folded, it has a multiple of four pages: blank ones are added after the last, and
the report counts them (`geometry.booklet-padded`).

A document that reads from right to left, which its viewer preferences say, is laid so: its rows start on the right, and its
booklet opens on its right edge.

## Choose the size of the sheets

Without a size, the sheet is made from the pages: large enough for each to keep its own size. Every sheet has the same size, even where
the pages differ. Its cells take the largest page, stand or lie as most pages do, and center the smaller ones.

Give a size to print on real paper. Each page is then made smaller, or larger, to fill its cell:

```csharp
new PdfImposer(imposition => imposition
    .AsGrid(2, 2)
    .OnSheets(PdfPageSize.A4)
    .KeepMargins(20)
    .SpaceCells(10)
    .DrawBorders());
```

Two pages side by side fill a sheet that lies: ask for `PdfPageSize.A4.Landscape()` with `AsGrid(2, 1)` or `AsBooklet()`, or each page takes half the
width of a standing sheet.

`KeepMargins` and `SpaceCells` take points, 72 to an inch. `DrawBorders` draws a thin black line around each page. A page that
lies while its cell stands, or the reverse, is turned a quarter to fill it; `KeepPagesUpright()` leaves it as it is, smaller.

## Know what the sheets keep

- **What a page shows** is kept as it is: its visible area, turned as a reader shows it. Its text stays text.
- **Links** are carried to where their page lies, their borders scaled with it. A link, a bookmark or a named destination that led to a page leads to its place on the
  sheet.
- **Other annotations**, such as comments and form fields, are left out: the report says how many for each page
  (`geometry.annotations-dropped`). To have the comments and stamps a printer shows [drawn on the sheets](flattening.md#lay-pages-on-sheets-with-their-comments), call `FlattenAnnotations()`. The form goes with them, and so do the page labels.
- **The logical structure** is left out of a tagged document, with its claim of PDF/UA, or of PDF/A at level A (`geometry.structure-dropped`). Keep the
  original for those who read with a screen reader.
- **What a page asks of a viewer** — an action when it opens, a transition between slides — is left out, as is the side of the paper the
  document asks to be printed on.
- **Signatures** are not carried: the sheets are a new document. A certified document is refused, unless you call
  `SaveWith(save => save.AllowInvalidatingSignatures())`.

The [report codes](../reference/stamp-report-codes.md) say what each entry means.

From a shell, [`adpdf impose`](command-line/normalize-pages.md) does the same.
