---
title: Edit bookmarks
description: Read a document's bookmarks, add, move or remove one, put the outline back, give one to an assembly, and carry it as JSON.
---

# Edit bookmarks

A document's bookmarks are its *outline*: a tree of items, each with a title and a place it leads to.
`PdfDocument.Outline` reads it as a value, `PdfOutline`, which no edit changes: an edit gives another outline, and
`SetOutline` puts one in the document's change set, which the next save writes.

## List the bookmarks

`Items` are the bookmarks of the top level, and each one's `Children` those below it. An outline nests as deep as its file
makes it: walk one from a file you did not produce with a stack rather than by recursion.

```csharp
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("report.pdf");

foreach (var item in document.Outline.Items)
{
    var place = item.Target switch
    {
        PdfPageTarget page => $"page {(int)page.Destination.Page + 1}",
        PdfNamedDestinationTarget named => $"the destination {named.Name}",
        PdfRemoteTarget remote => $"the file {remote.File}",
        PdfEmbeddedTarget embedded => $"the attachment {embedded.Attachment}",
        PdfUriTarget link => link.Uri,
        PdfOtherTarget => "an action",
        null => "nowhere",
    };

    Console.WriteLine($"{item.Title}: {place}, {item.Children.Count} below");
}
```

## Add, move or remove one

`Add`, `Insert`, `Replace`, `Move` and `RemoveAt` each give another outline. A bookmark has the same five for those below
it, so an edit further down replaces the bookmark that holds it. A page is counted from 0, as everywhere in the API:

```csharp
var outline = document.Outline
    .Insert(0, new PdfOutlineItem("Cover", PdfOutlineTarget.ToPage((PdfPageIndex)0)) { IsBold = true })
    .RemoveAt(2);

// A bookmark below the second one.
var chapter = outline.Items[1].Add(new PdfOutlineItem("Exhibits", PdfOutlineTarget.ToPage((PdfPageIndex)12)));
outline = outline.Replace(1, chapter with { IsOpen = true });

document.SetOutline(outline);
document.Save("report-edited.pdf");
```

`PdfOutlineTarget` makes each kind of target: `ToPage`, `ToNamedDestination`, `ToRemote` for another file, `ToEmbedded` for
an attachment, `ToUri`. `PdfOutline.Empty` leaves the document without bookmarks.

A bookmark read from the document keeps what the value does not show, such as the actions that follow its own. What an edit
makes it lose is in the save's `Report`, under the [codes of an outline](../reference/assembly-report-codes.md#codes-an-outline-reports).

## Give an assembly its outline

An assembly carries each part's bookmarks by default. `PdfAssemblyOptions.Outline` takes the place of them all; its pages are
those of the document written:

```csharp
var assembler = new PdfAssembler(new PdfAssemblyOptions
{
    Outline = new PdfOutline(
    [
        new PdfOutlineItem("Contract", PdfOutlineTarget.ToPage((PdfPageIndex)0)),
        new PdfOutlineItem("Exhibits", PdfOutlineTarget.ToPage((PdfPageIndex)8)),
    ]),
});
```

## Carry it as JSON

`ToJson` gives the outline as text a person or another program can edit, and `PdfOutline.FromJson` reads it back. Give
`ToJson` the pages' labels to have each written beside its page:

```csharp
File.WriteAllText("bookmarks.json", document.Outline.ToJson(document.Pages.Labels));

// Once edited.
var edited = PdfOutline.FromJson(File.ReadAllBytes("bookmarks.json"), out var report);
document.SetOutline(edited);

foreach (var entry in report.Entries)
{
    Console.WriteLine($"{entry.Code}: {entry.Message}");
}
```

From a shell, [`adpdf outline`](../reference/tool/index.md#bookmarks-as-json) exports and imports the same JSON.

The format is the one [`outline-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/outline-1.json) describes:

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/outline-1.json",
  "version": 1,
  "items": [
    {
      "title": "Contract",
      "page": 1,
      "label": "i",
      "open": true,
      "children": [
        { "title": "Signatures", "page": 7, "fit": "FitH", "top": 640 }
      ]
    },
    { "title": "Annex", "file": "annex.pdf", "page": 3 }
  ]
}
```

- **`page` counts from 1** in JSON, as a reader shows it. `label` is for a person to read: an import ignores it.
- **A position needs its `fit`**: `top` alone does nothing, since a bookmark without a `fit` shows the whole page. `XYZ` takes `left`,
  `top` and `zoom`; `FitH` and `FitBH` take `top`; `FitV` and `FitBV` take `left`; `FitR` takes the four sides. What a fit does not take
  is not written in the document, and `report` does not say so.
- **An action JSON does not hold** — JavaScript, one that starts a program — is written as its type alone, `action`, and
  comes back as a bookmark that leads nowhere. `report` says so for each. So is a destination the library could not read,
  or whose page the document lacks, as the action it equals, `GoTo`.
- **A bookmark of a tagged document may name an element of its structure**, which JSON marks (`structure`) without holding
  it. `report` counts them: edit the outline with `Add`, `Move` and the others where those must stay.
- **A document that claims PDF/UA-2 loses the claim** when a bookmark read from JSON that leads to a page is put in it:
  PDF/UA-2 asks that a bookmark name the element it leads to, which JSON does not hold. So does one that leads to a named
  destination which names no element; a bookmark that leads to a site or to another file changes nothing. The save's report says so
  (`assembly.conformance-claim-removed`). A bookmark edited with `Add`, `Move` and the others keeps the element it named; one
  given a page does not.
- **Anything else is refused** with a `JsonException` that says where: a bookmark without a title, one that leads to two
  places, a member given twice.
- **An import is bounded**, since the text may come from anywhere: 1,000 levels, a million bookmarks and 65,536 characters a
  title, which `PdfOutlineJsonOptions` raises.
- **What the document must have is checked by `SetOutline`**: a page past its last, or a `FitR` without its four sides,
  throws an `ArgumentException` and changes nothing.
