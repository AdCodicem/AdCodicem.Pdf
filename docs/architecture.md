# Architecture

A reference document. Load it when touching a boundary between layers or introducing a component. The
day-to-day frame is `CLAUDE.md`.

## 1. Overview

Two paths cross the library, and they share one object model and one writer:

```
HTML ─▶ parse ─▶ CSS cascade ─▶ box tree ─▶ layout ─▶ pagination ─┐
                                                                  ├─▶ PDF object model ─▶ writer ─▶ bytes
existing PDF ─▶ lexer ─▶ xref ─▶ lazy objects ─▶ manipulation ────┘
```

The meeting point is deliberate: "add an HTML page to an existing PDF" is not a special case, it is the
ordinary composition of the two paths.

## 2. Package split

| Package | Role | Dependencies | Milestone |
|---|---|---|---|
| `AdCodicem.Pdf.Abstractions` | The core's contracts ([ADR 64](adr/0064-every-service-is-an-interface-and-an-implementation.md)): the service interfaces, `IPdfDocument` and the interfaces of the revisions and the repair plan, the object model, the options, results, reports, diagnostics and exceptions, `ValidationProfile` as a descriptor, the value objects (page index and rotation, PDF version) | `AdCodicem.ValueObjects.Abstractions` ([ADR 65](adr/0065-a-value-with-a-rule-of-its-own-is-a-value-object.md)) | from M06 |
| `AdCodicem.Pdf` | The implementation: reader, writer, revisions, pages, fonts, logical structure, security (password handler, AES-GCM), CCITT decoding, OCR text layer, redaction, validation rules and the structural profile's, repair, the services and their registration | `AdCodicem.Pdf.Abstractions`, exactly its own version; `AdCodicem.ValueObjects.Abstractions` | M01 onwards |
| `AdCodicem.Pdf.Tool` | The command-line tool: a `dotnet tool` and a Native AOT binary | `AdCodicem.Pdf` and the satellites it drives | from M06 |
| `AdCodicem.Pdf.Fonts` | The OFL set — Liberation Sans, Serif and Mono, four styles each —, the release's files compressed with Brotli, and `AddLiberationFonts()`, referenced by `AdCodicem.Pdf.Html`; the core carries Liberation Sans regular itself, so that it can stamp a PDF/A document alone ([ADR 73](adr/0073-the-liberation-fonts-in-a-package-and-one-in-the-core.md)) | `AdCodicem.Pdf.Abstractions` | M08 |
| `AdCodicem.Pdf.Barcodes` | QR, Data Matrix, Code 128, PDF417, EAN and UPC as vectors, GS1 data, the SEPA transfer and the Swiss QR-bill ([ADR 75](adr/0075-the-barcode-and-payment-code-api-of-m10.md)) | `AdCodicem.Pdf.Abstractions` | M10 |
| `AdCodicem.Pdf.Html` | HTML parsing, CSS engine, layout, painting to PDF | AngleSharp, HarfBuzzSharp; SkiaSharp once it decodes images | M12 |
| `AdCodicem.Pdf.Hyphenation` | Where words may be cut, by Liang's algorithm over the patterns of seven languages, reviewed license by license, and those the caller gives: `PdfHyphenator`, behind the contract `IPdfHyphenator` the engine reads ([ADR 77](adr/0077-the-api-of-the-html-engine-of-m12.md)) | `AdCodicem.Pdf.Abstractions` | M12.2 |
| `AdCodicem.Pdf.AspNetCore` | DI registration, `IResult`, MVC integration | `AdCodicem.Pdf.Html` | M12 |
| `AdCodicem.Pdf.FacturX` | Factur-X and ZUGFeRD: embedding, extraction, validation, the invoice model | `AdCodicem.Pdf`, `AdCodicem.Pdf.Html` for renditions | M14 |
| `AdCodicem.Pdf.CaseFile` | The case-file model, inventories, court-portal presets, e-mail to PDF | `AdCodicem.Pdf`, `AdCodicem.Pdf.Html` | M18 |
| `AdCodicem.Pdf.Conformance` | PDF/A and PDF/UA profiles for the core's validation engine | `AdCodicem.Pdf` | M20 |
| `AdCodicem.Pdf.Imaging` | JBIG2, JPEG 2000 and JPEG decoders; lossless CCITT G4 and JBIG2 encoders (ADR 42) | `AdCodicem.Pdf` | M22 |
| `AdCodicem.Pdf.Compare` | Text and visual comparison, zone templates | `AdCodicem.Pdf` | M24 |
| `AdCodicem.Pdf.Rendering` | PDF → image rasterization | SkiaSharp, `AdCodicem.Pdf.Imaging` | M25 |
| `AdCodicem.Pdf.Signing` | PAdES signing, long-term validation and signature validation, the public-key security handler (ADR 41) | `AdCodicem.Pdf`, `System.Security.Cryptography.Pkcs` | M26, M27 |
| `AdCodicem.Pdf.Docx` | DOCX to HTML for the HTML engine | `AdCodicem.Pdf.Html`, `DocumentFormat.OpenXml` | M31 |

One more is named by its milestone without a package identifier yet: the color-management engine of print
production (M29).

The rule: **the core depends on nothing**, but the 95 KB of runtime contracts its value objects call
([ADR 65](adr/0065-a-value-with-a-rule-of-its-own-is-a-value-object.md)). That is what guarantees its Native AOT compatibility, its
memory profile and its reuse on a server as much as in a serverless function. Any temptation to let Skia,
AngleSharp or a native dependency into it is a sign the split is wrong.

The command-line tool, `AdCodicem.Pdf.Tool`, sits above the core: a .NET tool installing
`adpdf`, Native AOT on the platforms `pack-native.yml` packs, with trimming and AOT warnings as errors, and
framework-dependent elsewhere (ADR 66). Each verb is
an `IToolCommand` over the services (`docs/website/docs/reference/tool` lists the verbs), read by
an argument parser of its own, which kept the binary 0.7 MB smaller than System.CommandLine (M06). Every verb writes text
or, with `--json`, a document under a schema published with the site (`docs/website/static/schemas`), and ends with a
code of one table shared by every verb (`ToolExitCode`). It opens no socket, sends no telemetry, and writes no clock
reading into its outputs.

`AdCodicem.Pdf.Barcodes` sees of the core its contracts alone, and draws through `IPdfCanvas`:

```
Encoding/       The encoders, pure functions of a content and options to bars or modules, and Reed–Solomon. Nothing of PDF.
Gs1/            GS1 data, checked against the table generated from GS1's Barcode Syntax Dictionary.
Drawing/        The styles, and the painters that turn a code into one path of rectangles.
Payments/       The SEPA transfer and the Swiss QR-bill: values, rules, payloads, and the slip.
Marks/          Codes on M09's stamps, exhibit stamps and Bates numbers.
Specification/  A code and its size read from a line of text.
```

## 3. The core, `AdCodicem.Pdf`

The core is two assemblies, one namespace tree (ADR 64): `AdCodicem.Pdf.Abstractions` holds what a caller names — the
service interfaces, `IPdfDocument`, the object model, the options, the reports and the diagnostics —, and `AdCodicem.Pdf`
what does the work. The abstractions show their internals to the implementation, which depends on exactly their
version; a type keeps its namespace whichever assembly holds it, and the tree below is the two together.

```
Objects/      COS object model: PdfName, PdfInteger, PdfReal, PdfString, PdfArray, PdfDictionary,
              PdfStream, PdfReference. Immutable where it can be, interned for names.
IO/           PdfLexer (tokens), PdfObjectParser (objects), Filters/ (Flate with predictors, LZW,
              ASCII85, ASCIIHex, RunLength, DCT and JPX passed through), XRef/ (classic tables,
              cross-reference streams, object streams, the /Prev chain, rebuilding),
              PdfWriter (forward-only output).
Documents/    IPdfReader and PdfReader (open), PdfDocument (save), PdfReaderOptions and PdfReaderLimits, PdfPage,
              PdfPageCollection, attribute inheritance, cross-document deep copy, assembly; PdfResourceUsage, which
              finds the resources a page copied uses by the names its content may be read to hold (M07). IPdfGenerator and
              PdfGenerator, whose document writer gives the output each page as it finishes; a page and a form are drawn
              on alike, through IPdfCanvas (M08). IPdfStamper and PdfStamper, whose marks wait in the change set, kept by
              page (PageEdit), and are put around a page's content by either save as it writes the page (PageEditWriter,
              M09).
Annotations/  IPdfAnnotator and PdfAnnotator, and the document's annotations read as values, page after page (M11). A kind of
              annotation has a record to write, its builder, a record read, and an arm in AnnotationDraft.Of, which gives
              its own entries and its appearance: drawn as it is added, or by the save where it has text
              (PendingAppearance), so that a font is embedded once.
Fonts/        The standard 14 fonts: metrics, encodings and glyph list, generated from Adobe's files by
              tools/ and committed (ADR 44), and the simple Type1 dictionaries that name them (M08). Registry/ holds
              what PdfFontRegistry reads of the fonts an application gives, and chooses a face for each cluster of a text by the
              style's families, the script and the order given, from what each face states and covers (M08). TrueType and OpenType parsing, metrics, subsetting, Type0/CIDFontType2 embedding,
              the ToUnicode CMap, the font registry and family resolution.
Content/      PdfContentWriter, whose state machine lets through only what reads back as it was said, PdfFormWriter and
              the resource scope that names what they draw (M08), in the abstractions, since a page's writer hands one
              out. Internal, in the core: PdfContentReader, operators and operands over a page's streams joined into
              one sequence (PdfContentSequence); PdfContentBalance, what that sequence leaves open or takes from before
              it; PdfContentNames, every name any reader may find in it. SimpleText, the core's own path from a text to a
              page, a glyph a character. The interpreter of extraction (M15).
Layers/       Optional content (M11): IPdfLayerCollection, a document's layers, its configurations and what each shows for
              an event. LayerReader reads the groups and what a content waits on, LayerConfigurationReader the
              configurations; the evaluator is in the abstractions, on values alone, an expression a flat list there.
              Removing and flattening are one operation, the state of some layers fixed (LayerEdits): LayerReduction works
              each condition out again, LayerContents goes through what pages draw, and PdfContentEditor, the marked-content
              filter M19 extends, says what to cut from a content as a PdfContentPatch, applied as the save streams it.
Structure/    The logical structure tree (tagged PDF), marked content, the parent tree.
Security/     RC4 and AES decryption and encryption, permissions; MD5, RC4 and AES managed wherever
              the platform lacks them, browser WebAssembly first (ADR 41).
Diagnostics/  PdfDiagnostics: anomalies, repairs, guards reached, conformance losses; PdfException
              and its typed subclasses.
Validation/   IPdfValidator and PdfValidator, the rule engine and the structural profile: findings with stable rule
              identifiers, a severity, a location and a remedy hint (ADR 36, severities ADR 45). The
              structural rules read the reader's internals: what it recorded of the file's structure,
              the file's own index, whether an object the index holds could be produced, and, per
              object read, whether endobj follows it and whether a limit cut it. The reader also
              records what it found of a stream whose declared length the file did not confirm, for
              the stream slice's length rule — only such streams, so a sound file records nothing. The
              page tree and the objects the trailer reaches are walked once per validation, and the
              walk of the page tree is the one M06's page API is to build on. Arlington/ holds the
              object-shape tables, generated from the Arlington PDF Model by tools/AdCodicem.Pdf.Arlington
              and committed (ADR 44): static data, read by the walk that types each object reached. The
              PDF/A and PDF/UA profiles are the Conformance satellite's.
Repair/       IPdfRepairer and PdfRepairer, the decision layer between the reader's recovery, the
              structural findings and the writer (ADR 62): Analyze turns each finding into a remedy or
              the reason it is left alone, an immutable plan; Apply makes the plan's edits in the
              document's change set for the time of a save, conservative (an incremental update that
              keeps every signed revision) or a full rewrite, takes them back after it, and reports
              what was changed and what was lost.
DependencyInjection/
              The registration of the services for Microsoft.Extensions.DependencyInjection (ADR 64), whose
              abstractions .NET 11's shared framework holds: singletons built with immutable options, which
              the library's own binder sets from configuration, without reflection.
```

Diagnostics and findings answer different questions. A diagnostic is the reader's account of what it did
to read a file — a repair, a guard reached; a finding is the validator's verdict on the file. They have
separate types, separate severity scales, and vocabularies that never share a code.

### 3.1 The read path

1. **Indexing** — read the tail of the file (`startxref`), follow the `/Prev` chain, and build a map from
   object number to either a byte offset or a position inside an object stream. Only that map lives in
   memory: 40 bytes per object, up to about 80 when a rebuild grew it or about 96 for numbers spread far apart, and up to
   160 where the newest `/Size` numbers more objects than the sections give, whatever the objects weigh; a number finds its entry in a slot, or past the slots in a map hashed through the process's seed,
   which no number a file chooses can slow ([ADR 52](adr/0052-tables-keyed-by-numbers-are-dense-or-seeded.md)). Indexing also records what the file's
   own structure looked like — its header, what `startxref` gave, each section and its trailer as written —,
   a record per section and nothing per object, for the validation rules to judge the file as written — and for the
   revision history (M04): each section's place, kind and trailer, where a cross-reference stream's data ends, and, for an
   index rebuilt as the document opens, where the trailers its scan met lie. `PdfDocument.GetRevisions` groups those records
   into revisions on first use and reads, for each, a window past its last-written section, where its `%%EOF` lies
   (`RevisionHistoryReader`); opening reads nothing more for it. A revision opens as a read-only `PdfDocument` over
   `RevisionSource`, the document's source cut at the revision's end and shared, not owned: the view's reader indexes it
   as any file, from its own tail's `startxref`, from its newest section where its tail holds none of its own, or by a
   rebuild where that section's start is unknown. `PdfRevisionHistory.Compare` opens two such views and reads only the
   numbers whose entries differ between their indexes, compared by `PdfObjectComparer` without recursion.
2. **Repair** — if `startxref` is wrong, the table missing, or an offset does not point at the object it
   claims, fall back to scanning the whole file for `N G obj` headers and taking in the object streams among them,
   keeping the definition of each number the file writes last — an object stream's members counting where the stream
   lies, a later one that holds no value leaving the one before it —, a direct one under the generation its header gives and a member under generation 0, and saying once, as `object.redefined`, how many it met of numbers already found. A trailer whose `/Root` leads to no catalog does not discard a sound index: the catalog is looked
   for among the indexed objects first. Every repair is recorded in the diagnostics, and the index the chain
   gave is copied before a relocation or a rebuild changes it, so that validation still sees the file's own.
3. **Lazy resolution** — `PdfReference.Resolve()` reads and parses the object on demand. A bounded cache
   avoids reparsing hot objects (the page tree, shared resources) without ever retaining the whole document.
4. **Streams** — stream data is neither read nor decoded until the caller asks, nor kept once read
   (section 5), and decodes under the limits of the document it came from; a stream built in memory decodes
   under the defaults. A stream copied from one document to another travels **encoded**, with no
   decompress/recompress cycle. Its declared length is checked when it is parsed, against the `endstream` that
   must follow it after white space and comments, however many — in the window the object is parsed through, or
   in the file past it, read on as far as they run —, a comment counting only once white space comes before it: a
   `%` right where the length ends is the data's, and leaves the length unconfirmed. A length nothing confirms, or
   a `/Length` that gives none, goes to one search for the first `endstream` after the data's start ([#174]): in
   the bytes the parser holds, then forward in the file — once per stream, no further than the nearer of the next
   object the file's index places, as the file wrote it (as the reader rebuilt it when the document opened, when
   the file wrote none), and the first object header the file's bytes hold, or the end of the file, and the
   searches of a document reading a few times the file at most. A stream's data never counts toward its
   object's length: no window grows to find its `endstream`. Neither bound changes as objects are read: what a
   search keeps depends on the file's bytes and its index as written, and in the 401 corpus documents measured
   each stream — each copy of an object at its offset — takes the same length whatever was read before it. A
   crafted file can still make it depend on the number a stream is first read under or, once the searches of a
   document have read four times the file, on which streams were searched first ([#138], M23); the rebuild's merge
   of the trailers its scan takes reads no stream ([#171]). A stream whose `/Length` a guard cut or left out of the
   index may be valid, its length only hidden: when a header its data spells — an embedded file's does — stops its search, no `endobj` of its own before
   it, or an `endstream` it spells ends it, the data up to there is the guard's, cut by it, and nothing is said of the
   file. An `endstream` is the stream's own, and its end the file's, only where what follows the object's end — its
   `endobj`, or the `endstream` where none follows — is the next object the index places, a cross-reference stream
   the chain read, the end of the file, or `xref` or `startxref`, read once for each place ([#224]); white space
   before the keyword, which only the hidden length says is the data's or not, leaves the data's end to the guard as it
   decodes (`PdfStreamData.EndHidden`). With no
   `endstream` before the stop, the object's `endobj` ends the data where it
   follows the declared length as an `endstream` would, or where it is the last one, a whole keyword — no regular
   character, solidus or percent sign right before it, which would make it part of a token, a name or a comment that
   starts there: the data before it, which no lexing reads, says nothing of one further back —, and only
   white space and comments run from it to the stop. That last `endobj` is followed forward through the search's
   own reads, which read every byte up to the stop already: no byte before the stop is read a second time,
   backward, and a comment, which can be told only from the start of its line, is read as one. Without either,
   a declared length that ends before the stop is kept, and the data otherwise runs to the stop — to the end of
   the file, for a stream the file ends inside. Each is a diagnostic. What the search found is kept for the
   stream; whether `endobj` follows the declared length is read again only when a rebuild changes that length.
5. **Guards** — every read sized by the file is bounded. A bound a valid file can exceed — a stream's data
   read at once and its decoded length, the filters it passes through, an object's length, a cross-reference
   section's length and their number, a trailer's length, the entries of the index — is a `PdfReaderLimits`
   option, on by default and reported under its own `limit.*` code when reached; a bound only an invalid file
   reaches is an internal constant (ADR 34). What a guard cut is the guard's, never the file's fault: a value
   that leads to an object a guard cut or left out of the index — a stream's `/Length`, `/Filter` or
   `/DecodeParms`, a cross-reference stream's `/W`, a trailer's `/Prev` or `/XRefStm` the reader follows — is not
   judged as one the file gave. The stream's data is found by its `endstream`, an integer the cut left only a place to look for
   one at, and a missing `endstream` is still the file's fault but where the search stops at a header the data
   spells or an `endstream` nothing after it proves the stream's own (item 4); a reference the cut left whole is read
   through, as a load reads it; its chain of filters ends there, with the data
   left encoded; and the chain of cross-reference sections ends at that section, with nothing rebuilt and the
   older sections and their trailers the guard's to hide, wherever near its named offset the section is found —
   unless what the values read say makes it unreadable whatever the cut hides, or data whose length the file
   gives, its filters written direct, lacks the rows they declare whatever it hides — the file's fault, such a section
   read as read whole, lacking rows, its trailer merged and the chain going on where the data holds no row at the
   fewest bytes a row may take: rows it may hold, read with the cut value, are the guard's, the chain ending there. An
   object `MaxObjectLength` cut there is loaded once the chain is read, which reaches the guard — thrown at opening
   under `ThrowOnLimit` —, for a value the chain keeps: not for a place it dropped as no section. A cross-reference
   stream's `/Length` the chain could not read, which leads to such an object, ends the chain so wherever only it
   could say how far the data runs: with no `endstream` before the next object or the end of the file, the
   section is the guard's, not malformed; where the rows spell one and no `endstream` confirms what the cut left
   of the length, the rows past it are the guard's — unless what follows the `endstream` the data was taken to
   proves it the stream's own, as in item 4, which leaves the rows the data lacks to the file. Such data, whose end
   a guard hides, is decoded again as data a guard cut, a group its end parts dropped and what a filter says of the
   end silenced; a decoding guard the first decoding reached stands, and no more rows are held than it read.
   Data an `endstream` proven its own ends past white space or comments (item 4) decodes up to where that run
   starts — a comment past white space within the data, but in ASCII85 data, where a `%` is a digit —, the first
   filter's running out there silenced, and where its output may lack what the run holds, its end the guard's, as cut;
   Flate data whose deflate body ends in the data as taken is whole, its checksum alone reaching into the run.

### 3.2 The write path

The writer only ever moves forward: it alone knows byte offsets. As built in M03:

- **`PdfObjectSerializer`** writes every COS type into an `IBufferWriter<byte>` as the reader's parser reads it back,
  allocating nothing, and refuses what no file holds (`PdfWriteException`). It lies in the abstractions, for the content
  writer's operands.
- **`PdfWriter`**, internal, writes a file forward only through one pooled 64 KB output buffer: the header and its binary
  marker, objects under numbers **reserved ahead** — so that an object refers to one not written yet —, streams of known
  length copied as they are encoded, or compressed on the fly behind an **indirect `/Length`** written after them, object
  streams of at most 100 objects and 64 KB, then a classic table or a cross-reference stream whose `/W` is as narrow as
  its values allow, the trailer and the `/ID`. Its only memory that grows with the file is its offsets, 8 bytes an object.
  A write that fails partway leaves it refusing every call.
- **`DocumentRewriter`** is the **full rewrite**: it walks the graph from the trailer's `/Root` and `/Info` without
  recursion, renumbering in the order it meets objects, applies the change set (ADR 59), copies each stream's encoded data
  through one 1 MB buffer a piece at a time, and reports in the result what it drops, raises or breaks. It is one of the
  reader's walks, under the reader's guards, and one traversal serves `Save` and `SaveAsync`.
- **`UpdateWriter`** is the **incremental update**: it builds the revision whole in the writer's held buffer, patchable
  until committed (ADR 18) — past `PdfSaveOptions.IncrementalMemoryLimit`, given a directory, the buffer's earlier bytes in
  a temporary file —, then copies the original bytes a megabyte at a time, untouched — what keeps a signature
  valid — and appends the revision after them.
- **`PageEditWriter`** puts marks on the pages either save writes, and moves their content where the geometry changed (M09): what
  the change set keeps for a page (`PageEdit`) becomes a prefix and a suffix of ours around the page's own streams, which are named as they
  were and never rewritten, and names added to resources of the page's own. The key `ADCP_Marks`, under the library's developer prefix, says in
  these streams which marks they hold; `PageMarkReader` finds them there, so that a mark can be replaced or removed.
- **`PdfVersionRequirements`** computes the minimum version the document needs before the header is written, and the
  output is raised to it, reported (ADR 40).
- Output is deterministic: the write order follows the graph, never the reader's cache, and the `/ID` is a hash of what is
  written unless the caller supplies it.

### 3.3 Copying between documents

Extraction, page insertion from another document and assembly (M06) are one mechanism in `Documents/`, and the writer
of section 3.2 is its only output:

- **`PdfAssembler`** plans and writes a document made of parts ([ADR 63](adr/0063-an-assembly-is-a-plan-of-parts-behind-a-service.md)):
  `Analyze` reads each part once, one open at a time, for what the plan needs — its page count, its signatures, the
  version it needs — and returns an immutable plan bound to the bytes it read; `Write` opens each part for the catalog
  merges' analysis, then again, in plan order, and hands it to `PageAssemblyWriter`, one part open at a time. Memory follows the heaviest page's closure, plus a number
  per object copied and a key per object shared, never the parts' sizes.
- **Image files** become pages through `Images/`: a container parser a format (`JpegContainer`, `Jpeg2000Container`, `TiffContainer`, `PngContainer`) reads the
  headers, `ImagePageGeometry` lays the page out, and `ImageDocumentBuilder` writes the text of a small PDF file around the
  image, whose data stays in the image file (`ImageDocumentSource`). The reader opens it as any document, so an image part
  takes the assembler's one path: copied a piece at a time, deduplicated, reported. No image is decoded, but one no stream holds as its
  file does, such as an interlaced PNG: its samples are made a row at a time as they are read (`ImageComputedData`), and
  the copy compresses them (`PdfWriter.BeginSamples`).
- **`PdfSplitter`** plans and writes the documents one is split into ([ADR 68](adr/0068-the-case-file-operations-of-m07.md)): `Analyze` has the strategy
  give each part's pages, names the parts and reads what each loses; `Write` hands each to `PageAssemblyWriter` as an
  assembly of one part, in turn, into the stream a `SplitTarget` opens. What a copy reads of every page of the document is
  read once and kept from a part to the next (`DocumentReads`); where each part's links lead in the others is found before any
  is written (`CrossPartTargets`), for a part may be written before one that links to it; the
  outline, the names, the form's fields and the structure are read once, each part taking what leads to its pages
  (`OutlineIndex`, `DestinationIndex`, `StructureIndex`), what the parts read of the catalog all together under
  `MaxSplitCatalogEntries`.
- **`PdfImposer`** lays the pages of a document on the sheets of another ([ADR 74](adr/0074-the-api-of-marks-page-geometry-and-imposition-of-m09.md)):
  `SheetLayout` computes the sheets and where each page lies, which the plan shows; the write is `PageAssemblyWriter`'s, a
  document of one part whose pages are sheets. `SheetWriter` draws each page as a form XObject (`PageForms`, which keeps a single
  stream as the file encodes it, joins several, and adds what the content lacks to stand alone), and `PagePlacement` takes its links, and through
  `DestinationMap` every destination, to where it lies. A page is written before the next is read.
- **`PageAssemblyWriter`** reserves every number the catalog and the page tree need before a page is copied — the
  catalog, then a fresh `BalancedPageTree` of at most 32 kids a node, then the pages in order —: that reservation is the
  **page map**, source page to target page, so that a reference to a later page needs no second pass, and a reference to
  a page not copied resolves to nothing, for its owner to drop and report.
- **`PdfObjectCopier`** copies a page's closure into the writer's number space, one remap table per source, from a
  queue, each object once, never recursing. It never follows `/Parent`, the outline's links or a reference to a page or
  a page-tree node: each owner of such a link — the outline, the destinations, the form, the structure — rewrites it
  through the page map. Streams travel encoded, through the save's copy, never decoded.
- **Deduplication** is exact: `StructuralKeys` gives a shareable object a SHA-256 of its canonical form, each reference
  replaced by its target's key, a stream keyed on its encoded data and a color profile on its decoded bytes; the copiers
  of all the parts share one index, and the first occurrence keeps its number. What is reached from resources and
  appearance streams may be shared; pages, content streams, annotations, layers and anything keyed into a structure
  tree never are.
- **`CatalogAssembly`** builds the output's catalog from `CatalogMerge`s, one per family of keys — structure first,
  then extensions, page labels, the form, layers, output intents, viewer preferences, document actions, articles,
  permissions, requirements, attachments, metadata and its conformance claims, destinations, the other name trees,
  signature material, the base URI —, each reading every part before a page is copied and writing last, under numbers
  it reserved. A key no merge owns is the base's and is reported for every other part: no key leaves a part unreported.
  The user documentation explains the policies (Merge fidelity, `docs/website/docs/concepts/merge-fidelity.md`); each
  merge's own documentation holds its rule.

### 3.4 Fonts

A PDF embeds glyphs, not characters. The chain is therefore: text → shaping (HarfBuzz, in `.Html`) → glyph
identifiers → Identity-H encoding → an embedded subset. The core does no shaping: it receives resolved
glyphs and handles metrics, subsetting, embedding, and the `ToUnicode` table without which text is neither
copyable nor accessible.

- **Which face draws what** is the registry's answer (`FontResolver`): each cluster of a text, the character a reader sees, comes whole from
  one face.
- **A glyph is numbered with its text.** `FontSubsetter` gives a glyph a number for each text it stands for, in the order they are first
  drawn, and copies its outline under each: one code has one text in `ToUnicode`, where one glyph may draw two characters. The number is
  the code and the CID, so that a page can be written before the font is.
- **What a code cannot say, the page does**, in an `/ActualText`: several glyphs for one character, or a glyph for which no number is left.
- **A face is one font for the whole document**, a `Type0` with its widths, `ToUnicode` and, for PDF/A-1, `CIDSet`, written when the document
  is finished, when every glyph drawn is known. The font file stays open until then, and a document holds its programs, whatever the
  number of its pages (`GenerationMemoryTests`).

## 4. The HTML engine, `AdCodicem.Pdf.Html`

```
Parsing/   AngleSharp: an HTML5-conforming DOM. Nothing else of AngleSharp is used.
Css/       A level 3 CSS tokenizer, a selector parser, the default stylesheet, the cascade,
           inheritance, and **typed** computed values (structs, not strings).
Layout/    Box tree, block layout, inline layout (line breaking, alignment), tables, flex, grid,
           pagination (@page, breaks, headers and footers, counters).
Rendering/ Painting the box tree into content operators, links, bookmarks, and emission of the
           tagged logical structure.
Fonts/     CSS family resolution, @font-face, the font cache, HarfBuzz shaping.
```

**Why our own CSS engine rather than AngleSharp.Css**: its computed values are strings that must be
reparsed on every access, which is disqualifying inside a layout loop, and the package has been in
permanent prerelease. HTML5 parsing, on the other hand, is thankless, normative and thoroughly solved by
AngleSharp: reuse it without hesitation.

**Layout and painting are separate**: layout knows nothing about PDF, and painting recomputes nothing.
That boundary is what will later make a rasterization backend, or an SVG export, possible at all.

**DOM to PDF traceability**: every box keeps a reference to its source element. That is the precondition
for emitting the logical structure (PDF/UA) and for pointing at the offending line of HTML when something
goes wrong. No intermediate layer may drop it.

## 5. Memory and CPU strategy

- **Memory budget**: consumption follows the complexity of the **page** being processed, never the size of
  the document. A ten-thousand-page report must generate in the footprint of a ten-page one, but for the offsets of its objects,
  some twenty bytes a page. A stream's
  encoded data is kept by nothing: it is read each time it is asked for — lent where it lies by a source held
  in memory, read into an array of its length from any other —, at most `PdfReaderLimits.MaxStreamLength` of it
  at once, so that streams whose data share a stretch of the file hold no copy of it each ([#170]). One decoded
  stream is still held whole, up to `PdfReaderLimits.MaxDecodedStreamLength` and at most `Array.MaxLength`,
  until M23 decodes a piece at a time ([#48]), in native memory if a measurement asks for it (ADR 35). Of a chain
  of filters, the filters before the last share that bound for what they pass along together, so that decoding a
  stream holds two bounds at most however many filters it names, and `MaxFilterChainLength` (64) bounds how many it
  runs; and a stream resolves its filters and their
  parameters before any of its data, so that a chain of loads — a parameter an object stream holds, that object
  stream's own parameters — holds no decoded output per level. What reading holds at once is the object streams
  the reader keeps (32 MB), the one it decoded last, and one decoding in progress, which costs up to about five
  times its output while it runs. What writing holds is the reader's, the object being serialized, one object stream of
  at most 64 KB, the 1 MB copy buffer, pooled, and the 64 KB output buffer, and a few tens of bytes per object: the map
  from the file's numbers to the written ones, the list of objects to write and 8 bytes of offset. A full rewrite of the
  1,000-page journal holds 181 KB over the open document beside the copy buffer, flat within 100 bytes from 10 % to 100 %
  of its output, under the budget `CorpusRoundTripTests.Budgets` enforces (M03).
- **Pooling**: write buffers, glyph arrays and layout boxes come from `ArrayPool<T>` or dedicated pools.
  What is rented is returned, exceptions included.
- **Structs and spans**: computed CSS values, metrics, rectangles and positions are structs. Parsing works
  on `ReadOnlySpan<byte>` without materializing strings.
- **Strings**: PDF names are interned once; the rest of parsing avoids `string` wherever it can.
- **Asynchrony**: the public API is asynchronous at its I/O edges; computation (layout, writing) stays
  synchronous, because parallelizing across documents buys more than making one document await. The edges are the
  caller's streams: `PdfReader.OpenAsync(Stream)` reads one through `ReadAsync` alone into memory, then opens from
  there synchronously; `SaveAsync` (M03) serializes each object synchronously and flushes with `WriteAsync` between
  objects and between the 1 MB pieces of a copied stream, 64 KB at a time. Neither calls a stream's synchronous `Read` or
  `Write`, which ASP.NET Core refuses by default. The reader's own reads, from a file or from memory, stay synchronous
  ([ADR 61](adr/0061-long-operations-take-a-token-and-report-their-progress.md)). Async methods are compiled for the
  runtime's own suspension (ADR 56), which ignores a custom method builder: a wait the stream imposes costs a continuation
  for each frame on the stack, so the rewriter keeps two asynchronous frames between its loop over the objects and the
  stream's write — three within a stream's copy —, about 60 bytes a wait on average (#632,
  `WriterBenchmarks.RewriteAsync`).
- **Cancellation and progress**: every operation whose work grows with the document takes a `CancellationToken`, and an
  `IProgress<PdfProgress>` when it can say how far it is, checked once per unit of work and reported at a bounded rate,
  neither allocating (ADR 61).
- **Parallelism**: never implicit. One document is generated on one thread; the caller runs several
  documents in parallel, and the API must make that safe and obvious.

## 6. Conformance

Conformance is not a box ticked at the end of the pipeline; it is a constraint that reaches back into
layout:

- **PDF/A** requires every font embedded, an output ICC profile, XMP metadata consistent with the
  information dictionary, and the absence of certain constructs.
- **PDF/UA** requires a complete logical structure tree, an explicit reading order, alternative texts and a
  declared language. Hence the DOM → box → marked content traceability, which must exist from day one even
  though full emission arrives later.
- **In manipulation**, merging two conforming documents must produce a conforming document: structure trees,
  `OutputIntents`, metadata and fonts are recombined, not concatenated. Whatever cannot be preserved is
  reported in the diagnostics.

## 7. Errors and diagnostics

| Situation | Response |
|---|---|
| The input is not a PDF, or is unreadable even after repair | `PdfException` |
| The caller asks for the impossible (a page that does not exist, a wrong password) | A typed exception |
| The file is imperfect but usable | An entry in `PdfDiagnostics`, processing continues |
| A reader guard is reached — by a valid but exceptional file, or a hostile one | A `limit.*` warning naming the `PdfReaderLimits` property that lifts it, and what fits is kept; `PdfLimitExceededException` instead, from whichever operation reached it, when the caller set `ThrowOnLimit` |
| A CSS feature is unsupported | An entry in the diagnostics, degraded rendering, never a failure |
| An operation breaks a conformance guarantee | An entry in the diagnostics, with the precise cause |

The diagnostic report is a returned value, not a side effect: it can be inspected, serialized and asserted
on in tests.

## 8. Testing

- **Unit**: every component, with its degenerate cases. The lexer and parser are tested on malformed input
  as much as on valid input.
- **Corpus**: real documents from real producers, and documents damaged on purpose. No milestone closes
  without passing on it — see `docs/corpus.md`.
- **Round-trip**: open → save → reopen → compare semantically. The central invariant of the foundations.
- **External referees**: qpdf, pikepdf, pypdf and veraPDF run in CI to check our claims against tools we
  did not write.
- **Fingerprints**: generated documents are compared byte for byte against a reference, which determinism
  makes possible. An intentional difference is approved by regenerating the reference in the same commit.
- **Visual**: page images compared against approved references within a threshold.
- **Benchmarks**: BenchmarkDotNet with `MemoryDiagnoser` throughout. An allocation regression is a
  regression.
- **Security**: fuzzing of the reader and the validator seeded with the corpus, aiming at one rule: no input may
  produce an untyped exception, an infinite loop or an unbounded allocation under the default limits. Every commit
  mutates every small seed document a little; each night mutates, far more deeply, the smallest document of each
  reader structure and a rotating share of the others (`FuzzingSeeds`). `docs/threat-model.md` says which
  defense each test holds, and which inputs no test reaches yet.

## 9. Compatibility and versioning

Strict SemVer. While the major version is 0 the API may move, but every break is recorded. A public API
test — a checked-in baseline of exported signatures — makes any break visible in review rather than after
publication.

[#48]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/48
[#138]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/138
[#170]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/170
[#171]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/171
[#174]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/174
[#224]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/224
