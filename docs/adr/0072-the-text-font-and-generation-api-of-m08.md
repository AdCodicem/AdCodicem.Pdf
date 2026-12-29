# 72. The text, font and generation API of M08

Date: 2026-12-28

## Status

Accepted on 2026-12-28 by the maintainer, through the questions put when M08 opened, the names included. To be implemented by
M08's slices. Builds on [ADR 64](0064-every-service-is-an-interface-and-an-implementation.md) (every service is an interface and
an implementation), [ADR 65](0065-a-value-with-a-rule-of-its-own-is-a-value-object.md) (value objects),
[ADR 69](0069-every-options-type-has-a-fluent-builder.md) (fluent builders) and
[ADR 70](0070-an-invalid-state-is-not-written.md) (an invalid state is not written).

Completed on 2026-12-29, after the review of M08 (`docs/reviews/M08.md`, R-29), with the names the maintainer settled while the slices were
written ([#1272](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1272)):

- a page and a form are drawn on alike, through `IPdfCanvas`, which `IPdfPageWriter` extends, and a form by `AddForm(box, form => …)`;
- the generation's builder has `InLanguage` / `WithoutLanguage`;
- `PdfTextFont` is a closed record, `PdfFamilyTextFont` or `PdfStandardTextFont`; `PdfTextPainting`, `PdfTextAlignment` and
  `PdfMissingCharacterPolicy` are enumerations; `PdfPageSize` names the usual sizes.

Amended the same day by the maintainer, once the slices were in: `IPdfDocumentWriter` is disposable; the names, the codes and the
fallback of a standard font that the slices added are accepted (*Added by the slices*, below).

## Context

M08's milestone file was written before those four records. It drew a static `PdfDocumentBuilder.Create(output, options)`, a
`PdfFontRegistryBuilder` that gives a registry with no interface, font families as strings, weights as integers, and a public
reader of content streams. In the meantime a builder has come to mean what builds an options record (ADR 69), an operation a
service (ADR 64), and a value with a rule a value object (ADR 65).

M09's stamps, M10's barcodes, M12's engine, M16's fields and M21's conversion all write through what M08 ships, so its shape is
settled before its slices, which run in parallel sessions, begin.

## Decision

**Generating a document is a service, used in sequence.**

- `IPdfGenerator`, implemented by `PdfGenerator`, is built with a font registry and `PdfGenerationOptions`. `Begin(output)` gives an
  `IPdfDocumentWriter`; `AddPage(size)` an `IPdfPageWriter`; `Finish()` the `PdfOperationReport`.
- **Adding a page finishes the one before**, and finishing the document finishes the last: a caller closes nothing. A page that is
  finished refuses every later call.
- `AddPageAsync` and `FinishAsync` give the finished page to the stream through its asynchronous writes, for an HTTP response.
- **What writes forward is a `Writer`**: `IPdfDocumentWriter`, `IPdfPageWriter`, `PdfContentWriter`, `PdfFormWriter` for a form
  XObject. `Builder` stays for options.

**The font registry is a service of its own**, shared by every service that draws text.

- `IPdfFontRegistry`, implemented by `PdfFontRegistry`, is built with `PdfFontRegistryOptions`, whose builder adds fonts from a
  path, bytes or a stream, and folders. A collection registers every one of its faces. Nothing is scanned unless `AddFolder` asks.
- `Measure(text, style)` is the registry's, so that a caller can lay out before it opens a document.
- It is registered as the other services are, `ConfigureFonts` and `ConfigureGenerator`.

**What names or measures a font, or names a language, is a value object**, in place of a string, an integer or an enumeration:

| Type | Over | Rule | Named values |
|---|---|---|---|
| `PdfFontFamily` | `string` | Not blank, no control character; compared without case | `Serif`, `SansSerif`, `Monospace` |
| `PdfFontWeight` | `int` | 1 to 1000 | The nine of CSS, `Thin` to `Black` |
| `PdfFontWidth` | `double` | A percentage above 0 | The nine of CSS, `UltraCondensed` to `UltraExpanded` |
| `PdfStandardFont` | `string` | One of the 14 | The 14, `Helvetica` to `ZapfDingbats` |
| `PdfScript` | `string` | An ISO 15924 code, four letters | The scripts Unicode's `Script` property names |
| `PdfLanguage` | `string` | A BCP 47 tag, of its form; compared without case | None |

A family is written `(PdfFontFamily)"Inter"`, and a language `(PdfLanguage)"fr-FR"` (decided on 2026-12-29): no member takes a string for
them. Sizes and coordinates stay `double`.

**A line of a face is one value** (decided on 2026-12-29): `PdfFontFace.Underline` and `Strikeout` are a `PdfFontLine?`, a `Position` and a
`Thickness`, null where the face states none.

**Text and color.**

- `PdfTextStyle` is an immutable record with its builder. `PdfColor` is a closed record: `PdfGrayColor`, `PdfRgbColor` and
  `PdfCmykColor`. `PdfRgbColor`, a structure that bookmarks use, becomes one of its cases.
- **A style's font says the face it asks for**: `PdfFamilyTextFont` has the weight, the width, the slope and whether they are
  synthesized, beside its families, and `PdfStandardTextFont` its font alone, whose name says them. `IPdfFontRegistry.Resolve` takes a
  `PdfFamilyTextFont`. (Decided on 2026-12-29: they were the style's, and said nothing of a standard font.)
- A page draws a line, `DrawText(text, x, y, style)`; a block, `DrawText(text, rectangle, style, b => …)`, wrapped at spaces and
  aligned, which gives a `PdfTextFit`, the height used and the text left over; and glyphs already shaped, `DrawGlyphs`, given in a
  `PdfGlyphRun` as one list, `[.. glyphs]` (decided on 2026-12-29: no `params`, a run being what a shaper gives). Neither
  hyphenation nor justification: M12's. Coordinates are points from the bottom left corner, as everywhere in the library.
- `PdfContentWriter` says PDF's operators in words, chained, without an allocation per operator: `Save`, `Transform`,
  `Rectangle`, `Stroke`, `Fill`, `Clip`, `DrawForm`, `Restore`. A call out of place throws `InvalidOperationException`.
- **A form, an image and a font are named by a type of their own** (decided on 2026-12-29): `AddForm` gives a `PdfFormReference`, which
  `DrawForm` takes, `DrawImage` a `PdfImageReference` and `SetFont` a `PdfFontReference`, each written `new PdfFormReference(reference)`
  around the `PdfReference` of an object the caller has. Color spaces, patterns, shadings and property lists stay `PdfReference`.
- **The reader of content streams and the balance analysis stay internal**: M09 and M15, which need them, are in the core.

**Fonts and conformance.**

- **`Helvetica`, `Arial`, `Times` and `Courier` give an embedded face** of the same widths, Liberation, when the caller registered
  none under that name. A standard 14 font, never embedded, is asked for by `UseStandardFont(PdfStandardFont.Helvetica)`, and the
  conformance it costs is reported.
- **A character no face covers is drawn as a visible box**, its text still extractable, and reported by name.
  `RefuseMissingCharacters` makes the call that would draw it throw instead.
- **The conformance target stays internal until M13**, whose claim the library can then hold. M08's tests set it, so that what a
  target changes in the fonts is ready.

The names the maintainer settled:

| Builder | Methods |
|---|---|
| Generation | `WritePdf17` / `WritePdf20`, `DescribedBy(i => …)` / `WithoutInformation`, `SetDocumentId` / `DeriveDocumentId`, `Compress` / `StoreUncompressed`, `DrawMissingCharacters` / `RefuseMissingCharacters` |
| Font registry | `AddFont`, `AddFolder`, `UseForSerif`, `UseForSansSerif`, `UseForMonospace`, `UseForScript`, `EmbedRestrictedFonts` / `RefuseRestrictedFonts`, `Limit(l => …)` / `WithoutLimits`; `AddLiberationFonts` in `AdCodicem.Pdf.Fonts` |
| Font added (`PdfFontOptions`) | `KnownAs`, `OfWeight`, `OfWidth`, `Upright` / `Italic` / `Oblique`, `AsDescribed` |
| Text style | `InFamily`, `UseStandardFont`, `OfSize`, `Regular` / `Bold` / `OfWeight`, `Upright` / `Italic` / `Oblique`, `OfWidth`, `Colored`, `SpaceCharactersBy`, `SpaceWordsBy`, `ScaleHorizontallyTo`, `Filled` / `Outlined` / `Invisible`, `SynthesizeStyles` / `RefuseSynthesis`, `InLanguage` |
| Text block | `AlignLeft` / `AlignCenter` / `AlignRight`, `SpaceLinesBy` |
| Reader limits | `CapFontLength`, `CapCharstringOperations` |

**On a standard font, the verbs take the font of its family that is as asked** (decided on 2026-12-29): `UseStandardFont(Helvetica)`
then `Bold()` is Helvetica-Bold, then `Italic()` or `Oblique()` Helvetica-BoldOblique; `Regular()` and `Upright()` go back, and
`OfWeight` takes regular and bold. What none of the 14 is throws `InvalidOperationException`: another weight or width, a bold or a leaning
font of symbols, a word on synthesis. `UseStandardFont` names the whole font, so it replaces what was said before it. `InFamily` keeps the
weight, the width, the slope and the synthesis of a font of families, and starts from the defaults after a standard one.

**Added by the slices**, and accepted on 2026-12-29:

- **`IPdfDocumentWriter` is an `IDisposable`**: `Dispose` lets go of what a document left unfinished holds, writes nothing and does not
  finish it. It is not an `IAsyncDisposable`, since letting go reads and writes nothing.
- `IPdfFontRegistry.Options` and `.Diagnostics`; `PdfFontRun.IsMissing`, whether no face has the run's characters; the sources of a
  font added, `PdfFontFile`, `PdfFontData` and `PdfFontFolder`.
- The codes `text.fallback-used`, `text.style-synthesized` and `text.shaping-required`.
- **A generator's registry is optional**: given none, it has the 14 standard fonts and Liberation Sans, which the library carries.
- **A character a standard font lacks is drawn with a registered font**, Liberation Sans where none was, embedded and reported under
  `text.fallback-used`.

**`adpdf fonts FILE [--json]`** prints the columns of `pdffonts`, then what our parser made of each embedded program, and ends with
how many fonts the file has and how many are not embedded.

## Rejected alternatives

- **A document written inside a lambda**: `Finish` could not be forgotten, but a second form would be needed for asynchronous
  code, and pages would nest.
- **`Builder` for the writers**, as the milestone file had it: two meanings of one word in one API.
- **Fonts declared in the generator's options**: M09, M12 and M21 would each declare them again, and read the files again.
- **A string overload of `InFamily`** beside the value object: two ways to say one thing, as the `int` indexer of pages was
  (ADR 65).
- **An RGB color alone**: a black text written in RGB, which printers avoid, and a signature to change later.
- **A public reader of content streams**: an API to hold for a need no caller has stated. It can be made public when one does.
- **Drawing scopes as lambdas** in place of `Save` and `Restore`: an allocation wherever the lambda captures.
- **A standard 14 font for its bare name**: the font that silently voids a PDF/A claim would be one name away.
- **Refusing a missing character by default**: one emoji in a free text would fail a document.
- **A box for each character a standard font lacks**, unless a registry was given: a text would be lost for want of a setting.
- **A public conformance target now**: M08 writes neither the identification a claim has in the metadata nor the output intent it needs.

## Consequences

- `PdfRgbColor` changes from a structure to a record. No stable release has shipped it (ADR 30).
- Two services are added, `IPdfGenerator` and `IPdfFontRegistry`. A generator refuses a registry that is not the library's, as a
  service refuses a document it did not open (ADR 64).
- Later milestones add to these types: M13 the conformance target and the structure on `IPdfDocumentWriter`, M16 the form fields.
  Their files, written with the former names, are renamed with this record.
- The set of fonts itself, its sizes, its license and its package are [M08](../milestones/M08.md)'s slice 10, which records them in
  ADR 73.
