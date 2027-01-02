# Test corpus and acceptance rules

Read this before closing any milestone.

## Why a corpus

Synthetic files prove that the code handles what we imagined. Real documents prove that it handles what
producers actually emit — and those two sets differ far more than anyone expects. Word puts its
cross-reference table in one shape, Chromium in another, a scanner in a third; each of them writes fonts,
images, metadata and object streams in its own way, and each of them gets some detail slightly wrong.

Hence invariant 10: **no milestone closes on synthetic files alone**. Every milestone states which real
documents it must handle and what handling them means, and those statements are executable tests.

**Contributing a document**: `docs/corpus-contributions.md` says what is wanted, what to check before
handing anything over, and where it goes.

## Where the documents come from

| Origin | What it gives | Rule |
|---|---|---|
| Generated in-container by real producers — Chromium (Skia backend), LibreOffice, Python producers from pypi | Genuine producer quirks, reproducible, no licensing question | The build script and the producer version are recorded in the manifest |
| Generated on Windows from our own content — Word's Save as PDF, the Microsoft Print to PDF driver, the PDF24 printer (`build/build_word.ps1`) | The office desktop's writers, which no container runs | Our own fictitious content — the generated invoice today, M31's contract, letter, report, review and equations fixtures after it; nothing the script cannot account for, including what a driver stamps on its own; a DOCX kept beside its PDFs is checked for personal data in every part (`cp:lastModifiedBy`, `docProps/app.xml`, `w:docVars`) |
| Third-party documents found in public sources (`vendor/`) | Producers we will never run — Acrobat, InDesign, LiveCycle, copier firmware, a qualified-seal service — and damage from the wild | Attribution-only license (ADR 23), no real person's contact or identity data anywhere, byte-identical to the publisher's copy, at most 2 MB; source URL and SHA-256 recorded; see `docs/corpus-sources.md` |
| Contributed real documents | Everything the generators never do: legacy tooling, scanners, foreign-language typography, damaged files from the wild | No confidential content; origin and license recorded; anonymized before committing |
| Derived variants | Encryption, linearization, object-stream rewrites, and deliberate damage | Derived by a recorded, repeatable transformation from a document already in the corpus, named in the entry's `derivedFrom` from M04 on |
| Remote documents we may use but not redistribute (origin `remote`, ADR 32) | What only a bug report, a vendor's sample, a ShareAlike set or a file over 2 MB can give | Never committed, nor anything derived from them; fetched at a pinned SHA-256 and size from an immutable URL, or copied out of a pinned archive (ADR 33) — from the project's own copy when a license allows one (ADR 51); tested by a separate job |

Documents are **committed**, not generated at test time: producer output changes with producer version, and
a test suite that shifts under you is worse than no test suite. Regeneration is an explicit act, reviewed
like any other change. It also keeps CI free of any network dependency.

The first exception is the **remote corpus** (ADR 32): documents whose license forbids redistribution, or that
weigh more than 2 MB. The manifest describes them like any other document, with origin `remote`
and a mandatory `source.url`, `source.sha256` and `source.bytes`; `build/fetch_remote.py` downloads them into
`remote/`, which git ignores, and refuses any file whose hash or size differs — a changed file is a new
document, reviewed as one. A document published only inside an archive is copied out of it (ADR 33): the
archive is pinned too, downloaded at most once a run, and never extracted by its members' own paths. The test suite leaves out the remote entries whose file is absent, so the main CI job fetches nothing,
finds nothing, and tests exactly what is committed. The `Remote corpus` workflow fetches them every night and runs both suites over
them; a download failure is reported as such, never as a test failure. The manifest itself is public, so its
titles and `textContains` strings carry no personal data, and it lists only files anyone can download.

**Where a remote document is fetched from.** A document whose license allows verbatim redistribution — CC BY-SA,
CC0, a US federal work, or terms that allow it for non-commercial purposes, such as the Government of Canada's — is
remote only because ShareAlike would reach what the corpus derives from it, or for its
size. The project keeps a byte-identical copy of it in
[AdCodicem/AdCodicem.Pdf.Corpus](https://github.com/AdCodicem/AdCodicem.Pdf.Corpus), under its own license and
with its attribution (ADR 51): `source.url` names that copy at a commit, or as an asset of an immutable release
for a file over 100 MB; `source.publisher` keeps the publisher's URL; `source.copy` records the review of the
license, read again for that very file, that allowed the copy. Every other remote document is fetched from its
publisher, as before. Nothing derived from a document enters either repository, and nothing enters the copy
without an entry in the manifest. The fetcher tries the copy, then the publisher; a copy that no longer matches
its pins is refused, never replaced by the publisher's file.

**A host that fails, or asks to wait.** Each download gets four attempts, 15 s, 1 min and 2 min apart. A 429 or a
503 carrying `Retry-After` is retried after the delay it asks for, in seconds or as an HTTP date, capped at 2 min,
the longest back-off; a host that wore out every attempt on one document gets a single attempt for each later one,
so an outage costs minutes, not the job's hour. Every failed attempt is logged as it happens — the document, the
attempt, the HTTP status or the error —, a later success included, and the job summary counts them by host.

**What the job keeps between runs.** The `Remote corpus` workflow keeps the fetched documents in the Actions cache,
named by the SHA-256 of every remote document's pin, so a run meets the network only for a document added or
changed since. The cache is encrypted with a secret of this repository, `REMOTE_CORPUS_CACHE_KEY`: GitHub lets a
pull request's run restore what its base branch cached, a fork's included, so what such a run restores is
ciphertext it cannot read. A cache is saved only when every document was fetched, under a key that did not exist.
A fork, or a run without the secret, fetches everything, as before.

The second exception is an input the test support **synthesizes** at test time because committing it would be
pointless: M23's stream that decodes past 2 GB, about 2 MB of nested Flate over zeros, made the same way on every
run. It is not a corpus document and has no manifest entry.

Keep committed documents small — a few hundred kilobytes is the aim, since everyone who clones the repository
downloads them. That is a recommendation, never a reason to turn a document down: a document over 2 MB is
not committed, whatever its license, and joins the remote corpus instead, fetched from its public URL. The
private corpus is for confidential documents, never for heavy ones. `CorpusReadingTests` fails on a
committed document over 2 MB.

## Layout

```
tests/corpus/
  manifest.json          the index: one entry per document, whoever produced it
  manifest.schema.json   the JSON schema the manifest is held to
  sources/               the inputs documents are generated from (HTML, ODT, scripts)
    third-party/         inputs written by others — stylesheets, HTML templates, test suites, ICC profiles —
                         one folder each, with its license and SOURCE
    ocr/                 OCR sidecars (hOCR, ALTO, TSV) of committed scans, with the engine's version (M22)
  build/                 the generation scripts and their recorded producer versions
  documents/             the committed files, by category
  vendor/                third-party files, by source, with NOTICE and LICENSES/ for their terms
  remote/                documents fetched on demand by build/fetch_remote.py (ADR 32); ignored by git
  referee/               reports of a referee that cannot run in CI, each bound to the SHA-256 it judged (M29)
```

**Inputs written by others.** A stylesheet, an HTML template, a conformance suite or an ICC profile that someone
else wrote — Bootstrap, normalize.css, web-platform-tests, css-parsing-tests, the ICC's sRGB and CMYK profiles (M21,
M29) — is an input, not a corpus document: it lives in `sources/third-party/<name>/`, pinned to a release or a
commit, beside its license file and a `SOURCE` file giving the URL, the version and the SHA-256 of what was
retrieved, and is credited in `tests/corpus/NOTICE`. It follows the rule of vendored documents — an attribution-only
license or a public-domain dedication (ADR 23), and nothing personal —; one too large to commit, or not ours to
redistribute, is fetched at its pinned commit by the job that runs it, as the remote corpus is (ADR 32). Its
expectations come from the suite itself or from an independent tool, never from the library. A file of a format the
manifest describes — an XML invoice of KoSIT's suite, an image of PngSuite — is a corpus document instead, under
`vendor/<source>/` with its entry.

One manifest describes every document, so each is described exactly once. `build/build_corpus.py` writes
the entries of the documents it generates, marks them `"builtBy": "build_corpus.py"`, and replaces only
those; every other entry is written by hand, and the script adds nothing to it but the referees' verdicts.
`build_corpus.py --committed-only` refreshes those verdicts on every committed document, its own included, without
regenerating anything, and `build_corpus.py --remote` on each fetched remote document. `tests/corpus/README.md` gives the
container commands that make those verdicts the integration tests' own.

## Manifest

One entry per document. The manifest is the contract: tests read it, and a document nobody asserts
anything about is not part of the corpus.

Its shape is written down in `tests/corpus/manifest.schema.json` (JSON Schema, draft 2020-12), which the
manifest names in its `"$schema"` key, so that an editor completes, describes and checks every field while
it is typed. `CorpusManifestSchemaTests` holds the manifest — and `private.json`, where there is one — to it
in CI: every key at every level must be one the schema knows; a use case, an origin, a diagnostic code or a
rule identifier must be one that exists; a remote document must carry its pinned source and live under
`remote/<source>/`, as `fetch_remote.py` requires; no path has a `.`, `..` or empty segment; a raised reader
limit must raise its default, and replaces a skip rather than sitting beside one; every committed and remote
PDF carries the referee's verdict, which only a private entry — no script writes one for it — may leave out.
The patterns end with `$(?!\n)` and name their characters, so that the editor, .NET and Python agree. The same tests hold the schema to what reads the manifest — the model in
`tests/AdCodicem.Pdf.TestSupport/Corpus.cs`, `PdfDiagnosticCode`, `PdfValidationRuleId` and
`PdfReaderLimits.Default` —, so the three cannot drift apart. What a schema cannot see across entries — a
file listed twice, an archive pinned two ways — stays with `fetch_remote.py` and `CorpusReadingTests`.
What a file's bytes tell is held to them: `CorpusFeatureTests` checks, for every committed PDF, that it declares
a cross-reference stream (`xref-stream`, or `xref-streams`, `hybrid-xref`, `xref-stream-in-every-revision`) and
`object-streams` exactly where the file holds one, and `build_corpus.py` writes those two features, and the
`xref-table` of the entries that name their table, from the file it wrote rather than by hand.

```jsonc
{
  "file": "documents/invoice/chromium-invoice-fr.pdf",
  "builtBy": "build_corpus.py",          // the script that writes the file, if one does
  "title": "French invoice with VAT breakdown",
  "useCase": "invoice",                  // invoice | report | contract | form | scan | archival | damaged | stress
  "producer": "Chromium 147 (Skia PDF backend)",
  "origin": "generated",                 // generated | contributed | derived | remote
  "license": "MIT (generated from our own source)",
  "features": ["xref-table", "type0-subset", "utf16-metadata"],
  "expect": {
    "pages": 2,
    "clean": true,                       // no repair and no warning
    "indexRebuilt": false,
    "requiredDiagnostics": [],
    "refereeCheckSucceeds": true,        // qpdf --check's verdict, written by build_corpus.py
    "textContains": ["Facture", "TVA 20", "Total TTC"],
    "revisions": 1                       // pyHanko's count, written by build_corpus.py (M04); no "signatures": it holds none
  }
}
```

A signed entry's `signatures`, and a derived one's `derivedFrom` beside `file`, read like this — our contract
certified at P=2, then a field filled and a countersignature added:

```jsonc
"file": "documents/signed/pyhanko-contract-certified-p2-filled-countersigned.pdf",
"derivedFrom": { "file": "documents/contract/chromium-contract-fr.pdf", "transformation": "certify_p2_then_fill_and_countersign" },
"expect": {
  "revisions": 4,
  "signatures": [
    { "field": "Certification", "kind": "certification", "referee": "pyhanko", "revision": 1,
      "byteRange": [0, 39369, 47039, 614], "coverage": "ENTIRE_REVISION",
      "docMdp": 2, "modificationLevel": "FORM_FILLING" },
    { "field": "Contreseing", "kind": "approval", "referee": "pyhanko", "revision": 3,
      "byteRange": [0, 49401, 57065, 479], "coverage": "ENTIRE_FILE", "modificationLevel": "NONE" }
  ]
}
```

`expect` grows as milestones land, each adding its fields and their schema in the slice that first needs them: page
count and repair status from M01, validation findings from M02, round-trip fidelity from M03, revisions and signatures
— pyHanko's coverage and modification levels — and `derivedFrom` from M04, repaired-equals-original from M05,
attachments, form fields, page labels and merge invariants from M06, a block per format beyond PDF, defined in M07 (below),
annotations and layers from M11, the PDF/UA claim beside the PDF/A one from M13, Factur-X facts from M14, extracted
text — reading order, tables, images, hidden text, textless pages — from M15, encryption from M16, detections and
disclosure findings from M19, conformance verdicts from M20 — one list of every claim a document makes, PDF/A and
PDF/UA, then PDF/X, PDF/VT and Well-Tagged PDF, each with its referee's verdict and failed clauses —, the expected
conversion outcome from M21, decoded-sample hashes, blank pages, orientation and OCR sidecars from M22, optimization
counts from M23, EU DSS's verdicts from M27, and the print referee's from M29. Each comes from an independent
referee — qpdf, pikepdf, poppler, MuPDF, alone or through PyMuPDF, PDFium, veraPDF, pyHanko, EU DSS, KoSIT's validator, the PDF/X referee M29 chooses
— or from the file itself, never from the library. An expectation is never weakened to make a test pass — either the
library is fixed, or the expectation is corrected with the reason recorded in the commit message.

**Formats other than PDF.** Image files (M07), XML invoices (M14), FDF and XFDF (M16), messages (M18) and DOCX (M31)
are corpus inputs too, and one manifest describes them all (the maintainer's decision of 2026-09-27). An entry's
`format` says what its file is — `pdf` when absent —; the file's extension follows it, and so does what `expect` may
hold: a PDF's fields for a PDF, the block of its format alone for any other, with `unsupported` where the library cannot
read it yet.

| `format` | Extensions | Block in `expect` | Independent tool | From |
|---|---|---|---|---|
| `jpeg` | `.jpg`, `.jpeg` | `image`: each frame's size in pixels, mode, resolution and orientation, or the reason Pillow reads none | Pillow | M07 |
| `png` | `.png` | `image` | Pillow | M07 |
| `tiff` | `.tif`, `.tiff` | `image` | Pillow | M07 |
| `jp2` | `.jp2`, `.j2k` (a raw codestream), `.jpx` | `image` | Pillow | M07 |
| `xml` | `.xml` | `invoice`: its syntax, its profile and whether it is accepted, or why no validator judges it | KoSIT's validator | M14 |
| `fdf`, `xfdf` | `.fdf`, `.xfdf` | `exchange`: its fields and their values | Chosen by M16 | M16 |
| `eml`, `msg` | `.eml`, `.msg` | `message`: headers, body strings, attachments with their SHA-256 | Python's `email`, `olefile` | M18 |
| `docx` | `.docx` | `docx`: headings, tables, and the PDF Word made of the same version | Chosen by M31 | M31 |

```jsonc
"file": "documents/scan/a-photograph.jpg",
"format": "jpeg",
"expect": {
  "image": { "frames": [ { "width": 640, "height": 480, "mode": "RGB", "resolution": [300, 300], "orientation": 6 } ] }
}
```

- A milestone may add fields to its own block with its first files, and never changes another's.
- A non-PDF file follows the provenance, license, personal-data and size rules a PDF does, lives where a PDF of its
  origin would — `documents/<use-case>/`, `vendor/<source>/`, `remote/<source>/` —, and when remote is fetched and
  verified by the same `fetch_remote.py`. `CorpusReadingTests` fails on one no entry describes.
- `Corpus.Documents`, and every list the test model draws from it, holds the PDF files alone, so a test that opens each
  document needs no filter of its own; `Corpus.Files` holds every format. A test that reads the manifest raw filters on
  `format` itself. Each format has its own acceptance tests, in the milestone that reads it.
- `build_corpus.py` asks qpdf, pikepdf and pyHanko about PDF entries only, and Pillow about the image files
  (`record_image`): the sizes and the orientation the file stores, though Pillow turns a TIFF when it decodes it, and
  the first image alone of an animated PNG. `PillowRefereeTests` hears Pillow again in CI.
- What is written from a standard rather than received — M10's barcode payload set — is test data in
  `tests/AdCodicem.Pdf.TestSupport`, not a corpus document.

Five fields serve that rule:

- `unsupported` — the reason the library cannot yet meet the entry's expectations, and the milestone or the
  issue that will. The acceptance tests skip the document with that reason in their output; the expectations stay as
  the independent tool established them. When the reason concerns some tests only, `unsupportedTests` names them by
  method name, `["Opening_does_not_read_the_content_of"]`, and only they skip it: every other test holds the
  document to its expectations, so that a gap in one respect keeps it out of no other. A name may be a referee check
  of the integration suite, `Every_repaired_document_passes_qpdf_check`, as well as a test of the unit suite.
- `readerLimits` — beside `expect`, not in it, since it is a setting chosen rather than an observation:
  the reader limits the document is opened with, when it is valid but exceeds a default one (ADR 34), such
  as `"readerLimits": { "maxDecodedStreamLength": 536870912 }`. Its keys are the properties of
  `PdfReaderLimits` in camel case, in bytes, sections, entries or filters, and each must raise its default; a misspelled one
  fails loading. The document is then read, not skipped, and a test run on the remote corpus checks that the
  defaults still cut it, so that a raise outlives no reason. Every other document is opened with the defaults.
- `conformanceValid` — veraPDF's verdict on the PDF/A level the document claims (`claimsConformance`),
  for M20 to agree with. M13 adds the same pair for a PDF/UA claim (`claimsUa`, `uaConformanceValid`) — a dual
  claim is two claims, not one —, and M20 replaces both pairs with one list of claims.
- `findings` — the validation rules that report on the document under the default profile (M02), by
  identifier: exactly these, no more and no fewer, and none when the field is left out. A sound document
  that earns a warning nobody declared fails as surely as a damaged one that earns nothing. Like every
  expectation it comes from the file, not from the validator: for `file.eof-missing`, a search of the
  file's last 1,024 bytes; for the rules that follow, the referee's report or the damage the document was
  made with; for the object-shape rules generated from the Arlington PDF Model, an independent walk of the model over
  the document's objects, and, for a sound document, the words of ISO 32000-1 the object breaks, read in the file
  itself — a finding the text does not support is an override, not an expectation (`docs/website/docs/reference/validation-rules.md`).
  `build_corpus.py` writes it for the documents it damages. Updating the model's pinned commit is held to the same
  lists: the corpus tests show every finding it adds or removes.
- `source` — for a third-party file, the URL it was retrieved from, the date and the SHA-256 of the bytes
  as published, so provenance is checkable without trusting the repository. For a remote document it is
  mandatory, with the document's size in `bytes`, and it is what `fetch_remote.py` downloads and verifies.
  When the document is published only inside an archive (ADR 33), `url` serves the archive and
  `source.archive` pins it — its `sha256`, its `bytes`, and the `member` to copy out —, while `sha256` and
  `bytes` still pin the document: provenance is then checked by hashing the download against the archive's
  pin, then the member against the document's. `landingPage` gives the persistent identifier when there is
  one, such as a DOI.

**Page labels: qpdf's (M06).** `pageLabels` is the label of each page, in page order, for every document with a
`/PageLabels` tree: `build_corpus.py` writes it with the referees' other verdicts, for committed and fetched remote
entries alike, from the dictionary `qpdf --json` gives each page — its range's prefix, its style and the number qpdf
counted to —, written out as ISO 32000-1 (12.4.2) and pdf.js do, letters repeated past `Z`, `M` repeated past 3,999. A
page before the tree's first range has no dictionary and an empty label; a prefix qpdf can give only as bytes stops the
script rather than be guessed. Left out, the document has no tree, or qpdf cannot open it. `CorpusPageLabelTests` holds
the library's labels to it, before and after edits; the integration suite holds pdf.js's to it as well.

**Layers: pikepdf's (M11).** `layers` is each layer of a document, in the order of its `/OCGs`: its `name`, and whether it is
`shown` when the document opens, by the default configuration's `/BaseState`, `/ON` and `/OFF`, or without one, where every layer
is. `build_corpus.py` writes it with the other verdicts. Left out, the document has none, or pikepdf cannot open it.
`CorpusOptionalContentTests` holds the library's layers to it; its class in the integration suite holds pdf.js's to it, then the library to
pdf.js: the panel, and what each layer and each optional content of a page is on a screen and on paper.

**Revisions and signatures: pyHanko's verdicts (M04).** `build_corpus.py` writes them for every committed entry
(`--committed-only`, which rebuilds nothing) and every fetched remote one (`--remote`) by running pyHanko, pinned in
`build/requirements.txt` at the version the integration referee pins — never our reader. None of it needs a trust
anchor or any cryptography:

- `revisions` — pyHanko's count (`XRefCache.total_revisions`), or `revisionsNotCounted`, the error pyHanko gives on a
  file it cannot read.
- `signatures` — every filled signature field pyHanko finds, in signing order: its `field`, its `kind` (approval,
  certification, document time stamp — from the file), the `revision` it closes (`signed_revision`, counted from 0),
  its `byteRange` as written, its `coverage` (`evaluate_signature_coverage()`), the `docMdp` and `fieldMdp` pyHanko
  reads, and the `modificationLevel` of what follows (`evaluate_modifications()` under its default policy) —
  `SUSPICIOUS`, with pyHanko's `modificationNote`, where it finds a change it cannot explain. A signature pyHanko cannot
  parse keeps its field and revision with the reason it gives (`notEvaluated`); a level pyHanko cannot reach, its reason
  (`notAnalyzed`). `signaturesNotListed` replaces the list where pyHanko cannot read the catalog — an encrypted file
  whose password nobody recorded — or the file at all. Left out otherwise, the document holds none. Coverage and levels
  keep pyHanko's own names (`ENTIRE_REVISION`, `FORM_FILLING`), so that what is asserted is what the referee said;
  `docMdp` is its permission's number, 1 to 3.
- **The one exception: usage rights.** Neither pyHanko nor `pdfsig` reads `/Perms /UR3` or the legacy `/UR`, so their
  entries say `"referee": "eof-positions"` and follow the signature fields. The coverage is decided as pyHanko decides
  it, from the file's own markers — the gap exactly the `/Contents`, the `startxref` read back from the range's end
  naming the signature's revision —, as `file.eof-missing`'s expectation comes from the file's last bytes. The revision
  is pyHanko's `signed_revision` rule applied to the dictionary, or, for one held directly in `/Perms` as LiveCycle and
  Acrobat write it, the revision whose `startxref` ends its byte range — the last one, for a range over the whole file.
  The level comes from pyHanko's difference analysis run from that revision when later ones follow.
- **A disagreement is recorded with its reason**, beside pyHanko's value, as `conformanceValid` records veraPDF's
  verdict: `revisionsDisagreement` on the document, `disagreement` on a signature, each giving the library's answer and
  why. A difference in revision numbers is computed by the script from pyHanko's sections and the file's linearization
  dictionary, for one reason only: pyHanko counts a linearized file's first-page section as a revision of its own, where
  the library, after ISO 32000-1 Annex F, counts it with the main section it names. A signature's disagreement can also
  record where pyHanko's answer is a limit of the referee rather than a verdict — the signed variants below. `ExpectedRevisions`, `ExpectedRevision` and `ExpectedModificationLevel` in the
  test-side model give the library's answer either way — null where a disagreement says the signature closes no revision
  or leaves nothing to compare.

**Attachments (M06).** `attachments` lists the files a document carries as pikepdf lists them, at every level: a file's
key in the `/EmbeddedFiles` name tree, or, for a file held elsewhere — the catalog's or a page's `/AF`, a `FileAttachment`
annotation, an annotation's `/AF` —, its file name, `/UF` over `/F`; each name once. Left out, the document carries none:
the unit suite's `CorpusAttachmentTests` holds every committed document to it, and the integration suite holds each file's
level, key, name, MIME type, relationship and bytes to pikepdf's `attachments` command and to `pdfdetach`
(`AttachmentRefereeTests`, `AttachmentDetachRefereeTests`).

**Annotations (M11).** `annotations` counts the annotations the pages list, by subtype, as pikepdf finds them. Left out, the
pages list none, or pikepdf cannot open the file. The unit suite's `CorpusAnnotationTests` holds every document to it, and the
integration suite's holds each annotation's subtype, rectangle, flags, author, text, window, reply and layer to pikepdf's
`annotations` command and to pdf.js's `getAnnotations()`. A remote document may have annotations and no count, not having been at
hand when they were recorded: the integration suite asks pikepdf for the count of each, in the `Remote corpus` job.

**The signed variants (M04)** live under `documents/signed/`, each a recorded transformation of `build_corpus.py` that its
`derivedFrom` names: the signed twin of our contract, approved; certifications followed by changes — at P=2 a field
filled and a countersignature, at P=1 a security store and a document time stamp, a comment under P=2 and under P=3, a
locked field changed beside an unlocked one —; the shadow attacks *hide*, *replace* by font and by a field's appearance,
and *hide-and-replace*; an incremental saving attack; signature wrapping and universal signature forgery, made from the
twin by byte surgery; and the twin's signature dictionary redefined in an object stream. A ZUGFeRD invoice, PDF/A-3u, is approved
the same way: signed, and still PDF/A, which no other committed document is (#1209). pyHanko signs and time-stamps
them (its offline test time-stamper) over a fictitious PKI that the script derives from a fixed seed, so that no key is
committed; pyHanko's clock, the machine's time zone and every random draw these transformations make are fixed, and
pyHanko's messages' lists are sorted, so `build_corpus.py --signed` rebuilds them, from the committed contract and invoice alone,
byte for byte. Each entry carries pyHanko's verdicts like any other. Where pyHanko's answer is a limit of the referee —
its default policy has no rule for annotations and calls every added comment suspicious; on the wrapped, forged and
object-stream signatures it names the revision that last defines the dictionary, and refuses the coverage rather than
judges a change — `REFEREE_LIMITS` in the script, written by hand, gives the library's answer as the signature's
`disagreement`, with the reason: a level, `closesNone`, `notAnalyzed`, or the `coverage` and `revision` of the revision
the range ends with, which placed the dictionary an object stream later redefines. It holds third-party files too where pyHanko
refuses a change for a reason of its own (Legilux's seal, whose security store reuses a number below the signed revision's
`/Size`). One limit is computed instead of written: where pyHanko calls a revision suspicious only because a security
store update modifies or deletes a `/VRI` entry — EU DSS's sheet, the NeoOffice and PostSignum seals —, which ISO
32000-2's permissions count as no change, the script runs pyHanko's default policy again with that one check relaxed
(`vri_entries_renewable`) and records the level it then gives as the library's.

**The damaged copies with a known original (M05)** live under `documents/damaged/`, so that a repair can be compared
with the document it should give back rather than judged against qpdf alone. Beside the five copies of the Chromium
invoice, `build_corpus.py` applies the same damage — no index, shifted offsets, a lost tail, a junk prefix, a lying
`/Length` (`DAMAGES`) — to documents other producers wrote (`THIRD_PARTY_DAMAGES`): LibreOffice's invoice and report,
ReportLab's invoice and form, qpdf's report packed into object streams, whose damage cuts the cross-reference stream
from its object's header, and vendored documents whose license asks nothing of a derivative — public-domain works and
CC0 files, never a remote document. One damage is placed for one file alone (`SOURCE_DAMAGES`): the VA's developer
guide has 32 KiB zeroed inside an object stream's data, as a disk that lost sectors leaves them, so that the qpdf
referee holds on every pull request what the remote PDFBox copy holds only nightly. It also damages the signed twin after its signed revision (`SIGNED_DAMAGES`): an
update appended after the signature, redefining `/Info`, whose `startxref` names its object rather than its table, and
one whose `/Size` leaves the signature's objects past it; the signed revisions keep pyHanko's bytes, so that a repair
that touches them breaks their own byte ranges. Each entry's `derivedFrom` names its original, its `pages` is what
pikepdf still counts — left out where it counts none, the page tree's root lost with the tail —, its
`requiredDiagnostics`, `indexRebuilt` and `findings` are what the damage left in the bytes, written beside the source
where they differ from the invoice's, and pyHanko's verdicts are recorded like any other entry's.
`build_corpus.py --damaged` rebuilds them, from the committed originals alone, byte for byte.

**Form fields and the fillings of one form (M06).** `formFields` is the fully qualified name of every field qpdf's form
helper lists through pikepdf — each field that has a widget —, once each, in its order: `build_corpus.py` records it on
every committed entry (`--committed-only`), every fetched remote one (`--remote`) and every document it builds, opened with
the entry's password, and leaves it out where qpdf lists no field or cannot open the file. `CorpusFormTests` holds the names
the merge of forms gives to it, an encrypted document's waiting for M16. The two fillings of ReportLab's subscription form,
`pyhanko-subscription-form-filled-dupont.pdf` and `-martin.pdf`, are that form with different, fictitious values in every
field, each written as a viewer fills it — the value, a new appearance, the check box's state — in one incremental save by
pyHanko, whose clock and random draws are fixed; `build_corpus.py --forms` rebuilds them from the committed form, byte for
byte, and records the fields of every committed document, hearing no other verdict again.

**The exhibits list with relative links (M06)** is `documents/contract/libreoffice-exhibits-list-fr.pdf`: LibreOffice
exports `sources/exhibits-fr.html` with its links to the exhibits written relative (`ExportLinksRelativeFsys`), and
`qpdf-exhibits-list-fr-uri-base.pdf` is the same document given a base URI (`/URI /Base`) through pikepdf
(`derive_with_uri_base`), so that the rule that resolves a part's relative links against its own base has a real case.
`build_corpus.py --links` rebuilds the two alone.

**The report whose metadata pikepdf wrote (M07)** is `documents/archival/pikepdf-metadata-report-pdfa2b.pdf`: LibreOffice's
archival report, its packet written anew through pikepdf (`derive_with_pikepdf_metadata`), which declares each property's
namespace on the property itself, the PDF/A-2b claim's included. `build_corpus.py --metadata` rebuilds it alone.

**The pages whose geometry changes (M09)** are two. `documents/report/chromium-activity-report-cover-fr.pdf` is a landscape cover
whose band and gauges Chromium fills with gradients: patterns of the page itself, whose matrix a `cm` before the content does not
move. `documents/report/qpdf-turned-annotated-pages-fr.pdf` is Chromium's report with its links, the page a reader annotated and
the subscription form, put together and turned through pikepdf (`derive_turned_with_annotations`), no other committed document
having a page both turned and annotated. `build_corpus.py --geometry` rebuilds the two alone.

`derivedFrom` names, for each variant `build_corpus.py` derives, the source document — an entry of the manifest — and
the function of the script, or of `corpus_images.py`, that makes it (`damage_truncate`, `derive_linearized`), where a producer string once said
"derived from …"; `CorpusManifestSchemaTests` holds both to the manifest and to the script. The print driver's invoice,
scrubbed of its author by `build_word.ps1` from an output the corpus does not hold, is derived without one.

**The image files (M07)** live under `documents/scan/` and `vendor/pngsuite/`:

- `build/corpus_images.py` makes 62 from our own drawing and from the pages of a public-domain scan the corpus holds
  (`vendor/us-federal/finereader8-frb-sr0115-examiner-guidance.pdf`), with Pillow, OpenJPEG and libtiff's `tiffcp`:
  JPEGs in the eight EXIF orientations, with a JFIF density and without a JFIF segment, in gray, CMYK and YCCK, and with
  an ICC profile in three segments; PNGs with a profile, with chromaticities, animated and turned; TIFFs in every
  compression copiers use, in strips, tiles and separate planes, in both bit and byte orders and both photometric
  interpretations; JPEG 2000 files and a raw codestream. `build_corpus.py --images` rebuilds them alone, byte for byte
  under the same pins, and records what Pillow reads in every committed image.
- `vendor/pngsuite/` is Willem van Schaik's PngSuite: every color type, bit depth, interlacing and transparency, and
  files damaged on purpose. The seven files whose text names the author's e-mail address, and the logo, are left out.
- `remote/exif-orientation-examples/` holds one photograph in the orientations 0 to 8. Its repository is under the MIT
  license, but the photograph is a third party's, so it is fetched rather than committed.

**The pieces that link to one another, the portfolio and the scan batch (M07)**, which `build_corpus.py --pieces`
rebuilds alone:

- `libreoffice-linked-pleading-fr.pdf` and `libreoffice-linked-contract-fr.pdf`, under `documents/contract/`, link by
  `GoToR`; `chromium-linked-letter-fr.pdf` links to both by `file:` URIs with `#page=` and `#nameddest=`. Each names the
  others by their corpus file names, in one folder. LibreOffice writes a link to `#page=2` as the named destination
  `page3D2`, which no document defines; the file is kept as it writes it, and
  `qpdf-linked-pleading-fr-page-destinations.pdf` is the same pleading with explicit page numbers there. The pleading's
  third piece, `constat-a-venir.pdf`, is in no set on purpose.
- `qpdf-portfolio-fr-folders.pdf`, beside them, makes the exhibits list the cover of a portfolio: six members, two of
  them no PDF, in folders nested and side by side, compressed and not, under a schema with a hidden field and a sort.
- `documents/scan/qpdf-scan-batch-blank-separators.pdf` holds three scanned documents with a blank page after the first,
  without content, and after the second, whose content paints nothing.

**The acceptance text of M08**, by three producers, which `build_corpus.py --typography` rebuilds alone, with the fonts of
`tests/fonts` and no other: `chromium-`, `libreoffice-` and `weasyprint-typography-fr.pdf`, under `documents/report/`, from the one
source `typography-fr.html`. `CorpusTextTests` holds what is extracted from each to the lines our own document is held to. Of the same
two fonts with CFF outlines, Chromium makes Type 3, LibreOffice Type 1, and WeasyPrint alone keeps their outlines, in subsets embedded as `/OpenType`.
WeasyPrint's packages are pinned in `build/requirements-weasyprint.txt`, apart from what the referees need.

**The paged report of M12**, which `build_corpus.py --paged-media` rebuilds alone: `weasyprint-` and `chromium-paged-report-fr.pdf`, under `documents/report/`, from
`paged-report-fr.html`, in Noto Sans alone. It is the report with what no browser does of paged media: running headers with the title of the chapter and the
sections a page goes from and to, a table of contents with the numbers of pages after dots, chapters that start on the right with a blank page before them, and
landscape annexes whose first page is styled as such. WeasyPrint has all of it, and is what the engine is held to; Chromium has the named pages, the margin boxes
and the counters of pages alone.

**The letterhead of M09**, which `build_corpus.py --letterhead` rebuilds alone: `documents/report/chromium-letterhead-fr.pdf`, a colored band to the
paper's edges, a vector logo, an address block and a footer, with nothing between them, for other pages to be laid over. Chromium paints no
background under it, and embeds a subset of Noto Sans alone.

**The slips of Swiss QR-bills of M10**, which `build_corpus.py --qr-bills` rebuilds alone: `documents/invoice/chromium-swiss-qr-bills.pdf`, five
A4 pages the `qrbill` package draws and Chromium prints: a QR reference with the billing information and two alternative procedures, the same
with neither amount nor debtor, a creditor reference in euros, a gift without reference, amount or debtor, and the largest amount. qrbill has
German, French, Italian and English, not Romansh, and does not print the billing information its code holds. Its packages are pinned in
`build/requirements-qrbill.txt`, apart from what the referees need. The names, addresses and accounts are those SIX's guidelines print.

**The annotated documents of M11**, which `build_corpus.py --annotations` rebuilds alone:

- `documents/contract/pypdf-contract-fr-annotated-without-appearances.pdf` holds an annotation of each class pypdf has, as pypdf
  writes them: none has an appearance, and a note's flags are under `/Flags`, which no reader knows, not `/F`.
- `documents/report/qpdf-reader10-annotated-without-appearances.pdf` and `documents/contract/qpdf-word-file-attachment-without-appearance.pdf`
  are two annotated documents of Reader and of Acrobat without their appearances.
- `documents/form/qpdf-uscis-ar11-xfa-form-decrypted.pdf` is the USCIS form in the clear, for its two layers, one printed and one viewed.
  Its usage rights were signed over the encrypted bytes: their byte range ends after the file does.
- `documents/contract/pymupdf-contract-fr-annotated.pdf` holds every markup subtype but a movie's and a sound's, drawn by MuPDF, and
  `documents/contract/pdfjs-contract-fr-annotated-in-editor.pdf` what pdf.js's own editor writes, driven in Chromium by `pdfjs_editor.mjs`.
- `documents/contract/libreoffice-commented-contract-fr.pdf` is a document's comments exported by LibreOffice, from
  `commented-contract-fr.fodt`: notes without appearance, 0.05 points wide, dated all zeros, a reply no key links to what it answers.
- `documents/contract/pikepdf-contract-fr-review-thread.pdf` and `pikepdf-contract-fr-layers.pdf` are constructions, from the
  specification: replies and review states, and the layers' expressions, policies, radio buttons, lock, configurations and order.
  pdf.js 6.5 and poppler 24.02 show the layers as the lines drawn on them say; `mutool draw` opens the first alternate configuration instead.
- `documents/report/pdfium-*.pdf` are five of PDFium's hand-written templates, `sources/pdfium/*.in`, their offsets computed by the script.

What Foxit, Okular, Acrobat, macOS Preview and Edge write is under `vendor/pdfjs/` (`docs/corpus-sources.md`).

## Use-case categories

The corpus is organized by what the document *is*, not by which feature it exercises, so that coverage
gaps are visible in business terms.

| Category | Represents | Must eventually include |
|---|---|---|
| `invoice` | The highest-volume use case | Line items and totals, logo, accented text, a Factur-X invoice with its embedded XML, a PDF/A-3 invoice |
| `report` | Multi-page generated documents | Table of contents with real page numbers, repeated table headers, page numbering, bookmarks, charts as vector graphics |
| `contract` | Documents assembled from parts | Appendices from third-party files, an existing signature, file attachments, mixed page sizes and orientations |
| `form` | Interactive documents | AcroForm fields, filled and flattened states, field appearances |
| `scan` | Documents that are images | Image-only pages, CCITT and JPEG encodings, a mixed text-and-scan file |
| `archival` | Regulated output | PDF/A-2b and PDF/A-3b, PDF/A-4, tagged PDF/UA-1 and PDF/UA-2, a Well-Tagged PDF declaration, embedded ICC profile, XMP metadata |
| `damaged` | What the world actually sends | Missing cross-reference table, offsets off by a few bytes, truncated tail, junk before the header, several incremental updates, a lying `/Length` |
| `stress` | Scale | A document of several thousand pages, and one with a very large embedded image |

Two categories join with their first documents, each added to the schema's enum by the milestone that brings
them: `message` (M18) — e-mails as clients export them, EML and MSG, and a message printed to PDF — and `print`
(M29) — PDF/X-4 and PDF/X-4p, PDF/VT, spot colors and overprint, a statement as a print provider receives it.

## Test data beside the corpus

Some inputs are not corpus documents — nobody receives them, and no manifest entry describes them — but they are
held to the same discipline: our own or under a license as free as ADR 23 asks, nothing personal, at most 2 MB a
file, their license texts beside them and their origin in a `NOTICE` of their own directory:

- `tests/fonts/` — test faces (M08, M30);
- `tests/pki/` — the fictitious test PKI, as a Certomancer configuration (M26);
- `tests/trusted-lists/` — the pinned trusted-list snapshot, if its reuse terms and size allow (M27);
- `tests/visual/` — approved reference images, M12's and, under `rendering/`, M25's; its `APPROVALS.md` says how a page is approved and why each was.

**Test fonts.** M08's test fonts live in `tests/fonts/`, each under the SIL Open Font License or a license as free,
with its license text beside it. A CJK face is subsetted by fontTools to the ideographs the tests use and a margin,
the command recorded; a subset of a face whose license reserves a name is renamed as the license asks. Their WOFF
and WOFF2 forms are made by fontTools and Google's `woff2_compress`, and hostile fonts by recorded mutations. A face
that cannot be committed — a license that forbids redistribution, a size past 2 MB — is fetched on demand at a
pinned SHA-256, as ADR 32 fetches documents.

## The referees

The tools a test asks about a document run in containers (ADR 27), started once per run by
`tests/AdCodicem.Pdf.IntegrationTests`, with the corpus mounted read-only at `/corpus` and the run's output directory
— where a test writes the document it made, for a referee to read — at `/output`. Each prints the versions that answer
once it is ready. Where Docker is absent a test that needs a referee skips; where `ADCODICEM_REFEREE_REQUIRED` is
set, as in CI, a referee that cannot start fails it.

| Container | Tools | Pinned by | Helpers |
|---|---|---|---|
| `RefereeContainer` | qpdf; poppler's `pdfinfo`, `pdftotext`, `pdffonts`, `pdftoppm` and `pdfsig` (NSS, an empty database, `-nocert`); MuPDF's `mutool` | Alpine 3.21's packages, a stable branch | `PopplerReferee`, `PdfsigReferee`, `MutoolReferee`, and `RunAsync` for qpdf |
| `PythonRefereeContainer` | pikepdf, pyHanko, Pillow, PyMuPDF, which reads and draws pages and compares the drawings with NumPy; pypdfium2, which draws pages with PDFium; poppler, which renders the pages Pillow compares | `Referees/requirements.txt`: every package at an exact version, built wheels only, over Alpine 3.21's Python | `PikepdfReferee`, `PyHankoReferee`, `PillowReferee`, and `VisualReferee`, which holds pages to the images approved for them |
| `BarcodeRefereeContainer` | zxing-cpp and zbar, which read the codes of a page; segno, which makes SEPA codes; poppler's `pdftoppm` and MuPDF's `mutool`, which render it | The `python` image, by tag and digest, zxing-cpp being built for glibc alone; `Referees/barcodes/requirements.txt` at exact versions, built wheels only; Debian's packages, a stable branch | `BarcodeReferee` |
| `SwissQrBillRefereeContainer` | SwissQRBill, which reads and checks the text of a Swiss QR code | A JDK's image, `eclipse-temurin`, by tag and digest; the library at an exact version from Maven Central | `SwissQrBillReferee` |
| `ChromiumRefereeContainer` | Chromium through Playwright, which says what the elements of a page are to a selector | Playwright's own `playwright/python` image, by tag and digest, which brings the browser; `Referees/chromium/requirements.txt` at exact versions, built wheels only | `ChromiumReferee` |
| `VeraPdfContainer` | veraPDF | The consortium's `verapdf/cli` image, by tag and digest | `VeraPdfReferee` |
| `WeasyPrintRefereeContainer` | WeasyPrint, which says what the margins of each page show; poppler's `pdftotext` | `Referees/weasyprint/requirements.txt` at exact versions, those of `build/requirements-weasyprint.txt`, built wheels only, over Alpine 3.21's Python and Pango, with the fonts of `tests/fonts` alone | `WeasyPrintReferee` |
| `PdfJsRefereeContainer` | pdf.js (`pdfjs-dist` under Node) | `Referees/pdfjs/package.json` at an exact version and its lock, `npm ci` without scripts, the canvas binding pages are drawn with included, over Alpine 3.21's Node | `PdfJsReferee`, and `AnnotationRendering`, which compares its drawing of annotations with MuPDF's |
| `Gs1RefereeContainer` | GS1's Barcode Syntax Engine (`gs1encoder` under Node), which reads what a scanner sends | `Referees/gs1/package.json` at an exact version and its lock, `npm ci` without scripts, over Alpine 3.21's Node | `Gs1Referee` |

Each helper returns a typed answer: pikepdf's graph isomorphism between two documents — walked from the trailer's
`/Root`, `/Info` and `/Encrypt`, streams compared by their stored bytes without `/Length`, with what qpdf repaired in
each to read it, since a file whose offsets are wrong is rebuilt into the same graph —, the header version, the
extension level, the XMP properties and an object's value; pyHanko's coverage of each signature; `pdfsig`'s verdict and
signed ranges; the version `mutool info` and `pdfinfo` read; `pdfinfo`'s page count and `pdftotext`'s text, each with
what poppler or MuPDF printed on standard error about the file to give it (`RefereeAnswer`), since both answer on a file
whose table they rebuilt with exit code 0; veraPDF's verdict on the PDF/A claim; what pdf.js shows a viewer's user —
the default visibility and tree of the layers, the page labels —, one JSON line per document for a whole list at once,
since starting Node costs more than reading a small file. Their answers on the committed
originals M03's round trips start from are pinned by `PikepdfRefereeTests`, `PyHankoRefereeTests`,
`PdfsigRefereeTests`, `MutoolRefereeTests`, `PopplerRefereeTests` and `VeraPdfRefereeTests`, so that a slice comparing its output with its input compares against a known baseline; the
isomorphism is itself held to qpdf's own rewrite of each document, and to small files that differ where it must look.
A comparison of a writer's output with its input compares veraPDF's verdicts, claim included, rather than asking only
whether a claim is upheld; one held to poppler's or MuPDF's answer holds it to their repairs too, none where they read
the input as written, while a repair of a committed original is recorded in the test's output, not failed on. A referee
judges what was written from an original only where it read that original: a document pikepdf cannot open at all is
skipped (`PikepdfReferee.CannotReadAsync`), and the pages, the text and the warnings of one qpdf or poppler read only by
rebuilding its cross-reference table are their recovery's, not the file's, so an output is not held to them
(`RefereeRepairs.QpdfReconstructed`, `PopplerReconstructed`). Each
command run in a container is bounded at three minutes. veraPDF's image is written in `VeraPdfContainer` and in each
job's `docker pull`, kept equal by `RefereeImagesTests`, and Renovate proposes its tag and digest in the three at once.

## What the round trip leaves out

M03's round trips — the full rewrite read back, its determinism, the referees' verdicts on what it wrote — run over every
document of the corpus, committed and remote, but three kinds, which the manifest names:

- **Encrypted documents** (`expect.encrypted`): a save needs the file key to write their strings and streams back, which
  the library cannot use until M16. They are not skipped: `CorpusRoundTripTests.Encrypted_documents_are_refused_until_m16`
  asserts every save of them refused, a full rewrite or an update, `PdfEncryptedException`, nothing written.
- **Unsupported documents** (`expect.unsupported`), which the reader cannot open yet, each naming the milestone that will.
- **Documents whose catalog no reader recovers** (`expect.catalogRecoverable: false`): a full rewrite refuses a document
  with no catalog, since the file it would write opens in no reader, and
  `CorpusRoundTripTests.Documents_whose_catalog_no_reader_recovers_are_refused` asserts that refusal instead. An update
  of one is not refused, but writes no packet and cannot raise the version, which a catalog would carry:
  `CorpusIncrementalTests` holds it to that.

A signed document is rewritten with `AllowInvalidatingSignatures`, its broken signatures asserted reported; its default
save is asserted refused. The remote documents join every round trip in the nightly `Remote corpus` job, which also
holds the rewrite of a stream larger than the 1 MB copy buffer — the USGS map's image, the 1902 scan's JPEG 2000 plates —
to one buffer's memory (`CorpusRoundTripTests.Budgets`).

## How a milestone is accepted

Each milestone file lists its acceptance conditions in the form *"these documents, this behavior,
verified by this test"*. A milestone is closed when, and only when:

1. its functional tests pass;
2. its acceptance conditions pass **on the corpus**, in CI, with no document skipped;
3. its performance budgets hold on the `stress` documents;
4. `docs/status.md` records the measurements rather than promising them.

A document that cannot be handled and is not going to be handled in this milestone is not deleted: its
expectation is recorded as unsupported (`expect.unsupported`), with the milestone that will address it. A
document that is valid but exceeds a default reader limit is not such a document: it is opened under the
limit its `readerLimits` raises, and counts as read.
Silence is not an option; a known gap must be written down where the next session will read it. A
milestone is not closed while an entry still names it as the one that will.

A milestone may name **remote documents** in its acceptance conditions (ADR 32). The main CI job never sees
them, so such a milestone is closed only on a green run of the `Remote corpus` workflow, recorded in
`docs/status.md` with its date.
