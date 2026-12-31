# 74. The API of marks, page geometry and imposition of M09

Date: 2026-12-29

## Status

Accepted on 2026-12-29 by the maintainer: the shape and most names through the questions put when M09 opened, and what this
record adds to them, listed under *Added here*, once its text was read. To be implemented by M09's slices. Builds on
[ADR 63](0063-an-assembly-is-a-plan-of-parts-behind-a-service.md) (page edits wait for the save),
[ADR 64](0064-every-service-is-an-interface-and-an-implementation.md) (services),
[ADR 65](0065-a-value-with-a-rule-of-its-own-is-a-value-object.md) (value objects),
[ADR 69](0069-every-options-type-has-a-fluent-builder.md) (fluent builders),
[ADR 70](0070-an-invalid-state-is-not-written.md) (an invalid state is not written) and
[ADR 72](0072-the-text-font-and-generation-api-of-m08.md) (text, fonts, the canvas).

Amended on 2026-12-29, by the maintainer, when the command-line verbs were written: the plan of `stamp` holds every kind of mark, not a
volume's exhibits alone, and the options of the four verbs are those *The command line* lists.

Amended the same day, by the maintainer, as the slices opened: points 11 to 14 of *Added here*, and the tables of names the slices completed. Amended on
2026-12-30, by the maintainer: point 15 (#1334), then points 16 and 17, after the milestone's review (`docs/reviews/M09.md`).
Added to by [ADR 75](0075-the-barcode-and-payment-code-api-of-m10.md), points 3, 4 and 15: a drawing that knows its page; and by
[ADR 76](0076-the-api-of-annotations-and-layers-of-m11.md): the layer a mark is in, and whether it is printed, shown or both.

## Context

M09's milestone file was written before those records. It drew static operations, a plan applied by the caller, a stamper per
kind of mark that took a whole set of documents, and one `PdfMarkPosition` for every mark. Its slices run in parallel sessions,
and M10's barcodes, M11's layers and M18's case files write through what it ships: its API is settled first.

## Decision

**Marking a document is a service; the document's save writes the marks.**

- `IPdfStamper`, implemented by `PdfStamper`, is built with a font registry, optional as a generator's is, and `PdfStampOptions`.
  Its methods put marks in the document's change set, beside page edits; one `Save`, incremental or not, writes everything, and
  `PdfSaveResult.Report` says what happened.
- **A set is handled one document at a time**: numbering gives the range it used, whose `Next` starts the following document.
  There is no batch service, and no second way to open or save.

```csharp
var stamper = new PdfStamper(fonts, o => o.RefuseConformanceLoss());

using var document = reader.Open("volume.pdf");
stamper.Stamp(document, PdfStamp.Watermark("COPIE"));
stamper.Stamp(document, footer);
stamper.Stamp(document, PdfExhibitStamp.French("Cabinet Martin"), pieces);
PdfBatesRange range = stamper.Number(document, numbering, PdfBatesNumber.First);
document.Pages.Only(2, 3..5).Crop(PdfCropArea.Margins(20));
PdfSaveResult result = document.Save("volume-stamped.pdf");
```

**A mark is a closed record**, `PdfMark`: `PdfStamp`, `PdfHeaderFooter`, `PdfExhibitStamp` and `PdfBatesNumbering`, each with its
builder. The parent holds what all four have, the identifier, the depth and the opacity; a case holds the rest, so that a footer has
no corner to sit in and no angle.

- **Every mark can be found, replaced and removed by its identifier**, later and from another process. Each kind has a default
  one: stamping a file again replaces its marks rather than adding to them. `RefuseReplacement` makes it an error.
- **Two marks put on one page before a save under one identifier are refused**: a watermark and a logo, both left with the default,
  would otherwise replace each other in silence. The message names `KnownAs`.
- **What a caller draws on one page through `Draw`** is no mark: it has no identifier, and is not found again.
- **A mark asked over a page goes under it where the page's content is damaged**, settled by the maintainer on 2026-12-29, and is reported
  (`stamp.placed-under`, once a page): viewers stop at the damage, and show nothing drawn after it. Damaged means a stream that holds
  what its filter does not decode, or whose checksum disagrees with its data; not content that only leaves something open, which the wrapper closes, nor
  content that ends early or that a limit cuts, which keeps the mark over it (`stamp.content-unverified`). Over the 17 such pages of the
  corpus, a mark is shown on 0 by poppler, 3 by MuPDF and 6 by PDFium; under them, all three show it. What `Draw` draws follows the same rule.

**A text with fields is checked when the mark is built.** `"Page {page} / {pages}"` is a `PdfStampText`; an unknown field, or one
that this kind of mark cannot fill, is refused there, never at the save. A brace is written twice, `{{`.

| Field | Gives | In |
|---|---|---|
| `{page}`, `{pages}` | The page's number and their count, in the document | Every text |
| `{label}` | The page's label, as viewers show it | Every text |
| `{title}` | The document's title | Every text |
| `{piece}`, `{piece-page}`, `{piece-pages}` | The piece's number, the page's place in it, its page count | An exhibit stamp |

**No wording is assumed.** `PdfExhibitStamp.French(firm)` is a named preset; without it, the caller writes the lines.

**Conflicts are refused before anything is written, or reported.**

- A mark that would break the document's PDF/A or PDF/UA claim throws `PdfConformanceException`, which names the option, the claim
  and the clause. `RemoveBrokenClaims` writes the mark, removes the claim and reports it. Decided by the maintainer on 2026-12-29:
  - The policy is `PdfConformancePolicy { RefuseConformanceLoss, RemoveBrokenClaims }`, the first by default, on
    `PdfStampOptions.Conformance`; a claim removed is `PdfOperationCode.StampConformanceClaimRemoved`, `stamp.conformance-claim-removed`.
  - **What a caller's lambda draws is judged as it draws.** By default the call on the canvas that breaks the claim throws, which ends the
    save, whether the lambda catches it or not; under `RemoveBrokenClaims` the same save removes the claim and reports it. A save to a path leaves no
    file where it is refused; one to a stream may have written to it.
- **What a signed document accepts is the save's to say, whatever the change** (settled by the maintainer on 2026-12-29, in place of a
  policy of the stamper's, `StampAfterSignatures` / `RefuseSignedDocuments`). `PdfSaveOptions.Signatures` takes the place of the boolean
  `AllowInvalidatingSignatures`: `ProtectSignatures`, the default, refuses what breaks a signature, a certification's permission included,
  and writes after the signatures what they allow; `AllowInvalidatingSignatures` writes all the same and reports; `RefuseSignedDocuments`
  refuses any change of a signed document. Marks, geometry, pages moved, turned or removed and what M11 adds follow it alike, and so do
  the copies of pages made under such save options, as their policies for signed and certified parts say. A save that changes nothing is not refused.
- **What a change makes of a signed document is reported once for each save**, under codes no operation owns:
  `signature.changed-after`, which names the signatures by their object and says what changed; `usage-rights.broken`; and
  `xfa.placeholder-changed`. What `write.signature-invalidated` says is not said again.
  A repair reports its own losses, and not these.

**Page geometry is on the document's pages.** `document.Pages` has the operations for every page, and `Pages.Only(2, 3..5)` the same
ones, through `IPdfPageGeometry`, for the pages named: no parameter says "every page" by being null.

| Operation | Does |
|---|---|
| `FitTo(size, options)` | Scales each page onto a size; the options, or their lambda, are optional |
| `Crop(area)` | Crops to a rectangle or by margins |
| `SetBoxes(b => …)` | Gives, removes or keeps each box |
| `MoveOriginToZero()`, `FoldUserUnit()`, `FlattenRotation()` | Write the page without its offset, its user unit or its `/Rotate`, looking the same |

Their values, settled when slices 10 and 11 were written:

| Name | Holds |
|---|---|
| `PdfPageBoxChanges` | What `SetBoxes` takes: a `PdfBoxChange` each for `Media`, `Crop`, `Bleed`, `Trim` and `Art` |
| `PdfBoxChange.Keep`, `Remove`, `Set(box)` | The three changes of a box; `PdfGivenBox.Box` is the box given |
| `PdfCropRectangle.Box`; `PdfCropMargins.Left`, `Top`, `Right`, `Bottom` | What `PdfCropArea.Rectangle` and `Margins` were given |
| `PdfPageFitOptions` | What `FitTo` takes: `Margin`, `Scale`, `HorizontalAlignment`, `VerticalAlignment` |
| `PdfPageFitScale` | `ShrinkOrGrow`, `OnlyShrink`, `FillPage` |
| `PdfHorizontalAlignment`, `PdfVerticalAlignment` | `Center`, `Left`, `Right`; `Middle`, `Top`, `Bottom` |
| `PdfPageGeometryExtensions` | `FitTo` and `SetBoxes` with a lambda |
| `PdfReaderLimits.MaxGeometryCopies`, `CapGeometryCopies` | How many values are written again because pages or annotations that move apart share them: 10,000,000 by default, past which the change is refused (`PdfDiagnosticCode.LimitGeometryCopies`) |
| `PdfOperationCode.BoxClipped`, `AnnotationNotTransformed`, `AnnotationRevealed`, `AppearanceCopied` | What a change of geometry reports |
| `PdfSaveOptions.Signatures`, `PdfSignaturePolicy` | What a save does with a signed document |
| `PdfOperationCode.ChangedAfterSignature`, `UsageRightsBroken`, `XfaPlaceholderChanged` | What the save of a changed document reports |

**Imposition is a service**, since it makes another document: `IPdfImposer`, implemented by `PdfImposer`, whose
`Analyze(document)` gives an `IPdfImpositionPlan`, its sheets readable before anything is written, and whose `Write` and
`WriteAsync` write it. Each sheet of the plan is a `PdfImposedSheet`, a size and its `PdfImposedCell`s; `PdfGridOrder` is the order a grid
is filled in, `Across` or `Down`.

**One thing among several is a closed type** (ADR 70):

| Type | Cases |
|---|---|
| `PdfMark` | `PdfStamp`, `PdfHeaderFooter`, `PdfExhibitStamp`, `PdfBatesNumbering` |
| `PdfStampElement` | `PdfStampLine`, `PdfStampRule`, `PdfStampImage`, `PdfStampPage`, `PdfStampDrawing` |
| `PdfStampSize` | `PdfTrueStampSize`, `PdfWideStampSize`, `PdfHighStampSize`, `PdfFittedStampSize` |
| `PdfStampFrame` | `PdfNoFrame`, `PdfLineFrame` |
| `PdfCropArea` | `PdfCropRectangle`, `PdfCropMargins` |
| `PdfBoxChange` | `PdfKeptBox`, `PdfRemovedBox`, `PdfGivenBox` |
| `PdfImpositionLayout` | `PdfGridLayout`, `PdfBookletLayout` |
| `PdfImpositionSheet` | `PdfFixedSheet`, `PdfSheetFromPages` |
| `PdfImposedCell` | `PdfImposedPage`, `PdfBlankCell` |

**A value with a rule is a value object** (ADR 65):

| Type | Over | Rule | Named values |
|---|---|---|---|
| `PdfMarkId` | `string` | Not blank, no control character, no surrogate alone | `Stamp`, `HeaderFooter`, `Exhibit`, `Bates` |
| `PdfBatesNumber` | `long` | 1 or more | `First` |
| `PdfOpacity` | `double` | 0 to 1 | `Opaque` |
| `PdfMarkAngle` | `double` | Degrees, counterclockwise, brought into 0 to 360 | `None` |
| `PdfStampText` | `string` | Known fields only | — |

- `PdfOpacity` also types `PdfGraphicsState.FillOpacity` and `StrokeOpacity`, which M08 shipped as numbers.
- **`PdfExhibitNumber` is a structure written by hand**, with a value object's methods: `Create`, `Parse`, `TryParse`, comparisons,
  JSON. Its order is its own, 2.9 before 2.10 and 12, 12.1, 12 bis, 13; `AdCodicem.ValueObjects` compares a string's characters and
  takes no other order. It becomes a value object if the package accepts one. As one has them, `Value` is its text, and `IsEmpty` tells
  the default, which is no number.
- Sizes, margins and offsets stay `double`, in points (ADR 72); so do the count of digits, an `int`, and the prefix of a Bates
  number, a `string`.
- A builder takes the text itself, `Line("{page}")`, and the record holds the value object. It has no second overload.

The names of the builders:

| Builder | Methods |
|---|---|
| Every mark | `KnownAs`, `Over` / `Under`, `Faded` |
| A mark with a place: stamp, exhibit, Bates | `AtTopLeft`, `AtTopCenter`, `AtTopRight`, `AtMiddleLeft`, `AtCenter`, `AtMiddleRight`, `AtBottomLeft`, `AtBottomCenter`, `AtBottomRight`, each with optional offsets; `FromVisibleArea` / `FromTrimBox` / `FromMediaBox` |
| Stamp, header and footer, Bates | `OnEveryPage` / `OnPages` |
| Stamp | `Line`, `Rule`, `Image`, `Page`, `Drawing`, `Unframed` / `Framed(f => …)`, `Turned`, and `PdfStamp.Watermark(text)` |
| Frame | `Squared` / `Rounded`, `SingleLined` / `DoubleLined`, `Colored`, `Unfilled` / `Filled`, `Padded` |
| Header and footer | `Header(h => …)`, `Footer(f => …)`, each with `Left` / `WithoutLeft`, `Center` / `WithoutCenter`, `Right` / `WithoutRight`; `KeepMargins`, `IncludeFirstPage` / `SkipFirstPage` |
| Exhibit | `Line`, `LeavePagesUnnumbered` / `NumberPages`, `OnFirstPage` / `OnEveryPage` of the piece, `WithoutSeparators` / `InsertSeparators`, `Unframed` / `Framed(f => …)`, and `PdfExhibitStamp.French(firm)` or `French(firm, date)` |
| Bates | `Prefixed`, `Suffixed`, `PaddedTo`, `KeepPageLabels` / `MirrorInPageLabels`, `WidenOnOverflow` / `RefuseOverflow` |
| Text of any mark | `StyledAs(style)` or `StyledAs(s => …)`; `Line(text, style)` for one line |
| Stamper | `RefuseConformanceLoss` / `RemoveBrokenClaims`, `ReplaceMarks` / `RefuseReplacement` |
| Save | `ProtectSignatures` / `AllowInvalidatingSignatures` / `RefuseSignedDocuments` |
| Page fit | `KeepMargins`, `ShrinkOrGrow` / `OnlyShrink` / `FillPage`, `AlignCenter` / `AlignLeft` / `AlignRight`, `AlignMiddle` / `AlignTop` / `AlignBottom` |
| Page box changes | `KeepMedia` / `Media`; `KeepCrop` / `Crop` / `RemoveCrop`, and the same three for `Bleed`, `Trim` and `Art` |
| Imposition | `AsGrid` / `AsGridReadDown` / `AsBooklet`, `OnSheetsFromPages` / `OnSheets`, `KeepMargins`, `SpaceCells`, `WithoutBorders` / `DrawBorders`, `TurnPagesToFit` / `KeepPagesUpright` |

Of verbs that exclude each other, the first is the default. The place is the exception: a stamp starts in the center, an
exhibit stamp at the top right, a Bates number at the bottom right.

What placing the marks added, names and defaults settled by the maintainer on 2026-12-29:

| Type | Holds | Default |
|---|---|---|
| `PdfMarkPlace` | `Anchor`, `HorizontalOffset`, `VerticalOffset`, `Area` | The builder's verbs: 24 points from the edges the anchor is at |
| `PdfMarkAnchor` | The nine places, `TopLeft` to `BottomRight` | |
| `PdfMarkArea` | What the place is measured in: `VisibleArea`, `TrimBox`, `MediaBox` | `VisibleArea` |
| `PdfNoFrame`, `PdfLineFrame` | The two frames; the second has `Corners`, `Lines`, `Color`, `Fill`, `Padding` | No frame |
| `PdfFrameCorners`, `PdfFrameLines` | `Squared`, `Rounded`; `One`, `Two` | `Squared`, `One` |
| `PdfMarkBuilder<>`, `PdfPlacedMarkBuilder<>` | What the builder of every mark has, and of every mark with a place | |
| `PdfTrueStampSize`, `PdfFittedStampSize`, `PdfWideStampSize`, `PdfHighStampSize` | The four sizes of a page or an image; the third has `Width`, the fourth `Height` | `PdfTrueStampSize` |

What headers and footers added, kept consistent with the stamp's, settled by the maintainer on 2026-12-29:

| Type | Holds | Default |
|---|---|---|
| `PdfHeaderFooterSlots`, `PdfHeaderFooterSlotsBuilder` | `Left`, `Center`, `Right`, each a text or none; `Empty`, `IsEmpty` | Nothing said |
| `PdfHeaderFooter` | `Header`, `Footer`, `Style`, `SideMargin`, `EdgeMargin`, `SkipFirstPage`, `Pages` | 24 points for both margins |

What exhibit stamps added, settled by the maintainer on 2026-12-29:

| Type | Holds | Default |
|---|---|---|
| `PdfExhibitStamp` | `Lines`, `Style`, `Frame`, `Place`, `Extent`; `PageNumbers`, the text `NumberPages` takes, and `Separators`, the text `InsertSeparators` takes, null for none | 24 points from the top right, no page number, no separator |
| `PdfExhibitExtent` | `FirstPage`, `EveryPage` | `FirstPage` |
| `PdfPiece` | `Number`, `Pages`, a selection, `Title`, null for none | Every page, no title |
| `PdfStampedPiece` | `Piece`, `Pages`, where they now are, `Separator`, null for none; a public constructor, for what stands in for `IPdfStamper` in a test | |

The page number is the stamp's last line where the stamp is, and that line alone, at the same place, on the piece's other pages.
`InsertSeparators()` says the number alone, and the piece's title is under it where it has one. A separator bears no stamp, and `{piece-pages}` does not count
it; its text is a part of the mark, so that `Remove` clears it and leaves the page. `French(firm)` is the firm and `Pièce n° {piece}`, then
the date with `French(firm, date)`, in a frame of one line, `p. {piece-page}/{piece-pages}` on every page, and no separator. What
`Stamp` gives is in the order the pieces were given.

Stamping a file again finds the separators the first stamping inserted, which the record of the marks names (`/Separator`): each says the new stamp's text, none is
inserted twice, and none counts as a page of its piece. The piece's other pages lose the old stamp, also where the new one says nothing. A separator the pieces' pages
name elsewhere than before a piece, once they are divided otherwise, is cleared and stays as a blank page. A new stamp without
separators leaves the others as they are, and `PdfStampedPiece.Separator` gives where they are.

What Bates numbering added, settled by the maintainer on 2026-12-29:

| Type | Holds | Default |
|---|---|---|
| `PdfBatesNumbering` | `Prefix`, `Suffix`, `Digits` (1 to 19), `Overflow`, `PageLabels`, `Style`, `Place`, `Pages` | No text around the number, 6 digits, 24 points from the bottom right |
| `PdfBatesOverflow`, `PdfBatesPageLabels` | `Widen`, `Refuse`; `Keep`, `Mirror` | `Widen`, `Keep` |
| `PdfBatesRange` | `First`, `Count`, `Next`, `Prefix`, `Digits`, `Suffix`, `TextOf(number)`; `Last`, null exactly where `Count` is 0 | |
| `PdfBatesMap`, `PdfBatesMapEntry` | `Entries`, each a `Name` and a `Range`; `ToJson`, `WriteJson`, `FromJson` (`bates-map-1.json`), each document's name with its range's numbers, count, prefix, digits and suffix; the formatted texts are not written | |
| `PdfOperationCode.BatesWidened`, `PageLabelsReplaced` | What a numbering reports | |

Pages are numbered in the document's order, whatever the order they are named in, and a number is its page's from the call on. A number the
numbering refuses to widen for, or past the highest one, throws `OverflowException` before anything is changed.

What finding, replacing and removing marks added, settled by the maintainer on 2026-12-29:

| Type | Holds | Default |
|---|---|---|
| `PdfPlacedMark`, which `IPdfStamper.Find` lists | `Id`, `Pages` | |
| `PdfStampOptions` | `ReplacesMarks`, which `ReplaceMarks` and `RefuseReplacement` set | True |
| `PdfOperationCode` | `ForeignMark`, `stamp.foreign-mark` | |

`Remove` on a Bates numbering leaves the page labels it mirrored, settled by the maintainer on 2026-12-29: nothing in the file says that
they came from the numbering, nor what they took the place of. Its documentation says so.

A stamp larger than the room its place leaves is scaled down to it, whatever the size asked for the pages and images in it. `Watermark` is one line of 144 points, gray at 0.5, turned by 45
degrees, at an opacity of 0.3, in the center.

**Our marks are recognized by a key under the prefix `ADCP`**, fixed by the library: the prefix names who defines the key's format,
and no library looked at lets its caller choose it. It is registered before the first stable release
([#54](https://github.com/AdCodicem/AdCodicem.Pdf/issues/54)).

**`adpdf` gains four verbs**: `stamp`, `bates`, `normalize` and `impose`. An exhibit is an option of the first,
`stamp FILE -o OUT --piece 2.1 --firm "Cabinet Martin"`; `--remove ID` takes a mark out. A refusal by policy is exit code 4.

**The command line** (amended). An option that goes with another is a usage error without it, which names both.

- **`stamp --plan` holds every kind of mark**: a list, `marks`, of stamps, headers and footers, and exhibits with their pieces, put in one save. The
  plan is bounded, and refuses what its schema does not name, as `merge`'s does. The style, the frame and the distances of a mark are the plan's.
- **`--header SLOT=TEXT` and `--footer SLOT=TEXT`** repeat, `SLOT` being `left`, `center` or `right`.
- **A flag for each departure from a default**: `--remove-broken-claims`, `--refuse-replacement`.
- **`bates` is all or nothing**: the files, and the map, take their names once all have succeeded. Where one cannot, those named before it are taken back,
  and the files `--overwrite` had replaced put back.
- **`normalize`** has `--scale only-shrink|fill`, `--move-origin` and `--fold-user-unit` beside `--fit`, `--margins`, `--crop`, `--boxes`, `--pages` and
  `--flatten-rotation`. Lengths are in points. `--crop` takes `N` or `L,T,R,B`, as the reader sees the page, or `box=X0,Y0,X1,Y1` in its own units. In one
  run, boxes come first, then the crop, the user unit, the rotation, the origin, the fit: what is given in the page's units precedes what changes them, and
  the origin follows the rotation, so that the corner at the origin is the one a reader sees.
- **`impose`** has `--margins N`, `--spacing N`, `--borders` and `--keep-upright` beside `--grid`, `--booklet`, `--sheet` and `--order across|down`.

## Added here

What writing the record down brought, beyond the answers given:

1. **One `Stamp` per kind of mark, not one for `PdfMark`.** An exhibit stamp without a piece, or a Bates numbering without a first
   number, would compile and mean nothing. So: `Stamp(document, stamp)`, `Stamp(document, headerFooter)`,
   `Stamp(document, exhibit, pieces)` and `Number(document, numbering, first)`.
2. **The place and the angle are not on every mark**: a header has margins, and only a stamp turns.
3. **`OnPages` takes a selection, as `Take` does**, `OnPages(0..3, 5)`; a text goes through `PdfPageSelection.Parse("1-4,6")`. The
   whole document has a name, `PdfPageSelection.EveryPage`, which a mark's `Pages` starts from.
4. **The fields `{firm}`, `{date}` and `{bates}` are gone.** The firm and the date are text the caller has already;
   `French(firm, date)` writes the date as 29/12/2026. A Bates number is its prefix, its digits and its suffix.
5. **`Stamp(document, exhibit, pieces)` gives back where each piece now is**, `PdfStampedPiece`, since separators move the pages.
   `new PdfPiece(number)` is the whole document, `new PdfPiece(number, pages)` some of its pages.
6. **`Find` gives `PdfPlacedMark`**, an identifier and its pages, and `Remove` how many pages had the mark.
7. **The ranges make a map**, `PdfBatesMap`, written and read as JSON, which a load file and M18's inventory read.
8. **`Draw` writes an artifact**, which assistive technology skips, and a tagged document's report says so: real content needs a
   place in the structure, which M13 gives.
9. **Two verbs renamed**: `WithoutBorders` in place of `LeaveBorders`, which also reads as keeping them; `AsGridReadDown` in
   place of `ReadDown`, which a booklet would have had to refuse.
10. **No blend mode on a mark**: `Drawing` and `Draw` have it, through the canvas.

Decided on 2026-12-29 by the maintainer, as slice 6 opened:

11. **`PdfStampPage` takes a document the caller opened**, `PdfStampPage(document, index, size)`, as `Pages.Insert` does, which stays
    open until the last save. It takes no path and no stream: a stamp would then own files.
12. **`PdfStampSize` is the size of a page or an image in a stamp**, a closed record: `TrueSize`, the default, `Wide(points)`,
    `High(points)` and `FitPage`, the largest that fits the visible page, which an A4 letterhead under a US Letter page needs.
    Proportions are always kept.
13. **`Draw` runs its lambda in each save**, `Draw(document, page, draw, depth)`, since only the save knows which resource names the
    page leaves free: what it throws ends the save, a second save runs it again, and what it uses is still open then. Running it in
    the call would mean recording the canvas.
14. **The report codes of slices 6 and 12 keep their names**: `stamp.drawing-not-tagged`, `geometry.booklet-padded`,
    `geometry.contents-joined`, `geometry.annotations-dropped` and `geometry.structure-dropped`. A page a stamp brings reports
    under the same `geometry.*` codes as one an imposition does.

Decided on 2026-12-30 by the maintainer ([#1334](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1334)):

15. **An annotation that a page fitted to a size shows again is reported**, `PdfOperationCode.AnnotationRevealed`,
    `geometry.annotation-revealed`, one entry an annotation, and left as it is: no option, and no removal.

Decided on 2026-12-30 by the maintainer, after the milestone's review (`docs/reviews/M09.md`):

16. **A page number is a `Header` or a `Footer` artifact in PDF 2.0 too**, never `PageNum`: a slot can hold other words with it. A Bates
    number is `Bates` there.
17. **A link follows its page when the rotation is flattened**, whatever its flags, as viewers show it; other annotations with the
    NoRotate flag keep their appearance upright ([#1383](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1383)).

## Rejected alternatives

- **A plan for marks**, `Analyze` then `Write`, as an assembly has: the document's change set is that plan already, and a second one
  could not be combined with page edits in one save.
- **A service for sets**: the caller has the loop, the names and the errors of its files; the range's `Next` is all it lacks.
- **Geometry as a service, or as one method that takes a closed operation**: page edits are on `document.Pages` since M06, and a
  verb per operation reads better.
- **A null selection for every page**: ADR 70. **Two overloads for each operation**: a dozen members to say the same.
- **Typed fields in a text**, `["Page ", PdfStampField.Page]`: checked by the compiler, longer to write, and the command line needs
  the text form anyway.
- **French by default**: a surprise for whoever does not write French.
- **Removing a broken claim by default, or refusing signed documents by default**: the first loses conformance unasked; the second
  stops on the signed deeds a case file is made of.
- **A signed-document policy on the stamper alone**: turning a page or changing its box touches a signed document as a mark does, and two
  settings could disagree within one save.
- **A value object for the exhibit number with a comparer beside it**: `<` and a sort would compile and be wrong.
- **A prefix the application chooses**: a file stamped by one application would no longer be recognized by another, with the same
  library. **The product's name in `/PieceInfo`**, which needs no registration: it requires a modification date on every
  stamped page, which the caller would have to give (invariant 6).
- **Acrobat's own key beside ours**, so that its menus find our marks: no public document describes its format, and only Acrobat can check it
  ([#1311](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1311)).

## Consequences

- `PdfGraphicsState`'s two opacities change type, and `PdfSaveOptions.AllowInvalidatingSignatures` becomes `Signatures`. No stable release
  has shipped them (ADR 30). A repair keeps its own boolean.
- Two services are added, `IPdfStamper` and `IPdfImposer`, registered as the others are, `ConfigureStamper` and `ConfigureImposer`.
- `IPdfPageCollection` extends `IPdfPageGeometry`: whoever implements the collection has seven members to add.
- M10 draws a barcode in a stamp through `Drawing`; M11 adds a layer to a mark; M13 adds structure to `Draw`; M18 takes
  `PdfExhibitNumber`, its presets in other languages and `PdfBatesMap`. A new kind of mark is a breaking change to a `switch` over
  `PdfMark`, which ADR 70 accepts.
- `docs/milestones/M09.md` is brought in line with this record, which prevails where they differ.
