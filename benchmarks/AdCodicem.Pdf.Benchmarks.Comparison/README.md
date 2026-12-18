# Comparison benchmarks

AdCodicem.Pdf measured against other PDF libraries and tools on the same documents, so that the comparison the
documentation publishes rests on numbers anyone can reproduce rather than on claims. Three parts:

1. **In process**, against the .NET libraries a team would otherwise pick: BenchmarkDotNet, time and managed memory.
2. **AdCodicem.Pdf under JIT and Native AOT**, the same code compiled both ways, in one run.
3. **On the command line**, `adpdf` against qpdf, MuPDF's `mutool`, pdfcpu, pdftk and poppler's `pdfunite`: each job its
   own process, wall time and peak resident memory — and, for every output of the three parts, what it kept.

## In process

| Benchmark | What each library does |
|---|---|
| `OpenBenchmarks` | Opens the document from memory and returns its page count |
| `ContentBenchmarks` | Opens the document and decodes the content streams of every page |
| `MergeBenchmarks` | Opens the parts of a case file and writes one document of them, by default and doing pages only |
| `SplitBenchmarks` | Writes every other page of a document into a new one |
| `EditBenchmarks` | Turns the first page, removes the last, and saves the document in full |
| `IncrementalEditBenchmarks` | The same edit, saved as an incremental update |
| `RewriteBenchmarks` | Opens the document and saves it in full, changing nothing |
| `RepairBenchmarks` | Opens a damaged document — index gone or offsets shifted — and writes a sound one |

The documents are real files from real producers (`ComparisonDocuments`): five sound ones, from a one-page Chromium
invoice to ReportLab's thousand-page journal, through an Acrobat form and a tagged InDesign chapter with three
incremental updates; two case files of them for the merge; four damaged ones for the repair. Every library reads the
same bytes from memory and writes to a stream that counts the bytes and keeps none (`CountingStream`), so none pays for
the disk or for a buffer the size of its output. Each scenario is written once per library, in `Libraries/`, and the
benchmarks, the Native AOT run and the export of outputs all call it.

| Library | Package | License |
|---|---|---|
| AdCodicem.Pdf | this repository | MIT |
| PdfPig | `PdfPig` | Apache-2.0 |
| PDFsharp | `PDFsharp` | AGPL-3.0 (or commercial) since 6.5, which refuses to work until a license is loaded |
| iText | `itext` | AGPL-3.0 (or commercial) |

A library that has no call for a scenario takes no part in it, rather than being made to: PdfPig edits no page in
place, and neither it nor PDFsharp writes an incremental update.

## Native AOT

The same benchmarks, AdCodicem.Pdf's rows alone, compiled with the JIT and with Native AOT in one run, so that the ratio
between them is measured on the same machine at the same time:

```bash
dotnet run -c Release --project benchmarks/AdCodicem.Pdf.Benchmarks.Comparison -- \
  --filter '*.AdCodicem*' --runtimes net11.0 nativeaot11.0 --memory
```

The other libraries are not run that way: iText and PDFsharp declare no support for Native AOT, and a figure from a
library that only happens to run trimmed would not be one a user could rely on.

## On the command line

`cli/compare.py` runs each job — print the page count, merge a case file, keep every other page, turn the first page
(in full and as an incremental update), repair a damaged file — with every tool installed, a warm-up then ten measured
runs, each its own process. It reports the median wall time and the peak resident memory GNU time reads (the `time`
package, which the script needs besides the tools it compares). `adpdf` runs
three ways: framework-dependent with the JIT, as the dotnet tool runs; the same with ReadyToRun code beside its IL; and the
Native AOT binary CI publishes.

```bash
dotnet publish src/AdCodicem.Pdf.Tool -c Release -o /tmp/adpdf-jit
dotnet publish src/AdCodicem.Pdf.Tool -c Release -r linux-x64 --self-contained false -p:PublishReadyToRun=true -o /tmp/adpdf-r2r
dotnet publish src/AdCodicem.Pdf.Tool -c Release -r linux-x64 -p:PublishAot=true -o /tmp/adpdf-aot
dotnet run -c Release --project benchmarks/AdCodicem.Pdf.Benchmarks.Comparison -- --export /tmp/export
pip install --no-deps --only-binary=:all: -r benchmarks/AdCodicem.Pdf.Benchmarks.Comparison/cli/requirements.txt
python3 benchmarks/AdCodicem.Pdf.Benchmarks.Comparison/cli/compare.py --out /tmp/cli \
  --adpdf-jit /tmp/adpdf-jit --adpdf-r2r /tmp/adpdf-r2r --adpdf-aot /tmp/adpdf-aot --export /tmp/export
```

## Fidelity

`--export DIR` runs every in-process scenario once per library and keeps what each wrote, with any library's refusal.
`compare.py` reads those outputs and the command-line tools' with pikepdf: pages, outline items, links, widgets, form
fields, structure tree, page labels, named destinations, size, and whether `qpdf --check` finds the file sound. A merge
that is faster because it drops the bookmarks, or smaller because it drops the form, is not the same merge; the table
says so beside the time.

## What the numbers do not say

- **Like for like, and where not.** AdCodicem.Pdf, PDFsharp and iText return each page's decoded content and nothing
  more. PdfPig has no call that stops there: its pages come parsed into operations and letters, so its
  `ContentBenchmarks` row measures more work, and is labeled so. PdfPig writes a document it read only by building a new
  one page by page, which its rewrite and repair rows say.
- **A merge does what each library's merge does.** AdCodicem.Pdf carries each part's outline, named destinations, form,
  structure, labels and layers, and writes a resource the parts share once; iText's merger carries outlines, and the
  structure into a tagged document; PDFsharp and PdfPig copy pages and their resources. The pages-only rows bring
  AdCodicem.Pdf and iText closer to the others; AdCodicem.Pdf's still carries forms, named destinations and labels.
- **Opening is where the designs differ.** AdCodicem.Pdf reads the cross-reference index and nothing else until asked.
  The `Allocated` column shows what each of the others holds by the time the page count is known.
- **Allocated memory is managed memory only**, as BenchmarkDotNet's `MemoryDiagnoser` reports it; the command-line
  comparison gives the resident memory of the whole process.
- **The command line measures a process.** Its figures include the start of the runtime, which is what a script pays,
  and what the in-process figures leave out.

## HTML to PDF, later

When the HTML engine exists (M12), another benchmark will render the same templates with AdCodicem.Pdf.Html and with
headless Chromium through PuppeteerSharp, measuring time, allocated memory and the resident memory of the process — the
comparison the library was designed to win. Nothing is measured until there is something of ours to measure.

## Running

On demand, like every benchmark in this repository:

```bash
dotnet run -c Release --project benchmarks/AdCodicem.Pdf.Benchmarks.Comparison -- --filter '*' --memory
```

or through the `Comparison benchmarks` workflow (Actions tab → Comparison benchmarks → Run workflow), whose results are
the ones the documentation publishes, cited by run number, runner, date and package versions. Its `aot` input adds the
Native AOT run, after the others in the same job; its `cli` input the command-line comparison, in a job of its own.
