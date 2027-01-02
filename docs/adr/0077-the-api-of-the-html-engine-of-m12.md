# 77. The API of the HTML engine of M12

Date: 2027-01-01

## Status

Accepted on 2027-01-01 by the maintainer, once its text was read. The shape and most names come from the maintainer's answers of that day, when M12 opened;
what this record adds to them is listed under *Added here*. It holds the frame every sub-milestone shares, and is completed as each opens, with the names that are its own. To be
implemented by M12's slices. Builds on [ADR 8](0008-facade-immutable-options-dependency-injection.md) (the facade),
[ADR 38](0038-the-html-engine-loads-resources-deny-by-default.md) (resources), [ADR 39](0039-forward-references-late-filled-xobjects-and-two-bounded-passes.md)
(forward references), [ADR 64](0064-every-service-is-an-interface-and-an-implementation.md) (services),
[ADR 65](0065-a-value-with-a-rule-of-its-own-is-a-value-object.md) (value objects), [ADR 69](0069-every-options-type-has-a-fluent-builder.md) (fluent
builders), [ADR 70](0070-an-invalid-state-is-not-written.md) (an invalid state is not written) and
[ADR 72](0072-the-text-font-and-generation-api-of-m08.md) (fonts and generation).

## Context

M12's milestone file was written before ADR 64 to 76. It drew `PdfRenderer.Create(options)`, a source with a base address, options that repeat the
generation's, resources under names an application is likely to have too, and a result that carries a `PdfDiagnostics`, whose positions are bytes of a
PDF. M13 to M18, M29 and M31 build on what it ships, and its slices run in parallel sessions: the frame is settled first.

## Decision

**Rendering is a service, asynchronous only.**

```csharp
IPdfRenderer renderer = new PdfRenderer(fonts, o => o
    .LoadResources(r => r.AllowFolder("templates")));

PdfRenderResult result = await renderer.RenderAsync(HtmlSource.FromFile("invoice.html"), output);
```

- `IPdfRenderer`, its source, options, resources and result are in `AdCodicem.Pdf.Abstractions`, namespace `AdCodicem.Pdf.Html`: what asks for a PDF
  depends on no native library. `PdfRenderer`, with AngleSharp, HarfBuzz and later Skia, is in `AdCodicem.Pdf.Html`, which also has `AddPdfRenderer` and
  `ConfigureRenderer`.
- There is no synchronous form: a resource may come from a network or from the caller's own resolver, and would block the thread.
- The font registry is optional, as a generator's is.

**The source is a closed record**, `HtmlSource`:

| Made with | Case | |
|---|---|---|
| `FromText(html)` | `HtmlText` | |
| `FromFile(path)` | `HtmlFile` | Allows nothing but the file itself |
| `FromStream(() => stream)` | `HtmlStream` | Opened once per layout pass |
| `FromSections(head, sections)` | `HtmlSections` | An `IEnumerable<string>` or an `IAsyncEnumerable<string>`; the source whose memory does not grow with the document |

**Resources are allowed by place, and asked for in the order the places were given.**

| Verb of `HtmlResourceOptionsBuilder` | Allows |
|---|---|
| `AllowFolder(path)` | The files under a folder |
| `AllowEmbedded(assembly, prefix)` | The resources of an assembly whose names start so |
| `AllowOrigin(origin)` (M12.5) | A site |
| `AskResolver(resolver)` | What the caller's `IHtmlResourceResolver` answers |

- `data:` addresses are always allowed. `RefuseResources`, the default, allows nothing else.
- **A relative address is looked for in the allowed places, in their order.** No base address is asked for. A document's own folder is a place like another:
  giving the file does not allow it, so that a name put in a template cannot attach the settings file beside it.
- `IHtmlResourceResolver.ResolveAsync(HtmlResourceRequest, CancellationToken)` gives an `HtmlResourceAnswer`, a union of `HtmlResourceContent`,
  `HtmlResourceRefused`, `HtmlResourceMissing` and `HtmlResourceFailed`.

**The options are their own, and take the generation's whole.** `PdfRenderOptions`; `*` marks the default.

| | Verbs |
|---|---|
| Resources | `LoadResources(r => …)` / `RefuseResources`* |
| Styles | `AddStylesheet(css)`, `AddStylesheetFile(path)`: before the document's own |
| Page | `OnPagesOf(size)`, A4*; `KeepMargins(length)`, 2 cm* on each side. The document's `@page` wins |
| Media queries | `AssumeResolution(resolution)`, 300* |
| The file written | `GenerateWith(g => …)`: the `PdfGenerationOptions` of M08, not repeated |
| Report | `KeepFindings(count)` |
| Limits | `Limit(l => …)` / `WithoutLimits`; `ReportLimits`* / `ThrowOnLimit`. `PdfRenderLimits` has a `Cap…` per guard: `CapPages`, `CapBoxDepth`, `CapResourceCount`, … |

**The result says where in the HTML.** `PdfRenderResult` has `PageCount`, `LayoutPasses`, `Resources` — what was asked for and what came — and `Report`, a
`PdfRenderReport` whose `Findings` each have a severity, a code of `PdfDiagnosticCode`, a message, an `HtmlLocation` — the document or the stylesheet, the
line and the column — and a count: what is found again at the same place is counted, not repeated.

**Values with a rule are value objects**, wherever they are met; the last was added when the contract was reviewed:

| Type | Over | Rule | Also taken by |
|---|---|---|---|
| `PdfResolution` | `double` | Dots per inch, above 0 and a million at most | The pages made of images (M07) |
| `PdfMediaType` | `string` | `type/subtype`, with no parameter | Attachments (M06): a malformed one in a file is reported, and read as absent |
| `HtmlResourceOrigin` | `string` | A scheme, a host and a port, no path | |
| `HtmlResourceAddress` | `string` | An absolute URL, or an address relative to a place: not blank, not rooted, never above where it starts | A resolver, which can rely on it |

**What our CSS adds starts with `-adcp-`**, and our attributes with `data-adcp-`: the prefix of what we write in a PDF, `ADCP`. `@supports` answers for
them, and the engine ignores an unknown one as CSS asks, and reports it. It replaces the `-adc-` of the milestone files.

**Each sub-milestone opens with its own names.** What M12.2 to M12.7 add — hyphenation, page counters, batches, parts of an assembly, stamps, the options of
Puppeteer, ASP.NET Core, `html2pdf` — is put to the maintainer when it opens, and recorded here.

**M12.1's own names**, the maintainer's answers of the same day, once the record was accepted:

- `HtmlStylesheet` is `HtmlStylesheetText` or `HtmlStylesheetFile`; `HtmlResourcePlace` is `HtmlFolderPlace`, `HtmlEmbeddedPlace` or `HtmlResolverPlace`.
- `HtmlResourceUse` has a `Request` and an `Outcome`, the union of `HtmlResourceLoaded`, `HtmlResourceRefused`, `HtmlResourceMissing` and `HtmlResourceFailed`.
- `PdfRenderFinding` has `Severity`, `Code`, `Message`, `Location` and `Count`; `HtmlLocation` has `Source`, `Line` and `Column`, the source being the path of a file, `document`, `head`,
  `section 3`, or the address of a stylesheet. The stage of progress is `PdfProgressStage.LayingOut`.
- `limit.pages`, `html.script-ignored`, `attachment.media-type-ignored` and `css.syntax-error`.
- The guards of the document, or of each of its sections, what comes after being left out: `MaxDocumentLength`, 32 M characters or bytes, and `MaxNodes`, 1,000,000 elements and attributes, and as many comments,
  `limit.nodes`, which the length does not bound. Of its CSS: `MaxImportDepth`, 8,
  `limit.import-depth`; `MaxCustomPropertyExpansion`, 65,536, `limit.custom-property-expansion`; `MaxSelectorMatchingSteps`, 50 million, `limit.selector-cost`;
  `MaxSelectorDepth`, 32, `limit.selector-depth`: how deep selectors and rules nest, what is deeper being left out;
  `MaxTotalStylesheetLength`, 8,388,608, `limit.stylesheet-total-length`: the characters of a text, the bytes of what is loaded, which are counted before they are decoded; each stylesheet counts as
  often as it is named or imported, and one that goes past is left out whole. A file of
  200 KB named a thousand times took 4.2 GB within every other guard; the largest framework measured, Tailwind 2 with its dark variants, has 6.1 million.
  Of its text: `MaxShapingStepsPerCharacter`, 2,000, `limit.shaping-cost`, with the verb `CapShapingStepsPerCharacter`, what the layout tables of a font may ask for, for each character:
  four times what the heaviest real font asks for.
  Of its resources, those past a guard being left out whole: `MaxResourceCount`, 1,024; `MaxResourceLength`, 32 MB; `MaxTotalResourceLength`, 512 MB: a report of three hundred photographs needs
  no setting, and what a document can ask for is the application's own.
- `css.selector-unsupported`, `css.property-unsupported`, `css.value-unsupported`, `css.at-rule-unsupported`, `css.invalid-at-computed-value-time`, `css.custom-property-cycle`,
  `resource.refused`, `resource.not-found` and `resource.failed`, each constant named as its code; `text.layout-tables-ignored`, for a font whose
  layout tables are set aside because they drew nothing for a text that shows.
- `HtmlResourceAddress` has `IsAbsolute` and `Names`, the names of the path of a relative one, decoded and held to its rule, which a resolver joins to a folder; an absolute one has none.
- `AddPdfRenderer` draws with the Liberation fonts where the application registered none.
- `PdfRenderOptions.FindingCapacity` and `HtmlResourceOptions.Places`; `HtmlStylesheet.FromText` and `FromFile`; what the cases hold, `Html`, `Css`, `Path`, `Open`, `Encoding`, `Head`, `Sections`, `Prefix`,
  `Resolver`, `Reason` and `Length`; `PdfRenderReport.Empty`, `IsEmpty` and `WriteTo`; `PdfRenderLimits.Unbounded`; the section `Renderer` of the configuration.
- A stream is opened without blocking, the maintainer's answer of 2027-01-02 to the review of M12.1: `FromStream` has a second form that takes a `Func<CancellationToken, Task<Stream>>`, what
  Azure's `OpenReadAsync` and `HttpClient.GetStreamAsync` return. `HtmlStream.Open` is that form alone, and the first form wraps what it is given: one path in the engine, and no case to tell apart.
  It comes with [#1604](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1604).

**M12.2's own names**, the maintainer's answers of the same day:

- Hyphenation is a service, `IPdfHyphenator`, in `AdCodicem.Pdf.Abstractions`; `PdfHyphenator`, its patterns and `AddPdfHyphenator` are the package `AdCodicem.Pdf.Hyphenation`, which depends on the
  abstractions alone. A renderer takes one by its options, `HyphenateWith(hyphenator)` / `HyphenateNothing`; where they name none, `AddPdfRenderer` takes the one the application registered, as it does
  the fonts. Without one, `hyphens: auto` cuts a word at its soft hyphens only.
- `IPdfHyphenator` has `Supports(language)` and `Hyphenate(word, language, positions)`, which writes where the word may be cut and returns how many places there are: none for a language it does not
  know, which the render reports. `PdfHyphenator` has `Languages` besides; its options, `PdfHyphenatorOptions`, hold `Patterns`, each a `PdfHyphenationPatterns`.
- A language takes the nearest patterns: `en` and the territories of the United States the American ones, every other region of English the British. German in its old orthography, `de-1901`, is not
  known: the patterns of 1996 would cut it wrong.
- The package ships seven languages: French, American and British English, German in its 1996 orthography, Spanish, Italian and Dutch. Each file's license, read at a pinned commit, lets an MIT package
  carry it with its notice. `AddPatterns(language, patterns, minimumBefore, minimumAfter)` adds or replaces a language, from a text in TeX's format, which does not say how many letters stay on each
  side: 2 and 2 unless told. A malformed text is refused by a
  `PdfHyphenationPatternsException`, a `FormatException` whose `Line` says where; its length, 4,194,304 characters, and that of a pattern, 63 letters as TeX's, are bounded by constants.
- `PdfRenderOptions.ReservedCounterDigits`, 4, `ReserveCounterDigits(count)`: the width kept for a total known only at the end. A wider one is condensed into it, and reported.
- `PdfRenderLimits.MaxLayoutPasses`, 4, `CapLayoutPasses(count)`: the last pass writes, and the references that did not settle are reported.
- The pages of a document are its own: its `@page` rules win over `PageSize` and `Margins`, which are those of a document that says nothing, and no finding says so.
  `marks` and `bleed` are `css.value-unsupported`, with no option for a printer's sheet.
- `layout.page-adjusted`, a warning, for a page whose rules cannot be followed, which is then another; `layout.break-rule-relaxed`, information, and `layout.monolithic-overflow`, a warning, for
  a page that ends where a rule did not want it, and for what no page is high enough to hold.
- The order of a line is UAX #9's over a copy of each paragraph, with the control characters that `direction`, `unicode-bidi`, `<bdi>`, `<bdo>` and `dir` stand for; none of them is drawn or extracted.
- A form may be drawn before what it shows is known, by a caller without HTML as by the engine: `IPdfDocumentWriter.ReserveForm(box)` gives a `PdfReservedForm`, whose `Form` is drawn as any other and
  which `Fill(draw)` fills once. To fill it twice, or to finish the document with one left unfilled, is an `InvalidOperationException`.
- The pages of a group, those of one invoice among several, are `counter(-adcp-group-pages)`. `counter(pages)` keeps the meaning CSS gives it, the pages of the document.
- `layout.mode-unsupported`, a warning, for a box laid out as a block because its layout is not done; `layout.fixed-element-late`, a warning; `layout.overflow`, information;
  `css.streamed-selector-approximated`, a warning.

**M12.3's own names**, the maintainer's answers of 2027-01-02:

- `PdfRenderLimits.MaxTableColumns`, 10,000, `CapTableColumns(count)`, `limit.table-columns`: what is past it is not shown.
- What a table carries forward shows nothing where there is nothing to carry: `page-end` on its last page, `page-start` on its first. No keyword asks for it. An amount that cannot be read counts for
  zero, which `layout.sum-incomplete`, a warning, reports.
- `-adcp-shrink-to-fit` is `none`, `auto` or a number, the least factor allowed: `auto` is 0.5. What does not fit at that factor overflows, and is reported.

## Added here

Not asked one by one; the maintainer accepted them with this record.

1. `HtmlResourceRequest` has the `Address`, an `HtmlResourceAddress` — relative where no place is named yet, `..` above the root dropped as a browser does —, the `Kind`
   (`Stylesheet`, `Image`, `Font`, `Attachment`) and the `Location` that asks.
2. A place that answers *missing* lets the next one answer; *refused* and *failed* end the search.
3. `HtmlResourceContent` holds a stream the engine closes, and optionally its `PdfMediaType`; `FromBytes` takes bytes already in memory. The engine bounds
   what it reads, whoever gives it.
4. A `<base href>` is honored: relative, it is a folder of the allowed places; absolute, its origin must be allowed.
5. `KeepMargins` has a second form with the four sides, in CSS's order, kept as a `PdfPageMargins`.
6. An `HtmlStream` and an `HtmlFile` are read in the encoding the HTML Standard finds; `FromStream` takes one that overrides it.
7. The output is left open, and written by asynchronous writes alone. A render canceled or refused halfway leaves what was written.
8. `PdfRenderReport` has `Contains(code)`, `Count(code)`, `SuppressedCount` and `ToJson()`, as the report of an operation has; the first two answer for the findings not kept too, as a
   validation's do. An unsupported feature is a
   finding like another, not a list apart.
9. `PdfOperationReport` is not given: a render changes no document.
10. The engine's tests are a project of their own, `tests/AdCodicem.Pdf.Html.Tests`, so that the core's need no native library.

## Rejected alternatives

- **The contract in `AdCodicem.Pdf.Html`**: a project that only asks for a PDF would carry the native libraries. **A package of contracts for HTML alone**: one
  more to publish, for what ADR 64 already has a place for.
- **A synchronous `Render` beside `RenderAsync`**: a web server's thread blocked by the first download.
- **The folder of a file allowed by giving the file**: fewer lines for a first try, and every file beside a template readable by what is put in it.
- **A base address with each source**, as browsers have: asked at each call, and the folder still to allow.
- **The generation's verbs repeated on the render's options**: two places to change at each new option.
- **`PdfOperationReport` for the result**: it places an entry by page and by object, and the line of HTML would be in the message alone.
- **Names without the prefix**, `ResourceRequest`, `ResourceAnswer`: an application is likely to have them.

## Consequences

- M12's file, and those of M13, M17, M18 and M31, are brought to these names and to `-adcp-`.
- `PdfImagePageOptions.FallbackResolution` and `PdfAttachment.MimeType` change type; no stable release has shipped them (ADR 30).
- A template whose images are beside it needs one line, `AllowFolder`, which the first page of the documentation shows.
