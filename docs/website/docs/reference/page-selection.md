---
title: Page selection
description: The text that names pages of a document — runs, pages from the end, labels, bookmarks, odd and even, exclusions —, its C# form, and what is refused.
---

# Page selection

A page selection names pages of a document, in an order. The library takes one as a
[`PdfPageSelection`](api/AdCodicem.Pdf.Documents.PdfPageSelection.md) — `PdfAssemblyPartOptions.Pages` is one —, and
[the adpdf command](tool/index.md) reads the same text wherever a verb takes `PAGES`.

## The text

```
selection  = item { "," item }
item       = [ "!" ] target [ ":" parity ]
target     = page [ "-" page ]
           | "label:" label [ ".." label ]
           | "outline:" title { "/" title }
page       = integer | "z" | "r" integer
parity     = "odd" | "even"
```

Pages count from 1, and no space is allowed around an item.

| Item | Pages it names |
|---|---|
| `7` | Page 7 |
| `z` | The last page |
| `r2` | The second page from the end; `r1` is `z` |
| `1-3`, `5-z`, `r3-r1` | A run, its last page included |
| `3-1`, `z-1` | A run backward: `z-1` is the whole document, reversed |
| `label:iv` | The first page whose [label](../concepts/pages.md) is `iv` |
| `label:iv..xii` | From the first page labeled `iv` to the next one labeled `xii`; where none follows, back to the first page labeled `xii` |
| `outline:Annexes` | From the page the bookmark `Annexes`, of the outline's top level, opens to the page before the next one a bookmark of its level opens, or to the last page |
| `outline:Annexes/Exhibit 3` | The same for the bookmark `Exhibit 3` under `Annexes`: up to the next bookmark two levels down, under `Annexes` or another, so past the end of `Annexes` where the bookmarks after it have none below them |
| `1-z:odd`, `1-z:even` | The pages of the item whose number in the document is odd, or even: `6-9:odd` is pages 7 and 9, where qpdf counts places in the range and takes 6 and 8 |
| `!4`, `!label:iv` | None: takes these pages out of what the items before it named |

Items apply from left to right, so `1-9,!4,4` names page 4 last. An exclusion cannot come first.

A document without labels shows its page numbers, so `label:3` is its page 3. Labels and titles are compared
character by character, case included. Where two bookmarks have the same titles, the first in the outline is the one named.
Bookmarks may be in any order: the next one is the next by its page. Those of one level that open
the same page name the same pages. A bookmark with no title, and those below it, cannot be named. In an outline
[`MaxOutlineLength`](reader-limits.md) cut, only the bookmarks read are looked for, and the last of a level names the pages
to the last one of the document.

A backslash in a label or a title gives the character after it as it is. It is needed before a comma, before a final `:odd`
or `:even` that belongs to the text, and before a backslash; in a label, before a `..` and before a period that ends the
first label of a run; in a title, before a `/`: `label:Annex A\, 1`, `outline:Terms\, conditions`.

## The collection expression

In C#, a selection can be written as a collection expression, whose items mean what they mean in C#: **indexes count from
0, a range's end is excluded**, and `^1` is the last page.

```csharp
PdfPageSelection first = [0..3, 5, ^1];                       // pages 1 to 3, 6 and the last: "1-3,6,z"
PdfPageSelection same = PdfPageSelection.Parse("1-3,6,z");
PdfPageSelection run = [new PdfPageRange((PdfPageIndex)2, (PdfPageIndex)4)];   // a PdfPageRange includes its last page: "3-5"
PdfPageSelection more = [.. same, 7];                         // the items of another, then page 8
PdfPageSelection whole = PdfPageSelection.EveryPage;          // [0..], the whole document
```

Labels, bookmarks, parities, exclusions and backward runs are written as text; `[.. PdfPageSelection.Parse("z-1"), 0..2]`
mixes both.

## Resolution

`Resolve` gives the indexes of the pages a selection names in a document, counted from 0. A page named twice is given
once, where it is first named; the overload with `repeated` tells the first such page. An assembly refuses it, and so do the
command's `select`, `move`, `insert` and `merge`, where its place would be ambiguous.

| Refused | How |
|---|---|
| A text that is no selection | `Parse` throws a [`PdfPageSelectionException`](api/AdCodicem.Pdf.Documents.PdfPageSelectionException.md), whose `Error` gives the position, counted from 0, and the reason; `TryParse` returns false and the same error; the command ends with exit code 2 |
| A text over 65,536 characters or 10,000 items, or a page number over 2,147,483,647 | The same: no document needs one |
| A page the document does not have | `ArgumentOutOfRangeException`; exit code 2 |
| A label no page shows, a bookmark the outline does not hold, or one that leads to no page of the document | `ArgumentException`; exit code 2 |
