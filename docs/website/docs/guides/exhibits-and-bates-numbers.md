---
title: Number exhibits and sets of documents
description: Stamp the pieces of a case file with their numbers and their pages, put a separator page before each, give every page of a set of documents a Bates number of its own, and number again or remove.
---

# Number exhibits and sets of documents

An exhibit stamp names a piece of a case file, and the page within it. A Bates number names one page of a whole production.

## Stamp the pieces of a case file

A document that is one piece:

```csharp
using AdCodicem.Pdf.Documents;

var stamper = new PdfStamper();
using var document = new PdfReader().Open("contract.pdf");

stamper.Stamp(document, PdfExhibitStamp.French("Cabinet Martin"), [new PdfPiece(PdfExhibitNumber.Create("2.1"))]);
document.Save("contract-stamped.pdf");
```

The first page bears the firm, "Pièce n° 2.1" and "p. 1/12" in a frame at its top right, and each other page its "p. 2/12" at the same place.
`French("Cabinet Martin", new DateOnly(2026, 12, 29))` adds the date.

That wording is a preset, never a default. Write yours line by line:

```csharp
var exhibit = PdfExhibitStamp.CreateBuilder()
    .Line("Exhibit {piece}")
    .NumberPages("{piece-page} of {piece-pages}")
    .Framed(frame => frame.Rounded())
    .Build();
```

`OnEveryPage()` puts the whole stamp on each page of the piece. The verbs of a [stamp](stamps-and-watermarks.md) place, style and fade it.

`Drawing` adds [a drawing that knows its page](barcodes-per-page.md#draw-by-the-piece).

You give the numbers: the library reads and orders them, `2.10` after `2.9` and `12 bis` after `12`, and invents none.

## Stamp a volume, with a separator before each piece

Where several pieces are in one document, say which pages each has. Pages are numbered from 1 in each piece:

```csharp
var exhibit = PdfExhibitStamp.French("Cabinet Martin").ToBuilder().InsertSeparators("Pièce n° {piece}").Build();

var stamped = stamper.Stamp(volume, exhibit,
[
    new PdfPiece(PdfExhibitNumber.Create("1"), [0..15]) { Title = "Contrat du 3 mars 2026" },
    new PdfPiece(PdfExhibitNumber.Create("2"), [15..19]) { Title = "Mise en demeure" },
]);

foreach (var piece in stamped)
{
    Console.WriteLine($"{piece.Piece.Number}: page {piece.Pages[0].Value + 1}");
}
```

A separator is a page as large as the piece's first, with your text and the piece's title in its middle. It bears no stamp and is not counted in the
piece's pages. It moves the pages after it, so `Stamp` gives back where each piece now is. Bookmarks and links still open the pages they
did.

Two pieces that share a page are refused, and so is a piece without one, before anything is changed.

A document that claims PDF/A or PDF/UA keeps its claim, separators included, or [refuses the stamp](stamps-and-watermarks.md#stamp-a-pdfa-or-pdfua-document). A separator is
an artifact whole: a screen reader says nothing of it.

## Stamp the pieces again, or remove the stamps

Stamp the file again when a number, a title or the wording changes. Each page has the new stamp in place of the old one, and each separator says
the new number: none is inserted twice. A new piece is given its own separator. Name the pages of a piece as they now are, with its separator or
without: it is not counted.

Where a piece now starts at another page, a separator left inside a piece becomes a blank page: remove it. Keep `InsertSeparators` in the new stamp, or the
separators go on saying the old numbers.

```csharp
int pages = stamper.Remove(document, PdfExhibitStamp.French("Cabinet Martin").Id);
```

Removing clears what the separators say, and leaves their pages: they are the document's. Remove them too where you want none, at
the places `PdfStampedPiece.Separator` gave, or a later stamping inserts others beside them.

## Number one document after the other

A Bates number names one page of a whole production: `ABC000001`, then on, across every document, none twice and none missing.
`IPdfStamper.Number` numbers a document and says where the next one starts.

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
shows already is not looked for: choose a corner your documents leave free. `Drawing` adds [a drawing above it](barcodes-per-page.md#draw-by-the-bates-number).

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

## From a shell

[`adpdf stamp --piece`](command-line/stamp-exhibits.md) stamps a piece, and its plan a volume. [`adpdf bates`](command-line/number-a-set.md)
numbers a set, and writes every file of it or none.
