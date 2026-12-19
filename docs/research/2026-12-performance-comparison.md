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
  structure, no deduplication on our side, iText without its outline and tag merging — as near equal work as each
  allows: ours still keeps the form, which the others drop, and its 43 named destinations, of which iText keeps 23.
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
| Merge pages only, 35 / 1,035 pages | 18.7 / 32.6 ms | — | 5.6× / 3.3× ² | 5.1× / 3.7× ² |
| Every other page | 1.18 ms to 31 ms | 2.2× to 79× | **0.78×** to 4.3× | 1.27× to 3.0× |
| Edit, saved in full | 0.66 ms to 23.6 ms | — | 1.8× to 4.3× | 2.4× to 3.4× |
| Edit, incremental update | 0.46 ms to 16 ms | — | — | 1.5× to 2.3× |
| Rewrite unchanged | 0.64 ms to 22.7 ms | 3.5× to 132× | 2.0× to 5.2× | 2.7× to 3.5× |
| Repair | 1.5 ms to 22.4 ms | 2.1× to 13.8× ³ | fails ⁴ | 1.9× to 2.4×, **0.61×** ⁵ |

1. PdfPig parses every operator and positions every letter where the others decode the streams only.
2. iText merging pages only, and PDFsharp's own merge, which keeps pages only already, against our merge doing pages
   only.
3. PdfPig has no repair: it rebuilds the document page by page into a new one, and refuses the invoice without its index.
4. PDFsharp opens none of the four damaged files; iText and PdfPig refuse the invoice without its index, which only
   AdCodicem.Pdf repairs.
5. The Word document of 33 pages: 22.4 ms against iText's 13.7 ms (below); about 2.4 ms with the content rules left out
   of the analysis, which [#1080](https://github.com/AdCodicem/AdCodicem.Pdf/pull/1080) allows.

**Memory follows**: AdCodicem.Pdf allocates the least managed memory in every case, usually by a factor of 2 to 10 —
opening the thousand-page journal, 2.4 MB against PdfPig's 7.4, PDFsharp's 9.1 and iText's 6.2; the closest is decoding
it, 22.2 MB against PDFsharp's 23.7. Merging the
35-page case file allocates 13.7 MB, against 59 MB for PDFsharp, 121 MB for iText and 149 MB for PdfPig; the 1,035-page
one, 19 MB against 89, 144 and 1,589.

**Where it is behind**: in time, splitting the shortest document — 1.18 ms against PDFsharp's 0.92 ms for the invoice;
the report (1.29 against 1.22 ms) and the tagged chapter (7.64 against 7.67 ms) are ties within the noise — and repairing
the damaged Word document, 1.6 times slower than iText. Both are analyzed [below](#where-the-library-is-behind).

## Under the JIT and Native AOT

The same benchmarks, AdCodicem.Pdf's rows alone, compiled both ways and run side by side. Native AOT is slower once
running, by a steady factor, and allocates the same memory:

| Scenario | Under the JIT | Native AOT, against the JIT |
|---|---|---:|
| Open, page count | 32 µs to 3.7 ms | 1.51× to 1.74× |
| Decode every page | 67 µs to 24 ms | 1.07× to 1.32× |
| Merge, by default and pages only | 18.6 ms to 52.8 ms | 1.28× to 1.37× |
| Every other page | 1.26 ms to 28 ms | 1.24× to 1.41× |
| Edit, in full and incremental | 0.49 ms to 24 ms | 1.27× to 1.49× |
| Rewrite unchanged | 0.61 ms to 24 ms | 1.18× to 1.49× |
| Repair | 1.5 ms to 23 ms | 0.99× to 1.31× |

**Why.** A second run took the JIT's dynamic profile-guided optimization away (`DOTNET_TieredPGO=0`) and compiled Native
AOT for this machine's instruction set (`IlcInstructionSet=native`, AVX-512 as the JIT uses), over the opening, the
rewrite, the split and the merge. Without its profile, the JIT is 1.12× to 1.68× slower than the first run's JIT (median
1.39×), near Native AOT's 1.18× to 1.74× (median 1.42×). Within the second run, Native AOT is still 0.94× to 1.52× the
JIT without its profile (median 1.08×): dynamic PGO is most of the gap, not all of it. The JIT devirtualizes the calls its
profile shows to go one way, lays out hot paths and inlines along them; a binary compiled ahead of time has no profile.
The instruction set showed no gain: Native AOT compiled for this machine ran 0 to 28 % slower than the first run's
(median 6 %), the drift of a shared host, which would hide a small gain. BenchmarkDotNet compiles Native AOT optimized for speed; the `adpdf` binary CI publishes is
compiled blended, and optimizing it for speed (`OptimizationPreference=Speed`) gained 0 to 11 % on the command line, for a
binary 6 % larger (12.9 MB against 12.1).

**What it means.** In a process that lives — a server, a batch — the JIT runs the library about 1.3 times faster than
Native AOT once warm. Native AOT pays where the process is short: on the command line, below, it starts in 10 ms against
about 90.

**Against the other libraries.** None of the three declares support for Native AOT, so a team that publishes with it
weighs AdCodicem.Pdf under Native AOT against the others under the JIT. Of the 40 cases where another library does the
same job, AdCodicem.Pdf under Native AOT stays ahead of the fastest of them in 34, and is behind in six. As above, the ratio
is the other library's time divided by ours:

| Case | AdCodicem.Pdf, Native AOT | Fastest other, JIT | Ratio |
|---|---:|---:|---:|
| Splitting the invoice (1 page) | 1.55 ms | PDFsharp, 0.92 ms | 0.59× |
| Splitting the report (3 pages) | 1.73 ms | PDFsharp, 1.22 ms | 0.71× |
| Splitting the tagged chapter (21 pages) | 10.6 ms | PDFsharp, 7.67 ms | 0.72× |
| Opening the journal (1,000 pages) | 5.7 ms | iText, 4.4 ms | 0.77× |
| Repairing the damaged Word document, rebuilding or conservative | 22.8 ms | iText, 13.7 ms | 0.60× |

- The Word document's repair is as far behind under the JIT: Native AOT changes nothing there
  ([below](#repairing-the-damaged-word-document)).
- The short documents' split was level or behind under the JIT already, and Native AOT adds 25 to 40 %.
  [#1073](https://github.com/AdCodicem/AdCodicem.Pdf/pull/1073) takes the invoice's to about 1.3 ms, still behind.
- Opening is the path that loses most without dynamic PGO, 1.5 to 1.7 times: on the thousand-page journal, iText passes
  ahead.
- Everywhere else AdCodicem.Pdf stays ahead: decoding every page 1.35 to 6.6 times faster, merging 1.5 to 3.7, editing
  and rewriting 1.3 to 2.0, repairing the two other damaged files a competitor opens 1.5 to 2.2, opening the four other documents 1.24 to
  9.9, splitting the form and the journal 1.3 and 2.1, and the incremental update 1.06 to 1.6 — its two shortest cases
  within this run's noise.

Our times come from the Native AOT run, the others' from the in-process run. Our JIT times agree between the two runs
within 11 %, except the invoice's opening (23 %, at 42 µs). Scaling our in-process times by each case's Native AOT ratio
instead gives the same six cases.

## On the command line

Each job is its own process: what a script pays, the start of the runtime included. Median wall time of ten runs after
a warm-up, and peak resident memory in MiB as GNU time reads it. `adpdf` runs as the dotnet tool runs (framework-dependent,
JIT), with ReadyToRun code beside its IL, and as the Native AOT binary CI publishes (12.1 MB). A first run, earlier, was
14 % faster at the median and up to 37 % on single cells; the order of the tools changed in 8 of 407 pairs, all but one
within 10 % of each other.

| Job | adpdf JIT | adpdf R2R | adpdf AOT | qpdf | mutool | pdfcpu | pdftk | pdfunite |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Start (`--version`) | 99 / 34 | 86 / 32 | 10 / 11 | 8 / 8 | 5 / 6 | 9 / 12 | 83 / 43 | — |
| Page count, invoice | 256 / 39 | 119 / 38 | 8 / 13 | 7 / 8 | 5 / 8 | 16 / 18 | 198 / 60 | — |
| Page count, journal | 356 / 42 | 151 / 41 | 25 / 15 | 14 / 9 | 7 / 8 | 73 / 28 | 499 / 78 | — |
| Odd pages, invoice | 294 / 47 | 134 / 45 | 12 / 18 | 10 / 9 | 6 / 8 | 17 / 20 | 298 / 67 | — |
| Odd pages, form | 495 / 61 | 259 / 54 | 59 / 26 | 118 / 27 | 23 / 12 | 129 / 35 | 533 / 102 | — |
| Odd pages, tagged chapter | 411 / 50 | 196 / 49 | 35 / 20 | 40 / 12 | 9 / 9 | 74 / 27 | 533 / 82 | — |
| Odd pages, journal | 406 / 51 | 219 / 49 | 34 / 21 | 167 / 14 | 25 / 10 | 188 / 34 | 533 / 82 | — |
| Turn page 1, journal | 357 / 50 | 226 / 49 | 41 / 21 | 214 / 16 | — | 84 / 31 | 488 / 85 | — |
| The same, incremental | 353 / 50 | 178 / 49 | 36 / 21 | — | — | — | — | — |
| Merge, 35 pages | 808 / 71 | 436 / 65 | 122 / 35 | 175 / 47 | 26 / 12 | 221 / 45 | 751 / 107 | 140 / 18 |
| Merge, 1,035 pages | 1,032 / 76 | 595 / 70 | 186 / 40 | 424 / 61 | 85 / 15 | 366 / 55 | 1,005 / 118 | 192 / 20 |
| Repair, invoice without index | 391 / 49 | 174 / 47 | 15 / 18 | fails | 8 / 8 | 25 / 21 | fails | — |
| Repair, shifted report | 449 / 54 | 172 / 48 | 16 / 18 | 19 / 10 | 8 / 8 | 27 / 22 | 317 / 68 | — |
| Repair, damaged CFR | 485 / 54 | 183 / 48 | 17 / 19 | 15 / 9 | 8 / 8 | 23 / 21 | 314 / 67 | — |
| Repair, damaged Word document | 429 / 56 | 204 / 49 | 39 / 20 | 22 / 10 | 8 / 8 | 51 / 23 | 383 / 70 | — |

Times in milliseconds, then peak memory in MiB. `mutool` has no command that turns a page in place, and only `adpdf`
writes an incremental update; qpdf and pdftk refuse the invoice without its index.

- **The dotnet tool pays the JIT on every run**: 250 to 1,000 ms where the Native AOT binary takes 8 to 190 ms, and
  ReadyToRun only halves it. On the merges and the repairs it is the slowest of all, behind pdftk. Most users install `adpdf` as a dotnet tool, which runs the first way.
- **The Native AOT binary is level with qpdf and pdfcpu on small files**, within a few milliseconds of qpdf, and ahead of
  both on the larger ones: the form's split in 59 ms against qpdf's 118, the journal's in 34 against 167, the 1,035-page
  merge in 186 against 424 and 366. It is behind qpdf on the page counts — the form's 17 ms against 9.5, the journal's
  25 against 14 — and on two repairs, the CFR's (17 against 15) and the Word document's (39 against 22). pdftk, on the
  JVM, is the slowest of the other tools.
- **MuPDF's `mutool` is the fastest tool**, 1.4 to 5 times faster than the Native AOT binary, in a third of its memory —
  and it keeps the least: its split and merge drop the form fields, the widgets, the links and the structure tree, keeping
  the outline. `pdfunite` drops the form and the outline, qpdf the outline and the structure when it merges. Of all the
  tools, only `adpdf` and pdfcpu merge keeping fields, outline and structure, and pdfcpu takes 1.8 to 2 times longer.
- **Memory**: the Native AOT binary peaks at 11 to 40 MiB, below the JIT's 34 to 76 and pdftk's 43 to 118; qpdf, mutool and
  pdfunite stay under 20 MiB on most jobs.

## What each output kept

Every output passes `qpdf --check` but four kinds: the repairs of the two damaged files of the Open Preservation
Foundation, whose page content every tool leaves as damaged as it found it; PdfPig's rebuild of the CFR, whose stream
lengths qpdf has to recover; iText's incremental update of the form, whose new cross-reference entries qpdf finds of
an unexpected type; and `pdfunite`'s two merges, which qpdf checks with warnings. Beyond that:

- **Merging**, only AdCodicem.Pdf keeps the form: 406 fields in the merged file, against none for the three others,
  which keep the widgets but drop the `/AcroForm` that makes them fields. The outline (48 items) and the structure tree
  are kept by AdCodicem.Pdf and iText, the named destinations by AdCodicem.Pdf (43) and in part by iText (24). Our merged
  file is the largest — 2.38 MB against 1.44 for PDFsharp and 1.82 for iText — because of what the others drop: the
  form's default resources alone carry a complete 572 KB Arial.
- **Splitting**, AdCodicem.Pdf alone keeps the structure tree, the outline items that point at a page kept and the named
  destinations of the pages kept (24 for the chapter, of which iText keeps 13); its outputs are 53 to 60 % larger than
  PDFsharp's and iText's for it on the tagged chapter and the form, and on par on the journal, which has none of these (772 KB against 768 to 879 KB).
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
  [#1067](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1067), paid in
  [#1073](https://github.com/AdCodicem/AdCodicem.Pdf/pull/1073). Measured before and after in one session, the invoice's
  split goes from 1.12 to 0.97 ms, 14 % faster — about 1.02 ms on the main run's scale, 11 % behind PDFsharp's 0.92 —,
  the form's from 26.4 to 21.6 ms, the default merges are 10 to 14 % faster, the merges of pages only, which compute no
  key, unchanged, and allocations within 1 %.
- **Indexing the structure tree before copying takes 16.5 %.** The index walks the document's whole tree once
  (`StructureIndex`), so that each part learns which elements live from the content on its own pages, in time that
  follows the tree. It is the price of keeping the structure, which PDFsharp drops, and no debt is filed for it.

### Repairing the damaged Word document

iText repairs it in 13.7 ms, AdCodicem.Pdf in 22.4 ms. Opening it and saving it in full takes about 7 ms: the rest is the
analysis the repair runs first, a structural validation that includes the content rules. Five of the file's Flate
streams fail their checksum, and the line-ending repair that recovers them decodes each from its start again for every
candidate it tries — 5.6 ms for one stream of 17 KB. The content rules give the repair no remedy: they only list what it
cannot mend. Two axes, which add up:

- the line-ending search made linear by an inflater whose state can be saved and resumed, filed already as
  [#810](https://github.com/AdCodicem/AdCodicem.Pdf/issues/810) — this file's object 3 is the one it names;
- the content rules left out of a repair's analysis, or run only when the caller asks for the full report:
  [#1069](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1069). It changes what the report lists, so it is the
  maintainer's decision.

The command line shows the same file behind qpdf (39 ms against 22) and `mutool` (8 ms), for the same reason.

**Since.** The maintainer kept the content rules in a repair's analysis by default, and
[#1080](https://github.com/AdCodicem/AdCodicem.Pdf/pull/1080) adds `PdfRepairOptions.IncludeContentRules`, and
`adpdf repair --no-content`, to leave them out; the report names the rules left out. On this file they only add five
warnings that a stream's data is malformed, which the repair leaves alone: the plan, its remedies and the losses are the
same either way. Measured on one machine, in a run of its own (BenchmarkDotNet's short job, confirmed by its default
job):

| Document | Rebuild | Content not checked | Ratio | Allocated |
|---|---:|---:|---:|---:|
| Word document (33 pages) | 20.1 ms | 2.39 ms | 0.12 | 948 → 700 KB |
| CFR (19 pages) | 3.05 ms | 0.88 ms | 0.29 | 345 → 275 KB |
| Invoice without its index | 1.55 ms | 1.12 ms | 0.72 | 395 → 386 KB |
| Report with its offsets shifted | 2.09 ms | 1.64 ms | 0.79 | 641 → 635 KB |

Left out, the Word document's repair is about five times faster than iText's 13.7 ms, by an estimate across the two runs;
by default it stays where it was, and [#810](https://github.com/AdCodicem/AdCodicem.Pdf/issues/810) remains the axis that
would bring the checked repair down.

### The dotnet tool

Installed as a dotnet tool, `adpdf` runs under the JIT and takes 5 to 30 times the Native AOT binary's time — 90 to
250 ms more on the shortest jobs, 390 to 850 ms more on the merges and the repairs, where it is behind every other tool,
pdftk included; ReadyToRun only halves it. The Native AOT binaries CI builds
are not published yet ([#1036](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036)). The .NET 10 SDK packs a tool
per runtime identifier, Native AOT where it is built and framework-dependent elsewhere, so that `dotnet tool install`
would take the fast binary: [#1071](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1071), a decision on what a release
publishes and attests.

**Since.** [#1075](https://github.com/AdCodicem/AdCodicem.Pdf/pull/1075) packs the tool that way: `dotnet tool install`
takes the Native AOT executable on `linux-x64`, `linux-musl-x64`, `win-x64` and `osx-arm64`, the framework-dependent tool
elsewhere, and every release and prerelease attaches the four executables.

### Native AOT once warm

An application published with Native AOT runs the library up to 1.7 times slower than under the JIT — 1.07 to 1.74 on
every path but the repair, up to 1.31 there —, mostly for want of dynamic PGO. A profile under Native AOT would show which calls the JIT's profile devirtualizes; where a few carry
it, they can be made direct, and static PGO — a profile gathered over the corpus and given to the compiler — measured
against it: [#1072](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1072).

**Since.** A profile of the Native AOT binary put most of the gap in the lexer, which Native AOT compiles without the
JIT's profile: it tested every byte's class with a `SearchValues<byte>`, a virtual call the JIT devirtualizes and
inlines and Native AOT does not, behind a check that the class had been initialized; its loops read and wrote the lexer's
fields at every byte; and the number parser and the comment skipper stayed calls.
[#1079](https://github.com/AdCodicem/AdCodicem.Pdf/pull/1079) tests a byte in a 256-entry table, walks locals, and
inlines the number parser, its accumulator and the comment skipper. Measured before and after on one machine, in a run
of its own whose `main`, at 7016806, gives other figures than the run above (BenchmarkDotNet's short job, allocations
unchanged):

| Scenario | Native AOT, against the JIT, before | After | Native AOT, after against before |
|---|---:|---:|---:|
| Open, page count | 1.37× to 1.67× | 1.05× to 1.33×, the form 1.46× | 0.60× to 0.97× |
| Decode every page | 1.09× to 1.42× | 1.04× to 1.22× | 0.75× to 0.93× |
| Merge, by default and pages only | 1.22× to 1.25× | 1.03× to 1.18× | 0.83× to 0.93× |
| Every other page | 1.24× to 1.53× | 1.09× to 1.21× | 0.76× to 0.95× |
| Edit, in full and incremental | 1.21× to 1.50× | 1.04× to 1.24× | 0.74× to 0.91× |
| Rewrite unchanged | 1.26× to 1.51× | 1.12× to 1.31× | 0.72× to 0.94× |
| Repair | 1.05× to 1.48× | 1.01× to 1.30× | 0.81× to 1.01× |

The JIT gains too, up to 21 % on the opening and the rewrite, its profile having inlined most of it already.
On the repair the short job's JIT ran 0.91× to 1.17× its time before; measured again with the default job, it runs 0.93×
to 1.03×, within its noise, which accounts for part of the repair row's narrowing.
Against the other libraries, an estimate, since they were not run again: the report's Native AOT time for opening the
journal, 5.7 ms, scaled by this run's gain, or its JIT time scaled by this run's JIT gain and ratio, comes to 4.1 to
4.3 ms against iText's 4.4, level within the noise; splitting the three short documents and repairing the Word document
stay behind. The `adpdf` binary,
compiled for speed as well (`OptimizationPreference=Speed`, 6 % larger), runs 14 to 19 % faster on the command line, in
a run of its own: 13.5 ms against 16.6 to read the journal's information, 78 against 94 to merge four documents. What remains is dynamic
PGO's own: a static profile closes it except on the decoding, once the tool that writes one is published
([#1078](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1078)).

### Not gaps

- **The merged file's size.** It is the form and the structure the others drop; merging pages only, our file is
  2.05 MB against PDFsharp's 1.44, the rest being the form's fields and resources that only AdCodicem.Pdf keeps.
- **`mutool`'s speed.** MuPDF is 1.4 to 5 times faster than the Native AOT binary, but its split and merge drop the
  form, the links and the structure: not the same work.

### And a correction

The feature comparison still calls PDFsharp MIT; its 6.5, which these benchmarks use, is AGPL-3.0 and refuses every call
until a license is loaded: [#1068](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1068).

**Since.** [#1081](https://github.com/AdCodicem/AdCodicem.Pdf/pull/1081) gives PDFsharp's 6.5 license in the comparison:
the AGPL or a commercial one, which the application loads in code before it creates, opens or saves a document.

## Reproducing it

The comparison project's README gives the commands. The `Comparison benchmarks` workflow runs the three parts on three
GitHub runners at once — with the job set to `Medium`, Native AOT and the command-line job switched on — and uploads the
results, the outputs' fidelity and the versions of the tools. With `Medium`, the in-process part takes over two hours.
