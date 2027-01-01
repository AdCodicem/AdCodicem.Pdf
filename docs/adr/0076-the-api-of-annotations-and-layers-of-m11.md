# 76. The API of annotations and layers of M11

Date: 2026-12-31

## Status

Accepted on 2026-12-31 by the maintainer, once its text was read. The shape and most names come from the maintainer's answers of that day, when
M11 opened; what this record adds to them is listed under *Added here*. To be implemented by M11's slices. Builds on
[ADR 64](0064-every-service-is-an-interface-and-an-implementation.md) (services),
[ADR 65](0065-a-value-with-a-rule-of-its-own-is-a-value-object.md) (value objects),
[ADR 69](0069-every-options-type-has-a-fluent-builder.md) (fluent builders),
[ADR 70](0070-an-invalid-state-is-not-written.md) (an invalid state is not written) and
[ADR 74](0074-the-api-of-marks-page-geometry-and-imposition-of-m09.md) (marks), to which it adds a layer and an audience.

Amended the same day, by the maintainer, as the slices were written: points 12 to 15 of *Added here*, the names the first slices needed; then points 16 to 20,
the names of what the next ones write, the color of a free text, the lines a file gives, the lengths and what a certified document keeps; then points 21 to 25,
the names and the codes of removal, flattening and layers, what they do, the name of a layer and the size of a text as value objects, the command line, and the
verbs that take an option back.

## Context

M11's milestone file was written before those records. It drew one family of annotation types to read and to write, a filter and options of each
subtype, a type apart for a stamp that prints and does not show, and changes that returned a report at once. M09 has since made a mark a closed
record that the document's save writes, and M06 has made attachments a collection of the document.

## Decision

**Annotations are read on the document, and changed by a service; the document's save writes the changes.**

```csharp
var annotator = new PdfAnnotator(fonts, o => o.RefuseConformanceLoss());

PdfAnnotation added = annotator.Add(document, 3, PdfHighlight.Over(quads, h => h
    .By("Me Martin").Saying("Clause à revoir").At(date)));
annotator.Reply(document, added, r => r.By("Me Durand").Saying("D'accord"));
annotator.Review(document, added, PdfReviewState.Accepted, r => r.By("Me Durand"));
annotator.Stamp(document, received, a => a.By("Greffe").At(date));   // any PdfStamp of M09

int removed = annotator.Remove(document, f => f.By("Me Martin").Before(date));
int flattened = annotator.Flatten(document, o => o.AsPrinted());
document.Save("out.pdf");
```

| `IPdfAnnotator` | |
|---|---|
| `Add(document, page, annotation)` | Gives the annotation as it will be read |
| `Reply(document, annotation, …)`, `Review(document, annotation, state, …)` | A reply, or a review state, under an annotation the file has or that was just added |
| `Stamp(document, stamp, …)` | A stamp of M09 as an annotation: movable and removable in a viewer, and allowed where a certification forbids changing the pages |
| `Remove(document, annotation)`, `Remove(document, filter)` | How many are taken out |
| `Flatten(document, …)` | How many are drawn into the pages and taken out |
| `DrawMissingAppearances(document, filter)` | How many are given the drawing they lack |

It is built with a font registry, optional as a stamper's is, and `PdfAnnotatorOptions`: `RefuseConformanceLoss`* / `RemoveBrokenClaims`.

**Two closed families: `PdfAnnotation` is what a file says, `PdfAnnotationSpec` is what we write.** A file can say anything, faults included; what we
write is always valid. `PdfX` is written, `PdfXAnnotation` is read, under ISO 32000's names but one: its *Text* is `PdfNote`.

| Written | Made with | Verbs of its own; `*` marks the default |
|---|---|---|
| `PdfHighlight`, `PdfUnderline`, `PdfStrikeOut`, `PdfSquiggly` | `Over(quads)`, `Over(area)` | |
| `PdfNote` | `At(x, y)` | `Showing(icon)`, `Closed`* / `Open` |
| `PdfCaret` | `At(x, y)` | `OfHeight(points)`, `NewParagraph` / `WithoutSymbol`* |
| `PdfFreeText` | `In(area, text)` | `StyledAs`, `AlignedLeft`* and the others, `Framed` / `Unframed`, `Plain`* / `PointingAt(tip, …)` / `Typewritten`; the callout `EndedBy(ending)`, `Colored(color)` |
| `PdfSquare`, `PdfCircle` | `In(area)` | `Outlined(width)`, `Solid`* / `Dashed(on, off)`, `Unfilled`* / `Filled(color)` |
| `PdfLine` | `Between(start, end)` | These, `StartingIn(ending)`, `EndingIn(ending)`, `Uncaptioned`* / `Captioned(text)`, `WithoutLeaders`* / `WithLeaders(length)` |
| `PdfPolygon`, `PdfPolyline` | `Through(points)` | As `PdfSquare`, and the endings for a polyline |
| `PdfInk` | `Along(strokes)` | `Outlined(width)` |
| `PdfLink` | `Over(quads, target)`, `In(area, target)` | `Unframed`* / `Framed(width, color)` |

- **The geometry is asked first**: an annotation with no place cannot be written. Each has `ToBuilder`.
- **Every one takes** `KnownAs(name)`, `Saying(text)`, `At(date)`, `Colored(color)`, `Unlocked`* / `Locked`, `InLayer(name)`, and `EverywhereAlike`* /
  `OnlyWhenPrinted` / `OnlyOnScreen`; all but a link take `By(author)`, `About(subject)` and `Faded(opacity)` as well. A free text
  has no `Colored` (point 17).
- **No date and no name comes from a clock or from chance**: a date not given is left out, a name not given is derived from the page, the subtype and
  the content.
- **Every one is written with its appearance**, so that each viewer draws the same.

| Read | |
|---|---|
| `PdfAnnotation` | `Page`, `Subtype`, `Area`, `Name`, `Contents`, `Modified`, `Color`, `Flags`, `Layer`, `HasAppearance` |
| `PdfMarkupAnnotation`, closed, under it | `Author`, `Subject`, `Created`, `Opacity`, `RichText`, `Parent` and how it is tied to it, `State` |
| Its cases | `PdfHighlightAnnotation` and the others of the table above, `PdfStampAnnotation`, `PdfFileAttachmentAnnotation`, `PdfRedactAnnotation` |
| The other cases | `PdfLinkAnnotation`, `PdfPopupAnnotation`, `PdfWidgetAnnotation`, `PdfWatermarkAnnotation`, and `PdfOtherAnnotation` for every other subtype, known or not |

`document.Annotations` reads them page after page, never all at once; `OnPage(page)` gives those of one; `ToJson` and `WriteJson` list them.

**Removing.** `PdfAnnotationFilter` has `OnPages`, `OfSubtype`, `By`, `Before`, `After` and `Matching(predicate)`, all of which must hold.

- **The replies and the popup go with what they answer**, whoever wrote them, and the report counts them (`annotate.replies-removed`).
- A link is taken only when `OfSubtype` names it. A form field never is: asked for, it is refused until M16.

**Flattening** draws the annotation into the page and takes it out.

| `PdfFlattenOptions` | |
|---|---|
| `Everything`* / `AsPrinted` / `AsShown` | What is seen somewhere, on paper, or on a screen |
| `EveryAnnotation`* / `Only(filter)` | |
| `KeepLayers`* / `ApplyLayers` | What is in a layer stays in it, or is drawn or dropped as the layer is shown |
| `DrawMissingAppearances`* / `LeaveMissingAppearances` | |

Links and form fields stay as they are. What is lost, a note's text or a thread, is reported and never refused.

**Layers are the document's**, as attachments are.

```csharp
foreach (PdfLayer layer in document.Layers) { … }
bool shown = document.Layers.VisibilityFor(PdfLayerEvent.Print).Shows(layer);

document.Layers.Add("Mentions", l => l.PrintedOnly());
document.Layers.Remove(layer);                    // and what it shows
document.Layers.Flatten(PdfLayerEvent.View);      // what is shown stays, the rest goes
```

| `IPdfLayerCollection` | |
|---|---|
| `Default`, `Configurations` | `PdfLayerConfiguration`: its name, the layers it shows and locks, its radio groups, a viewer's panel |
| `VisibilityFor(event)`, with a configuration and a context | `PdfLayerVisibility`: `Shows(layer)`, `Shows(condition)`. The context is a zoom, a language, a user |
| `Add(name, …)` | `Everywhere`* / `PrintedOnly` / `ShownOnly`, `Visible`* / `Hidden`, `Unlocked`* / `Locked`, `ListedInPanel`* / `LeftOutOfPanel` |
| `Remove(layer)` | The layer and all it holds |
| `Flatten(event)`, `Flatten(layer, event)` | What the event shows becomes ordinary content, the rest is taken out |
| `RemoveUnused()` | The layers nothing is in |

`PdfLayerCondition` says what a content waits on: its layers and the rule that joins them. A visibility expression is evaluated, never given as a
tree: a file may write one that holds itself.

**A mark can be in a layer, and be printed only.** Both are options of every mark, `PdfStamp`, `PdfHeaderFooter`, `PdfExhibitStamp` and
`PdfBatesNumbering`.

- `InLayer("Mentions")` names the layer, so that one mark serves several documents. The layer is created, shown everywhere, where there is none; where
  several have the name, the first is taken and the report says so (`optional-content.name-ambiguous`).
- `OnlyWhenPrinted`, `OnlyOnScreen`, `EverywhereAlike`*. The library chooses the form, an annotation or a layer, from what the document claims.
  PDF/A allows neither: the mark is refused, unless `RemoveBrokenClaims`.

**One type for where a bookmark and a link lead.** `PdfOutlineTarget` is renamed `PdfLinkTarget`.

**A file pinned on a page is drawn**: `Attachments.Add(page, area, spec, icon)`, a push pin by default, placed in a tagged document's structure.

**Seven value objects.** All but the first are names ISO 32000 lists without closing the list: the known ones are given, and any other is read.

| Type | Known values |
|---|---|
| `PdfAnnotationName` | None: not empty, no control character, no lone surrogate |
| `PdfAnnotationSubtype` | Those of ISO 32000-2, table 171 |
| `PdfNoteIcon` | `Note`, `Comment`, `Key`, `Help`, `NewParagraph`, `Paragraph`, `Insert` |
| `PdfAttachmentIcon` | `PushPin`, `Paperclip`, `Graph`, `Tag` |
| `PdfStampName` | The fourteen of table 184, `Approved` and `Draft` among them |
| `PdfReviewState` | `Accepted`, `Rejected`, `Cancelled`, `Completed`, `None`, `Marked`, `Unmarked` |
| `PdfLineEnding` | The ten of table 179 |

`PdfPoint` and `PdfQuad` are structures. An author and a subject stay text: they have no rule. A layer's name has one (point 23).

**The command line.**

```text
adpdf annotations FILE list [--json]
adpdf annotations FILE add NOTES.json -o OUT
adpdf annotations FILE remove [--type T] [--by AUTHOR] [--before DATE] [--after DATE] [--pages P] -o OUT
adpdf layers FILE list [--json] | remove NAME -o OUT
adpdf flatten FILE [--as everything|printed|shown] [--type T] [--by AUTHOR] [--pages P] [--layers] -o OUT
adpdf stamp FILE … [--print-only | --screen-only] [--layer NAME] [--as-annotation [--by AUTHOR]] -o OUT
```

What `list --json` writes, `add` reads: `page`, `type`, the geometry, `by`, `saying`, `at`, `replies`. What only a file can say is left out and
reported.

## Added here

1. **`PdfAnnotationSpec` and `PdfAnnotation` are closed, `PdfMarkupAnnotation` included**: a subtype added to a stable release is a major change, but for
   what `PdfOtherAnnotation` holds until then.
2. **`Before` and `After` compare the date of the last change**, or of the creation where there is none. An annotation with no date is not taken.
3. **A stamp put as an annotation is found by `document.Annotations`**, not by `IPdfStamper.Find`. A stamp asked under the page is refused: an
   annotation is always over it.
4. **A free text that does not fit is drawn as far as it does**, and reported (`annotate.text-cut`); the annotation holds it whole.
5. **A reply with no text is refused**, as a stamp with no line is.
6. **A color not given**: yellow for a highlight and a note, red for the others, none for a link.
7. **`Remove` of a file pinned on a page takes the file with it**, and reports it (`annotate.attachment-removed`).
8. **An imposition can flatten first**: `PdfImpositionOptions` gains `DropAnnotations`* / `FlattenAnnotations`, as printed.
9. **Codes** are under `annotate.*`, `flatten.*` and `optional-content.*`; the validation rules under `annotation.*` and `layer.*`.
10. **In a tagged document, what is added is placed in its structure, and what is removed or flattened leaves it**, without being asked: at the end of the
    page's last element, which is reported (`annotate.tag-appended`), until M13 names elements.
11. **Signed documents** follow ADR 74: the save refuses what a signature forbids, unless it is told otherwise.
12. **Annotations, the names of the frame**: written, `PdfMarkupAnnotationSpec` for what a reader answers and `PdfTextMarkup` for the four that mark a text, whose spec has
    `Date`, `IsLocked`, `Layer` and `Visibility`; read, `PdfTextMarkupAnnotation` and `PdfShapeAnnotation` between `PdfMarkupAnnotation` and its cases, `Id`,
    `PdfAnnotationFlags`, `PdfAnnotationParent` and `PdfAnnotationRelation`. The service is registered by `AddPdfAnnotator` or `ConfigureAnnotator`, from the section
    `Annotator`. `PdfLineEnding` names the reversed arrows `OpenArrowReversed` and `ClosedArrowReversed`; what a file writes wrongly is reported as
    `annotation.entry-ignored`.
13. **Layers, all that a file says of one is public**: `PdfLayer.Usage` is a `PdfLayerUsage`, with its `PdfLayerCreator`, `PdfLayerLanguage`, `PdfLayerZoomRange`,
    `PdfLayerPageElement` and `PdfLayerAudience`. `PdfLayerCondition.Rule` is a `PdfLayerRule`. `PdfLayerContext` has a builder. A viewer's panel is a list of `PdfLayerPanelItem`,
    closed: `PdfLayerPanelLayer` and `PdfLayerPanelTitle`, each with its level. Three more value objects: `PdfLayerIntent`, `PdfLayerContentKind` and `PdfLayerPrintKind`. Two more
    codes: `layer.expression-ignored` and `layer.radio-group-conflict`.
14. **One enumeration for where something shows**, `PdfVisibility`, for marks and annotations alike: `EverywhereAlike`, `OnlyWhenPrinted`, `OnlyOnScreen`.
15. **`PdfMagnification`, a value object**, wherever a zoom is read or given: a destination, a bookmark, a layer's range, the context. It is above 0; what a file writes as 0 keeps
    the viewer's, and is read as none. A builder's verb takes the number, as ADR 74 says.
16. **What is written, the names of the next slices** (2026-12-31):

    | Type | Names |
    |---|---|
    | `PdfReply`, what a reply and a review are written with | `By`, `About`, `Saying`, `At`, `KnownAs` |
    | `PdfStampAnnotationOptions` | The same, `Unlocked`* / `Locked`, and `Meaning(name)`, the `PdfStampName` the stamp stands for |
    | `PdfShape`, over all that is drawn with a line | `LineWidth`; the verb `Outlined(width)` |
    | `PdfShapeAnnotation`, as it is read | `LineWidth`, null where no line is drawn: the file gives a width of 0 |
    | `PdfFilledShape`, over all of them but `PdfInk` | `Fill`, `LineStyle`: `PdfLineStyle.Solid`* or `PdfLineStyle.Dashed(on, off)` |
    | `PdfLine` | `StartEnding`, `EndEnding`, `LeaderLength`; the verbs `Uncaptioned` and `WithoutLeaders` |
    | `PdfPolyline` | `StartEnding`, `EndEnding` |
    | `PdfFreeTextKind` | `PdfPlainFreeText`, `PdfCalloutFreeText`, `PdfTypewrittenFreeText` |

    The default colors of point 6 are confirmed for the marks of a text: yellow for a highlight, red for the three others.
17. **A free text has no color but its letters'** (2026-12-31), `StyledAs(s => s.Colored(red))`. The line of a callout is colored with the callout, red by
    default: `PointingAt(tip, c => c.EndedBy(PdfLineEnding.OpenArrow).Colored(red))`, by a builder of its own.
18. **What a file does not give is null, once** (2026-12-31): `PdfFreeTextAnnotation.Callout` is a `PdfCallout`, its `Points` and `Ending`, and `PdfLineAnnotation.Ends` a
    `PdfLineEnds`, `Start`, `StartEnding`, `End` and `EndEnding`. The JSON ends with `"isComplete": false` where a limit of the reader may have kept annotations
    out of the list, known once they are written, and says nothing otherwise.
19. **`PdfLength`, a value object** (2026-12-31), wherever something drawn has a length: the `LineWidth` of a shape, written or read, the width of a link's frame, the
    height of a caret, `On` and `Off` of a dashed line, and M09's `PdfWideStampSize.Width` and `PdfHighStampSize.Height`. It is above 0 as it is written and a billion
    points at most, the farthest an annotation is placed. The verbs take the number, as ADR 74 says. A page's size and a rectangle keep their own rules; a leader's
    length stays a number, which has a sign and is 0 for none. A line's width a file gives as 0 is read as none.
20. **A certified document that allows annotations keeps its structure and its certification** (2026-12-31): an annotation put in one is not tagged, and
    `annotate.tag-omitted` says so.
21. **Removal, flattening and layers, the names the last slices needed** (2026-12-31):

    | Type | Names |
    |---|---|
    | `PdfAnnotationFilterBuilder`, the verbs that take a condition back | `OnEveryPage`, `OfAnySubtype`, `ByAnyone`, `AtAnyTime`, `WithoutCondition` |
    | `PdfFlattenOptions` | `Mode`, a `PdfFlattenMode`: `Everything`*, `AsPrinted`, `AsShown`; `Filter`, `DrawsMissingAppearances`, `KeepsLayers` |
    | `PdfLayerOptions` | `IsVisible`, `IsLocked`, `IsListedInPanel`, `Visibility` |
    | What is written | `PdfColoredAnnotationSpec`, over what has a color; `PdfLinkFrame`, a width and a color; `PdfCalloutFreeTextBuilder` |

    And the codes that say what they did, beside those named above: `annotate.reference-dropped`, `annotate.tag-kept`, `annotate.conformance-claim-removed`,
    `annotate.appearance-not-drawn` and `annotate.appearance-approximated`; the five of `flatten.*`; and those of `optional-content.*`, one for each thing a layer
    taken out leaves guessed, widened, joined or unreadable. The reference of the codes says what each one means.
22. **What they do where several answers were possible** (2026-12-31). Nothing goes in silence: each case is refused, or reported.
    - A filter that names links or form fields is refused by `Flatten`, which leaves both as they are.
    - An annotation seen nowhere is left where it is by `Everything`, and reported.
    - With `ApplyLayers`, an annotation in a layer that is not shown goes with it, and is reported.
    - `Layers.Add` refuses a name the document has. The layers the library makes by itself are named *Printed only* and *On screen only*.
    - A file pinned on a page that took the place of another goes with its annotation, and the other does not come back: the result is the same before and after a save.
    - A merge unites the intents of the documents' configurations, which can hide a layer its own document shows. The bytes are not changed for it: each such layer is
      reported, `optional-content.merge-conflict`, with whether it is hidden on the screen, on paper or both. A condition on several layers, which may change with no
      layer's own state changing, is not compared, and the documentation says so.
    - A layer is added where the document's configuration considers none (an empty `/Intent`): both are given an intent of the library's, `ADCP_Layer`, so that the new
      one has an effect and the others stay ignored.
23. **Two more values with a rule** (2026-12-31). `PdfLayerName`, not empty and without a lone surrogate, is the `Layer` of a mark and of an annotation we write; the
    layer of a file, which may have any name or none, stays a text, and `InLayer` and `Layers.Add` take one. `PdfTextStyle.Size` is a `PdfLength`, and `OfSize` takes
    the number. `PdfGraphicsState.LineWidth` stays a number: 0 is the thinnest line there.
24. **The command line** (2026-12-31). `annotations remove` and `flatten` take `--type` and `--by`, each given again for another, and `--pages`; `remove` takes `--before` and
    `--after` as well, both strict, a day starting at midnight UTC. Taking nothing is a success, the file is written, and a kind or an author no annotation has is named
    on the standard error. `flatten --layers` flattens the annotations and the layers; with it, as with `layers remove`, the exit code is 5 where a layer stays. In JSON:
    `flattened`, `removed` and `layers`, with its `before`, `after` and `annotationsRemoved`; in a plan of stamps, `layer` and `visibility`, one of
    `everywhereAlike`, `onlyWhenPrinted` and `onlyOnScreen`.
25. **What may be left out has a verb that takes it back** (2026-12-31), as ADR 69 asks: `WithoutName`, `WithoutContents`, `WithoutDate` and `WithoutLayer` for every
    annotation, `WithoutAuthor` and `WithoutSubject` for those a reader answers, `WithoutMeaning` for a stamp put as one, and `WithoutLayer` for every mark. An answer
    has the same, but for the layer.
26. **What a removal or a flattening leaves** (2027-01-01):
    - An answer goes with what it answers whatever its kind, but a link or a form field.
    - Flattening does not apply a redaction: it is drawn, and reported under `flatten.contents-lost`, since what it marks is still in the document.
    - With `ApplyLayers`, the layer of the appearance decides as the annotation's does.
    - A stamp put as an annotation in a tagged document is described by its words, "Stamp: REÇU", and by "Stamp" where it shows none. A description the library writes by
      default is no text someone wrote: it gives no `/Alt`, and is not reported lost.
    - Flattened in a tagged document, a picture keeps what was said of it as the `/Alt` of its element, where the element holds it alone; words shown are read themselves.

## Rejected

- **One family to read and write.** A highlight read from a file may have no quads, and one written may not: each property would be nullable for the one
  and required for the other.
- **Changes on `document.Annotations`.** Drawing an appearance takes fonts and a policy on conformance, which a document does not have.
- **A service for layers.** It would have nothing to be built with.
- **A type for a print-only stamp.** A footer or a Bates number can be asked for on paper alone as well.
- **A layer given to a mark as `PdfLayer`.** It belongs to one document, where a mark serves many.
- **Enumerations for icons, endings and states.** A name outside the list would be lost.

## What would reopen it

- M15's text search, if quads turn out to be asked for otherwise than as `PdfQuad`.
- M16's form fields, if flattening them needs more than an option here.

## Consequences

- `PdfOutlineTarget` disappears: code written against a preview is changed, which ADR 30 allows.
- M13 tags what is annotated in generated documents with the same types; M16 maps XFDF to them; M19 writes redactions; M21 calls
  `DrawMissingAppearances`.
