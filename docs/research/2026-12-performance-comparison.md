# How AdCodicem.Pdf compares, December 2026

On 2026-12-18, once M06 had closed, the maintainer asked how the library's performance compares with the alternatives a
team would otherwise pick, on what is comparable, under the JIT and under Native AOT, and what to improve wherever it is
behind ([#1066](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1066)). This page answers from one local run of the
[comparison benchmarks](https://github.com/AdCodicem/AdCodicem.Pdf/tree/main/benchmarks/AdCodicem.Pdf.Benchmarks.Comparison),
extended for the purpose. The figures the user documentation publishes will come from the `Comparison benchmarks`
workflow instead, cited by run number; this run is the analysis.

## What was measured

- **In process**, against the .NET libraries — PdfPig 0.1.16, PDFsharp 6.5.0 and iText 9.8.1.1 — with BenchmarkDotNet:
  opening a document, decoding every page's content, merging a case file, keeping every other page, editing pages
  (turning the first, removing the last) saved in full and as an incremental update, rewriting unchanged, and repairing
  a damaged file. Each library does each job with its own natural call; one that has none takes no part rather than
  being made to. The merge runs twice, as each library does it by default and doing pages only — no outline, no
  structure, no deduplication on our side, iText without its outline and tag merging — so that the work is equal.
- **AdCodicem.Pdf under the JIT and Native AOT**, the same benchmarks compiled both ways in one run, our rows alone:
  iText and PDFsharp declare no support for Native AOT.
- **On the command line**, `adpdf` against qpdf 11.9.0, MuPDF's `mutool` 1.23.10, pdfcpu 0.16.4, pdftk-java 3.3.3 and
  poppler's `pdfunite` 24.02.0, each job its own process: median wall time of ten runs after a warm-up, and peak resident
  memory.
- **What every output kept**, read with pikepdf 10.18.5: pages, outline items, links, widgets, form fields, structure
  tree, page labels, named destinations, size, and whether `qpdf --check` finds it sound.

The documents are real files of the corpus: a one-page Chromium invoice, a three-page LibreOffice report, a ten-page
Acrobat form with 406 fields, a 21-page tagged InDesign chapter with three incremental updates, and ReportLab's
thousand-page journal; two case files of them for the merge, the first four (35 pages) and all five (1,035 pages); and four
damaged files for the repair — the invoice with its cross-reference table gone, the report with every offset shifted, and
two damaged files of the Open Preservation Foundation's corpus, a Distiller 3 CFR (19 pages) and a PDFMaker Word document
(33 pages) whose index points nowhere and five of whose Flate streams fail their checksum.

**The machine**: a cloud container, Intel Xeon at 2.10 GHz, 4 cores, 15.7 GB, Ubuntu 24.04, .NET 11.0.1 (SDK 11.0.101),
RyuJIT x86-64-v4. BenchmarkDotNet's `Medium` job was shortened to fit the session — 6 warm-up iterations of 250 ms, 2
launches of 15 measured iterations, the overhead not evaluated — after the full job proved to take 65 s a case. The
99.9 % confidence margin is within 5 % of the mean for 99 of the 131 cases, and 15 % at worst: a ratio under 1.15× is
within this run's noise. A container shares its host: ratios measured in one run hold better than absolute times.

## In process

Each cell is the other library's mean time divided by ours: above 1, AdCodicem.Pdf is faster.

| Scenario | Our time | PdfPig | PDFsharp | iText |
|---|---|---:|---:|---:|
| Open, page count | 42 µs (1 p.) to 3.77 ms (1,000 p.) | 1.9× to 13.9× | 5.3× to 73× | 1.16× to 27× |
| Decode every page | 67 µs to 25 ms | 21× to 57× ¹ | 1.6× to 17× | 2.4× to 12× |
| Merge, 35 pages | 40.1 ms | 5.9× | 2.6× | 2.7× |
| Merge, 1,035 pages | 59.0 ms | 25× | 1.8× | 3.2× |
| Merge pages only, 35 / 1,035 pages | 18.7 / 32.6 ms | — | — | 5.1× / 3.7× ² |
| Every other page | 1.18 ms to 31 ms | 2.2× to 79× | **0.78×** to 4.3× | 1.27× to 3.0× |
| Edit, saved in full | 0.66 ms to 23.6 ms | — | 1.8× to 4.3× | 2.4× to 3.4× |
| Edit, incremental update | 0.46 ms to 16 ms | — | — | 1.5× to 2.3× |
| Rewrite unchanged | 0.64 ms to 22.7 ms | 3.6× to 132× | 2.0× to 5.2× | 2.7× to 3.5× |
| Repair | 1.5 ms to 22.4 ms | 2.1× to 13.8× ³ | fails ⁴ | 1.9× to 2.4×, **0.61×** ⁵ |

1. PdfPig parses every operator and positions every letter where the others decode the streams only.
2. iText merging pages only, against our merge doing pages only.
3. PdfPig has no repair: it rebuilds the document page by page into a new one, and refuses the invoice without its index.
4. PDFsharp opens none of the four damaged files; iText and PdfPig refuse the invoice without its index, which only
   AdCodicem.Pdf repairs.
5. The Word document of 33 pages: 22.4 ms against iText's 13.7 ms (below).

**Memory follows**: AdCodicem.Pdf allocates the least managed memory in every case but one — opening the thousand-page
journal, 2.4 MB against PdfPig's 7.4, PDFsharp's 9.1 and iText's 6.2 — usually by a factor of 2 to 10. Merging the
35-page case file allocates 13.7 MB, against 59 MB for PDFsharp, 121 MB for iText and 149 MB for PdfPig; the 1,035-page
one, 19 MB against 89, 144 and 1,589.

**Where it is behind**: in time, splitting the shortest document — 1.18 ms against PDFsharp's 0.92 ms for the invoice;
the report (1.29 against 1.22 ms) and the tagged chapter (7.64 against 7.67 ms) are ties within the noise — and repairing
the damaged Word document, 1.6 times slower than iText. Both are analyzed [below](#where-the-library-is-behind).

## Under the JIT and Native AOT

TODO-AOT

## On the command line

TODO-CLI

## What each output kept

Every output passes `qpdf --check` but three kinds: the repairs of the two damaged files of the Open Preservation
Foundation, whose page content every tool leaves as damaged as it found it; PdfPig's rebuild of the CFR, whose stream
lengths qpdf has to recover; and iText's incremental update of the form, whose new cross-reference entries qpdf finds of
an unexpected type. Beyond that:

- **Merging**, only AdCodicem.Pdf keeps the form: 406 fields in the merged file, against none for the three others,
  which keep the widgets but drop the `/AcroForm` that makes them fields. The outline (48 items) and the structure tree
  are kept by AdCodicem.Pdf and iText, the named destinations by AdCodicem.Pdf (43) and in part by iText (24). Our merged
  file is the largest — 2.38 MB against 1.44 for PDFsharp and 1.82 for iText — because of what the others drop: the
  form's default resources alone carry a complete 572 KB Arial.
- **Splitting**, AdCodicem.Pdf alone keeps the structure tree, the outline items that point at a page kept and the named
  destinations (iText keeps 13 of the chapter's 24); its outputs are 20 to 50 % larger for it on the tagged and the form
  documents, and on par on the journal, which has none of these (772 KB against 768 to 879 KB).
- **Editing and rewriting**, AdCodicem.Pdf, PDFsharp and iText keep the same things; PdfPig, which rebuilds page by page,
  drops the outline, the fields and the structure.
- **Repairing**, AdCodicem.Pdf and iText give the same pages, outline and structure on the three files both open.

## Where the library is behind

### Splitting a short document

PDFsharp splits the invoice in 0.92 ms against 1.18 ms; on the report and the tagged chapter, the two are level. Part of the gap is work the others do not do — the structure tree, the outline and the destinations kept
— but a profile of the invoice's split shows two fixed costs that do not depend on the pages kept:

- **The copier's structural keys take 15.7 % of the split, and 18.8 % of the 35-page merge.** Each tag, each 8-byte
  word and each character of a name reaches SHA-256 through a call of its own into the platform's cryptography.
  Gathering the canonical form in a buffer gives the same keys for a fraction of the calls:
  [#1067](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1067), paid in the pull request that follows this one, with
  its benchmark.
- **Indexing the structure tree before copying takes 16.5 %.** TODO-STRUCTURE

### Repairing the damaged Word document

iText repairs it in 13.7 ms, AdCodicem.Pdf in 22.4 ms. Opening it and saving it in full takes about 7 ms: the rest is the
analysis the repair runs first, a structural validation that includes the content rules. Five of the file's Flate
streams fail their checksum, and the line-ending repair that recovers them decodes each from its start again for every
candidate it tries — 5.6 ms for one stream of 17 KB. The content rules give the repair no remedy: they only list what it
cannot mend. Two axes, which add up:

- the line-ending search made linear by an inflater whose state can be saved and resumed, filed already as
  [#810](https://github.com/AdCodicem/AdCodicem.Pdf/issues/810) — this file's object 3 is the one it names;
- the content rules left out of a repair's analysis, or run only when the caller asks for the full report: TODO-REPAIR.
  It changes what the report lists, so it is the maintainer's decision.

TODO-MORE

## Reproducing it

The comparison project's README gives the commands. The `Comparison benchmarks` workflow runs all three parts on a
GitHub runner — the job `Medium`, with Native AOT and the command-line job switched on — and uploads the results, the
outputs' fidelity and the versions of the tools.
