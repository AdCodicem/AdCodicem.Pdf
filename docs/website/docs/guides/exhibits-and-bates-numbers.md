---
title: Number a set of documents
description: Give every page of a set of documents a Bates number of its own, mirror it in the page labels, number again or remove, and keep the map of which document has which numbers.
---

# Number a set of documents

A Bates number names one page of a whole production: `ABC000001`, then on, across every document, none twice and none missing.
`IPdfStamper.Number` numbers a document and says where the next one starts.

## Number one document after the other

```csharp
using AdCodicem.Pdf.Documents;

var reader = new PdfReader();
var stamper = new PdfStamper();
var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").PaddedTo(6).Build();

var entries = new List<PdfBatesMapEntry>();
var next = PdfBatesNumber.First;

foreach (var path in Directory.EnumerateFiles("production", "*.pdf").Order(StringComparer.Ordinal))
{
    var name = Path.GetFileName(path);
    using var document = reader.Open(path);

    var range = stamper.Number(document, numbering, next);
    document.Save(Path.Combine("numbered", name));

    entries.Add(new PdfBatesMapEntry(name, range));
    next = range.Next;
}
```

The order of the calls is the order of the numbers: sort the files yourself. To go on from an earlier production, start
at `PdfBatesNumber.Create(4712)`, or at the `Next` of its last range.

`OnPages` numbers some pages alone. They are numbered in the document's order, and a page left out uses no number.

## Keep the map

```csharp
File.WriteAllText("map.json", new PdfBatesMap(entries).ToJson());
```

[`bates-map-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/bates-map-1.json) describes the format, and `PdfBatesMap.FromJson` reads it back. Each range gives the text a load file
wants:

```csharp
foreach (var entry in entries)
{
    // Null where no page of the document was numbered.
    if (entry.Range.Last is { } last)
    {
        Console.WriteLine($"{entry.Name};{entry.Range.TextOf(entry.Range.First)};{entry.Range.TextOf(last)}");
    }
}
```

## Show the numbers in the viewer's page box

```csharp
var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").MirrorInPageLabels().Build();
```

Each page's label is then its number, and a reader goes to `ABC000123` by typing it. The labels the document had are replaced, and the save
reports it (`stamp.page-labels-replaced`). Pages you left out keep the label they show. Insert separator pages before you
number: one inserted after has no number, and a label that may read as its neighbor's.

A text after the number, `.Suffixed("-EN")`, costs more once mirrored: [`PdfBatesPageLabels.Mirror`](../reference/api/AdCodicem.Pdf.Documents.PdfBatesPageLabels.md) says how much.

## Choose what happens past the last digit

After `ABC999999` comes `ABC1000000`, one digit wider, and the save reports the first page concerned (`stamp.bates-widened`): such numbers no longer
sort as text. To be stopped instead, before anything of the document is changed:

```csharp
var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").PaddedTo(6).RefuseOverflow().Build();
```

`Number` then throws `OverflowException`. Pad to more digits, and number the set again, from its originals or from the files
numbered already: [Number again, or remove the numbers](#number-again-or-remove-the-numbers).

## Place and style the number

The number stands at the bottom right, 24 points from both edges as the reader sees the page. The verbs of a
[stamp](stamps-and-watermarks.md) place, style and fade it: `AtTopRight()`, `StyledAs(style => style.OfSize(9))`, `Faded(0.5)`. What the page
shows already is not looked for: choose a corner your documents leave free.

A document has one numbering under each identifier. A second one, for a second party, needs a name and a place of its own:

```csharp
var theirs = numbering.ToBuilder().Prefixed("XYZ").AtBottomLeft().KnownAs("bates-xyz").KeepPageLabels().Build();
```

## Number again, or remove the numbers

The file saved remembers its numbers. Number it again under the same identifier, and each page numbered has the new number in the place
of the old. A page you leave out the second time keeps the number it had: to number fewer pages, remove the numbers first.

```csharp
int pages = stamper.Remove(document, PdfMarkId.Bates);
```

The page labels stay in both cases, unless the new numbering mirrors its own: nothing in the file says that they came from the numbers.
To have a document already numbered refused, build the stamper with `new PdfStamper(options => options.RefuseReplacement())`.
[Change or remove a mark later](stamps-and-watermarks.md#change-or-remove-a-mark-later) says the rest.

## When a document cannot be numbered

A document that claims PDF/A or PDF/UA refuses numbers that would break its claim, as it [refuses such a
stamp](stamps-and-watermarks.md#stamp-a-pdfa-or-pdfua-document). What cannot be stamped cannot be numbered either: [when a document cannot be stamped](stamps-and-watermarks.md#when-a-document-cannot-be-stamped).
