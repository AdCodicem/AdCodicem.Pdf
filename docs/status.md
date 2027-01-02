# Project status

A living file, updated **at the end of every session**. It describes the real state, not intentions.
Keep it short: the history is [`journal.md`](journal.md), and the detail of each pull request is in its body. What
is tracked item by item lives on GitHub since 2026-09-27: each milestone's slices and the known
debt are issues, filed under the [milestones](https://github.com/AdCodicem/AdCodicem.Pdf/milestones) the
Tracking workflow mirrors from `docs/roadmap.md` (*Debt and open points*, below).

## At a glance

- **Current milestone**: **M12 — HTML → PDF engine** (`docs/milestones/M12.md`), opened on 2027-01-01. The maintainer settled the frame of its public API that day
  (ADR 77); what each sub-milestone adds to it is settled as that one opens. **M12.1, the CSS engine**, has all of its slices, [#1517] to [#1524], and its adversarial review ([#1525], `docs/reviews/M12.1.md`): 48 findings kept, of which M12
  had 27 left to pay, in [#1596] to [#1603], and one addition, [#1604]. [#1602] and [#1604] are paid, and the others are being. The majors are the memory of a hostile stylesheet ([#1596]), over 2 GB where the measure below has 1.9, and variables that do not inherit ([#1597]).
    **M12.2, layout, text and pagination**, has all of its slices, [#1535] to [#1546], on `main`, and its adversarial review ([#1547], `docs/reviews/M12.2.md`): 34 findings kept, no blocker, of which M12 has 22 left to pay, in [#1628] to [#1636], nine of them majors. **M12.3, tables**, has its first two slices, [#1585] and [#1586], and **M12.4, flexible boxes and grids**, has begun ([#1615]).
  - **What is there**: the contract of the renderer, `IPdfRenderer`, in the abstractions; the package `AdCodicem.Pdf.Html`, with `PdfRenderer` and
    `AddPdfRenderer`; and the guards of a document's length, elements, comments, depth and pages ([#1517]).
    What a document names is loaded from the places allowed, and from nowhere else: folders, embedded files, the application's own resolver; its stylesheets are read with their imports, their
    conditions answered for paper and their nested rules laid flat ([#1522]), and say what they have that is not supported.
    Its CSS is read in tokens, rules and declarations ([#1518]), its selectors matched as Chromium matches them, under guards of their own ([#1519]), its rules cascaded with the engine's own
    stylesheet, HTML's presentational attributes and the `style` of each element ([#1520]), and the style of each element computed, each property of the declared level described once in a data
    file, with `var()`, `calc()` and `@property` ([#1521]), which the site's page *CSS support* is written from, with what a render applies of it ([#1523]).
    **A document is laid out** in boxes and lines, page after page, and drawn: blocks, with their margins, borders and background colors, and lists ([#1535]); texts in the fonts they ask for,
    shaped by HarfBuzz under a guard ([#1536]), in lines ([#1537]) that are read both ways by UAX #9 and drawn in order ([#1538]); counters, the styles of `@counter-style`, markers and quotes, the
    number of a page among them ([#1543]); justified lines, and words cut at their end by the hyphenator of the options ([#1539]); each page as `@page` asks for it, and ended where CSS asks
    ([#1540], [#1541]); floats, with the text beside them, and positioned boxes, the fixed ones on every page ([#1542]); tables, with the widths of their columns as the stylesheet says or as what they hold asks, captions, spans and borders apart
    or shared, over pages between their rows ([#1585], [#1586]). Its boxes are held to Chromium over 82 fixtures and 527 documents of the W3C's tests, its tables over 299 more, its lines over 55 bodies, 142 texts beside floats and 50 fixtures of two directions. The text of the
    contract comes out as Chromium's, each word within a point of its place; the invoice is on one page and the report on four, as Chromium has them.
    **What is laid out as blocks until its slice lands**, and reported by `layout.mode-unsupported`: flexible boxes, grids and columns. A header of a table is not shown again on the next page, and a row is cut by none, until the next slice ([#1587]).
    **What is in the margins of pages is drawn** ([#1544]): numbers, strings and elements that run, each of them as WeasyPrint has it, marked as artifacts of pagination; an element that runs is written once for the pages it is
    alike on. How many pages there are in the document, or in the invoice a page is of, is drawn there once it is known, in one layout; in the text it takes more, four at most ([#1545]).
    **What comes next**: what the reviews of M12.1 and M12.2 left, the majors first; the rows of tables over pages ([#1587]), and the boxes side by side that flexible boxes and grids share with them.
    **No suite runs on Windows or macOS**, where the confinement of folders has code of its own ([#1621]): whether CI has those jobs is the maintainer's to say.
  - **The regression threshold** of the visual references (`tests/visual`): rendered at 150 dpi, a pixel differs when a channel is more than 2 of 255 away; at most 0.01 % of the
    pixels of a page may, and no region of them over 3 pixels. A removed word is a region of 136.
  - **Measured**, on the three French sources of the corpus: 13 to 25 ms a document once the code is warm, and 2 to 3 MB. 32 M characters of ordinary text are 6,595 pages, in 11 s and 0.8 GB. A hostile document
    as long takes 27 s and 2.2 GB at the most by its lists, 12 s and 3.2 GB by its inline boxes, 20 s and 1.1 GB by lines of Arabic, 15 s and 1.1 GB by lines kept as they are (`pre`), 11 s and 1.8 GB by tables, 8 s and 1.8 GB
    by one word, and, measured before this layout, 24 s and 1.9 GB by its stylesheet, whose guards end it.
    **Memory** ([#1546]): a report given in sections holds 0.9 MB at its 10th page and at its 500th; given whole, 25 MB at the start, about 25 KB a page, let go as the pages are written. To find where a line ends allocates
    nothing once the faces are warm; to make the line takes about 0.9 KB. The values of Bootstrap's stylesheet are read in 1.8 ms and 1.8 MB (`StyleBenchmarks`, a short job). Styling the report a hundred times over with Bootstrap, 13,806 elements,
    takes 65 ms and 6 MB from the text of the stylesheets to the styles (`CascadeBenchmarks`), and putting 1,000 characters in lines 112 µs and 65 KB, short jobs too.
    With no allocation: 11 to 21 ns a character to find where lines may end, 2 ns to find the direction of French and 16 to 20 ns of Hebrew or Arabic, about half a microsecond to cut a word.
- **Last milestone closed**: **M11 — Annotations and optional content** (`docs/milestones/M11.md`), on 2027-01-01: its exit criteria ticked, the remote
  rows on `Remote corpus` run 298, green on the closing group's branch at `ba49869a`, before its last commits, with all 263 remote documents, and every issue filed under the
  [M11 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/12) closed. It opened on 2026-12-31. The maintainer settled its public API
  that day (ADR 76). Its slices, [#1433] to [#1445], were written in parallel sessions, and followed by the adversarial review ([#1446]).
  - **What is there**: the layers of a document read ([#1441]) — `document.Layers`, its configurations, what each shows on a screen, on paper and exported, a content that waits on
    several, visibility expressions included —, held to pdf.js and to pikepdf over the corpus, with three validation rules; a magnification as a value object; the corpus of
    annotated and layered documents ([#1445]), 263 remote documents with those of it that may not be redistributed; every annotation read, listed as JSON and validated ([#1433]);
    `IPdfAnnotator`, which puts on a page a text marked four ways ([#1434]), notes with their replies and review states, carets and drawn pins ([#1435]), free texts and stamps a
    reviewer can move ([#1436]), shapes, lines and ink ([#1437]), and links ([#1438]), each drawn in the file, tagged where the document is, and refused where it would break a claim;
    layers removed, or fixed as they show ([#1443]); annotations removed, by a filter or one at a time, given the appearance they lack, or flattened into their pages ([#1439],
    [#1440]); layers added, and every mark put in a layer, on paper alone or on the screen alone ([#1442]); `adpdf annotations`, `adpdf flatten` and
    `adpdf layers`, and what `adpdf stamp` gained: an annotation, a layer, one medium alone ([#1444]).
  - **Its adversarial review** ([#1446], `docs/reviews/M11.md`), by a fresh session: 77 findings, five of them blockers and three major. 38 were fixed with it, 37 were filed under M11
    in nine issues and are paid, with the debts of the slices, in [#1500], [#1509] and [#1514]; two are recorded on [#1450].
  - **Measured** (short jobs, the corpus's 1,000-page journal, a full rewrite then an update): the save alone takes 10.4 and 7.2 ms;
    a note and a highlight on every page 99 and 101 ms, 41 MB allocated; a stamp on every page as an annotation 75 and 71 ms, 31 MB; a thousand notes on one page 60 and
    57 ms, 28 MB. From the journal so annotated: a layer removed 75 and 72 ms, 33 MB; its 3,000 annotations removed 55 and 65 ms, 26 MB; flattened 165 and 171 ms, 76 MB, and
    with the layers applied 183 and 270 ms, 94 MB; listed in 31 ms and 20 MB, and as JSON in 47 and 43 ms, 28 MB. A layer taken out of the content of a guide of 49 pages takes 35
    and 24 ms, 10 MB. A stamp seen on paper alone takes 341 ms and 129 MB, where one seen everywhere takes 308 ms and 117 MB (`MarkAnnotationBenchmarks`, a full rewrite).
  - **Still wanted**: a real document reviewed in an annotation tool, with replies and review states ([#73]).
- **Closed before it**: **M10 — Barcodes** (`docs/milestones/M10.md`), on 2026-12-31: its exit criteria ticked, the remote
  rows on `Remote corpus` run 291, green on the closing group's branch at `2bde4265`, with all 251 remote documents, and every issue filed under the
  [M10 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/11) closed. It opened on 2026-12-30. The maintainer settled its public API
  that day (ADR 75).
  - **What is there**: the package `AdCodicem.Pdf.Barcodes`, with its API baseline and one pack script for both releases ([#42]); Code 128, EAN-13, EAN-8,
    UPC-A and UPC-E ([#1398]), QR Code ([#1400]), Data Matrix ([#1401]) and PDF417 ([#1402]), drawn as vectors on any canvas; GS1 data, checked against GS1's
    own dictionary, in the three codes that take it ([#1403]); in the core, the drawing that knows its page ([#1399]);
    the QR code of a SEPA transfer ([#1404]); the Swiss QR-bill's data ([#1405]) and its slip ([#1406]); codes on stamps, exhibit stamps and
    Bates numbers ([#1407]); the barcode specification, which
    names a code and its size in a line of text; in the tool, `adpdf barcode`, `adpdf qrbill`, which checks a bill given as JSON and draws its slip, and the codes of
    `stamp` and `bates` ([#1408]).
  - **Its adversarial review** ([#1409], `docs/reviews/M10.md`), by a fresh session: 35 findings, none of them major. 24 were fixed with it, and the 11 others, in six
    issues, [#1422] to [#1427], are paid in one group, with [#1428], found on the way ([#1431]).
  - **By the maintainer's hand**: the codes of the Swiss variants through SIX's validation portal ([#1432]), which the milestone was closed without.
- **Closed before M10**: **M09 — Content on existing documents** (`docs/milestones/M09.md`), on 2026-12-30: its exit criteria ticked, the remote
  rows on `Remote corpus` run 289, green on the closing group's branch at `cdf2011a`, with all 251 remote documents, and every issue filed under
  the [M09 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/10) closed. It opened on 2026-12-29. The
  maintainer settled its public API that day (ADR 74). Its fourteen slices of code, [#1313] to [#1326], were written in
  parallel sessions, and followed by the adversarial review ([#1327]).
  - **What it adds**: `IPdfStamper` puts stamps and watermarks ([#1316]), headers and footers ([#1319]), pages of other documents,
    images and drawings ([#1320]), the stamps of a case file's exhibits, with their separator pages ([#1321]), and Bates numbers,
    a set numbered one document at a time ([#1322]). A mark waits in the change set and either save writes it, in a prefix and a
    suffix around the page's own content, which is never written again ([#1313]); it is an artifact, is held to what the document claims
    to conform to ([#1317]), and is found again, replaced or removed ([#1323]). `document.Pages` and `Pages.Only(…)` change boxes, crop,
    fit to a size, straighten and normalize ([#1324], [#1325]), `IPdfImposer` lays pages on sheets and booklets ([#1314]), and a save
    says what it does with a signed document whatever changed ([#1318]). Six values with a rule are types ([#1315]). `adpdf` has
    `stamp`, `bates`, `normalize` and `impose` ([#1326]).
  - **Beside its slices**: what M08 left as nullable values, strings and bare references is said by types ([#1329], the maintainer's
    request); an update of a file whose index was rebuilt writes again each stream whose `/Length` is wrong, which left pages blank in
    MuPDF ([#1363]).
  - **Its debts, paid**: those of the marks ([#1374]), of the layers ([#1361], [#1375]) and of the geometry ([#1334], [#1335], [#1377]).
  - **The review** ([#1327], `docs/reviews/M09.md`), by a fresh session: 48 findings kept, one of them major, 27 fixed with it, 19 filed under
    M09 in nine issues, [#1383] to [#1391], one under M23 ([#1392]) and one recorded on [#1221]. The nine, and [#1394] found on the way, are paid in
    one group ([#1396]).
  - **Measured** (short jobs, the corpus's 1,000-page journal, a full rewrite then an update): the save alone takes 8.8 and 5.7 ms;
    a watermark 75 and 76 ms, 45 MB allocated; a footer 82 and 80 ms, 45 MB; Bates numbers 79 and 79 ms, 44 MB; both 89 and
    98 ms, 53 MB; fitting to A4 73 and 75 ms, 40 MB. A letterhead under every page takes 65 ms and 36 MB, a page of its own on each
    155 ms and 104 MB, and the sheets of four pages 62 ms and 46 MB. What a save retains grows by 0.15 MB at most from the first tenth of
    the pages to the last (`StampMemoryTests`), under a budget of 1 MB.
    An update that writes 200 MB of streams again, 4,000 of them with a wrong length, takes some 510 ms against 105 to 123, holds 76 MB
    against 68, and doubles the output.
  - **The cross-engine threshold**: rendered at 150 dpi, a pixel differs when a channel is more than 24 of 255 away, with no match within
    one pixel; at most 1 % of the pixels of the region compared may, and no region of them over 144 pixels. The pages straightened differ by 0.000 %. veraPDF upholds the
    claims of documents to conform after each of 111 marks and under 22 letterheads.
- **Closed before M09**: **M08 — Fonts, text and content streams** (`docs/milestones/M08.md`), on 2026-12-29: its exit criteria
  ticked, the remote rows on `Remote corpus` run 280, green on the closing group's branch at `0ea1ba0d`, with all 251 remote documents,
  and every issue filed under the [M08 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/9) closed. It opened on
  2026-12-28. The maintainer settled its public API that day (ADR 72): generation in sequence through `IPdfGenerator`, a font
  registry that is a service, five font value objects, the reader of content streams internal, and the Liberation set shipped as
  the release's own files compressed with Brotli, in place of WOFF2 (ADR 73).
  - **What it adds**: a document generated page by page, with text drawn in the fonts an application registers, embedded as
    subsets ([#1247], with [#1277]), or in the standard 14, which are named and not embedded ([#1243]), text in what several
    pages repeat and the document's language ([#1272]); `adpdf fonts` ([#1250]). Inside the library: the tables, metrics and character maps of TrueType and OpenType fonts ([#1240]), their outlines, `glyf` and CFF
    ([#1241]), their subsets ([#1244], [#1245]), content streams written, read as operators and checked for balance ([#1242]),
    WOFF 1.0 and WOFF 2.0 decoded ([#1248]), and the resumable inflater that repairs a Flate checksum wherever the changed line
    ending lies ([#810]). The font registry ([#1247]): the fonts an application adds, the one that draws each part of a
    text, and how wide a text is. A character no font asked for has, a standard one included, is drawn with another registered, a
    bold or an oblique none has is imitated, and the report says each. The twelve Liberation
    fonts, in the package `AdCodicem.Pdf.Fonts`, and one of them in the core, which a registry given no font holds ([#1249], ADR 73, which closes [#34]). Embedding ([#1246], with [#1267]): a run of glyphs already shaped is drawn with its font
    embedded, as a subset where the license allows one, and its text extracts exactly.
    Memory is held to budgets over 1,000 pages, and what is embedded to what is drawn ([#1251]).
  - **The review** ([#1252], `docs/reviews/M08.md`), by a fresh session: 29 findings kept, 21 fixed with it, 8 filed under M08
    ([#1296] to [#1303]), paid in one group with what the remote corpus found ([#1294]). Left under M23 by them: [#1304], [#1306].
  - **Measured**: a font opens in 0.67 µs; a character is mapped and measured in 15 ns; a glyph's box takes 60 ns (`glyf`) and
    446 ns (CFF); an operator takes 24.5 ns to write and 64.7 ns to read. Each but the opening allocates nothing. A Latin web font
    is decoded in 192 µs (WOFF 1.0) and 668 µs (WOFF 2.0). A page of about 5,300 characters is generated in some 250 µs, and 100
    of them in 27 ms, 830 KB allocated in all; with a registered font, 100 pages take some 105 ms, against 23 ms with a standard one
    in the same short run. A document of 1,000 pages holds 50 KB of heap (budget 128 KB) with a standard font and 1,042 KB (budget
    1,536 KB) with one embedded: the font's program, 411 KB, and some 500 KB kept of the text of the densest page for the next. Either
    grows by 20 KB from 10 pages to 1,000 (budget 40 KB).
    A subset is written in some 29 µs (`glyf`) and 72 µs (CFF), short runs both.
- **Closed before M08**: **M07 — Case-file completion** (`docs/milestones/M07.md`), on 2026-12-24: its exit criteria ticked,
  the remote rows on `Remote corpus` run 272, green on the closing branch at `bd1dd72c`, with all 251 remote documents, and
  every issue filed under the [M07 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/8) closed. It opened on
  2026-12-23. The maintainer settled its public API that day (ADR 68), then its options' builders (ADR 69) and that an invalid
  state is not written (ADR 70). Its slices ran in parallel sessions, and those ready together landed as one group, a commit
  each (ADR 71).
  - **What it adds**: page selection and collation ([#1110]), the splits by ranges, page count and labels ([#1112]), by
    bookmark, with the links across parts ([#1113]), and by file size and separator pages ([#1114]), outlines and their JSON
    ([#1115]), the links between pieces ([#1116]), the corpus's formats beyond PDF ([#1117]), image pages for JPEG and
    JPEG 2000 ([#1118]), TIFF ([#1119]) and PNG ([#1120]), portfolios ([#1121]), the pruning of what pages copied
    ([#1111]) or inserted ([#1130]) do not use, and the signature values a copy still carried ([#925], [#1014]). One index of
    the catalog serves all the parts of a split ([#1151]). `adpdf` has `images`, `collate`, `outline`, `split` and `unpack`,
    replaces a file only with `--overwrite` and writes into a pipe or a device ([#1122], [#1189], [#1196]). Every options
    type has its builder ([#1126]), and the internal code passes no bare null but two, kept on purpose ([#1140]).
  - **The review** ([#1123], `docs/reviews/M07.md`), by a fresh session: 29 findings kept, 15 fixed with it, 8 filed under M07
    ([#1209] to [#1216]), 5 under M23 ([#1217] to [#1221]). The eight, the three found while paying them ([#1223], [#1225],
    [#1226]) and one the group's checks found ([#1232]) are paid in one group. Left under M23 by them: [#1224], [#1228] to [#1231]
    and [#1233]; [#1227], a merge of PDF/UA-2 documents that broke the claim it kept, is paid on 2026-12-25,
    and its review filed [#1236] and [#1237], two rarer shapes that still do.
  - **Memory, against the heaviest page or header**: a split of the USGS volume of 1902 holds 0.5 to 0.9 MB, its heaviest
    page 2.2 MB; of Title 42 of the US Code, 6.3 MB, bound 12 MB; of the 1000-page journal, 0.9 to 1.0 MB; of the Kernel
    guide by bookmark, 7 to 10.9 MB, bound 22 MB. A plan of 1,000 parts holds 0.54 MB. A volume of 100 images allocates
    10 MB, whether their data weighs 8 MB or 500: it follows their headers. Unpacking a member of 32 MB holds 1.2 to 3.4 MB,
    bound 8 MB.
- **Performance comparison** ([#1066], in [#1070], 2026-12-18, the maintainer's request): the comparison benchmarks
  measure merging, splitting, editing in full and incrementally, rewriting and repairing against PdfPig, PDFsharp and
  iText, AdCodicem.Pdf under the JIT and Native AOT, and `adpdf` against qpdf, `mutool`, pdfcpu, pdftk and `pdfunite`, with
  what each output kept; the `Comparison benchmarks` workflow runs all three, and the published figures will cite one of
  its runs. One local run is analyzed in [How AdCodicem.Pdf compares](research/2026-12-performance-comparison.md):
  faster than the three libraries in nearly every case, and the only one to keep a merged form; behind PDFsharp on
  splitting a one-page document and iText on repairing a damaged Word file; Native AOT up to 1.7 times slower than the
  JIT once warm before [#1079], still ahead of the others under the JIT in 34 cases of 40. Filed under M23: [#1067] (structural keys hashed a few bytes at a time, paid in [#1073]: the invoice's
  split 14 % faster, the default merges 10 to 14 %), [#1069], [#1071], [#1072]; [#1068] corrects the feature comparison's PDFsharp license.
  [#1071] is paid with [#1036] in [#1075] (2026-12-19, the maintainer's choice, ADR 66): `AdCodicem.Pdf.Tool` points to a
  Native AOT package for `linux-x64` (glibc 2.28, linked on AlmaLinux 8), `linux-musl-x64`, `win-x64` and `osx-arm64`,
  each packed on its system by `pack-native.yml`, and to the framework-dependent `AdCodicem.Pdf.Tool.any` elsewhere;
  every release and prerelease attaches the four executables with their notices, attested with the packages. Every tool
  package but the pointer carries `NOTICE` and the licenses of what it compiles in. The tool runs on a thread with an
  8 MiB stack, without which the musl executable read every document as nested too deep, and CI holds every executable
  to the .NET tool over the corpus on its system. Filed under M23: [#1074] (the Windows executable is not code-signed),
  [#1076] (a library caller on the main thread under Native AOT on musl meets the same stack misread).
  [#1072] is paid in [#1079] (2026-12-19, the maintainer's choice: the code, then static PGO measured and left): the
  lexer tests a byte's class in a 256-entry table rather than a `SearchValues<byte>`, which Native AOT left a virtual
  call, walks locals rather than its fields, and inlines the number parser and the comment skipper; Native AOT goes from
  1.05–1.67 times the JIT to 1.01–1.33 (opening the form 1.46), the JIT gains up to 21 %, and `adpdf`, compiled for
  speed as well, 14 to 19 % on the command line. A static profile would close the rest except on the decoding; `dotnet-pgo`,
  which writes it, is not published: [#1078], under M23. [#1069] is paid in [#1080] (2026-12-19, the maintainer's
  choice: the content rules kept by default, an option to leave them out): `PdfRepairOptions.IncludeContentRules` and
  `adpdf repair --no-content` leave them out of a repair's analysis, and `PdfRepairReport.SkippedRuleIds` names the rules
  left out; the plan answers the findings it keeps as it would, but a stream whose data does not decode and a change made
  after a signature go unreported. The damaged Word document's repair goes from 20.1 to 2.4 ms that way, ahead of iText's
  13.7; checked, it stays behind until [#810]. [#1068] is paid in [#1081] (2026-12-19): the feature comparison gives
  PDFsharp's license from 6.5, the AGPL or a commercial one, loaded in code, checked by two independent passes. [#1076]
  is paid in [#1082] (2026-12-19): `limit.nesting-depth`'s reference and *Read or refuse a document that reaches a limit*
  say that the stack's case is lifted by a thread started with an explicit stack size, which a Native AOT application
  for `linux-musl` needs on its main thread; the maintainer filed the runtime's side as dotnet/runtime#139732
  (2026-12-22), which the reference now links, closing [#1083] in [#1102]. [#1074] is closed in [#1090] (2026-12-19, the maintainer's choice): the
  executables stay unsigned, as qpdf's and MuPDF's are, and `adpdf` is not offered on the Microsoft Store; SignPath
  Foundation and the Store, chosen in [#1086] and [#1088], are set aside. [#1089] plans where `adpdf` is distributed:
  macOS and Linux through a Homebrew tap of the project's own, [#1084]; winget through a manifest in winget-pkgs,
  [#1085]; then a Scoop bucket, a container image and `.deb` and `.rpm` packages. The tap,
  [AdCodicem/homebrew-tap](https://github.com/AdCodicem/homebrew-tap), updates itself: its `update` workflow, every six hours since 2026-12-25,
  checks the executables of the release it follows against the release's attestation, renders the formula, installs
  and tests it on macOS Arm64 and Linux x64, checks that Homebrew left the macOS executable unquarantined, and commits
  it. The preview of 2026-12-21 stopped before publishing, its notes refusing the hyphen of the platform packages' IDs
  and a timing test past its bound among the whole suite's theories, both fixed in [#1092]; `0.2.0-preview.1164`,
  dispatched that evening, is the first to attach the executables, and `brew install adcodicem/tap/adpdf` installs it
  since, unquarantined, its ad hoc signature valid. [#1084] is closed in [#1093]: *Install the tool*, `SECURITY.md`,
  `GOVERNANCE.md`, `ARCHITECTURE.md`, `docs/security-assessment.md` and `docs/releasing.md` describe the tap. The Scoop
  bucket, [AdCodicem/scoop-bucket](https://github.com/AdCodicem/scoop-bucket), which the maintainer created on
  2026-12-22, follows the tap's design on Windows: its daily `update` workflow checks the `win-x64` executable and the
  notices against the attestation, renders `bucket/adpdf.json`, installs it with Scoop on Windows, runs `adpdf`, a
  rebuild repair and the result's validation, checks the installed file against the attestation, and commits it;
  `scoop install adcodicem/adpdf` installs `0.2.0-preview.1164` since, documented in [#1097]. Left of the comparison's
  debt: [#1089], whose [#1085] waits on the first stable release; and [#1078] until `dotnet-pgo` ships. [#1094],
  filed under M23 in [#1093], is paid in [#1095], below. [#1099] adds the Linux packages: every release attaches the
  linux-x64 executable as `adpdf-<version>-linux-x64.deb` and `.rpm`, built by nFPM in its pinned image
  (`packaging/linux/nfpm.yaml`, `linux-packages.sh`), read for their five files and no script, installed, run and
  removed on the oldest and newest Debian and RHEL lines (`linux-packages-check.sh`) by `ci.yml`'s `packages` job and by
  a read-only `linux` job of `preview.yml` and `release.yml` before the push, then attested and attached with the
  executables; the first preview after the merge is the first to carry them. [#1100] adds the container image,
  `ghcr.io/adcodicem/adpdf:<version>`: the linux-musl-x64 executable on Alpine 3.24 with `libssl3`, run as uid 10001
  (`packaging/container/Dockerfile`, `container-image.sh`), checked — the release's executable, a rebuild repair
  without network, its result validated — and scanned by Grype, which holds it back for a high or a critical
  vulnerability with a fix it lacks, before anything is pushed (`container-image-check.sh`), by a read-only `image` job
  of `preview.yml` and `release.yml`, and by `ci.yml`'s `packages` job, where a finding is a warning; their
  `image-push` job, the one holding `packages: write`, pushes that archive once nuget.org has the version, never over a
  version the registry has, and attests it in the registry (`container-push.sh`); `latest` and `<major>.<minor>` move
  only to the highest stable version. The first push, `0.2.0-preview.1172` on 2026-12-22, created the package public:
  it takes the repository's visibility. That preview's prerelease job could not tag its commit, `main`'s workflows having
  changed since, and the maintainer pushed the tag. That hand repair, which `releasing.md` gives, is the accepted answer
  (the maintainer's decision, [#1107]).
- **CI's native legs** ([#1094], in [#1095], 2026-12-22, the maintainer's decisions, ADR 67): GitHub abandoned
  `native / osx-arm64` three times on 2026-12-21 for want of a macOS Arm64 runner, and `gate` held [#1092] and
  [#1093]. A pull request now runs `pack-native.yml`'s legs and `packages` only when it changes a path off
  `native-inputs.sh`'s list of paths with no effect (`docs/`, root Markdown but `README.md`, `.claude/`, `tests/` but
  the corpus, `.github/` but workflows and scripts); `gate` (`ci-gate.sh`) tolerates on a pull request a macOS leg the
  run's jobs show never got a runner, with a warning; a push to `main`, `preview.yml` and `release.yml` require every
  leg, and `native-retry.yml` re-runs theirs up to twice, fifteen minutes apart, when macOS got no runner.
  `native-scenarios.sh` holds the three rules; the documentation-only [#1096] showed the legs skipped and `gate`
  green, and was closed unmerged. The retry loop's rare wrong endings are fixed, and the loop is held by scenarios
  run against a fake API and clock ([#1098], in [#1101]). A re-run that builds the site again names its Pages
  artifact after its attempt, so its deployment no longer fails and ends the retries early ([#1103], in [#1104]).
  `preview.yml` deploys the site after a run that publishes only once its publish job has succeeded, so a macOS leg
  without a runner no longer labels the site with a version nuget.org lacks ([#1105], in [#1106]).
- **Closed before M07**: **M06 — Pages and case-file assembly** (`docs/milestones/M06.md`), on 2026-12-18: its exit
  criteria ticked, the remote rows on `Remote corpus` run 258, green on [#1063]'s branch at `8234303`, the tree `main`
  holds at `525aeef` once it merged, with all 242 remote documents, and every issue filed under the
  [M06 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/7) closed, 74 of 74. It opened on 2026-12-12: its
  slices were issues [#880] to [#891], the adversarial review [#892] last, beside the debts filed under it — [#815] and
  [#869]; the `help wanted` [#65] and [#66] moved to M07 on 2026-12-16. [#869] is paid (2026-12-16, Clément's choice): a save of a document whose catalog's `/Pages` names no
  page tree reports `write.pages-lost` and points to a repair, and the referees expect the loss on the corpus's one such
  file. The page debts [#935], [#936], [#937] and [#984] are paid together (2026-12-16); their review found [#1000] (a
  cache keyed by the change count, met again after a restored mark). The page cleaner's debts [#1007], [#1008] and [#1009],
  which the stopped review found, are paid together (2026-12-17): a shared `/K`, `/Kids`, `/Names` or parent-tree value
  walked once by the object its chain of references ends at, fields judged in post-order, beads once across articles,
  the structure also walked from the parent and ID trees and up `/P`, and every destination, action, key, annotation,
  article and name owners share read once; the 1040 form keeps 53 widgets after page 0 goes. Their review filed [#1017]
  under M06 and [#1022], [#1023] under M23. [#1000] and [#1017] are paid together (2026-12-17): the page list, the labels
  and the attachments are kept by a state of the change set that a restored mark never meets again for other edits, and
  pages removed together leave their nodes and the page list in one pass; their review filed [#1025] and [#1026] under
  M23. The maintainer's decisions of 2026-12-12, recorded in ADR 63 (accepted the same day): the assembly is a service,
  `IPdfAssembler` and `PdfAssembler`, as repair is; page edits go through `PdfDocument.Pages` and wait for the save;
  slices 1 to 3 run in order, then 4 to 10 in parallel threads, the tool (slice 12) from the start. Accepting ADR 63,
  the maintainer made every service an interface and an implementation, never a static class; the services already
  written are brought to that shape in their own thread and ADR.
  - **Slice 1** ([#880]) is done in its pull request: `PdfDocument.Pages`, a `PdfPageCollection` of `PdfPage`
    (effective media, crop, bleed, trim and art boxes as `PdfRectangle`, `Rotate` normalized, `UserUnit`,
    `Resources`), the four inheritable keys taken from the path walked down, never `/Parent`; the pages M02's walk
    counts, a kid that is no page a blank US Letter stand-in, a repeat bounded by the object count
    (`pages.repeats-cut`). Every committed document lists its manifest's count; pikepdf, which pushes inherited
    attributes down, agrees page by page on every one it reads but `handwritten-dict-is-stream.pdf`, whose stream page
    it does not list (`PageTreeRefereeTests`). Listing the 1000-page journal's pages allocates 2.4 MB (budget 3.5 MB).
  - **Slice 2** ([#881]) is done in its pull request: `PdfPageCollection.Rotate`, `RemoveAt`, `Move`, `InsertBlank` and
    `AddBlank` change a regular tree in place — only the nodes on the page's path and the page recorded in the change
    set —, refusing a tree that lists a page or node twice, holds a kid that is no page or writes a page inside its
    node (repair first). A rotation writes the page's own `/Rotate`; a page moved under another node writes what it
    inherited; a page removed leaves the document, and `PageReferenceCleaner` drops every reference to it — links,
    outline destinations, named destinations, open action, structure content, widgets and fields, article beads —,
    each reported in `PdfSaveResult.Report`, a `PdfOperationReport` of `PdfOperationEntry` under `PdfOperationCodes`.
    The certified US Code refuses a rotation (`PdfSignatureInvalidationException`). Every committed document of three
    pages or more, edited and saved both ways, lists its pages as qpdf does (`PageEditRefereeTests`, run locally with
    pikepdf: 82 of 82). A full rewrite after a page was moved, removed or added writes a fresh balanced tree (32 kids a
    node, slice 3's `BalancedPageTree`), each page carrying what it inherited and every other node named by nothing
    ([#903], in its pull request); a tree the walk found cut or irregular, or one a repair attaches pages to, keeps its
    shape, and an incremental update writes only what changed.
  - **Slice 3** ([#882]) is done in its pull request: `PdfPageCollection.Extract` writes pages into a new document, and
    the internal `PageAssemblyWriter` merges pages of several documents, the assembly service's core (slice 11). Numbers
    are reserved ahead — catalog, a balanced tree of 32 kids a node, pages —; `PdfObjectCopier` copies each part's
    closure through a remap table and a queue, streams encoded, a page reference through the page map or to nothing,
    never `/Parent`, the tree or the catalog; `StructuralKeys` keys what resources and appearances reach (SHA-256 of the
    canonical form, references by their target's key, color profiles on their decoded bytes, a cycle by identity), never
    pages, content or what carries `/StructParent(s)`. Every catalog key but `/Pages` is dropped and reported
    (`assembly.catalog-entry-dropped`). Every committed document split in two halves and joined back lists its pages
    with their attributes (`CorpusPageCopyTests`, 388 cases); qpdf `--check` and pdftotext read the 172 committed ones as
    the originals (`PageCopyRefereeTests`, one run of the container; checked locally with pikepdf and poppler 24.02).
    Merging the Chromium report with its two qpdf rewrites writes each font program once, in under half the inputs'
    bytes. Copying pages in place into an open document (`Insert` from another document) did not come with slice 11:
    the review filed it under M06 ([#1038]).
  - **Slices 4 to 10** run side by side since 2026-12-13, each in its own thread, over one structure agreed between them
    ([#886]): `CatalogAssembly` builds the output's catalog from `CatalogMerge`s, one per family of keys of the table —
    every part analyzed before a page is copied, readied and collected around the copy of its pages, the catalog written
    last —, and `PdfObjectCopier.Carry` gives a part's value as the output holds it. A key no merge carries is dropped
    and reported, a `/Names` dictionary key by key.
  - **Slice 4** ([#883]) is done in its pull request: a copy or a merge of pages carries what leads into them
    (`DestinationsMerge`). Each part's explicit destinations land through its page map, an index made the page it named;
    the named destinations of every part's `/Dests` and `/Names /Dests` become one string name tree (`NameTreeWriter`),
    the base keeping its keys and a later colliding one taking the smallest free `~n` (`NameKeys`), every link, go-to
    action and outline item of its part following (`assembly.destination-renamed`). A name the document written does
    not hold is never left to resolve elsewhere: a link goes (`assembly.link-removed`), an outline item loses its
    destination while an item below it stays and goes otherwise (`assembly.outline-item-dropped`), any other go-to's
    `/D` is written null (`assembly.action-destination-removed`). Outlines are placed `Keep`, `Nest` (under the part's
    title) or `Drop`, walked from `/First` and `/Next` once with a visited set, `/Count` worked out again with its sign;
    the base's `/OpenAction` is remapped. The internal `ICopyRewriter` lets a merge rewrite what a part's copier writes;
    what many values share is looked up once and written once, through chains of references too. A structure
    destination (`/SD`) and an item's element (`/SE`) stay where slice 9's merge writes their element, and go otherwise.
    `GoToR` waits for M07, the public rename map for slice 11's plan. The three acceptance volumes
    (`CorpusAssemblyTests`) keep every bookmark and link on its page shifted by its part's offset — 22, 0 and 180
    bookmarks, 35, 24 and 80 internal links, 23 and 69 URI links, the course's quarter turns —, and the sixteen
    colliding names of the report's three copies are renamed; pikepdf, which runs qpdf's check, and pdf.js resolve them
    the same way (`DestinationRefereeTests`, `DestinationPdfJsRefereeTests` through the shared referee's `navigation`
    command; checked locally with pikepdf 10.18 and pdfjs-dist 6.5.438).
  - **Slice 5** ([#884]) is done in its pull request ([#922]): `PdfDocument.Pages.Labels` reads `/PageLabels` into
    `PdfPageLabels` — ranges of `PdfPageLabelRange`, a style, a prefix, a start —, its keys bounded by the page count
    and its strings by the new guard `MaxPageLabelLength` (4,096, `limit.page-label`). An edit keeps each page's label
    with it, an inserted page continuing the label before it. `PageLabelsMerge`, in the table, labels a
    merged document by `PdfPageLabelPlan`: `Keep` each part's own labels (none written when no part has any),
    `Continuous`, `PerPart` with a prefix a part, or `Explicit` ranges checked against the pages at analysis. The
    manifest records qpdf's labels (`expect.pageLabels`) for the 32 committed documents that carry some; the reader
    agrees on each, edited or not, and qpdf and pdf.js label the merged sets as each plan asks (`PageLabelRefereeTests`,
    `PageLabelPdfJsRefereeTests`). Its debt [#935] is paid (2026-12-16): an edit plans the labels it writes back and takes
    their object numbers, all or none, before its first change.
  - **Slice 6, forms** ([#885]) is done in its pull request: `AcroFormMerge` carries each part's form — the fields with
    a widget on a page copied, the rest pruned and reported —, renames a later part's colliding field to the smallest
    free `_n` (nest, join and refuse internal until slice 11), unites `/DR` and rewrites `/DA` where a font is renamed,
    sets `/NeedAppearances`, `/SigFlags` and `/CO`, removes `/XFA`. `expect.formFields` on 43 committed documents; the
    two Cerfa forms merge into 426 names, pikepdf agreeing field by field; two fillings of the subscription form keep
    both values. Debt: the `Join` path before slice 11 ([#929], paid in slice 11), `/DR` nested direct to the parser's depth ([#930],
    paid: each category written as an object of its own);
    found beside it, a shared `/Annots` walked per page in page removal ([#936]), a large page tree node parsed again
    for each page that inherits from it ([#937]), both paid (2026-12-16): a shared array is read once, at the end of its
    chain of references, and the page list keeps what the nodes above the page made last gave.
  - **Slice 7, the rest of the catalog** ([#886]), done. Merged into the table: layers (groups unioned and never
    shared, `/D`'s `ON`, `OFF` and `Locked` unioned with `/BaseState /OFF` turned into `OFF`, each part's `/Order` under
    its title, `/RBGroups`, `/AS` by event and category, `/Configs`), output intents (one per subtype, profiles compared
    on their decoded bytes, `assembly.output-intent-conflict`), `/Extensions` (highest level per prefix), `/Perms` (usage
    rights removed, `assembly.usage-rights-removed`; DocMDP left to slice 10), the base's `/AA`
    (`assembly.document-action-dropped` for the others), viewer preferences, page mode and layout, `/Requirements`, and
    every key no row names from the base. pdf.js joins the referees (`PdfJsRefereeContainer`, pinned with its lock), and
    holds the layers' visibility; qpdf's JSON holds the extensions. Then `/Threads` (each article with the beads on pages
    copied, in a ring of its own, `assembly.thread-shortened`) and the conformance-claim rule: the base's `/Metadata`,
    its PDF/A and PDF/UA claims kept only when every part makes the same, the intents agree and name one profile, the
    merged layers keep the rules on optional content every part kept, the parts and the output are tagged where the claim
    asks for it and the version suits it, otherwise taken out of the packet and reported
    (`assembly.conformance-claim-removed`); veraPDF upholds every claim kept on the corpus (`ConformanceClaimRefereeTests`).
    Then the `/Names` trees no other slice owns, on [#918]'s and [#919]'s seams: `/AP`, `/Templates`, `/Pages`,
    `/Renditions`, `/AlternatePresentations` and `/JavaScript` merged by key, a later colliding key renamed
    (`assembly.name-renamed`), scripts carried, never run, and reported (`assembly.active-content-carried`); `/IDS` and
    `/URLS` unioned. Then typed viewer preferences: `PdfViewerPreferences` and the open value objects `PdfPageMode`,
    `PdfPageLayout`, `PdfReadingDirection`, `PdfPrintScaling`, `PdfDuplex`, read through `IPdfDocument`, set over the
    base's by `AssemblySettings`. Last, `/URI`, through slice 4's copy rewriters: the base's kept; a later part's relative
    URI actions made absolute against its own base (RFC 3986, `assembly.uri-base-resolved`), within `MaxObjectLength`
    (`limit.object`), or, with no base of its own under the base's, reported (`assembly.uri-base-changed`); the exhibits
    list LibreOffice writes with relative links, and its variant given a base, join the corpus. Every key the table names
    now has its merge but `/Version`, which the writer sets, and `ContainerWalk` walks a copied value's containers once
    each for both rewriters. Its debt:
    [#945] is paid: what a name tree's walk leaves out is reported once a document and a tree, by every reader of a
    tree a merge makes (`names.tree-entries-ignored`); [#934] is paid: a read the walk's guard cuts while a merge reads a part
    refuses the save, checked after each part's analysis, preparation and collection against the cuts counted when its
    walk began. Its review left [#984] (a page list walked past a cut kept for a later save, paid 2026-12-16: it serves
    that walk alone) and [#985] (the assembly's
    inspection takes a version need with no cut check).
  - **Slice 8** ([#887]) merged ([#943]): `IPdfDocument.Attachments` lists, reads, adds, replaces and removes
    the files a document carries at its three levels — the `/EmbeddedFiles` tree and catalog `/AF`, a page's `/AF` and
    `FileAttachment` annotations, an annotation's `/AF` —, a file's bytes read from the caller's `Func<Stream>` only as a
    save writes them, its `/Size` and `/CheckSum` from a managed MD5 (RFC 1321; browser WebAssembly has none), and read
    back a piece at a time, Flate inflated through one 64 KB buffer. A key met again in the tree, and what else its walk
    leaves out, is reported (`attachment.tree-entries-ignored`); `/RF` is read as absent. `AttachmentsMerge` merges the
    parts' trees, a colliding key given the first free suffix (`assembly.attachment-key-renamed`), and unions their
    `/AF` (`assembly.associated-files-combined` past one part); a portfolio's files stay its own. `expect.attachments`
    is asserted on every committed document; pikepdf and pdfdetach read the same files, byte for byte (checked locally
    on 174 documents, pikepdf). `NameTreeReader` and `NameTreeWriter` ([#918]) are shared with slices 4 and 9.
    `AttachmentBenchmarks` (short job): the managed MD5 takes 1.4 to 1.5 times the BCL's; a 4 MB file read streamed
    allocates 64 KB in 3.7 ms, where decoding it whole allocates 15.7 MB in 7.2 ms.
    Then, on Clément's two answers, in a follow-up pull request: a file's content is a `Func<Stream>` or a `Stream` the
    caller holds, read from where it stood when given and left open, sought back for each read, a second read refused
    where it does not seek; and a file is pinned on a page as a `FileAttachment` annotation, without appearance until
    M11, refused on a document that claims PDF/A or PDF/UA, or that is PDF 2.0 and the area more than a point; M11 draws
    and tags it, which pays [#956] and [#959]. [#932], [#957] and [#958] are paid (2026-12-17): a Remove or a Replace takes out of
    the session's change set the objects the collection added for the file it takes out, which nothing else holds, and
    out of an annotation the collection changed last, so an incremental update writes none of the file's bytes; an edit whose file the document's PDF/A claim does not admit, or a removal that breaks it, throws
    `PdfConformanceException` before anything changes (Clément's choice; `PdfAttachmentSpec.IsPdfA`, the tool's `--pdfa`
    and exit 4); an incremental update past `PdfSaveOptions.IncrementalMemoryLimit` (4 MB) spills the revision to a
    temporary file, beside the target of `Save(path)` or in `TemporaryDirectory` (Clément's choice). Left: [#1004],
    [#1005], [#1019], [#1020].
  - **Slice 9** ([#888]) is done in its pull request: `StructureMerge` carries `/StructTreeRoot`, `/MarkInfo` and `/Lang`.
    Several parts give one `Document` element over a `Part` for each tagged part (`PdfStructurePolicy.Nest`, with its
    language where it differs from the first part's), or over their top-level elements (`Keep`); one part keeps its
    tree's shape; `Drop` leaves it out. The parent tree's keys are given anew in the order the copy meets them, a form
    XObject copied for two parts keyed in each; role map, class map and identifiers renamed where they collide (a standard
    type a part remaps too, in a volume; a type mapped to itself kept), each reported; elements whose content lies only on
    pages left out pruned; an untagged part reported. Elements the parent tree names that the tree does not reach, as
    LiveCycle forms' `Form` elements, are written outside the tree; those of an old tree a save left behind are not.
    A document's tree is walked once per assembly however many parts give it (`StructureIndex`, [#944]), with an explicit
    stack, each element once; each part writes the elements over its own pages. veraPDF's PDF/UA-1 profile passes the
    volume of the three PDF/UA-1 documents, slice 7's catalog included ([#921] closed), and fails on the IRS 1040 copied
    no rule its source passes. pikepdf reaches the volume's 1,605 marked-content identifiers once each, but the one a
    source's orphan figure held (run locally; the Python container cannot reach its package index here). Reviewed in
    seven rounds and mutated. Debt: [#939] and [#951], paid together (a key into the parent tree an annotation written
    direct holds given anew; the parent tree's entries and `/P` followed to where their chains end, an old tree's
    elements a kept entry names reported); [#944] paid with slice 11.
  - **Slice 10** ([#889]) is done in its pull request: no signature survives a copy of pages. `PdfSignedPartPolicy`
    (`CarryUnsigned` by default, `AttachOriginal`, `Refuse`) and `PdfCertifiedPartPolicy` (`Refuse` by default, `Insist`),
    public for slice 11's options, decide before a byte is written; each signature value is left out of the copy and its
    field reported (`assembly.signature-not-carried`), a certification insisted on reported void; `AttachOriginal` attaches
    the part's file, its exact bytes, to its first page as a `/Source` associated file and lists it in `/EmbeddedFiles`
    through slice 8's `AttachmentsMerge`. `Pages.Extract` refuses a certified document unless `AllowInvalidatingSignatures`.
    `/DSS` and `/Legal` are dropped and reported, a portfolio's cover carried and its members counted. A later part's
    version need raises the output's, the part named in the report. pyHanko validates every attached original as intact
    and finds no signature in the merged volume; `pdfdetach` takes each original out byte for byte. Its debt [#928] is
    paid (a signed widget the form does not reach is found on the part's pages, left out, reported and refused as a
    field is), and with it most of [#925]; M07 paid the rest: the value of a direct kid that inherits `/FT /Sig`, and that of
    a field that inherits it, which only an action on a copied page names ([#1014]), are left out and reported too.
  - **Slice 11** ([#890]), done. Its first pull request: `IPdfAssembler` and `PdfAssembler` — `Analyze` reads each
    part (a file, a stream a factory gives, or an open document; `PdfAssemblyPartOptions.Pages` takes `PdfPageRange`s) and
    returns an `IPdfAssemblyPlan`, `Write` writes it through `PageAssemblyWriter` and returns its `PdfOperationReport`;
    progress under the new `PdfProgressStage.Analyzing`, then `Writing` ([#940]). Its second pull request makes the slices'
    policies public options: `PdfAssemblyOptions` takes `PageLabels`, `FieldCollisions`, `Structure`, `SignedParts`,
    `CertifiedParts`, `PageMode` (`UseOutlines` by default), `PageLayout` and `ViewerPreferences` (`DisplayDocTitle` by
    default); `PdfAssemblyPartOptions` a part's `Title` (its bookmark, its `Part` element's `/T`, its layer group),
    `Outline` (`PdfOutlinePlacement`, now public), `LabelPrefix` and `FieldGroupName`. A part's `/Version` is no longer
    reported dropped ([#962]). Its third carries into the report the diagnostics reading each part raised during the write,
    under the part, and the writer's (`PdfOperationReport.Diagnostics`, `PdfOperationDiagnostic`), and gives the report as
    JSON (`WriteTo`, `ToJson`). The write now holds one part open at a time (Clément's choice, 2026-12-15): a file or a
    stream is opened for the merges' analysis, closed, opened again for its copy, closed; the plan finds each part's
    signatures, refuses what its policy refuses and finds the version each needs, before a byte is written. Measured on
    100 corpus documents: holding them open costs about 15 MB, an open about 1.3 ms. Its fourth holds the write to its
    memory budget (`CorpusAssemblyTests.Budgets`, in the timing job): ten, fifty and one hundred committed documents,
    the retained heap sampled at every tenth of the output. Measured on 2026-12-15: 0.4, 2.4 and 4.6 MB at the peak,
    while a large part is open (ceiling 10 MB); 13.5 KB a document left held at the end, the plan's metadata (budget
    20 KB). A part copied had kept its reader through its destination map, 38 KB a document, before this pull request.
    Every acceptance merge written twice gives the same bytes. `AssemblyBenchmarks` (short job, 2026-12-15): ten
    documents merged in 5.6 ms held open and 14.5 ms from files opened again for each pass (fifty: 29 and 72 ms), the
    price of one part at a time over documents whose reads the caller's instances already cached; twenty pages of the
    1,000-page journal extracted in 0.5 ms, 465 KB allocated. Its fifth adds `WriteAsync`: the writer deferred, the
    copier writes the data of the streams it meets at fixed points — after a part's preparation, after each page, after
    its catalog, and between the steps the catalog's merges take, the outline 64 items a step and the parent and identifier trees
    a node a step ([#972]) —, the same in both writes, which give the same bytes;
    an attached original goes a buffer at a time. Its acceptance rows left without a test are written ([#973]): pages
    extracted alone, moved or turned keep the boxes and resources they inherited, qpdf agreeing through pikepdf; every
    page of every committed document extracted alone and joined back shows what it showed, qpdf `--check` and pdftotext
    agreeing; popups keep their markup (where it lies on a later page too, since [#974]) and multimedia annotations are
    reported as active content carried; only a document's latest revision is copied, pdftotext showing none of the text
    an earlier one held; a field tree that loops, or a widget that is its own parent, is repaired and reported
    (`assembly.field-tree-repaired`); `adpdf info` gives the manifest's pages and `adpdf merge` the service's bytes and
    report. Extracting twenty pages of the United States Code's Title 42 (remote, 9,302 pages, 37.6 MB) holds the
    retained heap 11.6 MB above where it stood, measured on 2026-12-15 for four, twenty and two hundred pages alike —
    the page index and the reader's caches — under a ceiling of 24 MB, in 1.1 to 1.7 s.
    Its sixth reads a document given as several parts once ([#926]): its destinations and outline land on whichever of
    its parts copies their page. The structure tree is read once per document too ([#944]): the document's first tagged
    part builds a `StructureIndex` — the elements in the order a walk enters them, each one's first parent and place, the
    content each page holds and the parent tree's entries, numbers only —, its last lets it go, and each part writes the
    elements over its own pages. Six hundred one-page parts of a tagged 600-page document: 43.7 s before, 0.2 s after;
    `StructureAssemblyBenchmarks` (short job): 150, 300 and 600 parts nested in 16, 39 and 207 ms, dropped in 6, 24 and
    90 ms. A part no longer lists every page of its document ([#977]), nor reads its form's exclusions and annotations
    again ([#976]): its report names a field removed or an open action left out once per document. The plan now holds each part to what it
    analyzed ([#966], [#969]): a file's length, last `startxref` and `/ID`, a document's edits, and the writing
    assembler's signature policies; the report carries what the analysis raised and counts what a full record could not
    keep (`PdfOperationReport.SuppressedCount`); a file given as several parts reports its
    readings once, and the write reads a part under the reader options of its analysis ([#983]). The remote rows' expectations were wrong on four documents, the library
    right ([#981]). [#934] is paid. The join of fields under `Join` ([#929]): a kid put under an earlier part's group
    keeps what it inherited where that group gives another, a third part joins what a second gave, the work follows the
    kids joined, a joined widget loses its field triggers and the report says so, and a join or a refusal acts only
    where the milestone's rule says two names collide. The remote rows passed on a green `Remote corpus` run of `main` on 2026-12-16 ([run 49673898235](https://github.com/AdCodicem/AdCodicem.Pdf/actions/runs/49673898235)). A part whose version need a cut read lowered is refused at its analysis ([#985]). Slice 11 is done. Absurd counts in the catalog merges cost linear work: a portfolio's shared name-tree arrays ([#1010]), a layer configuration's category and intent arrays ([#1011]), and color profiles, decoded once per document and object within one budget per operation ([#1012]).
  - **Slice 12, the command-line tool** ([#891]), done. `AdCodicem.Pdf.Tool` installs `adpdf` with its six verbs:
    `info`, `validate`, `repair` ([#894]), `pages` ([#909]), `merge` ([#947]) and `attachments` ([#954]), each with
    `--json` against a published schema and the one exit-code table, 7 added for an output not written. Its own argument
    parser, measured: the AOT binary weighs 9.79 MB, System.CommandLine would add 0.7 MB. `ci.yml`'s `tool` job builds
    the AOT binary for `linux-x64`, `win-x64` and `osx-arm64` and holds the Linux one to the .NET tool over the corpus.
    `info` gives the pages, their labels, page mode and layout and the files carried; the outline, form fields and
    conformance claims wait for M07, M16 and M15's public APIs ([#1001], [#1003], [#1002]). `merge --plan` reads a JSON
    plan naming the assembly's and each part's policies, `adpdf-merge-plan-1.json` ([#963]). `merge --json` lists
    the assembly report's diagnostics beside its entries, within `adpdf-merge-1.json`, and its text counts them
    ([#967]). An encrypted file's document information is withheld, ciphertext until M16 ([#1013]).
  - **Documentation** ([#989]): the pages the milestone names are written, each in its Diátaxis section. The tutorial
    *Assemble your first case file* (`tutorials/first-case-file.md`) makes one case file of two received documents — a
    contract labeled `i` to `3` with three bookmarks, an annex labeled `A-1` and `A-2`, written by ReportLab in
    `samples/FirstCaseFile` —, a bookmark for each and every label kept; `FirstCaseFileTutorialTests` holds it to its
    sample, as `FirstStepsTutorialTests` holds the first, both through `TutorialTests`. The explanation *Merge fidelity*
    (`concepts/merge-fidelity.md`) says what an assembly carries, the catalog's policies by kind, forms, conformance
    claims, signed and certified parts, the structure, and what M07, M09 and later milestones add. The milestone's list
    names the guide as it exists (`guides/assemble-documents.md`); the introduction and `architecture.md` (the copier,
    the page map, deduplication, the catalog's merges, the tool) say what M06 built. The review set `roadmap.md` to
    in progress, and M06's features with it; `FeatureTablesTests` refuses one available before M06 closes.
  - **The review** ([#892], `docs/reviews/M06.md`, 2026-12-17), by a fresh session over [#893] to [#1027]: 19 findings
    kept, none refuted. Fixed in its pull request: M06's section of the threat model, the roadmap and the feature
    tables, ADR 9's amendments, the package descriptions, the specification's drift and, as the maintainer decided,
    ADR 61 and 63 brought in line with the plan and the `Writing` stage. Filed under M06, which waits on them: [#1029]
    (the tool exits with a stack trace on a valid file that reaches a guard), [#1030] (one color profile of more than
    1 MB under two encodings taken for two), [#1031] (the assembler not registered for dependency injection), [#1032]
    (`PdfOpenAction`), [#1033] (the size row), [#1034] (the determinism property), and by the maintainer's choice
    [#1037] (the base part, the caller's metadata and dates, deduplication off) and [#1038] (pages from another
    document inserted in place). Under M23: [#1035] (fuzzing three new readers), [#1036] (attested binaries).
  - **The review's first five issues** are paid together ([#1040], 2026-12-18): `AddPdfAssembler` and an `Assembler`
    configuration section register the assembler ([#1031]); `adpdf` ends a run the library cannot go on with exit code 3
    and one line, every verb taking `--no-limits`, which a guard's message names ([#1029]); a color profile is compared
    by its decoded bytes whatever its size, a lone Flate profile inflated and hashed 64 KB at a time, under a new guard,
    `MaxProfileDecodeLength` (256 MB a document, `limit.profile-decode`, [#1030]); the size row holds its three sets
    ([#1033]); the determinism property draws 24 plans from the corpus ([#1034]).
  - **The open action** ([#1032], [#1042], 2026-12-18): `IPdfDocument.OpenAction` reads the catalog's `/OpenAction` as a
    `PdfOpenAction` — a `PdfDestination` (a page index, one of ISO 32000's eight `PdfDestinationFit`s and the numbers it
    takes), or the action as the document holds it, a go-to's named destination looked up as an assembly lands it —, a
    destination read only where pdf.js opens one; `PdfAssemblyOptions.OpenAction` sets where a volume opens, a page past
    the last the plan writes refused before anything is written; `adpdf merge --plan` takes it as `openAction` ([#1037]).
    Left under M06: [#1037] and [#1038].
  - **The base part and deduplication off, the first of two pull requests of [#1037]** ([#1048], 2026-12-18):
    `PdfAssemblyOptions.BasePart` names the part whose catalog is the base — its metadata and claims, document
    information, an intent's subtype, open action, preferences, language, base URI and document actions, the version
    and cross-reference format a save keeps —, the pages keeping the plan's order and a base past the last part refused
    before anything is written; the claims and intent subtypes of the parts before it are held as values until its
    catalog is read, a base other than the first opened once more as the write begins. `Deduplicate = false` copies each
    part's objects as its own. `adpdf merge --plan` takes `basePart`, `deduplicate` and `openAction`. The base's
    `/PrintPageRange` names the pages its pages are written as, an insertion's too. Filed under M23: [#1050] (pieces of
    the base's document reported as dropped), [#1051] (named-destination keys held once a part), [#1052] (the base's
    unparsed packet reported without its part). The second pull request, the caller's metadata and dates, closes
    [#1037].
  - **The caller's metadata and dates, the second pull request of [#1037]** ([#1054], 2026-12-18):
    `PdfAssemblyOptions.Information`, a `PdfDocumentInformation` — the six text entries and the two dates, none the
    clock's —, replaces the base's `/Info` whole, and `PdfAssemblyOptions.Metadata` stands in for the base's packet, one
    the library cannot edit refused when the assembler is built. The two forms are settled by the rules a save applies
    (`MetadataPlanner.Settle`), in PDF 2.0 also when no option is given; the claims of the caller's packet go through the
    claim rule, a base claim it drops reported as not carried; under a PDF/A-4 claim in PDF 2.0, `/Info` keeps
    `/ModDate` at most (ISO 19005-4, 6.1.3). `adpdf merge --plan` takes `information` and `metadata`, a packet file of
    16 MiB at most. A PDF/UA claim falls with a title the caller's information takes out. veraPDF upholds the PDF/A-1b,
    2b, 3u and 4 claims of volumes given the caller's information, and PDF/UA-1 beside its title. Filed: [#1053] under
    M28 (a PDF 2.0 save of a PDF/A-4 document writes dates into `/Info`); [#1055] and [#1061] under M23 (guard reports of
    the base's packet decoding dropped; the base's `/Info` written as a page's object, a custom `/Parent` left out, or as
    a value where it was held for a PDF/A-4 claim); [#1056], [#1058] and [#1059] under M07 (XMP properties that declare
    their own namespace read as unread, the claims pikepdf writes unseen; translations an entry given or cleared leaves
    in the packet).
  - **Pages of another document inserted in place, in four pull requests** ([#1041], [#1047], [#1049], [#1060],
    2026-12-18):
    `IPdfPageCollection.Insert(index, source, part, options)` writes a two-part assembly into the change set, the
    document itself in place through an identity copier, the source copied, deduplicated and put through every policy
    of the assembler; `ChangeSetOutput` holds the writes and records them only once the insertion succeeded, and the
    source's streams are read at the save, which refuses once a source is disposed. The second merges the fields of the
    pages inserted into the document's form, its own fields kept under their numbers and names and written again only
    where a join changes them, collisions under `PdfPageInsertOptions.FieldCollisions` (renamed by default), its field
    tree read only once a field is kept. The third carries the structure of the pages into the document's tree, under
    `PdfPageInsertOptions.Structure` (a `Part` element by default): the pages' elements go where their pages lie in the
    reading order, under the grouping element (the `Document` element, a section, an article) that holds the content
    around them, after the element that holds the content read last before them, the root and that element written again
    under their numbers; its parent tree written again with the pages' keys past every key it and the pages hold, its
    names the pages' are renamed against. The fourth closes [#1038]: `adpdf pages IN -o OUT insert PAGES --from FILE --to N`,
    a certified file's pages refused but with `--allow-invalidating-signatures`; the German PDF/UA-1 chapter, Kraxi's
    invoice inserted before its eleventh page and the InDesign form after its last, keeps every marked-content identifier
    reached once, each document under a `Part` naming its language between the content of the pages around it, in either
    save mode, and veraPDF's PDF/UA-1 profile finds nothing no input failed; Word's tagged invoice inserted by the tool
    after the first page of every committed document whose tree an edit can change; the edit-pages guide and the pages
    concept describe it. An edit of `pages` or `attachments`, or a conservative `repair`, that finds no object number left
    above the highest the input names ends with exit code 3 and its remedy, where it crashed. Filed under M23: [#1043] (an insertion held in memory until the save), [#1044] (no
    cancellation), [#1045] (a source whose pages all left still binds the save), [#1046] (a direct thread dictionary
    dropped unreported in place), [#1057] (a structure object that is also a form field written twice in place), [#1062] (a page tree that lists a page
    through a bare reference, which neither repair clears).
  - **The remote corpus.** Runs 253 and 254 were green on 2026-12-16; runs 255 to 257 failed, none on the
    library: `adpdf attachments remove` refused, rightly since [#1021], the last embedded file of the corpus's one PDF/A-4f
    invoice; the orphan rule, judging more openings since [#992], found five orphaned pages in the truncated PDFBOX-3950
    file that its manifest entry did not declare; and a ratio of `RepairHostileTests` measured 10.2 to 10.6 against its
    bound of 10 after the whole suite in one process, 3.9 to 5.3 in a process of its own. [#1063] holds the tool test to the
    refusal, declares the finding, and runs the timing collection in a process of its own, as CI's `timing` job does: the
    acceptance tests took 8 minutes and the timing collection 6 in run 258, against 19 for both before. The closing
    run: 258, green on the branch at `8234303`, whose tree `main` holds at `525aeef`: 31,101 acceptance tests, 31,080
    passed and 21 skipped; 143 timing tests; 10,121 referee checks, 9,923 passed and 198 skipped. Run 259, dispatched on
    `main` at `525aeef`, passed its tests and was cut by the referee step's 50-minute bound on a runner a quarter slower;
    that step took 30 to 50 minutes over fourteen runs, filed as [#1064] under M23. The maintainer chose to close on run
    258 (2026-12-18), and raised the referee step's bound from 50 to 60 minutes, the job's 80 kept.
- **Nightly fuzzing** (2026-12-12): night 90 found a crash of the change classification on a form whose `/Fields` names a
  field under a generation it does not carry, fixed in `ChangeClassifier.CompareField` ([#906]). Nights 88 to 90 took 43
  to 47 minutes where earlier nights took 7 to 26, and night 89 was canceled at the job's 60-minute bound: the Flate
  line-ending search (#799) makes a mutant three to four times dearer. The bound is kept; the three targets now run side
  by side, a class each, for some 35 minutes on night 89's share; the search's own fix is [#810] (M08).
- **CI's unit tests** (2026-12-14, [#914]): `Build and unit tests` took 25 minutes, 15 of them the timing collection
  run alone after the rest. The collection now runs in a job of its own, `timing`, beside it, selected by the trait
  `Category=timing` and under the same coverage, which Codecov merges and waits for: `build` takes 9 minutes, `timing`
  9.5, and `Integration tests`, some 12, is now the longest. Run alone, the collection first overran its 30 minutes: a
  repair test left a million names interned, which every forced collection after it walked; they are taken out once the
  test is done. The two slowest memory walks, of #312, sample every 256 reads instead of 16 ([#915]): what they keep
  stays kept, so they find the same most live, and each still fails with its defense removed.
- **Closed before M06**: **M05 — Repair** (`docs/milestones/M05.md`), on 2026-12-12: its exit criteria ticked,
  the remote row on `Remote corpus` run 249, green on `main` at `f90d8b5` ([#876] merged), with all 242 remote documents, and every issue filed under the
  [M05 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/6) closed, 56 of 56. It opened on 2026-12-10
  ([#794], ADR 62); its slices were issues [#786] to [#793], the adversarial review last.
  - **What it delivered.** A repair service in the core, `IPdfRepairer` and `PdfRepairer`: `Analyze(document,
    progress, token)` gives an immutable `PdfRepairPlan`, one remedy per finding of the structural profile, which the
    caller narrows with `Without`; `Apply(plan, output, progress, token)` writes the repaired file and returns a
    `PdfRepairReport` — findings addressed, remedies applied, findings left alone and why, `LeavesFaults`, and every
    loss (`PdfRepairLoss`, with its kind, `Page` among them, and `PageIndex`). `PdfRepairOptions`, immutable, given at
    construction: `Mode` — `Conservative`, the default, an incremental update that never rewrites a signed revision and
    whose section after one lists only the rows that differ from its index, or `Rebuild`, a full rewrite refused on a
    signed document unless the caller insists —, `AllowInvalidatingSignatures`, `DocumentId`. ADR 62 records the model
    and its two amendments; ADR 45 keeps three severities ([#109]). Remedies: the index rebuilt, stream lengths
    recomputed, unproducible objects dropped and their references nulled, dangling references nulled, the page tree
    derived again with orphaned pages attached beside a broken tree, the trailer's `/Root`, `/Size` and `/ID` mended.
    The reader's debts [#635], [#142] and [#143] were paid on the way.
  - **The maintainer's decisions**: on 2026-12-10, the service, the options, the immutable plan, three severities, an
    orphan attached only beside a broken tree; `Analyze` refuses pending changes ([#818]); in rebuild mode `Without`
    refuses a remedy the rewrite always applies ([#817]); `LeavesFaults` and `LossDescription` ([#819]); the signed
    section's rows ([#801]). On 2026-12-11, whole-document remedies planned from the validation's per-rule counts
    ([#832], in [#850]); `PdfRepairLossKind.Page` (in [#847]); the page-tree rules run over the rebuilt index where a
    broken index hides pages ([#865], in [#871]). On 2026-12-12, `LeavesFaults` counts a warning left without a remedy
    as well as an error, an informational finding never ([#819]).
  - **The review** ([#793], `docs/reviews/M05.md`): 39 findings kept, none refuted, 10 fixed in its pull request,
    [#817] to [#828] filed under M05 and paid in [#831], [#834], [#836], [#843] and [#845]; the debts their reviews and
    the referees found, [#832] to [#872], paid in [#842], [#847], [#850], [#852], [#854], [#857], [#860], [#867],
    [#868], [#871] and [#874].
  - **Budgets** ([#803], *Current measurements* below): the plan retains 33 KB at most (ceiling 256 KB); the
    application holds 182 KB of heap at most (ceiling 512 KB); CPU guards of 210 ms for the analysis and 60 ms for the
    application. The hostile shapes — every object damaged, a page tree that is one cycle, a million orphaned pages —
    are held to time and allocation budgets by `RepairHostileTests` ([#845]).
  - **The remote corpus.** Runs 242 to 244 found remote damaged documents a repair did not make sound, paid in the
    review's debts and in [#857] (the members of an object stream read in part, written again); runs 245 and 246 were
    green; run 247 found the orphaned page of four iPRES documents the rebuilt index now shows, declared in the manifest
    by [#875]; run 248 was canceled by the job's 80-minute bound, which [#876] raised to 100 minutes before the maintainer kept it at 80 (run 249 took 52), its one timing
    failure the quadratic walk [#874] removed. The closing run: 249, green on `main` at `f90d8b5` ([#876] merged), with all 242 remote documents.
  - **Moved out**: [#810] (a resumable inflater) to M08; [#815] (the tables a rebuild's scan found, read again) and
    [#869] (a plain save of a file whose page tree the index lost writes no page) to M06; the `help wanted` [#65] and
    [#66] to M06; [#829] (tighter isolation tests, an FsCheck property) and [#873] (a mutant of the freeing pass killed
    only by stack exhaustion) to M23.
- **Closed before M05**: **M04 — Revisions and signature coverage** (`docs/milestones/M04.md`), on 2026-12-10: its
  exit criteria ticked, `Remote corpus` run 241 green at `0d3a2ee`, the head of `main`, and every issue filed under the
  [M04 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/5) closed. It opened on 2026-12-08; its
  slices were issues [#695] to [#706], the adversarial review last; the corpus work is [#694] (pyHanko's expectations
  in the manifest) and [#701] (the signed twin and the crafted fixtures); [#625] is paid by slice 5. The maintainer's
  four public API decisions are in `M04.md` (*The maintainer's decisions of 2026-12-08*): `GetRevisions`,
  `GetSignatures` and `ClassifyChanges` are methods under ADR 61; a revision opens as a read-only `PdfDocument`
  (`IsReadOnly`); `PdfSignatureInvalidationException` gains `FieldName` and `Permission`. T25 was fixed by M02, so
  slice 1 records the sections only. [#65] moved to M05, the first milestone it unblocks that has not started, and on to
  M06 since. Slices 1
  and 2 ([#695], [#696]) are done, reviewed, in [#712]: opening keeps where each cross-reference stream's
  data ends and the trailers a rebuild's scan met; `PdfDocument.GetRevisions` groups the chain's sections into
  revisions (a linearized pair one revision, a hybrid stream its oldest naming table's), ends each past the `%%EOF`
  after its last-written section — or where the next save's bytes start —, counts the bytes past the newest
  (`revision.trailing-bytes`), reports an end not found (`revision.end-not-found`), and marks unreliable the history of
  a chain a loop, a missing section or a guard cut, or of an index rebuilt at opening; it reports under the new stage
  `Enumerating`. pyHanko counts 59 linearized committed files one revision more, the disagreement [#694] records. Slice 3
  ([#697]) is done, reviewed, in its pull request: `PdfRevision.Open` gives a read-only `PdfDocument` (`IsReadOnly`)
  read from the document's source cut at the revision's end — from its newest section where its tail holds no
  `startxref` —, sharing the source, refusing every change and a save over the file it reads; `CopyTo` writes the
  revision's bytes; each copy is held to qpdf and pikepdf in the integration suite. Its debt [#721] is done in its pull
  request: a view with no `startxref` of its own records the older one its tail holds, which validation reports as
  `file.startxref-wrong`, and is rebuilt where its newest section's start is unknown. Slice 4
  ([#698]) is done, reviewed, in its pull request: `PdfRevisionHistory.Compare(older, newer, progress, token)` gives a
  `PdfRevisionDiff` — the objects added, changed, rewritten unchanged and freed, containers compared by what they
  hold — from the two revisions' views, reading only the numbers whose entries differ, compared by the internal
  `PdfObjectComparer`, under the new stage `Comparing`; the corpus's consecutive revisions agree with pikepdf. The
  revisions half of slice 10 ([#705]) is done in its pull request, which refers to the slice without closing it:
  `RevisionBenchmarks` and `CorpusRevisionTests.Opening_a_revision_reads_only_its_own_index`, which holds opening revision 0
  of EU DSS's sheet of 50 revisions, the United States Code and the updated 1000-page journal to its header, its own index and
  its catalog, nothing past its end, and enumerating to each revision's sections and the window past them, 8 KB a
  revision at most; the site's `concepts/revisions-and-signatures.md`,
  its signatures section left for slices 8 and 9. Its figures, a short job in a sandbox on 2026-12-09: enumerating
  EU DSS's 50 revisions adds 0.12 ms and 25 KB to opening it (0.46 ms, 135 KB); opening its revision 0 takes 0.02 ms and
  14 KB; opening the United States Code's revision 0 takes 4.1 ms and 1.1 MB, as opening the whole file does (3.8 ms), its
  index being revision 0's; comparing its two revisions 8.0 ms and 2.5 MB. The signatures half is done, in its pull request
  ([#705]): the fourth benchmark opens the document, lists its signatures and classifies the changes after each — EU
  DSS's 25 take 318 ms and 73 MB, the United States Code's one 16 ms and 1.4 MB (ShortRun, 2026-12-09, a sandbox) —;
  `concepts/revisions-and-signatures.md` says what a signature covers, how its permissions are read and what the library
  does not claim, `guides/revisions.md` lists signatures, and `corpus.md` shows a signed, derived entry. Slice 10's closing pull request ([#705]) adds the
  acceptance rows still unheld (placeholders and usage rights, the malformed remote signatures, the section outside the
  chain as trailing bytes, the forgery's coverage, `pdfsig`'s whole-document verdict) and states the **budgets**. The
  figures, `RevisionBenchmarks` in ShortRun on 2026-12-09 at `16561df` (slices 8 and #713 merged), in a sandbox, and the
  budget each is held to, about twice the figure: EU DSS's sheet — opening 0.62 ms and 135 KB (budget 1.2 ms, 270 KB),
  enumerating its 50 revisions 160 KB in all (320 KB), opening revision 0 0.03 ms and 14 KB (0.1 ms, 28 KB), comparing
  the last two 1.2 ms and 420 KB (2.4 ms, 840 KB), listing and classifying its 25 signatures 260 ms and 73 MB (520 ms,
  145 MB); the United States Code — opening 3.7 ms and 1.1 MB (7.5 ms, 2.2 MB), opening revision 0 3.8 ms and 1.1 MB
  (7.5 ms, 2.2 MB), comparing its two revisions 8.6 ms and 2.5 MB (17 ms, 5 MB), classifying its signature 16 ms and
  1.4 MB (32 ms, 2.7 MB); the updated journal — comparing 0.6 ms and 190 KB (1.2 ms, 375 KB). The hard bounds are the
  laziness test's, in bytes read: opening revision 0 reads nothing past its end and nothing but its header, its tail, its
  index and its catalog; enumerating, a window past each revision's last section. Timings are a sandbox's, compared
  release to release, not across machines. `Remote corpus` run 236, dispatched on `main` at `16561df` on 2026-12-09,
  failed one test of 22,815: DSS-1872's manifest entry did not declare the `signature.byte-range-malformed` slice 8
  reports on its range past the file's end; run 237, on `main` at `de8cf69`, was red on that one document only. The
  correction lives in [#705]'s pull request, so the closing run, 238, was dispatched on its head, `30133b2` (`main`
  `de8cf69` plus that pull request), on 2026-12-09, and passed: 22,874 tests, 9 skipped, and 9,103 integration tests,
  166 skipped, by their own conditions, none for a missing document. The next nightly on `main` confirms it once that
  pull request merges. [#694] is done, reviewed, in its pull request: the manifest carries pyHanko's
  `revisions` and `signatures` for every committed entry and 235 of the 242 remote ones, with `revisionsDisagreement` on
  the 59 linearized files whose first-page section pyHanko counts as a revision, and `derivedFrom` on the 9 variants
  `build_corpus.py` derives; the seven remote files this sandbox could not fetch are [#708], and the schema tests'
  keyword matching [#710]. Slice 5 ([#699], with [#625]) is merged ([#709]): `PdfDocument.GetSignatures` lists every signature dictionary (fields with `/FT` and `/V` inherited, `/Perms /DocMDP`, `/UR3`, `/UR`) with its byte range, its `/Contents` located by lexing the dictionary's own bytes, and its coverage placed against slice 2's history; the committed signed documents agree with pyHanko and `pdfsig`; its debt is [#713] to [#717] and [#723]. Slice 6 ([#700]) is merged ([#732]): `PdfSignatureInfo.Permissions` reads the certification's access permission, the field's `/Lock` and the `/FieldMDP` transform with their union, and the usage rights' parameters, taking what cannot be read as the most restrictive; one reader a listing reads what the file shares once, its unions bounded under `limit.object`; the committed documents agree with pyHanko's `docMdp` and `fieldMdp`; its debt is [#724] (M16), and [#725] with [#736], [#728] and [#729], which a batch pays in [#737]: every field's lock and every FieldMDP transform united, the unions weighed in bytes. [#713] is paid ([#747]): a signature dictionary a later revision wrote again is lexed where the revision its range ends with placed it, found in that revision's own sections without opening a view; its debt [#744], [#749] and [#750] is paid on `claude/m04-signatures` — a dictionary moved into an object stream, an index row a few bytes early, and two stream sections the chain reads are placed too. Slice 7 ([#702], with [#720]) is done, reviewed and mutated, in its pull request: `PdfDocument.ClassifyChanges(signature)` sets the revision a signature closes against the newest, gives each object added, redefined or freed a class from the structures that may change after signing (field tree, pages' `/Annots`, DSS, `/Perms`, `/Info`, XMP), and judges it against the permissions the signed revision declares, read from it and never from the newest; a signature closing no revision, an encrypted document, an unreliable history or an undecidable coverage is `NotAnalyzed`. Every committed signed document classifies at pyHanko's recorded level; `build_corpus.py` records the library's level where pyHanko refuses a `/VRI` renewal (pyHanko rerun with that one check relaxed) and for Legilux's seal. Its debt is [#734] and [#736]. Slice 9 ([#704]) is merged ([#739]): before an incremental update writes a byte, its change set is set against each signature that closes a revision and classified by slice 7's classifier as if it were the next revision; a change a certification or a lock forbids refuses the update with `PdfSignatureInvalidationException`, which now names `FieldName` and `Permission` (null for a full rewrite), or is written and reported as `write.signature-invalidated` under `AllowInvalidatingSignatures`; as slice 9 shipped, only what the update appends was judged — [#738] replaced it, below —, an empty change set and a signature the classification cannot judge refuse nothing; `PdfDocument.WouldBreakSignatures` is the internal check M05, M06 and M09 make. ADR 60 amended as the maintainer approved on 2026-12-09. pyHanko allows an `/Info` edit under the GPO's certification the guard refuses (its `LTA_UPDATES` on metadata, slice 7's recorded disagreement); a page changed is refused and called suspicious by both. Its debt is [#738]. [#738] is merged ([#748]): the update builds its revision whole and the guard classifies each signature against the file followed by it, its signed revision opened from the history read before the update, a change breaking a permission its object did not break before refusing it; the metadata a plan writes is judged with the edits, the classification runs inside the save, and the internal check takes the save's options. [#701] is done in its pull request: fourteen signed variants of the contract under `documents/signed/` — the signed
  twin, certifications followed by allowed and forbidden changes, the shadow, incremental saving, wrapping and forgery
  attacks, a signature dictionary in an object stream — rebuilt byte for byte by `build_corpus.py --signed` over a test
  PKI derived from a fixed seed, each with pyHanko's verdicts and its `derivedFrom`. [#708] and [#710] are done in their pull request: the seven remote verdicts recorded by a
  dispatch of `Remote corpus` whose new `referee-verdicts` job runs the referees, fully pinned, in `alpine:3.21` without
  any secret; the schema tests see only the failures that refuse an entry. M04's debt batch A is done, reviewed, in its pull request:
  [#714] (a direct signature value known by the object it is written in and its path), [#715] (`ByteRange` keeps 64
  integers, `ByteRangeCount` added, the maintainer's choice of 2026-12-09), [#716] (the lexing window allows the header's
  lead), [#717] (a repeated key on the way to a direct dictionary, a reference to a reference), [#723] (the distance to a
  revision's end bounded before its cast); [#713] was tried and withdrawn — a revision's view costs its whole index for
  each revision a range ends in — and stays open with the reason. Slice 8 ([#703]) is done, reviewed and
  mutated, in its pull request: the `signature.*` rules — eight, and a ninth, `signature.checked-in-part`, from [#741] — run in the structural profile on what `GetSignatures` and
  `ClassifyChanges` read — a coverage defect kept with each signature, the permissions' malformations, each signed
  revision's changes classified once a validation and summarized, never kept on the document —, the two change rules
  being content rules; `PdfReaderLimits.MaxSignatureClassifications` (100, `limit.signature-classification`) bounds the
  revisions a validation classifies, as the maintainer decided on 2026-12-09. Every signed corpus entry declares its
  signature findings, by construction in `build_corpus.py` and pyHanko's verdicts for the remote ones. Its debt,
  [#740] and [#741], is paid with [#734] in the debt pull request that follows it: the search for what refers to an
  added object widens to the newest catalog and pages before any whole-revision walk; `MaxSignatureClassifications`
  weighs only classifications that compare two revisions, the oldest first, and `signature.checked-in-part` (the
  maintainer's choice of 2026-12-09) says what the change rules left; their decodings share `MaxContentCheckLength`
  with the stream rules, a verdict kept for the classifications that compare the same data again.
- **M04's review** ([#706], `docs/reviews/M04.md`, 2026-12-09): 60 candidates, 46 findings kept, none refuted whole; 22 fixed in
  its pull request, 17 filed under M04 in [#757] to [#761], each paid before the closing — one blocker and three
  majors among them —, 7 under M23 in [#762] and [#763]. [#757] and [#758] are done in their pull request: the guard's refusal and
  `write.signature-invalidated` name a signature by its dictionary's object and a change by its object, never a
  field's name, and a change keeps its field's name as shared links made on demand; a catalog's `/Version` or
  `/Extensions` raised no longer lets a lone metadata change through a certification, every update is judged, one
  with no edit included, and beside a forbidden change, that change is the one reported as breaking.
  [#768], filed by #766's review, is done in its pull request: the names a classification makes to match a field lock
  are made only where a lock includes or excludes names, and cost no more than `MaxObjectLength` in all — bytes and
  links, both revisions, once a lock —, past it
  reported under `limit.object` and the fields taken as locked. [#775] and [#776], filed by #774's review, are done in
  their pull request: the prefixes a lock looks up are charged to that bound, and the write guard's refusal says when
  it was reached.
- **Closed before M04**: **M03 — Writing and round-trip fidelity** (`docs/milestones/M03.md`), on 2026-12-08: its
  exit criteria ticked, `Remote corpus` run 229 green at `b4213f4`, the head of `main`, and every issue filed under the
  [M03 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/4) closed. It opened on 2026-12-06; its slices
  were issues [#598] to [#609], the adversarial review last. Slice 0 is done, reviewed, in [#610]: [#191]'s
  decisions — every reference read from a document resolves through the document's own source, which cannot dispose of
  it; `PdfDictionary`'s indexer get-only; `PdfEncryptedException` taking an inner exception — and [#35]'s public API
  baseline, `PublicApiTests`. The maintainer settled [#240] (a full rewrite removes a catalog `/Version` lower than the
  header it writes, slice 3) and [#483] (`PdfObject` becomes `closed`).
  [#52], [#331] and [#367] are done, reviewed, in [#611]: a read that gives fewer bytes than asked is asked again for
  the rest, and a read that gives none ends the source's data there, at one place for every read; a source whose end
  moves is outside that contract, read bounded but unspecified, as the maintainer chose on 2026-12-06. Its review filed
  [#612] under M23. Slice 1, serialization ([#599]), is done, reviewed, in [#614]: `PdfObjectSerializer` writes every
  COS type into an `IBufferWriter<byte>` as the reader's parser reads it back, allocating nothing, and refuses what no
  output holds with `PdfWriteException`, public, as the maintainer chose; `PdfName.FromText` builds a name from a
  text's UTF-8 bytes. It filed [#613], a stream an invalid file writes inside a container, which the serializer
  refuses until slice 3 decides, and [#615], under M03, and its mutation step [#616] under M23. Slice 5's object-model half
  ([#603], ADR 59) is merged, in [#622]: what the reader builds is read-only, `Clone()` gives a writable copy of the direct
  content, and `PdfDocument` records edits in a change set (`SetObject`, `AddObject`, `RemoveObject`, `SetInfo`, `Info`),
  which `GetObject`, every reference, `Trailer` and `Catalog` read and the writer reads through the internal
  `PdfChangeSet`; the first edit settles the index; `Validate` judges the file, not the edits; the document's own
  diagnostics refuse a caller's entries ([#310]); `PdfArray`'s constructor refuses a null item ([#615]). The
  referees M03's
  integration tests need — qpdf, poppler with `pdfsig`, MuPDF, pikepdf, pyHanko and veraPDF in containers, typed
  helpers, their answers pinned on the committed originals — are in [#618] (`docs/corpus.md`, *The referees*).
  [#36] and [#483] are done, reviewed, in [#617]: `PdfString.ToText` reads full PDFDocEncoding, UTF-8 and UTF-16 behind
  their marks, removing language escapes of one to four code units, never throwing; `FromText` writes PDFDocEncoding
  when every character has a code there, UTF-16BE otherwise, the encoder slice 8 needs; and `PdfObject` is `closed`, as
  the maintainer decided on 2026-12-06 (ADR 58).
  Slice 9's half for reading ([#607]) is done, reviewed, in [#621]: `PdfDocument.Open`, every overload, a new
  `OpenAsync(Stream)` that reads a stream through `ReadAsync` alone, and `PdfValidator.Validate` take an
  `IProgress<PdfProgress>` and a `CancellationToken`, checked once a unit of work and reported at a bounded rate, neither
  allocating (ADR 61); a rebuild a validation's token cancels runs again as soon as the index is read or described. A
  property cancels each operation at each of its checks in turn. `Save` and `SaveAsync` adopt the convention in the
  writer's slices, which close [#607]. It filed [#620] under M23: the stretches a cancellation still waits for. Slice 2,
  the writer ([#600]), is done, reviewed, in [#624]: `PdfWriter`, internal, writes a file forward only — header and binary marker,
  objects under numbers reserved ahead, streams of known length or made on the fly, compressed with Flate or not, a
  classic table, the trailer and its identifier — through one pooled buffer, and refuses every call once a write fails
  partway. Slice 3, the full rewrite ([#601], [#613]), is done, reviewed, in [#636], with slice 5's application of the
  change set and its pikepdf proof, which close [#603]: `PdfDocument.Save` writes every object reachable from `/Root`
  and `/Info`, renumbered, without recursion, streams copied encoded, a direct stream written as an object of its own,
  the edits applied; a signed document is refused unless the caller allows it (ADR 60); the save is one of the reader's
  walks, refused where its guard would cut a read. A reference read from another document is refused ([#626]). It filed
  [#625] under M04, [#627] and [#628] under M23, and [#634] under M03, paid by slice 10 at the latest: a save or a
  change made from inside a callback the document runs is not refused.
  Slice 7, the output version ([#605]), is done for the full rewrite, reviewed, in [#637]:
  `PdfSaveOptions.Version`, `PdfOutputVersion` `Pdf17` or `Pdf20`, null for the version the document declares; the
  version written the later of that and the minimum `PdfVersionRequirements` computes before the header — the declared
  version, each developer extension's base version, 2.0 for `ISO_`, 1.5 for a cross-reference stream (slice 4 passes it),
  2.0 for a UTF-8 string among the change set's values —, each raise reported (`write.version-raised`); 1.8 read as 1.7,
  above 2.0 as 2.0, none as 1.7, reported (`write.version-unknown`); `/Extensions` written as read, its model and
  `Union` internal for M06. The catalog `/Version` of an update waits for slice 6. It filed [#630] under M23.
  Slice 9's half for saving ([#607]) is done, reviewed, in [#633]: `Save` takes the reporter and the token on a
  stream and a path, and `SaveAsync` on both writes through `WriteAsync` alone — one traversal of `DocumentRewriter` for
  both, over a deferred `PdfWriter` when asynchronous —, checked before each object and each megabyte of a stream's data
  past the first, reported as `Writing` and `Copying`; a canceled save leaves the document as it was and deletes its
  temporary file. Slices 4, 6, 7 and 8 keep those checks in what they add to the writer. It filed [#632] under M03 and
  [#638] under M23. [#634] is paid in [#644]: a save or a validation started on a document while another
  operation runs on it — from a reporter, the output stream or the caller's source —, or while it reads an object or
  rebuilds its index, throws `InvalidOperationException` at the call, and so does a change made meanwhile, or before an
  asynchronous save's task completes.
  Slice 4 ([#602]) is done, reviewed, in [#641]: `PdfSaveOptions.CrossReference` and
  `ObjectStreams` — `Auto` follows the input's newest section, a PDF/A-1 claim keeps a table, `write.conformance-lost`
  when the caller breaks it —; cross-reference streams and object streams of at most 100 objects and 64 KB. It filed
  [#635] under M05, a cut hybrid file read through its pre-1.5 table, paid in [#797], and its mutation step [#639] under
  M23.
  Slice 6 ([#604]) is done, reviewed, in its pull request: `PdfSaveMode.Incremental` copies the file byte for byte and
  appends the change set — objects under their own numbers and generations, removed ones as free entries of raised
  generation, a section of the newest section's kind whose `/Prev` names it where the reader read it, `/Size` from the
  sections, the permanent identifier kept and the changing one hashed from the previous one, offsets in the header's
  frame —; an empty change set writes the input as it is; the version is raised through the catalog's `/Version`, slice
  7's remainder; a rebuilt index gets a section listing every object, without `/Prev`. The revision is held whole in
  `PdfWriter.ForRevision`'s buffer, patchable until committed (ADR 18). An update keeps signatures and refuses none
  (ADR 60 amended). Over the 150 committed documents neither encrypted nor unsupported, qpdf reports nothing it did not
  report on the original, pyHanko gives every signature `ENTIRE_REVISION` and `pdfsig` the same verdicts and ranges
  (checked here by hand; CI runs the referees). It filed [#647] under M03, paid in its own pull request with [#652]: an
  update plans its metadata as a full rewrite does — `/Info` carried into XMP when raised to 2.0, the two forms in step
  in 1.7 —, writing the packet, the catalog naming a new one and `/Info` as objects of the revision, an `/Info` left
  with nothing written empty so that no earlier trailer's is read.
  Slice 8, PDF 2.0 output ([#606]), is done for the full rewrite, reviewed, in its pull request: in 2.0 output the
  entries of `/Info` with an XMP equivalent but the two dates are carried into the catalog's XMP packet — edited in place,
  or new — and removed from `/Info`, XMP winning a conflict, reported; a packet that does not parse, or declares a
  document type, leaves `/Info` whole; a PDF/A-1, 2 or 3 claim written in 2.0 is reported lost; in 1.7 output the two
  forms are brought in step when the change set touches one. The packet is the first XML the library parses
  (`XmpPacketReader`, `XmlReader` with no document type and no resolver; `docs/threat-model.md`). An update's metadata
  follows it ([#647]). It filed [#643] under M03, paid in its own pull request: the two forms led entry by entry, a removal
  from `/Info` taking the packet's value out; it filed [#648] under M03, paid in its own pull request: the caller's two
  edits that disagree reported, a value the packet superseded said so, the file reads' guards and refusals as the save's.
  [#619] is done, reviewed, in [#645]: poppler's and MuPDF's answers carry what they repaired to give them
  (`RefereeAnswer`), a rewrite held to no more repair than its original; Renovate proposes veraPDF's tag and digest.
  Slice 10 ([#608]), with [#632], is done, reviewed, in its pull request. Async methods are compiled for the runtime's own
  suspension (ADR 56), which ignores `PoolingAsyncValueTaskMethodBuilder`: a wait a stream imposes costs a continuation
  per frame on the stack, so `DocumentRewriter.WriteOne` is no longer asynchronous — about 63 bytes a wait instead of
  107, as `WriterBenchmarks.RewriteAsync` measures over a stream that completes none of its writes at once.
  `WriterBenchmarks.Rewrite` and `Update` over the journal are M03's `RewriteTheJournal` and `UpdateTheJournal`.
  `CorpusRoundTripTests.Budgets` holds the journal's full rewrite flat, the retained heap measured inside the save at
  10, 50 and 100 % of its output: 181 KB over the open document beside the pooled 1 MB copy buffer, under a ceiling of
  512 KB, growing by 80 bytes at most against a budget of 1 MB; the fastest of five saves took 10 to 17 ms of the
  thread's time against a guard of 60 ms, three times 20. The update of the journal holds 2 KB under the same ceiling;
  over the remote corpus, the USGS map and the 1902 scan are copied within 31 KB and 253 KB, under 1 MB. The encrypted
  documents and the one whose catalog no reader recovers are asserted refused. The round trip's graph leaves out the
  metadata a 2.0 save rewrites, and the update's theories hold a document with no catalog object to what an update of
  one can do: both failed over the remote corpus once slices 6 and 8 merged. It filed [#654] under M03: a new object can take a number a dangling reference
  already names. The referees met the remote corpus for the first time: a rewrite now writes a reference to nothing in
  an array as a reference to an object whose value is null, which qpdf reads as it reads the original's reference, and a
  referee judges an output only against an original it read without rebuilding its table. Slice 10's proof: `Remote
  corpus` run 223, green on 2026-12-07 at `1ee54b9`, the branch's head, with all 242 remote documents: 20,747 acceptance
  tests, 20,744 passed and 3 skipped, and 7,230 referee checks, 7,093 passed and 137 skipped where the referee cannot
  judge the original.
  [#654] is done, reviewed, in its pull request: the first number `AddObject` gives, and an update's own objects, start
  above every number the file names — defined, named by a trailer or its `/Size`, or by a reference inside any object the
  index defines —, scanned once per document (`ReferencedNumbers`), so that a dangling reference — the Kodak scan's
  outline `/First`, the iPRES file's `/Root` — does not come to read the caller's object; `/Size` stays one above the
  highest number defined. It filed [#658], [#659] and [#660] under M23.
  [#662] is done, reviewed, in its pull request: a number the file names raises where new numbers start only within the
  tighter of `MaxIndexEntries` above the highest number defined and a third of the file's length, past which qpdf ignores
  an object; a number past it — a hostile `/Size 2147483647`, a stray `2147483647 0 R` — is reported once
  (`object.number-past-index`) and kept as a range that `AddObject` and an update's own objects skip, so that no number
  the file names is ever given and a huge one no longer refuses every new object. With [#653] merged, a cross-reference
  stream's dictionary skips its `/Prev` and `/XRefStm` as a trailer does, the gap that leaves listed in the threat model.
  M03's adversarial review ([#609]) is recorded in `docs/reviews/M03.md`: 82 candidates, 70 findings kept, 34 fixed in
  its pull request, 27 filed under M03 in [#666] to [#670], each paid before the closing, 8 under M23 ([#671]) and M14
  ([#672]). The maintainer's standing instruction for M03 settled its four questions with their recommended options, none
  touching a public API: ADR 34 and ADR 61 amended, ADR 60's amendment carried by [#667]. The `Remote corpus` run 223
  predates [#653], [#662] and [#665]; the eight remote failures #662's entry names were fixed by [#665], and the closing's
  run, 229, is green at the head of `main`, once [#689] was paid and [#692] had made CI green there again.
  [#667] is done, reviewed, in [#675]: `SetInfo` leaves an object of another shape that a damaged `/Info` names — a name
  `/Type`, a dictionary `/Parent`, array `/Kids`, or the catalog — and adds a new information dictionary, a text `/Type`
  (Acrobat's custom property) not counting; a named-number scan the `MaxObjectStreamDecodePasses` guard cut gives no
  number, whatever `ThrowOnLimit` says, keeps nothing and reports nothing; numbers named past the window are kept one by
  one, up to `MaxIndexEntries`, so that new numbers skip each and give the numbers between; the trailer's read-only
  refusal names `SetInfo`; a `/ByteRange` of any even count of four integers or more is a signature (ADR 60 amended). It
  filed [#676] and [#677] under M23.
  [#668], from M03's review, is done, reviewed, in its pull request: a guard a packet's decoding reaches is reported in the
  save's diagnostics under its `limit.*` code; an empty XMP value carries nothing and never displaces a value of `/Info`;
  a value the packet held that wins in 2.0 is reported superseded; a value `/Info` gives a language alternative replaces
  its `x-default` item and any language's copy of the old value, the other languages kept, and `dc:creator` held as more
  than one item is written item by item. It filed [#678] under M23.
  [#666], filed by M03's review, is done, reviewed, in its pull request: an update's revision past what an array holds is
  refused as `PdfWriteException`, documented on `Save`; a stream an invalid file holds directly in its trailer is written
  as an object of its own, as a full rewrite writes it, but under a key the writer gives itself; a removal's free row
  takes a generation above the one the file gives the object in use, whatever the caller named; both copy paths report
  `write.version-unknown`. It filed [#681] under M23.
  [#669], the review's acceptance debt, is done in its pull request: poppler and pikepdf read the 2.0 rewrite (pikepdf
  leaving out `/Info` and `/Metadata`, which 2.0 rewrites), veraPDF the 1.7 update, poppler every update; pyHanko and
  `pdfsig` hold each signature of an update to their own answer on its original, which the remote signed documents run
  too, as the update's byte ranges do (`Corpus.RemoteSigned`); one `write.signature-invalidated` per signature; and the
  unit tests *Tests required* asked for — the update's `/ID` hashed exactly, after a table and a stream, a million-entry
  dictionary saved, the PDF/A claim's scan linear on its deepest path, equal allocation under a token for the four saves —,
  the update shapes' newest section read from `startxref`, and the corpus's declared version taking the catalog's when the
  header names none. No defect in `src/`. Its proof: `Remote corpus` run 225, green on 2026-12-08 at `a88424f`, its tests'
  head: 20,874 acceptance tests, 20,871 passed and 3 skipped, and 8,085 referee checks, 7,931 passed and 154 skipped where
  the referee cannot judge the original; the referee step took 36 minutes, under the 50 it now has.
  [#670], the edges of a save from M03's review, is done, reviewed, in [#684]: as the maintainer chose on 2026-12-08,
  `PdfString.FromText` refuses a lone surrogate as `PdfName.FromText` does, and while a save is under way a read not the
  save's — `GetObject`, `Trailer`, `Catalog`, `Info`, `ObjectCount`, `ObjectNumbers`, a reference — throws
  `InvalidOperationException`: while it waits on a write of its output stream (`SaveOutputStream`), or from a thread other
  than the save's outside its execution context; `Dispose` is documented as the caller's to avoid, the save then failing
  with `ObjectDisposedException`. The same-file check of `Save(path)` asks the file system — two spellings that differ by
  case alone are one file unless a directory lists both — and a cleanup the file system refuses no longer masks the save's
  exception. It filed [#685], [#686] and [#687] under M23.
  [#689], from the review of M03's closing, is done in [#690]. M03's corpus theories, unit and integration, and
  `Corpus.RemoteSigned` used to leave out every document with an `unsupported` reason. They now take in a document whose
  reason names other tests, and skip it only in the tests its reason covers. The two [#47] remote documents meet every
  M03 theory with no defect and no new reason; pyHanko skips the signed one, whose `/adbe.x509.rsa_sha1` it ignores. Its
  proof: `Remote corpus` run 227, green on 2026-12-08 at `6b6cf37`. Acceptance: 20,985 tests, 20,982 passed, 3 skipped.
  Referee: 8,104 checks, 7,949 passed, 155 skipped. The referee step took 46 minutes.
  [#691], CI's unit job near its timeout, is paid in [#692]. The job doubled at [#674], from about 11 to 21 to 30
  minutes, and timed out twice on 2026-12-08, once on `main`. Two tests intern hundreds of thousands of numbered names,
  which `PdfName` keeps for the process's life: the million-entry `SaveTests` test and `HostileInputTests`' null-keys
  test. Every forced full collection in the `timing` collection, which runs last, walked them again. The tests now take
  those names back out (`ForgottenNames`; [#37] owns the table itself). Locally the suite went from 2,172 to 1,099 s, and
  the `timing` collection from 1,899 to 822 s. In CI the unit step went from 1,018–1,383 s to 751 s (run 1980, the first
  fix) and 840 s (run 1983's re-run, the whole change). Its first attempt ran the step 36 minutes before the job's
  timeout cancelled it, as main's had at 30, with nothing in the log to say why: the step now runs the test application
  itself, whose log shows the tests still active, and its twenty slowest. The job's timeout is now 45 minutes. It filed [#693] under
  M23: a processor-time guard that counts the collections the rest of the suite causes.
- **Closed before M03**: **M02 — Document validation** (`docs/milestones/M02.md`), on 2026-12-05: its exit criteria
  ticked, `Remote corpus` run 214 green at `ded6a7d`, the head of `main`, and every issue filed under it closed.
  Slices 1 to 7 are done: the
  engine and the report (ADR 36), twenty file and cross-reference rules under ADR 45's severities, the object, page
  tree and Arlington object-shape rules (ADR 44), the stream and font rules, the security, annotation, destination and
  date rules, the report's JSON, and the milestone's review. Step 4's fifty-two batches of
  reader and validation debts, thirty-two settled with the maintainer on 2026-10-01, five on 2026-11-17, eight on
  2026-11-25, one on 2026-11-26, one on 2026-11-29 and one on 2026-12-05, the first
  four of which, [#117], [#187],
  [#159] and [#193], merged with [#203] and [#211] that day and [#213] and [#214] on 2026-10-02, the fifth, [#157] and
  [#186], with [#217] that day, and the sixth, [#182] with [#215] and [#216], with [#225] on 2026-10-03, the seventh,
  [#118], with [#226] that day, the eighth, [#119] and [#172], with [#231] on 2026-10-04, the ninth, [#125] and [#126],
  with [#238] that day, and the tenth, [#190] and [#212], with [#248] on 2026-10-14; the eleventh, [#164] and [#183],
  with [#249] that day; the twelfth, [#165] and [#166], filter chains, with [#199], [#209], [#219] and [#247], with
  [#252] on 2026-10-15. Slice 4's two blockers, [#141] and [#144] — batch 23 and half of batch 24 —, brought forward at
  the maintainer's request on 2026-10-15, merged with [#254] on 2026-10-16; the thirteenth, [#128] and [#237], with
  [#253], with [#258] on 2026-10-17; the fourteenth, [#129] and [#175], with [#256] and [#259], with [#265] on
  2026-10-21; the fifteenth, [#160] and [#161], object stream members, with [#200], [#202], [#255], [#257], [#273],
  [#274] and [#275], with [#278] on 2026-10-22; the sixteenth, [#174] and [#170], stream data, with [#220], [#224],
  [#230] and [#263], with [#297] on 2026-10-25; the seventeenth, [#155], tables keyed by numbers dense or seeded (ADR
  52), with [#308] on 2026-10-30; the eighteenth, [#167] and [#168], what a rebuild leaves a caller and what the
  validator's analyses cost, with [#201], [#277], [#307] and [#312], with [#318] on 2026-11-03; the nineteenth, [#188],
  [#197] and [#156], where the chain's sections lie and what it reports of one it reads in part, with [#207], [#208],
  [#210], [#221], [#222], [#241], [#261], [#264], [#281] and [#317], in [#344]; the twentieth, [#189], [#276] and [#320],
  which definition a rebuild keeps and what a place the search near a section drops leaves, in [#347]; the twenty-first,
  [#154] and [#171] with [#327], [#348] and [#350], in two pull requests by area, the rebuild in [#352] on 2026-11-13,
  the searches near an offset and a row in [#360] on 2026-11-16; the twenty-second, seven issues, in two pull requests
  by area as the maintainer chose on 2026-11-16: the chain at opening, [#218], [#322], [#323] and [#325], in [#380]
  that day, then the catalog after a rebuild, [#132], [#229] and [#260], in [#382] on 2026-11-17; the twenty-fourth,
  [#169], what a full diagnostics record still answers for, in [#384]; the thirty-third, brought forward, in two pull
  requests by area as the maintainer chose on 2026-11-17, the first, [#362] and [#361], the loads' look past a whole
  value and the rebuild's read bound made a guard, in [#386], the second, [#363], [#365], [#366] and [#372], the
  indirect lengths a rebuild's scan confirms and its memo's kinds, in [#394] on 2026-11-19; the twenty-fifth, in two
  pull requests by area as the maintainer chose on 2026-11-20, the first, [#181]'s reader paths with [#280], [#296] and
  [#385], in [#398] on 2026-11-21, the second, [#315] and [#181]'s walk, with [#314] closed by its documentation, in
  [#400] on 2026-11-22; the twenty-sixth, in two pull requests by area as the maintainer chose that day, the first,
  decoding, [#162], [#250], [#283] and [#288], in [#404] on 2026-11-22, the second, [#326]'s counts and header faults
  and [#349]'s reasons for a rebuild's losses, with [#406], its own regression, in [#407] on 2026-11-23; the
  twenty-seventh, in four pull requests by area as the maintainer chose on 2026-11-23, the first, the nesting guards
  and what a read keeps by its depth, [#163], [#313] and [#395] to [#397], in [#409] on 2026-11-24, the second, the
  parser at its guards, [#262], [#279], [#282] and [#294], with [#415], in [#419] that day, the third, the chain at its
  guards, [#289], [#295], [#328], [#329], [#292] and [#324], in [#427] on 2026-11-25, the fourth, a hidden end's
  proofs and the definition a rebuild keeps, [#287], [#293], [#290] and [#351], in [#436] that day; the thirty-eighth,
  brought forward as the maintainer chose on 2026-11-25, the rebuild's scan — [#387]'s time in the square of the lines,
  [#389] and [#438] —, in [#454]; the twenty-eighth, [#185], a reference under a generation its object does not carry,
  in [#457]; the twenty-ninth, [#173], a chain of references read through 32 and reported where it reaches no value, in
  [#458]; the thirtieth, [#192] and [#374], LZW and strings decoded without needless arrays and the rebuild's scan
  keeping its lexer inlined, with [#463], the SDK band sessions and CI compile with, in [#462]; the thirty-first's first
  pull request, [#107], [#111] and [#381] — rows out of the 20-byte form, a catalog written in the trailer, and what
  `file.root-invalid` says after a rebuild —, in [#464]; its second, [#330] and [#332] — a stream an older table's
  `/Prev` reaches read again as that table's previous section, and the chain's sections told by their data —, in
  [#470]; its third, [#321] and [#333], with [#466] to [#469] — a hybrid stream named again two revisions late, an
  older stream told by its table, a revision's own stream told from an older one's by its table's rows —, in [#476];
  the thirty-second, the tests' own debt — what remained of [#158], with [#223], [#336], [#342] and [#426]: the parser
  target re-aimed, properties over their named domains, time bounds on the thread's processor time —, in [#480];
  the thirty-fourth, [#368] to [#371] and [#392] — the searches near a row and a section's offset, where a stream's
  data ends without `endstream`, and the scan memo's kinds near a lost one —, in [#502]; the thirty-fifth, [#353],
  [#356] to [#358], [#388] and [#432] — the rebuild's header walk, where its scan's pieces start and what their edges
  take, and the object streams' expansion in rounds —, in [#507]; the thirty-sixth, [#354] and [#355] — the trailers a
  rebuild merges from cross-reference streams and from attached files, and an `/Encrypt` a rebuild resolves late —, in
  [#511]; the thirty-seventh, [#375] to [#379] — a dictionary a classic table's rows run into before its `trailer`
  keyword, every classic trailer bounded, and what a table read in part reports —, in [#524]; the thirty-ninth, [#391],
  [#393], [#405] and [#512] — the indirect lengths a rebuild reads, one its scan does not find and one an object stream
  holds, the members an expansion takes in through a definition a later stream replaces, and an attached PDF a cut inside
  its data serves as the document —, in [#530]; the forty-third, [#428] to [#431], [#435] and [#449] — white space
  before a header bounded apart, a trailer cut the chain does not take for a section, the chain's own stop, a
  `/Length` after a rebuild, the first section's report, and the chain's rows that still count after a rebuild —, in
  [#572]; the fifty-second, [#574] to [#577] and [#591] — a page's own font located on its page, the navigation walk
  keeping each named destination's verdict in place of the destination, a referee that cannot start failing the runs
  that require it, the font rules' silent cases, and an encrypted document's undecoded streams reported —, in [#595].
  Every one of those batches is done. The milestone's adversarial review, slice 7 ([#137], ADR 46), ran on 2026-12-05
  (`docs/reviews/M02.md`): 57 findings kept of 60, 35 fixed in its pull request, five filed under M02 — [#574] to
  [#577] and [#591], batch 52 —, nine under M23 ([#578] to [#586]) and three under none ([#587] to [#589]). The closing
  followed batch 52 that day. The debts come from the reader's own work, the threat model's first
  version ([#135], `docs/threat-model.md`), M01's review after the fact ([#136], `docs/reviews/M01.md`), the planning of
  step 4 ([#199] to [#202]), its second batch ([#207] to [#210]), its third ([#212]), its fifth ([#215], [#216]), its
  sixth ([#218] to [#224]), its eighth ([#229], [#230]), its ninth ([#237]), its tenth ([#241], [#247]), its twelfth
  ([#250]), slice 4's blockers ([#253]), its thirteenth ([#255] to [#257]), its fourteenth ([#259] to [#264]), its
  fifteenth ([#273] to [#277]), its sixteenth ([#279] to [#283], [#287] to [#290], [#292] to [#296]), its seventeenth
  ([#307]), its eighteenth ([#309], [#312] to [#315], [#317]), its nineteenth ([#320] to [#330], [#332], [#333],
  [#336], [#342]), its twentieth ([#348] to [#351]), its twenty-first ([#353] to [#359], [#361] to [#363], [#365] to
  [#374]), its twenty-second ([#375] to [#379], [#381]), its twenty-fourth ([#385]), its thirty-third's two pull requests
  ([#387] to [#389], [#391] to [#393]), its twenty-fifth's first ([#395] to [#397]), its twenty-sixth's first ([#401]
  to [#403]) and its second ([#405]), its twenty-seventh's first ([#410] to [#416]), its second ([#420] to [#426]),
  its third ([#428] to [#435]) and its fourth ([#437], [#438]), its thirty-eighth ([#449] to [#453]), its twenty-eighth ([#455], [#456]), its twenty-ninth ([#459]), its thirtieth ([#463]), its thirty-first's second
  ([#466] to [#469]) and third ([#471] to [#475]), its thirty-second ([#479]), its thirty-sixth ([#512]), the move to .NET 11 ([#484]); [#123] moved to M20. The seventeenth filed [#305] and [#306] under M23, the
  eighteenth [#310] under
  M03 and [#311] under M23, the nineteenth [#331] under M03 and [#343] under M23, the thirty-third's first pull request
  [#390] under M23, the twenty-fifth's second [#399] under M23; [#367] and [#373], which the
  twenty-first filed under M02, moved to M03 and M23 on 2026-11-17; the move to .NET 11 filed [#482] under M23 and
  [#483] under M03, and filed [#491], which the pull request after it paid. Since 2026-12-02, as the maintainer chose, a
  debt a session files stays under M02 where real files have its input and goes under M23 where only a hand-made file
  does: the thirty-fourth filed [#503] to [#506] under M23, the thirty-fifth [#508] to [#510] under M23,
  the thirty-sixth [#513] and [#522] under M23, the thirty-seventh [#523] under M23, the thirty-ninth [#547] and
  [#548] under M23, the forty-third [#566] to [#571] under M23, the milestone's review [#578] to [#586] under M23, the fifty-second [#593]
  and [#594] under M23.
- **Services** ([ADR 64](adr/0064-every-service-is-an-interface-and-an-implementation.md), accepted on 2026-12-12, beside
  M06): every public operation is an interface and an implementation built with its options. `IPdfValidator` and
  `IPdfReader` with `PdfReader` exist ([#896](https://github.com/AdCodicem/AdCodicem.Pdf/issues/896)), and so does their registration for dependency injection,
  `AddAdCodicemPdf` and one method per service, options set in code or from configuration by the library's own binder
  ([#899](https://github.com/AdCodicem/AdCodicem.Pdf/issues/899)); the reports the services return have public constructors, so that a caller's test builds
  them ([#898](https://github.com/AdCodicem/AdCodicem.Pdf/issues/898)). The contracts are a package of their own, `AdCodicem.Pdf.Abstractions`, with no
  dependency: the service interfaces, `IPdfDocument`, `IPdfRevision`, `IPdfRevisionHistory`, `IPdfPageCollection` and
  `IPdfRepairPlan`, the object model, the options, reports and diagnostics, `ValidationProfile` as a descriptor whose
  rules stay with the validator; `AdCodicem.Pdf` implements them and depends on exactly their version, which `ci.yml`
  checks in the nuspecs ([#901](https://github.com/AdCodicem/AdCodicem.Pdf/issues/901)). `PdfDocument.Open` and `OpenAsync` are withdrawn, a document opens through a
  `PdfReader` built with its options, and the tests, benchmarks, samples, tool and documentation call it
  ([#897](https://github.com/AdCodicem/AdCodicem.Pdf/issues/897)). A real service refuses a document or a plan it did not make. A value with a rule of its own is a value object of
  `AdCodicem.ValueObjects` ([ADR 65](adr/0065-a-value-with-a-rule-of-its-own-is-a-value-object.md), amending invariant 1):
  the abstractions depend on its runtime contracts alone, the generator stays private. `PdfPageRotation`, `PdfPageIndex`
  and `PdfVersion` are done, and `IPdfPageCollection`'s only indexer takes a `PdfPageIndex`; so are the diagnostic and
  operation codes, `PdfDiagnosticCode` and `PdfOperationCode`, and the validation rule identifiers, `PdfValidationRuleId`,
  whose named values carry the documentation, their constant catalogs now internal for switch labels and test
  attributes: #904 is done ([#904](https://github.com/AdCodicem/AdCodicem.Pdf/issues/904)).
- **User documentation**: organized along Diátaxis since 2026-09-30 ([ADR 47](adr/0047-the-user-documentation-follows-diataxis.md),
  [#148]), on `main`: two tutorials, each held to its sample by a test, fourteen how-to guides, nine reference
  pages — the validation rules among them, moved from the project documents — with the API reference under them, and
  twelve explanations.
- **Platform**: every project targets `net11.0`, C# 15, compiled by the SDK band `global.json` pins, 11.0.1xx, which
  every workflow's `setup-dotnet` reads ([ADR 56](adr/0056-net110-only-c-15.md), superseding ADR 10, on 2026-11-30);
  the .NET 11 compatibility island is removed (ADR 48, amended). Async methods compile for runtime async
  (`runtime-async=on`, ADR 56); `src/` has none yet, so only the tests change. The previews on nuget.org before it
  target `net10.0`.
  On SDK 11.0.100, after the rebase on [#481], 11,221 unit tests passed and 24 skipped without the remote documents,
  1,493 integration tests passed and 2 skipped with Docker, the inlining check green. The benchmarks run on
  BenchmarkDotNet 0.16.0-preview.2, the first that knows .NET 11; against `main`, the lexer and the rebuild's scan are as
  fast or faster, a comment now searched a vector at a time ([#491]).
- **Closed before M02**: **M01 — Object model and tolerant reading**, on 2026-09-14.
- **Tests**: for M11's closing, `Remote corpus` run 298, green on the closing group's branch at `ba49869a`, with all 263 remote documents: 55,721 acceptance tests, 55,560 passed and 161 skipped, 212 timing tests, and 13,765 referee checks, 13,503 passed and 262 skipped; `Fuzzing` run 123, on the same commit, passed 278 of its 289 targets at 20,000 iterations, the 11 others having no content to edit, and its 31 properties. For M10's closing, `Remote corpus` run 291, green on the closing group's branch at `2bde4265`, with all 251 remote documents: 47,275 acceptance tests, 47,204 passed and 71 skipped, 194 timing tests, and 12,612 referee checks, 12,353 passed and 259 skipped; `Fuzzing` run 120, on the same commit, passed its 198 targets at 20,000 iterations and its 31 properties. For M09's closing, `Remote corpus` run 289, green on the closing group's branch at `cdf2011a`, with all 251 remote documents: 45,820 acceptance tests, 45,783 passed and 37 skipped, 190 timing tests, and 12,544 referee checks, 12,285 passed and 259 skipped; `Fuzzing` run 118, on the same commit, passed its 198 targets at 20,000 iterations and its 31 properties. For M08's closing, `Remote corpus` run 280, green on the closing group's branch at `0ea1ba0d`, with all 251 remote documents: 37,931 acceptance tests, 37,910 passed and 21 skipped, 182 timing tests, and 10,955 referee checks, 10,733 passed and 222 skipped; `Fuzzing` run 113, on the same commit, passed its 198 targets at 20,000 iterations and its 31 properties. For M07's closing, `Remote corpus` run 272, green on the closing branch at `bd1dd72c`, with all 251 remote documents: 35,164 acceptance tests, 35,143 passed and 21 skipped, 173 timing tests, and 10,395 referee checks, 10,197 passed and 198 skipped; `Fuzzing` run 108, on the same commit, passed its 187 targets at 20,000 iterations and its 28 properties. For M06's closing, `Remote corpus` run 258, green on [#1063]'s branch at `8234303`, the tree of `main` at `525aeef`, with all 242 remote documents: 31,101 acceptance tests, 31,080 passed and 21 skipped, 143 timing tests, and 10,121 referee checks, 9,923 passed and 198 skipped. For M05's closing, `Remote corpus` run 249, green on `main` at `f90d8b5` ([#876] merged), with all 242 remote documents. For M04's closing, on `main` at `0d3a2ee`, `Remote corpus` run 241 with all 242 remote documents: 23,050
  acceptance tests, 23,041 passed and 9 skipped — the guard's theory on the six encrypted signed files, refused for
  their encryption, the laziness test on the two [#47] documents and the private manifest the runner lacks —, and
  8,651 referee checks, 8,485 passed and 166 skipped where the referee cannot judge the original. For M03's closing,
  on `main` at `b4213f4`, `Remote corpus` run 229 with all 242 remote documents: 20,985 acceptance tests, 20,982
  passed and 3 skipped — the laziness test on the two [#47] documents and the private manifest the runner lacks —, and
  8,104 referee checks, 7,949 passed and 155 skipped where the referee cannot judge the original; the acceptance step
  took 12 minutes and the referee step 32, against 25 and 37 in run 228, before [#692]. For M02's closing, on `main`
  at `ded6a7d`, `Remote corpus` run 214 with all 242 remote documents: 15,985 acceptance tests, 15,982 passed and 3
  skipped — the laziness test on the two [#47] documents and the private manifest the runner lacks —, and 4,194
  referee checks, 4,087 passed and 107 skipped where the referee cannot judge: 82 documents rebuilt as they open and
  19 `pdffonts` cannot read, left out of `FontRefereeTests`, and six trees qpdf cannot walk. Before it, 14,098 unit on
  [#480]'s branch at `00cd395`, compiled by the pinned SDK 10.0.404, with 235 of the 242 remote documents fetched,
  14,095 passed and 3 skipped; at its head, 11,244 without them, 11,220 passed and 24 skipped; the 72 timing and
  memory tests alone; `Remote corpus` run 154 green on its branch; CI green, the integration suite, the .NET 11
  compatibility island and the seeded-comparer class under dynamic coverage among it; every changed line Codecov
  counts covered. Before it, 14,087 unit on [#476]'s branch at `36c635d`, compiled by the pinned SDK 10.0.404, with
  235 of the 242 remote documents fetched, 14,084 passed and 3 skipped; the 72 timing and memory tests alone; the
  corpus differential against `main` byte-identical over 403 documents at `3c631a9`, the library's code changed since
  in comments alone; `Remote corpus` run 153 green on its library code; CI green, the integration suite and the .NET
  11 compatibility island among it; every changed line Codecov counts covered. Before it, 11,135 unit on [#470]'s
  branch at `0546319`, compiled by the pinned SDK 10.0.404, without the remote documents, 11,111 passed and 24
  skipped; the 72 timing and memory tests alone; the corpus differential against `main` byte-identical over 403
  documents, objects and findings among it; `Remote corpus` run 151 green on its library code; CI green, the
  integration suite among it. Before it, 13,837 unit on [#464]'s branch at `c2d8fb2`, compiled by the pinned SDK
  10.0.404, with 235 of the 242 remote documents fetched, 13,834 passed and 3 skipped; the 72 timing and memory tests
  alone; the corpus differential against `main`, the reader's output identical over 403 documents and 13,423 damaged
  variants, the findings differing by the two new rules alone; `Remote corpus` run 149 green on its library code.
  Before it, 13,767 unit on [#462]'s branch at `28d2d0a`, compiled by the pinned SDK 10.0.404, with 235 of the 242
  remote documents fetched, 13,764 passed and 3 skipped; the 72 timing and memory tests alone; the corpus differential
  against `main` identical over 806 reads; CI green, the inlining check, the integration suite and the .NET 11
  compatibility island among it; `Remote corpus` run 148 green on its code. Before it, 13,731 unit on [#458]'s branch
  at `5dc8ad7`, with 235 of the 242 remote documents fetched, 13,728 passed and 3 skipped; the 72 timing and memory
  tests alone; the corpus differential against `main` identical over 806 reads; the integration suite and the .NET 11
  compatibility island green in CI; `Remote corpus` run 146 green on its code. Before it, 13,674 unit on [#457]'s
  branch at `ab02627`, with 235 of the 242 remote documents fetched, 13,671 passed and 3 skipped; the 72 timing and
  memory tests alone; the corpus differential against `main` identical over 802 reads; the integration suite and the
  .NET 11 compatibility island green in CI; `Remote corpus` run 145 green on its code. Before it, 13,639 unit on
  [#454]'s branch at `cbaed88`, with 235 of the 242 remote documents fetched, 13,636 passed and 3 skipped; the 69
  timing and memory tests and the 623 of `HostileInputTests` and `WindowEdgeTests` alone; the corpus differential
  against `main` identical over 802 reads; the integration suite green in CI; `Remote corpus` run 144 green on its
  code. Before it, 10,703 unit on [#436]'s branch at `91c3fde`, without the remote documents, 10,679 passed and 24
  skipped; the 69 timing and memory tests, the 359 of `HostileInputTests` and the 252 of `FilterTests` alone; `Remote
  corpus` run 142 green on its code. Before it, 10,627 unit on [#427]'s branch at `8e75b8e`, without the remote
  documents, 10,603 passed and 24 skipped; the 69 timing and memory tests and the 359 of `HostileInputTests` alone;
  `Remote corpus` run 138 green on its code. Before it, 12,997 unit on [#407]'s branch at `5fb2ae2`, with 235 of the
  242 remote documents fetched, 12,994 passed and 3 skipped; the 69 timing and memory tests alone; `Remote corpus` run
  133 green over all 242 on its code. Before it, 12,959 unit on [#404]'s branch at `9950958`, with 235 of the 242
  remote documents fetched, 12,956 passed and 3 skipped; the 69 timing and memory tests alone; the integration suite
  green in CI; `Remote corpus` run 131 green over all 242 on its code. Before it, 12,829 unit on [#400]'s branch at
  `2f8cc89`, with 235 of the 242 remote documents fetched, 12,826 passed and 3 skipped; the 69 timing and memory tests
  alone; the integration suite green in CI; `Remote corpus` run 130 green over all 242 on its code. Before it, 12,769
  unit on [#398]'s branch at `d95e0f0`, with 235 of the 242 remote documents fetched, 12,766 passed and 3 skipped; the
  61 timing and memory tests alone; the integration suite green in CI; `Remote corpus` run 128 green over all 242 on
  its code. Before it, 12,589 unit on [#394]'s branch at `797ca09`, with 235 of the 242 remote documents fetched,
  12,586 passed and 3 skipped; the 60 timing and memory tests alone; the integration suite green in CI; `Remote
  corpus` run 125 green over all 242. Before it, 12,363 unit on [#386]'s branch at `c935daf`, with 235 of the 242
  remote documents fetched, 12,360 passed and 3 skipped; the 58 timing and memory tests alone; the integration suite
  green in CI; `Remote corpus` run 123 green over all 242. Before it, 12,214 unit on [#384]'s branch at `7aa8ac7`,
  with 235 of the 242 remote documents fetched — the container reached neither web.archive.org nor a GitHub release
  for the other seven —, 12,211 passed and 3 skipped; the 54 timing and memory tests alone; the integration suite
  green in CI; `Remote corpus` run 122 green over all 242. Before it, 12,231 unit on [#382]'s branch at `f72cff6`,
  with 240 of the 242 remote documents fetched, 12,228 passed and 3 skipped — on the committed corpus, 9,321, 9,297
  passed and 24 skipped —; the 54 timing and memory tests alone; `Remote corpus` run 120 over all 242. Before it,
  12,206 unit on [#380]'s branch at `de0482b`, with 240 of the 242 remote documents fetched, 12,203 passed and 3
  skipped — on the committed corpus, 9,297, 9,273 passed and 24 skipped, at the commit after it —; the 54 timing and
  memory tests alone; the integration suite green in CI, and `Remote corpus` run 118 over all 242. Before it, 8,644
  unit on [#352]'s branch at `7a91f02`, on the committed corpus, 8,620 passed and 24 skipped; with 235 of the 242
  remote documents fetched, 11,267 at `0dc139f`, 11,264 passed and 3 skipped; the 52 timing and memory tests alone;
  the integration suite green in CI, and `Remote corpus` run 113's acceptance tests and referee checks over all 242,
  on the library code [#352] ends with. Before it, 8,497 unit on [#347]'s branch, on the committed corpus; with 235 of
  the 242 remote documents fetched — the container reached neither web.archive.org nor a GitHub release for the other
  seven —, 11,120 at `0423a7f`, 11,117 passed and 3 skipped; the integration suite green in CI, and `Remote corpus`
  run 111's acceptance tests and referee checks over all 242, on the library code [#347] ends with. Before it, 8,466
  unit on [#344]'s branch (20 skipped: 2 by design, the theory over the remote corpus's streams whose length is wrong,
  the fifteen remote documents of the theory over the corpus's filter chains, which have no document without them, the
  test held to PDFBox's remote report, and iPRES's stream that lost its `endstream`) + 1,495 integration (skipped
  without Docker) + 48 for the remote corpus's fetcher + 43 for the roadmap's mirror on GitHub. With all 242 remote
  documents fetched, on [#344]'s branch: 11,155 unit on the maintainer's machine at `2c7cf01` — 11,052 at `19a2296` —,
  11,152 passed and 3 skipped — the laziness test on the two documents recorded as unsupported until [#47], which
  every other test holds to their expectations, and the private manifest the machine lacks —; 3,760 integration
  against qpdf in its container at `26ce787`, run class by class, 3,754 passed and 6 skipped where qpdf cannot walk a
  damaged document's pages; and `Remote corpus` run 109's 11,155 acceptance tests and 3,760 referee checks, on the
  library code [#344] ends with.
- **Coverage**: on [#470]'s branch at `0546319`, as Codecov counts it, 98.99 % of the patch, 197 of its 199 coverable
  lines whole; the other two, partial, are defenses no input takes, as their equivalent mutants show: the bounds of the
  window around a place the search near an offset found (`PdfFileReader.Relocation.cs`), and the state
  `StreamReadAgain` asks of a section only a read one reaches (`PdfFileReader.XRefChain.cs`). Before it, on [#464]'s
  branch, as Codecov reports it, every modified and coverable line of the patch covered. Before it, on [#462]'s branch,
  likewise. Before it, on [#458]'s branch at `5bbccdf`, as Codecov counts it, 98.97 % of the patch, 193 of its 195 coverable
  lines whole; the other two, partial, are the `?.` on `_chains` in `ObjectGraph.AddCuts` and `CountCut`, which run only
  once the walk has read a link of a chain, the table then held. Before it, on [#457]'s branch at `ef9121e`, as Codecov
  counts it, 99.43 % of the patch, 175 of its 176 coverable lines whole; the other, partial, is `TakeCatalog`'s generation of 0 (`PdfFileReader.Rebuild.cs`), a defense no input takes: the
  catalog search reads a candidate, which notes the generation it carries, before it takes it. Before it, on [#454]'s
  branch at `4e6aa4f`, as Codecov counts it, 98.10 % of the patch, 103 of its 105 coverable
  lines whole; the other two, partial, are in `NoteNoHeader` (`PdfFileReader.Loading.cs`): the `??=` that creates the
  memo of cut headers, which the load's `NoteHeaderCut` always created before, and the `Math.Min` that keeps the
  smallest window found to hold no header, which only a second such reading at the place in a smaller window takes,
  under another bound — [#453]'s input. Before it, on [#436]'s branch at `91c3fde`, as Codecov counts it, 97.95 % of the patch, 143 of its 146 coverable
  lines whole; the other three, in `PdfFileReader.Scan.cs`, are arms no input takes: the `objAt < 0` arm of
  `TellNoValueFromPiece`, whose callers that pass it give an empty piece and return first, and `TellNoValue`'s check of
  a header's tokens with its `return false`, which every header the scan took passes, only a source whose bytes change
  between two reads failing it. Before it, on [#427]'s branch at `8e75b8e`, as Codecov counts it, 98.64 % of the patch; its three partial lines, in
  `PdfFileReader.XRefStreams.cs`, are arms no input takes: `MayStartHeader`'s empty span, and the `?.` and `??` of
  `DeclaredBesideCut`. Before it, on [#407]'s branch at `5fb2ae2`, counted from the unit suite's report by Codecov's
  rule, 96.40 % of the patch: 134 of its 139 coverable lines whole; the other five, two missed and three partial, are
  the defensive arms of the reasons a rebuild loses an object — a served definition no load finds, and a stream the
  rebuilt index holds as no object — which no input takes, as the mutation step's second opinion confirmed. Before it,
  on [#404]'s branch at `9950958`, counted from the unit suite's report by Codecov's rule, 99.57 % of the
  patch: 231 of its 232 coverable lines whole; the other, partial, is the retake's defensive check of a length that reads
  as nothing, which no input takes, its every caller giving it a reference. Before it, on [#400]'s branch at `681cba0`,
  counted the same way, 98.64 % of the patch: 217 of its 220 coverable lines whole; the other three, two missed and
  one partial, are `Describe`'s defensive check of the index, which no input takes, a stream a link leads to having
  been loaded through the index the validation settled before its first rule. Before it, on [#398]'s branch at
  `d95e0f0`, counted the same way, 98.21 % of the
  patch: its 446 coverable lines covered, eight partial on a branch no input takes, each traced through its callers — the
  three `?.` of `ForgetObject` on sets a rebuild has let go of before it runs, the second reading's `??=` on an exception
  its first reading always keeps, the `-1` arm of the walk guard's report for an object the index holds as a regular
  entry, the walk guard's exception tested in the kept-throws check that never holds one, the parser's arm without a
  stream-data provider, and the orphaned-page rule's `?.` on a chain index never null. Codecov had reported 97.98 % at
  `b378761`, with a ninth partial line that a test now takes. Before it, on [#394]'s branch, as Codecov reports it,
  every modified and coverable line of the patch covered; two branches no input takes stay partial, `StartsLine`'s empty read and `FindLengthHeader`'s window check. Before it, on
  [#386]'s branch at `c935daf`, as Codecov reports it, 99.53 % of the patch, one line partial: the arm
  of `RowLexer.CommentEnd` that keeps the last comment's end, which no input takes, a second agent agreeing in the
  mutation step. Before it, on [#384]'s branch, as Codecov reports it, every modified and coverable line of the patch
  covered. Before it, on [#382]'s branch at `f72cff6`, counted from the unit suite's report by Codecov's rule, 100 % of the
  patch: its 40 coverable lines whole, on the committed corpus alone too. Before it, on [#380]'s branch, counted the
  same way, 100 % of the patch: its 114
  coverable lines whole, on the committed corpus alone too, once a test took the branch only a remote document had
  (Codecov had reported 99.12 % at `c367676`, one line partial). Before it, on [#352]'s branch at `0dc139f`, as Codecov
  reports it, 99.52 % of the patch; of its 624 coverable
  lines, measured at `7a91f02`, 621 whole and 3 partial, branches no input takes and their proofs checked by a second
  agent — an `obj` at the start of the bytes the header walk is given with `startsData` false, which no caller passes
  (`ReadHeaderBackwards`), the rank of a member whose stream the expansion has not recorded (`TakeInMembers`), and the
  arm the compiler adds for `EndOfInput`, which the container loop leaves before its switch (`DelimitWithin`). Before
  it, on [#347]'s branch at `0423a7f`, as Codecov reports it, 99.71 % of the 19,833 lines it counts, against
  99.73 % on `main`; of the patch's 151 coverable lines 149 whole and 2 partial, both defensive branches no input takes —
  the rank of a member whose stream the expansion has not recorded (`ExpandEachObjectStream`), and a served stream whose
  header the probe cannot read (`CheckMembersARebuildServesElsewhere`). Before it, on the committed corpus, as Codecov
  counts it (a line with an untaken branch is partial, the generated Arlington tables left out), 99.48 % of `src/`, 10,005 of 10,057 lines, of the patch's 1,461 coverable lines 1,460 run
  and 1,456 whole, and 1,307 of their 1,313 branches, at `2c7cf01` on [#344]'s
  branch — at `dfb03fc`, of its patch's 1,462 coverable lines 1,460 run and 1,455 whole, the seven not whole a defensive
  branch of the parse of an object no section records (two lines), the line test's guard against a place before the
  bytes it read (two), two lines of `SizeWrongRule` (a branch the compiler adds, 71, and the arms of `Counted` that give
  null, 162) and the defensive arm of the walk past a header's signs, none of which an input takes but the line test's
  guard, which a test written since in the mutation step takes —; on [#318]'s, 99.44 %, 8,859 of 8,909 lines, of its
  patch's 1,123 coverable lines 1,122 run and 1,120 whole, and 933 of their 935 branches. Codecov's patch report leaves
  `ObjectStreamDependencies.cs` out, so [#318]'s figures were counted from the unit suite's own report by Codecov's
  rule, which gives Codecov's totals for `663cb80` to the line. The branch's figures are counted the same way, from the
  suite's report at `2c7cf01`, and leave 52 lines. Five are the batch's, in its patch, none of which an input takes: the
  defensive check of the parse of an object no section records, whose one caller asks only places the search found
  inside the file (`PdfFileReader` 4075, 4077); the defensive arm of the walk past a header's signs, a place the search
  finds lying whole within the bytes searched, its number or `xref` with it (5567); and two lines of `SizeWrongRule`
  that only a section named again that is no hybrid stream would take, every such record leaving a chain the rule does
  not judge — the arms of `Counted` that give null for it (162), and the branch the compiler adds for the `?.` through
  which the loop reads that null (71). The other 47 are the 50 left on [#318]'s branch but three, given below at the
  line numbers `2c7cf01` gives them, the batch having moved `PdfFileReader`'s and a few of `PdfObjectParser`'s and
  `PdfFilterPipeline`'s. The 50 left on [#318]'s branch are those the rule of 2026-09-29 leaves (`CLAUDE.md`,
  *Coverage*), and five that only faults filed reach. Forty-seven are [#297]'s; three are batch 18's, in
  `ObjectStreamDependencies`: a defensive arm of a chain's walk, which the walk enters only while it is not done (924,
  926), and a `??=` on a list the walk of a standing made as it began (1353). [#297]'s are members that are private, or
  of a private type, which no input reaches — eight lines of `ArlingtonWalk` (194, 925, 1029, 1039, 1040, 1060, 1062,
  1152) and three of a defensive branch of `PdfLexer` (161, 164, 165) —, a `?.` on an index never null where it is read
  and a switch's default arm (`CrossReferenceProbe` 125 and 311, `PageTreePageOrphanedRule` 50, `RootInvalidRule` 111
  and 120), a line the compiler puts after a call that never returns (`PdfFileReader` 2955), two branches the compiler
  adds that no input takes (`FileQuote` 145, an interpolation's buffer too small; `PdfObjectParser` 1292, a
  concatenation's null check); a defensive arm of the real's expansion (`PdfReal` 66, batch 5), one of the six ways out
  of a cross-reference stream row's `switch` (8294) and `Repair`'s guard against a second rebuild (9738, 9740);
  `KeepObjectStream`'s release of the contents it replaces (9693, 9695, batch 13). Batch 14's five: the switch over a
  header's place (`CrossReferenceProbe` 184), whose target past the enumeration's values the compiler adds and no input
  takes; the one over a kid's presence (`PageTreeWalk` 382), whose default the batch's arm for a cut object leaves to
  `Deferred`, which `GetPresence` never answers; the test that a judged catalog's `/Pages` is a dictionary or a stream
  (`ObjectGraph` 312), which the walk judged a root there, so is one; and two defensive lines of a rebuild:
  `FinishRebuild`'s `??=` when reading `/Root` reaches a guard (`PdfFileReader` 9904), which always finds one held
  already — a `/Root` a guard cuts is a regular object, or a member of an object stream, that the rebuild read as it
  took in object streams, reaching the guard first —, and `KeepMembersHiddenByGuard`'s position of a stream the rebuilt
  index lacks (10184), when every stream it marks hidden was read from that index. Batch 15's two, in the probe's
  judging of the members only a rebuild places: the arms that pass over an object stream the rebuilt index does not hold
  as a regular object, or whose header the reader cannot read as one (`CrossReferenceProbe` 478), when the rebuild
  placed the members there for having found that stream and read its header; and a `?.` on the chain's index (492),
  which a chain a guard stopped has read. Batch 16 takes three off — `EndStreamAfter`'s two defensive arms, which a
  document whose searches are spent now takes, and the switch over a `/Length`'s presence —, brings a fourth into its
  patch, the `HasValue` checks the compiler adds on a `long?` (`PdfFileReader` 8106), and leaves fifteen. In its patch,
  nine no input takes: a `?.` on the set of what the chain read, never null where it is forgotten (2892), and on a
  cross-reference stream's `/W` element, `/Size` and `/Index` pair, which the parser never leaves null there (7548,
  7587, 7603); those `HasValue` checks, on values already tested (8106); a deferred length's search, always memoized by
  the parse before (7297), and its value, never null (7474), defensive arms of private members; the operand of
  `ChecksumDisagrees` its one caller's precondition makes true (`PdfFilterPipeline` 369); and a header's generation
  neither cut nor an integer, which the tests before it rule out (`PdfObjectParser` 1647). Outside it, the dispatch the
  compiler builds over `SkipContainer`'s token kinds, to which the batch's arm for a header adds a leaf no kind reaches
  (`PdfObjectParser` 1370); and five lines that inputs still reach, but only to show a fault filed rather than pinned: a
  classic table's first token the probe's bound cut (`PdfFileReader` 5962, 5964, 5965, [#295]), and `MarkCutByGuard`,
  which a `stream` a guard's edge parts reaches (9045, 9047, [#294]). Batch 19 takes three of batch 16's off, which the
  branch runs whole: that generation's test and `MarkCutByGuard`'s two lines. `codecov.yml` asks 95 % of each patch, and
  lets the project drop by half a point at most; the aim is 100 %.
- **Mutation testing**: since 2026-10-30, a finite step of every pull request that changes `src/`, apart from its own
  review (ADR 53): a fixed, first-order catalog over the lines it changes, and over the conditions it adds to or changes
  in a test that reads the library's code; each survivor killed by a test, classed equivalent or, in such a test,
  widening, each with its reason, or filed as debt. Batch 17's review, whose mutation sweeps had found no fixed point in
  seven rounds, set it ([#308]). Since 2026-11-01, at the maintainer's choice, a mutant that changes only what the code
  costs is killed where a deterministic measure tells it apart — allocation, an exact count —, and is otherwise classed
  equivalent in what is reported, its reason the bound of its extra cost, a benchmark holding the constant factor
  (invariant 9). Batch 18 ran the step on its implementation and on the fixes of each round that changed code in `src/`
  (those of rounds 7, 8 and 10 changed none), and over its whole patch at its end: 1,675 distinct mutants run, 1,593
  killed by a test, 57 classed equivalent, 8 equivalent in what is reported and 17 superseded by a later rewrite or
  removal of their line, none filed; one more, which did not compile as written, classed equivalent by reading without a
  run ([#318]). Batch 19 ran it at each stage of its implementation and of its fixes that changed code in `src/`, and
  over its whole patch at its end, 3,751 mutants, of which 15 a stage record still covered: of the 3,736 run at
  `19a2296`, 3,193 were killed, 224 did not compile, and the 319 that survived were settled — 113 killed by tests
  written since, 206 classed equivalent, 29 of them in what is reported —, none filed; every first verdict of
  equivalence was checked a second time, against an input built to tell the two apart, which overturned 39 of the 245
  ([#344]). Since 2026-11-11 (ADR 53 amended, ADR 54) the step runs once, after the review loop stops, over the
  defenses among the changed lines only — bounds, guards, depth and count limits, visited sets, the exits of loops and
  recursions that read the file —, and a mutant no document and no public call tells apart is equivalent: about 6,000
  mutants since batch 5 had found one defect of the library. Batch 20, the first under it, built 51 mutants over the
  defenses among its changed lines — the windows of the scan and of both searches near an offset and the byte past them,
  the cache's eviction, the object streams' weight, the tentative index's rollback, the probe's room — and left the rest
  to the review: 27 were killed by the suite as it stood, 4 of them once compiled without warnings as errors; 12 by tests
  the step wrote, 3 of them after the second opinion overturned their first verdict; 12 were classed equivalent, one in
  cost only, each verdict checked by a second agent; none was filed ([#347]). Batch 21's first pull request built 92
  over its scan, walk, sweep, delimiting, stream confirmation and read budget, expansion and encryption at opening: 50
  killed by the suite, 7 of them by a hang, 2 by tests outside the runner's class filter; 34 by tests the step wrote,
  each re-run on the final commit; 6 classed equivalent, each checked by a second agent; 1 filed, told apart only by a
  file of `Array.MaxLength` bytes ([#353]); and 1 gone with the code it mutated, a second resolution of `/Encrypt`,
  once the second agent overturned its equivalence and the maintainer chose to remove it ([#352]). The step also found
  two defects, filed in [#356] and [#358]. Its second pull request built 396 over the scan memo's bound, slots, trims
  and growth, the scan's pieces, sweeps and windows for the memo, the reads past declared lengths and their budget, the
  search for a stream keyword past a piece, the last values a length's object is looked for among, the searches near a
  row and near an offset, settling and the probe: 247 killed by the suite, 6 of them by a hang, each kill only a timing
  test made under load re-run alone, one of which survived it; 115 by tests the step wrote, 2 of them timing rows, each
  re-run on the final commit; 32 classed equivalent, each checked by a second agent, which overturned 6 of the 40 verdicts
  it checked; 2 filed, told apart only past 2^30 slots ([#373]). The step found a defect `main` had not, a length past
  the end of a source that says it holds `long.MaxValue` bytes overflowing as opening threw, fixed in the pull request
  with its 7 mutants run, 1 equivalent ([#360]). Batch 22's first pull request built 23 over the defenses among its
  changed lines — the guards that leave a table the guard's, the first section's reports, the empty chain's snapshot of
  the guards reached, the rule's room —: 18 killed by the suite, 4 by tests the step wrote, 1 classed equivalent, a
  second agent confirming it; none filed. Its second pull request built 24 over the rebuilt trailer's guards, the flags
  that say what a guard cut or left out, the search's note of a cut candidate and the finding's guard arms: 18 killed by
  the suite, 5 by tests the step wrote; 1 claimed equivalent, which a second agent told apart through a caller that
  removes `/Root`, where the original said no object the reader could read is a catalog though a guard had cut the one
  the search took: the condition was dropped, a test holds it, and the suite kills its new line's 2 mutants ([#382]).
- **Review rounds**: since 2026-11-11 (ADR 54) a finding's severity follows its effect and whether real files have its
  input; a pull request's rounds stop at the first with no blocker and no major, at the eighth at the latest, and a
  batch pays at most six issues. Batch 19's 13 rounds, measured, are in
  [Where a batch's time goes](research/2026-11-session-speed.md). Batch 20 stopped at its first round: seven lenses, 21
  findings, the one major refuted as [#171]'s, 5 minors and 15 nits, whose texts and tests the final pass fixed and the
  rest filed as [#348] to [#350] ([#347]). Batch 21's first pull request stopped at its fifth: round 1, six lenses,
  29 findings — 11 blockers, all the new scan's cost, 1 major, an unbalanced parenthesis the maintainer settled —;
  rounds 2 to 4, one or two blockers each in the code the round before wrote; round 5, 3 minors and a nit; the rest
  filed as [#353] to [#358] ([#352]). Its second pull request ran all eight: 18, 10, 17, 12 and 9 findings in rounds 1
  to 5, blockers and majors in each but the fifth, which stopped the loop until its final pass found a blocker on a valid
  hand-made file and the maintainer chose to bound the read it made; 6 and 9 in rounds 6 and 7, 2 and 5 blockers; round 8,
  a rule by construction — a length the scan cannot confirm changes only how its memo counts places —, 1 minor and 7 nits;
  the rest filed as [#361] to [#363] and [#365] to [#372] ([#360]). Batch 22's first pull request ran two: round 1,
  five lenses, no blocker and one major claimed, which its refuter downgraded to a nit, 3 minors and about twenty
  nits — the minors regressions on hand-made shapes, which the maintainer chose to fix in a second round —; round 2,
  three lenses over those fixes, no blocker, major or minor; the rest filed as [#375] to [#379]. Its second ran three:
  round 1, three lenses, no blocker or major, 3 minors — wording on real-file shapes — and a nit regression on a
  hand-made one; round 2, two lenses over the fixes, no blocker or major, 3 minors; round 3, one lens, no blocker or
  major, a minor the final pass fixed; the maintainer chose after rounds 1 and 2 to fix their minors in a further
  round; the rest filed as [#381] ([#382]).
- **CI**: for M11's closing, green on the closing group's pull request, [#1514]. Before it, for M10's closing, green on the closing group's pull request, [#1431]. Before it, for M09's closing, green on the closing group's pull request, [#1396]. Before it, for M08's closing, green on the closing group's pull request, [#1309]. Before it, for M07's closing, green on `main` at `8cea3d9f`, [#1222] merged, macOS Arm64 included, and on the closing group's pull request. Before it, for M06's closing, green on `main` at `525aeef`, [#1063] merged, whose tree `Remote corpus` run 258 passed on the branch; run 259 there was cut by the referee step's bound ([#1064]). Before it, for M05's closing, green on `main` at `f90d8b5`, [#876] merged, where `Remote corpus` run 249 is green too. Before it, green on `main` at `0d3a2ee`, [#781] merged (CI run 2171), where `Remote corpus` run 241 is green too.
  Before it, green on `main` at `a2bd2b4`, [#778] merged (CI run 2169), where `Remote corpus` run 240 is green too. Before it, green
  on `main` at `b4213f4`, [#692] merged (CI run 1986), where `Remote corpus` run 229 is green too. Before it, red on `main` at `950be49`, [#690] merged (CI run 1976): `Build and unit tests` ran past its 30 minutes
  twice, which [#692] paid; `Remote corpus` run 228 was green there. Before it, green on `main` at `c9c8628`, [#684]
  merged (CI run 1970), where `Remote corpus` run 226 is green too. Before it, green on `main` at `ded6a7d`, [#595]
  merged (CI run 1793), where `Remote corpus` run 214 is green too. Before
  it, green on [#382]'s branch at `fed4109`, the integration suite against qpdf, the .NET 11 island and the site
  included; `Remote corpus` runs 119 and 120 green on it, the second at `f72cff6`, whose library code the branch keeps;
  the patch's coverage 100 % as Codecov counts it. Before it, green on [#380]'s branch at `c367676`, the integration suite against qpdf, the .NET 11 island and the site
  included; `Remote corpus` run 118 green on it at `de0482b`, whose library code the branch keeps. Before it, green on
  [#360]'s branch at `e2f2275`, the integration suite against qpdf, the .NET 11 island and the site
  included; `Remote corpus` run 117 green on it at `6a5a4df`, whose library code the branch keeps but for two comments;
  the patch's coverage 99.5 % as Codecov counts it. Before it, green on [#352]'s branch at `7a91f02`, the integration suite against qpdf, the .NET 11 island and the site
  included; `Remote corpus` run 113 green on it at `0dc139f`, whose library code the branch keeps. Before it, green on
  [#347]'s branch at `0423a7f`, the integration suite against qpdf, the .NET 11 island and the site
  included; `Remote corpus` run 111 green on it at `3dfdf9d`, whose library code the branch keeps. Before it, green on
  `main` at `21a0298` (CI run 927), and on [#344]'s branch at `2c7cf01`
  (CI run 1055). `Remote
  corpus` passed on every document in the nightly run 18, on `main` at `8c54490`, and in runs 19 and 20, on [#203]'s and
  [#211]'s branches, each rerun once after web.archive.org refused a document ([#204]), in run 21, on [#213]'s branch,
  at its first attempt, and in run 22, on [#214]'s branch, rerun once for the same refusal. The nightly run 23, on
  `main`, failed only because web.archive.org refused the download of ECan's scan (`Connection refused`, [#204]): every
  test over the 241 it fetched passed. Run 24, on [#217]'s branch, lost the same document at its first attempt and
  passed whole at its one rerun; run 25, on [#225]'s branch, passed whole at its first attempt; run 26, on [#226]'s
  branch, lost ECan's scan again at its first attempt and passed whole at its one rerun. The nightly run 27, on `main`
  at `2f26244`, lost the CFIA's form, web.archive.org refusing the connection ([#204]), and passed every test over the
  241 others. Runs 28 and 29, on [#231]'s branch, passed whole at their first attempt, the second on the code the branch
  ends with; CI run 473 is green on that code. The nightly run 30, on `main` at `78ff13b`, passed whole at its first
  attempt, and so did runs 31 and 32, on [#238]'s branch, the second on the batch's last code; run 33, on that code
  rebased onto `main`, lost ECan's scan at its first attempt, web.archive.org refusing the connection ([#204]), and
  passed whole at its one rerun. CI run 509 is green on that code. The nightly runs 34 to 36 and 39 to 41, on `main` at
  `83d15a1`, passed whole at their first attempt; runs 37 and 38 lost ECan's scan, web.archive.org refusing the
  connection, and run 42 the 88 documents of the ipres2017 archive, its host timing out ([#204]), every test over the
  others passing. Run 43, on [#248]'s branch, and run 44, on its last code, lost the ipres2017 archive the same way at
  their first attempt, every other test passing; run 44 passed whole at its one rerun. CI run 534 is green on that code.
  The nightly run 45, on `main` at `a930544`, passed whole at its first attempt, and so did run 46, on [#249]'s branch,
  on the batch's last code. Runs 47 and 48, on [#252]'s branch, each failed on a test the branch then fixed — the corpus
  manifest's schema, which the new guard's commit had left out, then a test that took a cut cross-reference stream's
  rows as read —, every other test over the 242 documents passing; runs 49 to 51 passed whole, run 51 on the batch's
  last code. The nightly run 53, on `main` at `2d7d5dc`, lost ECan's scan, web.archive.org refusing the connection, and
  failed one test, an allocation window that a collection elsewhere counted 8 KB over ([#253]), every other test
  passing. On [#254]'s branch, run 52, on its first code, and run 54, on the code its second review changed, passed
  whole at their first attempt; run 55, on its last code, lost ECan's scan, web.archive.org refusing the connection, and
  the 88 documents of the ipres2017 archive, its host timing out ([#204]), every test over the others passing; at its
  one rerun it lost the ipres2017 archive alone, every test over the 154 others passing, and the 88 it lost pass on that
  code in this container, whose unit and integration runs hold them. The nightly run 56, on `main` at `2d7d5dc`, and run
  57, on [#254]'s last code, lost documents their hosts refused or timed out on ([#204]) — run 57 ECan's scan and the
  ipres2017 archive —, every test over the others passing, run 57's 5,216 acceptance tests and 2,575 referee checks over
  153 documents. The nightly run 58, on `main` at `8385c81`, passed whole at its first attempt, and so did runs 59 and
  60, on [#258]'s branch, run 60 on the code it ends with. The nightly run 61, on `main` at `55ea05f`, lost ECan's scan,
  its host timing out in the TLS handshake ([#204]), every test over the 241 others passing: 6,691 acceptance tests and
  3,751 referee checks. Run 62, on [#265]'s branch at `d3c0239`, lost the ipres2017 archive, its host timing out
  ([#204]), every test over the 154 others passing: 6,024 acceptance tests and 2,905 referee checks. Runs 63 to 65, on
  its next commits, passed whole at their first attempt, run 65 on the code it ends with. The nightly runs 66 to 68, on
  `main` at `55ea05f`, and 69, at `6a5aad3`, passed whole at their first attempt. Run 70, on [#278]'s branch at
  `f3a0d32`, failed one test: the manifest still required `object.redefined` of PDFBox's `pdfbox3947`, whose broken
  object stream header the batch ends before the pairs the rebuild had taken for eleven definitions of one number, and
  the branch corrected the expectation. Run 71, on `48c7172`, passed whole at its first attempt, and so did run 72, on
  `e69756b`. Run 73, on `0de8727`, the same tree under a corrected commit message, lost ECan's scan at its first
  attempt, web.archive.org refusing the connection ([#204]), every test over the 241 others passing, and passed whole at
  its one rerun. Run 74, on the code [#278] ends with, passed whole at its first attempt: 7,135 acceptance tests and
  3,760 referee checks. The nightly run 75, on `main` at `a76c9da`, passed whole; run 77 lost ECan's scan, its host
  timing out in the TLS handshake, and run 79 the 88 documents of the ipres2017 archive, its host timing out ([#204]),
  every test over the others passing. On [#297]'s branch, run 76, on `8f6a085`, passed whole; run 78, on `241d701`, lost
  the ipres2017 archive the same way and failed one test, whose bounds the zlib of this container set and the zlib-ng of
  the runtime CI installs does not keep, which `d468352` corrected; run 80, on that commit, passed whole at its first
  attempt: 7,742 acceptance tests and 3,760 referee checks. Run 81, on `b9df537`, the first form of the record [#297]
  ends with, lost two documents at its first attempt, web.archive.org refusing the connection or timing out ([#204]),
  every test over the 240 others passing, and passed whole at its one rerun; CI run 780 is green on that code. The
  nightly run 83, on `main` at `ce30948`, [#297] squashed, passed whole at its first attempt, and so did runs 84 to 86
  ([#300]) and the nightly run 88, on `main` at `e3e2034`. On [#308]'s branch, runs 87, on `5b19cbc`, the first form of
  the batch's record, 89, on `1b8edde`, and 90, on `3109cb5`, whose library code the branch ends with, passed whole at
  their first attempt: run 90's 7,885 acceptance tests and 3,760 referee checks. Run 93, on `b932b9b`, with ADR 53 and
  the last samples, passed whole at its first attempt: 8,020 acceptance tests and 3,760 referee checks. The nightly runs
  94 to 97, on `main` at `75999e4`, [#308] merged, passed whole at their first attempt. On [#318]'s branch, run 98,
  on `1355cd8`, passed whole at its first attempt, from the cache alone: 9,346 acceptance tests and 3,760 referee
  checks; run 99, on `755750b`, whose library code the branch ends with, failed one test, [#317]'s, on .NET 10, every
  other passing, and passed whole at its one rerun. The nightly runs 100 to 108, on `main` at `21a0298`, [#318] merged,
  passed whole at their first attempt, run 108 from the cache alone: 9,346 acceptance tests and 3,760 referee checks. On
  [#344]'s branch, run 109, on `9a21ac7`, whose library code the branch ends with, passed
  whole at its first attempt, from the cache alone: 11,155 acceptance tests and 3,760 referee checks.
- **Corpus**: 442 committed documents, 30.8 MB, 212 of them PDF and 230 images (PNG, TIFF, JPEG, JPEG 2000) — 69 generated
  here, 57 derived from others (damaged copies beside their originals, signed variants, a form's fillings, a base URI
  added), 316 contributed: PngSuite's images, three from Word and PDF24 on Windows, the rest third-party files
  under attribution-only licenses (`docs/corpus-sources.md`). Beside them, a **remote
  corpus** of 251 documents we may use but not redistribute, nine of them JPEG files, fetched at a pinned SHA-256 and size (ADR 32),
  88 of them out of their authors' archive (ADR 33), 5 out of web.archive.org, and tested every night by `Remote
  corpus`, last green in run 280, for M08's closing. Since
  [#204] and [#291], 104 of them — the iPRES archive and two Government of Canada forms among them — come from the
  project's own copy in [AdCodicem/AdCodicem.Pdf.Corpus](https://github.com/AdCodicem/AdCodicem.Pdf.Corpus)
  (ADR 51), and the job keeps what it fetched in an encrypted Actions cache. All 693 are described in `tests/corpus/manifest.json`.
- **Published**: [`AdCodicem.Pdf`](https://www.nuget.org/packages/AdCodicem.Pdf) `0.1.1-preview.10` to
  `0.1.1-preview.57`, one per push to `main` until [#227], through trusted publishing, 1,141 downloads on 2026-10-02.
  The `AdCodicem.*` prefix is reserved: nuget.org marks the package as verified. With [#227] merged, previews come
  from `preview.yml`, weekly and on dispatch, only when a package input changed, numbered after the next release:
  the first will be `0.2.0-preview.<N>` (ADR 49).
- **A preview carries no guarantee** (ADR 30, 2026-09-26): an API no stable release has shipped may change or
  go with the next preview.
- **No stable release yet.** `v0.1.0` is a tag with no package behind it, by design, and the stable path has
  never run. With [#227] it packs and tests without credentials, publishes from `nuget-stable` behind a reviewer,
  pushes through a release App and attests; the settings it waited on (journal of 2026-10-03, *Left to the
  maintainer*) were made on 2026-11-30, and [#41] and [#439] close with the review of M02.
- **The site**, <https://adcodicem.github.io/AdCodicem.Pdf/>, is versioned (ADR 31). With [#227] it is redeployed by
  every preview run, and by a push to `main` that changed no package input since the version on nuget.org (ADR 49);
  before the first stable release the preview is the whole documentation. Since 2026-10-04 ([#235]) it
  wears the AdCodicem design system, serves the documentation
  under `/docs` behind a homepage, redirects every former address, and has a local search
  (`docs/website/README.md`, *Look and feel*).
- **Supply chain**: OpenSSF Scorecard **7.6** on `74ce382`. What Scorecard still marks down is settings and
  people: Code-Review 0 (nothing has ever been approved by a second person), Branch-Protection 5 (T15), Maintained 0
  (the repository is younger than 90 days), Contributors 3, CII-Best-Practices 0 (T18), Signed-Releases
  unscored until a release exists (T19). What it does not measure, the threat model found in code: the release jobs
  built and tested with the right to publish ([#177]), which [#227] moves into jobs without credentials; what ties a
  preview to `main` is `preview.yml`'s own ref check, the environments' setting admitting `v*` tags as well ([#178]); and only the packed nuspec is checked for a
  dependency of the core since [#227], not the assembly's references ([#179]).
- **Codecov**: uploaded by OIDC since 2026-11-30, with no token; the Codecov GitHub App is installed since 2026-09-27,
  and reports on each pull request as `codecov[bot]` (#40, formerly T14). The line rate also goes to the job summary.
- **Repository standard** (`repo:init`, personal open source, complete tier): merged with #481 on 2026-11-30, and
  the settings were applied that day.
  - **Rulesets**:
    - `main`: no direct push, no deletion, linear history, squash merges only, no approval required. The required
      checks are `gate`, `pr-title`, `pre-commit`, `workflows` and `CodeQL`. The account's shared release App
      (5993342, #489) bypasses it; administrators bypass it through a pull request only.
    - `main-human-gates`: the same checks on an up-to-date branch, plus `code_quality` at errors and coverage of at
      least 61 %. The release App and the Renovate App (5953776) are exempt.
    - The "Default" ruleset is deleted.
  - **Settings**:
    - web commits require a sign-off;
    - actions must be pinned by full SHA;
    - CodeQL runs as an advanced setup (`codeql.yml`), its default setup off, and passes on `main`;
    - Dependabot raises alerts only, and its security updates are off.
  - **Renovate** (ADR 55) has replaced Dependabot's updates. Dependabot's earlier pull requests and settings are in
    the journal (#439, #440, #444, #446).
  - **OpenSSF Best Practices**: the project is
    [registered as 17328](https://www.bestpractices.dev/en/projects/17328). The answers for passing and OSPS
    Baseline levels 1 and 2 are prepared for the maintainer to review and submit. Two MUSTs block passing:
    - the previews carry no release notes ([#485]);
    - the npm tooling has alerts open for more than 60 days ([#486]).
  - **Left out**:
    - the actions lockfile, because `gh actions-lock` requires tag refs where the repository keeps full-SHA pins;
    - the move to the .NET 11 SDK and the end of the compatibility island, a task of their own.
- **Branches**: five merged branches are still on the remote and hold nothing `main` needs —
  `claude/dependabot-prs-review-p3mx79`, `claude/nuget-pdf-html-dotnet-msyz8z`,
  `claude/package-preview-deployment-h0lakt`, `claude/scorecard-improvement-4ckfxd`,
  `claude/scorecard-pipeline-47mgrj`. The maintainer asked for their deletion on 2026-09-26, but this
  session's git proxy refuses to delete a branch the session did not create (HTTP 403), so it is the
  maintainer's to do; their tips are `c5b0a19`, `d597294`, `e0c5aba`, `cd31f84` and `637772e`, should one be
  wanted back.

### Current measurements (BenchmarkDotNet, ShortRun)

| Operation | Document | Time | Allocated |
|---|---|---|---|
| Indexing | synthetic, 1000 pages, ~4 MB | 193 to 222 µs | 84 KB |
| Indexing, then reading every page | synthetic, 1000 pages, ~4 MB | 3.3 to 3.7 ms | 1.8 MB |
| Indexing and walking the page tree | real ReportLab document, 1000 pages | — | 3.2 MB |
| Indexing a classic table (xUnit, after a first reading) | generated, 300,000 objects | — | 12.0 MB |
| Indexing a cross-reference stream whose rows Flate stores (xUnit, after a first reading) | generated, 300,000 objects | — | 22.5 MB |
| Indexing a chain of a thousand classic sections (xUnit, after a first reading) | generated, 300,000 objects | — | 24.2 MB |
| Opening a chain of 1,024 cross-reference streams from a file | generated | 6.9 to 7.1 ms | 1.96 MB |
| Opening a chain of 1,024 hybrid sections from a file | generated | 11.9 to 12.0 ms | 3.11 MB |
| Indexing a classic table of numbers three apart, which the index's map serves | generated, 300,000 objects | 64 ms | 20.9 MB |
| Validating under the structural profile, the document already open and read, a medium job | synthetic, 1000 pages | 2.8 ms | 623 KB |
| Typing and checking the objects the trailer reaches against the Arlington model, alone, a medium job | synthetic, 1000 pages | 1.7 ms | 312 KB |
| Opening and validating under the structural profile, a medium job | synthetic, 1000 pages | 6.2 to 6.5 ms | 2.3 MB |
| Settling the index of a sound document, after opening it | synthetic, 1000 pages | 0.2 ms | 400 B |
| Probing the cross-reference entries, the document open and settled | synthetic, 800 pages | 0.25 ms | 7.2 KB |
| Probing rows that all lead into one run of 2 MB of null bytes | generated, 800 rows | 0.52 ms | 428 KB |
| Walking the object streams' dependencies | generated, 1000 object streams sharing a 16 KB `/DecodeParms` | 2.9 to 3.3 ms | 1.1 MB |
| Walking the object streams' dependencies through nests of streams by `/Length` | generated, 1000 object streams leading through 16,128 | 360 to 364 ms | 16.9 MB |
| Rebuilding an index past 12,000 `trailer` keywords that two comment lines hold, which hide them | generated, two comment lines | 0.22 to 0.31 ms | 6.2 KB |
| Indexing, then reading every member of one object stream, a medium job | generated, 100,000 members | 136 ms | 64.2 MB |
| Rewriting in full, the document open and read (`WriterBenchmarks.Rewrite`, M03's `RewriteTheJournal`) | real ReportLab document, 1000 pages, 1.5 MB | 2.7 to 3.1 ms | 596 KB |
| Analyzing a repair (`RepairBenchmarks`, 2026-12-10) | real ReportLab document, 1000 pages, intact | 17.6 ms | 3.81 MB |
| Applying a repair conservatively | the same, intact (a copy) | 0.087 ms | 968 B |
| Applying a repair as a rebuild | the same, intact | 2.77 ms | 612 KB |
| Analyzing a repair | the same, its `startxref` zeroed | 18.3 ms | 3.79 MB |
| Applying a repair conservatively (an index appended) | the same, its `startxref` zeroed | 0.41 ms | 351 KB |
| Rewriting in full, under a live token and a reporter | the same | 3.1 to 3.8 ms | 596 KB |
| Rewriting in full through `SaveAsync`, every write of the stream completed later (`RewriteAsync`, [#632]) | the same, 24 waits | 3.1 to 3.4 ms | 598 KB, 599 KB before [#632] |
| Rewriting in full, the same three ways | Word's invoice, one page | 141 to 199 µs | 9.9 KB; 11.0 KB through `SaveAsync` |
| Appending an incremental update, `/Info` edited (`WriterBenchmarks.Update`, M03's `UpdateTheJournal`) | real ReportLab document, 1000 pages, 1.5 MB | 107 µs | 4.1 KB; 4.8 KB through `SaveAsync` |
| Decoding a whole Flate content stream | 4 MB decoded, about 330 KB encoded | 8.3 ms | 13.1 MB |
| Decoding the same stream without its checksum, or without its last five bytes | 4 MB decoded | 11.7 ms | 13.1 MB |
| Decoding the same stream under a wrong checksum, kept whole | 4 MB decoded | 12.1 ms | 13.1 MB |
| Decoding a stream that turns corrupt halfway, the 2 MB before the fault kept | 4 MB of content | 8.1 ms | 6.6 MB |
| Decoding a chain of ASCII85 and Flate | 4 MB decoded | 10.4 ms | 13.7 MB |
| Indexing, then parsing every page's content stream, each past the reader's first window | synthetic, 1000 pages of 16 KB | 4.0 to 4.6 ms from memory, 7.2 to 7.4 ms from a file | 1.75 MB |
| The same, each stream declared 2 bytes too long and searched for its `endstream` | synthetic, 1000 pages of 16 KB | 10.6 to 11.3 ms from memory, 14.9 to 16.4 ms from a file | 2.71 MB |
| Searching a damaged stream's data for its `endstream`: text lines, then nested strings | generated, 4 MB | 399 to 403 µs, then 35.0 to 36.1 ms | 7.2 KB |
| Rebuilding an index by scanning for object headers, each with a comment between its tokens, each object delimited, a medium job | generated, 4 MB, 100,000 headers | 82 ms | 17.8 MB |
| Parsing one object, a medium job | Word's page dictionary | 6.0 µs | 4.6 KB |
| Serializing one object, every object of the document in turn | ReportLab's 1000-page journal; Word's invoice | 394 to 448 ns; 349 to 431 ns | 0 B |
| Splitting into parts of 1, 10 and 100 pages (`SplitBenchmarks`, 2026-12-24) | real ReportLab document, 1000 pages | 24.8, 7.5 and 5.6 ms | 24.7, 4.6 and 2.7 MB |
| Extracting the same parts one by one | the same | 311, 34.4 and 7.1 ms | 433, 44.8 and 6.1 MB |
| Making a volume of 100 images, planned and written, metadata kept (`ImagePageBenchmarks`, 2026-12-24) | JPEG files of 80 KB, then of 5 MB | 23 ms, then 833 ms | 10.0 MB for both |
| The same, metadata stripped | the same | 25 ms, then 783 ms | 10.1 MB for both |
| Making a page of a PNG file whose data is copied (`PngPageBenchmarks`, 2026-12-24) | generated, 3000 × 2000 | 13 ms | 110 KB |
| The same, its opacity split off, then interlaced as well | generated, 3000 × 2000, RGBA | 1.6 s, then 2.1 s | 170 KB, then 188 KB |
| Encoding a short text in Code 128, EAN-13, Data Matrix, PDF417 and QR Code (`BarcodeBenchmarks`, ten iterations, 2026-12-30) | a Bates number, an article number, then a link of 30 characters | 0.47, 0.25, 14, 12 and 98 µs | 168, 176, 256, 320 and 328 B |
| Filling Code 128, Data Matrix, PDF417 and QR Code | 250 digits, 2,334 characters, 1,850 letters, 2,953 bytes | 6.7 µs, then 0.85, 0.89 and 1.1 ms | 0.9, 3.5, 3.0 and 4.4 KB |
| Reading and checking GS1 data | a GTIN, an expiry date and a batch | 1.3 µs | 2.2 KB |
| Drawing one of a page's hundred codes: Code 128, EAN-13, Data Matrix, PDF417 and QR Code | the short texts above, no text under the bars | 2.6, 2.5, 11, 23 and 16 µs | 7, 7, 20, 45 and 31 B |
| Stamping a code all pages share, then one of each page's own, then a Bates number and its code | real ReportLab document, 1000 pages, rewritten in 12.8 ms and 3.9 MB with no mark | 100, 132 and 137 ms | 45.5, 50.6 and 55.2 MB |
| What the first two of those stamps add to the file (`CorpusBarcodeTests`) | the same | 630 bytes a page, as a stamp of nothing does, the code being written once; then 753 | — |

The gap between the first two rows is the library's promise: opening a document does not read its content. The
validation rows are slice 3's thirty-eight rules. The first measures the rules alone on a document whose objects the
reader has cached: each entry of the index probed, the page tree walked, every object the trailer reaches met once and
typed and checked against the Arlington model, every object of the index looked at for a page the tree leaves out — the
allocation is the sets of object numbers met, each page's index, and the Arlington walk's queue and tallies. The second
is that walk alone, which the four rules generated from the model share. The third is what a caller validating a file it
has not read pays: every object parsed for the first time, about 2.7 KB a page, no stream's data read. Slice 3's first
thirty-four rules took 716 µs and 308 KB on the first row, slice 2's twenty-one 214 µs and 8.9 KB, slice 1's one rule 86
ns and 232 B; the rows grow with each slice of M02. Since batch 13 ([#258]) the validator settles the index first: on a
sound document, that is reading the header each regular entry places, 0.25 to 0.28 ms and about 50 bytes for a thousand
pages, which the third row includes; the first, whose document is settled already, pays nothing more. The three
validation rows allocate what they did on `main` before the batch, to 40 bytes; under a medium job, twice, alternated,
the first took 3.0 and 3.7 ms there, 3.4 and 3.6 ms on the branch, and the third 8.4 and 9.3 ms there, 9.2 and 9.7 ms on
the branch, settling within a gap the runs' spread covers. Since batch 14 ([#265]) settling and the probe read each
header as a load does, in the reader's `PlaceHeader`: on a sound document the first 64 bytes decide each, as before, and
settling allocates about 400 bytes, the record of the runs of blanks a reading crossed; under a medium job, twice,
alternated, opening and settling took 0.40 and 0.42 ms on `main`, 0.47 ms on the branch, and opening and validating 6.6
and 6.8 ms there, 6.9 ms on the branch. The probe rows are `CrossReferenceProbeBenchmarks`' (ShortRun, twice): a sound
document of 800 pages, 1,602 entries, took 0.18 to 0.20 ms and 6.7 KB on `main`; rows that lead into one run of blanks,
which `main` read 64 bytes of each, were crossed once, from the first row to its end, in 0.43 ms, against 0.40 to 0.41
ms; the 412 KB, on both, were the 800 findings. The walk of the object streams' dependencies reads once an object their
decoding keys share: a thousand streams sharing a 16 KB `/DecodeParms` took 118 to 128 ms and 125.6 MB on `main`, each
stream parsing it again, and took 4.1 to 4.3 ms and 2.3 MB (`ObjectStreamDependencyBenchmarks`, ShortRun, twice). Since
batch 15 ([#278]) the walk follows a key's chain apart from a filter's walk: 4.2 to 4.3 ms and 1.9 MB, against 4.1 to
4.9 ms and 2.3 MB on `main` in the same runs. A member of an object stream is read to the next one's start, and the
header's tables grow with its pairs rather than being allocated from `/N` (`ObjectStreamMemberBenchmarks`, ShortRun
twice and a medium job, `main` and the branch alternated): indexing and reading the 100,000 members of one stream takes
136 ms under the medium job, against 176 ms on `main`, within the runs' spread, and allocates 64.2 MB against 63.2 MB,
the tables' growth; a thousand take 1.2 ms and 728 KB on both. With each entry giving the next member's index, so that
every member is found through the stream's lookup by number, 198 ms against 188 ms, 96.8 MB against 94.8 MB. The probe
allocates 16 KB more for the 800 rows that lead into blanks, 428 KB against 412 KB, in 0.52 ms against 0.45 to 0.60 ms,
and 20 bytes more for a sound document of 800 pages, 0.24 to 0.27 ms against 0.22 to 0.32 ms. Opening allocates 140
bytes more, the reader's new fields; the parser and the validation rows allocate what they did to 160 bytes, their times
within the runs' spread. Indexing costs the index, 40 bytes an object numbered in order, whatever the objects weigh,
since a section makes room for its rows before reading them ([#164]); an index a rebuild grows allocates 80 to 160, and
numbers spread far apart, which the seeded map past the slots holds, keep 60 to 110 ([#155], ADR 52), the fourth
generated row's 20.9 MB for 300,000 numbers three apart (`IndexBenchmarks`, ShortRun, twice). A cross-reference stream
adds 7 to about 35 bytes an object for its rows, and the object stream holding the catalog, when one does, what it
holds. Batch 17 ([#155]) made the hash table the index was arrays, and hashed every other table keyed by numbers through
the process's seed: under a medium job, twice, alternated, indexing a thousand pages took 200 to 222 µs and 83 KB
against 230 to 242 µs and 123 KB on `main`, an index of 300,000 objects 8 to 13 % less time, and the validation rows 2.9
to 3.2 ms against 2.6 to 2.7, the Arlington walk 2 to 6 % more, opening and validating 7.0 to 7.3 ms against 6.7 to 6.8
— the seeded hash the validator's walks now pay, about 15 % on the rules, is filed ([#305]). The first row is batch 11's
(ShortRun, twice): 394 KB on `main` in the same runs, 304 to 324 µs. The second is batch 16's ([#297], ShortRun, twice,
alternated): no stream keeps its raw bytes since, each read from its source when it is asked for, so reading every page
takes 4.1 to 4.3 ms and 1.79 MB, against 6.3 to 7.1 ms and 5.82 MB on `main`. The third row is asserted as a budget in
CI (`CorpusReadingTests`), so an allocation regression fails the build; it was 2.4 MB when M01 closed, and M01's review
measured 3.2 MB on 2026-10-01, under the 4 MB budget. The three generated rows are held to 12.6 MB, 23.6 MB and 25.5 MB,
5 % over their figures (`DocumentReaderTests`, [#193], [#164], [#155]), where the hash table the index was allocated
16.9 MB, 27.4 MB and 30.6 MB sized so, and 32.6 MB, 43.1 MB and 33.2 MB left to grow; those rows' MB are 10^6 bytes. A
stream that ran out is read twice to tell a lost checksum from lost data (T32), which costs time on damaged streams
only; the second reading keeps nothing. A stream whose checksum is wrong, or that turns corrupt, is read again after the
fault ([#56]): its body as raw deflate, then, when that faults too, once more a byte at a time through the 8 KB piece of
input the fault was met in. A sound stream is read once, as it was, and allocates 8 bytes more for it (88,480 → 88,488 B
at 64 KB); a medium job measured 93.5 → 88.8 µs at 64 KB and 10.0 → 8.85 ms at 4 MB, within noise, and the 25,157 sound
streams of the corpus decode to the same bytes in a time within the spread of four alternating runs. Damaged streams pay
for the replay: the corrupt 64 KB stream took 54 µs to be left encoded and takes 671 µs to keep its 32 KB; the
byte-at-a-time part costs about 0.3 µs an input byte, 8 KB at most per reading of a form of the data, so an 8,013-byte
stream that faults at its end takes 1.8 to 2.5 ms instead of 64 µs, and a file made of nothing but small corrupt streams
reads about 40 times slower than before — still in time linear in its size. The damaged streams of the corpus take 43 →
60 ms in all. What a 4 MB decode allocates is the output doubling towards its size, T28's and M23's business. The last
two rows are [#55]'s (`StreamLengthBenchmarks`, medium job, before the check and with it). A stream past the 8 KB window
is checked by asking the file for the 64 bytes after its declared length. From memory that is a copy, and costs a valid
document nothing measurable: 4.4 ms before, 3.9 ms with it, 2.02 MB both. From a file, the way the library recommends
opening a large document, it is one read more for each stream: 6.4 → 7.1 ms for the thousand, about 0.7 µs a stream,
allocating nothing more. A length Distiller 3 wrote two bytes too long sends the reader searching the 8 KB of data past
the window for each stream — 4.1 → 6.4 ms from memory, 6.8 → 10.3 ms from a file, 2.02 → 2.82 MB for a report and a
record each; looking for an object header in what it reads as well costs about 0.6 µs more a stream from memory and 1.4
µs from a file — 6.7 → 7.3 ms and 11.2 → 12.5 ms, the means of two medium runs of each alternated, the same allocation;
carrying what a read cuts of a header into the next, and the first read sized from what the parser holds, cost nothing
measurable beside it, 7.1 → 7.0 ms and 11.4 → 11.1 ms measured the same way. Data made of near-headers costs the search
more than data that holds none: 16 MB of ` obj` over and over take about 63 ms to search to the end, of `0 0 obj ` 44
ms, of letters 10 ms — some 4 ms a megabyte searched at worst, and, the budget letting a document's searches read about
five times the file, some 20 ms a megabyte of file. Since batch 16 ([#297], medium job, twice, alternated) a sound
stream costs what it did, and a wrong length about 2 µs and 120 to 300 bytes more: one search inside the window or past
it, memoized with what follows the `endstream`, up to the next object's header or the next object the index places; the
last two rows were 8.5 to 9.1 ms and 12.4 to 13.6 ms, 2.59 MB, on `main` in the same runs ([#296]). Inside the window
the check is what it was, but a wrong length now costs its record and its mark of one report: about 440 bytes more
allocated per stream (the 4 KB streams, 2.20 → 2.64 MB), and about 180 bytes kept for the life of the document — 50,000
such streams, read with a cache of 64 objects, keep 9.1 MB more. A sound stream allocates and keeps nothing more. The 4
KB streams take 3.3 → 3.5 ms from memory and 5.2 → 5.3 ms from a file, 3.7 → 3.9 and 6.0 → 6.0 ms when each length is
wrong, within the measurement's error. The last row is `ParserBenchmarks`' ([#119], [#172]), the means of two medium
runs of each alternated, before the checks of the syntax and with them. What a sound object allocates is what it was, to
10 bytes: 4.6 KB for Word's page dictionary, 1.37 MB for a thousand dictionaries of strings, 1.56 MB for a thousand of
escaped names, 1.44 MB for ten thousand distinct keys. The checks cost 5.7 → 6.0 µs for the page dictionary, about 9 ns
for each of its 34 names, 1.71 → 1.77 ms for the names, 1.47 → 1.49 ms for the strings and 2.74 → 2.76 ms for the keys.
A hostile object pays for its reports, formatted until the diagnostics hold 1,000 and counted past them: a thousand
hexadecimal strings with stray bytes take 81 → 214 µs and 118 → 448 KB, a thousand names whose `#` is no escape 76 → 201
µs and 55 → 432 KB, ten thousand entries that give ten keys again and again 1.22 → 1.53 ms and 524 → 799 KB; ten
thousand distinct keys given null, which a set now holds to tell a repeat that follows, 1.03 → 2.18 ms and 313 → 970 KB;
an object the end of the data leaves open, 19.6 → 21.0 µs.

Batch 18 ([#318]) left indexing, reading every page and the probe as they were, to 160 bytes, and the validation rows
within the runs' spread, 1.1 KB more allocated (`ValidationBenchmarks`, a medium job, twice, alternated: the rules 2.79
to 2.81 ms against 2.63 to 2.75 on `main`, opening and validating 6.2 to 6.5 ms against 6.3). The walk of the object
streams' dependencies now follows what each stream's decoding reads, through the streams and the other object streams'
objects a chain meets, and so walks nests `main` did not: a thousand streams leading through 16,128 streams by `/Length`
take 360 to 364 ms and 16.9 MB, where `main` took 4.8 to 5.1 ms and 5.5 MB and found none of their loops. The shapes
`main` walked cost less: a thousand streams sharing a `/DecodeParms` 2.9 to 3.3 ms and 1.1 MB, against 3.8 ms and 2.2
MB; in a ring 4.2 to 5.4 ms and 3.5 MB, against 41 to 43 ms and 60 MB; whose standings wait 54 to 77 ms and 3.3 MB,
against 640 to 713 ms and 108 MB (`ObjectStreamDependencyBenchmarks`, ShortRun, twice, alternated, the branch's
benchmark run on `main`). The rebuild's scan for trailers past 12,000 keywords that share long comments takes 211 to 220
ms over a reference or a null and 408 to 447 ms over a dictionary, against 258 to 288 ms and 473 to 475 ms on `main`
(`TrailerScanBenchmarks`, a medium job, twice, alternated).

Batch 25's second pull request ([#400]) takes the validator's walk of object streams' dependencies off what it walked
again, and leaves the rest where `main` has it (`ObjectStreamDependencyBenchmarks` and `ValidationBenchmarks`, a medium
job, `main` and the branch alternated twice, one process at a time, the branch's benchmark class on both; `nests` and
`waits` at a thousand streams three more times). A thousand object streams hiding their holders behind their `/Length`
walk in 56 to 59 ms and 17.8 MB, against 4.62 to 4.78 s and 1.50 GB on `main`; a hundred in 52 to 53 ms and 17.6 MB,
against 517 to 537 ms and 178 MB. Nests of a thousand streams take 326 to 381 ms against 288 to 328, each of five pairs
above `main`, about 20 % at the medians ([#399]), and a hundred 67 to 71 ms against 73 to 74; both allocate a megabyte
more, the stores' bookkeeping. Waiting streams stay within the runs' spread, 52 to 71 ms against 48 to 66 at a thousand,
allocating the outcomes they keep, 3.63 MB against 3.31. The other shapes and validation stay within the runs' spread,
allocations equal to half a kilobyte.

Batch 25's first pull request ([#398]) takes [#296]'s waste off a wrong `/Length` read from a file, and leaves the rest
where `main` has it (`StreamLengthBenchmarks`, a medium job, `main` and the branch alternated four times, one process at a
time). A thousand pages whose `/Length` is 2 bytes too long read from a file in 6.23 to 6.62 ms at 4 KB, against 6.72 to
7.04 on `main`, and in 9.57 to 10.29 ms at 16 KB, against 9.63 to 10.80; from memory, where the read [#296] (b) saves
cost about 10 ns, 4.65 to 4.99 ms against 4.76 to 5.16 at 4 KB and 6.75 to 7.26 against 6.51 to 7.05 at 16 KB. They
allocate what they did, 2.69 and 2.70 MB to the benchmark's precision: [#241] had paid the boxed `long?`. Sound lengths
stay within the runs' spread, sixteen kilobytes from memory 2.93 to 3.22 ms against 2.81 to 3.04 — the first two pairs
about 11 % apart, the last two within the spread, and the branch's head timed in one harness with `main`, 2.99 and 2.95
ms against 3.05 and 2.78. Reading every member of an object stream, parsing, the search for a lost `endstream` and
validating stay within the runs' spread (`ObjectStreamMemberBenchmarks`, `ParserBenchmarks` and
`StreamEndSearchBenchmarks` twice, `ValidationBenchmarks` three times, alternated): opening and validating a thousand
pages 6.03 to 6.28 ms against 6.16 to 6.76, the rules alone 2.63 to 2.68 against 2.59 to 3.10. Opening a document
allocates about 200 bytes more, the reader's new fields and its set of the streams reported short, which every row that
opens one shows; parsing allocates what it did.

Batch 33's second pull request ([#394]) leaves the rebuild's scan, the memo's and the search for a lost `endstream`
where `main` has them, allocations equal (`ObjectScanBenchmarks`, `StreamEndSearchBenchmarks` and
`StreamLengthBenchmarks`, a medium job, `main` and the branch alternated twice, one process at a time). One statement the
scan's loop gained had taken the method past the JIT's threshold of tracked locals, so that it stopped inlining the lexer
that reads back a header's comment line and the index's lookups, [#374]'s mechanism: 4 MB of lines of a string holding a
`%` rebuilt in 57.3 and 58.6 ms against 50.6 and 51.7, the memo's scan 58.4 and 64.4 against 50.7 and 50.9. Written
without temporaries, the statement gives them back, 50.6 and 54.5 ms against 50.0 and 52.2 on `main`, the memo's scan
50.8 and 52.4 against 50.3 and 50.5. The margin is about `main`'s: a few more locals in `ScanForObjects` would lose the
lexer again.

Batch 21's second pull request ([#360]) leaves the rebuild where `main` has it: every shape within the runs' spread,
allocations equal to the byte (`ObjectScanBenchmarks`, a medium job, `main` and `6a5a4df` alternated twice, one process
at a time) — a sound thousand-page document 3.7 and 3.8 ms against 4.5 and 3.9, 100,000 plain headers 53.4 and 49.6
against 52.4 and 53.8, 4 MB of lines of a string holding a `%` 41.8 and 44.7 against 50.2 and 46.2. The scan for the
memo, which only a search makes, takes 2.1 to 3.4 ms over the sound document, 19 to 21 ms over the plain headers and
42 ms over the strings. The JIT no longer inlines the lexer in two of the scan's three compiles, where `main` does, at
no cost the benchmark tells ([#374]).

Batch 21's first pull request ([#352]) makes the rebuild's scan delimit each object it takes, which costs time in
every shape and allocates what it did (`ObjectScanBenchmarks`, a medium job, one process at a time, `0dc139f` against
`main`): a sound thousand-page document rebuilt in 4.9 ms against 4.1, 100,000 plain headers in 69 ms against 51, as
many with a comment between their tokens in 82 ms against 66, 4 MB of comment lines in 11.9 ms against 10.2, and 4 MB
of lines of a string holding a `%`, 100,000 objects of 18 bytes, in 61 ms against 20. The 12,000 `trailer` keywords
that two comment lines hold are none to the scan, which sweeps each line once: 0.22 to 0.31 ms and 6.2 KB, against 249
to 474 ms and 0.26 to 3.4 MB on `main` (`TrailerScanBenchmarks`, ShortRun). Indexing, reading every page and the
search for a lost `endstream` stay within the runs' spread (`IndexBenchmarks`, `ReaderBenchmarks`, ShortRun;
`StreamEndSearchBenchmarks`, a medium job).

Batch 19 ([#344]) leaves indexing, reading every page, the probe, validating, the
stream-length rows and the rebuild's scan for trailers within the runs' spread, each 0.96 to 1.09 times what it takes on
`main`, the error bars of the branch's runs and of `main`'s overlapping on every row (`ReaderBenchmarks`,
`IndexBenchmarks`, `CrossReferenceProbeBenchmarks`, `ValidationBenchmarks`, `StreamLengthBenchmarks` and
`TrailerScanBenchmarks`, ShortRun, each class twice on `2c7cf01` and twice on `main`, alternated, one process at a
time): indexing a thousand pages takes 172 to 173 µs against 167 to 169 µs, reading every page 2.86 to 2.93 ms against
2.75 to 2.84, the rules 2.51 to 2.55 ms against 2.56 to 2.65, opening and validating 5.67 to 5.84 ms against 5.59 to
5.61. Opening allocates about 770 bytes more, whatever the document (5.47 → 6.23 KB for ten pages, 82.84 → 83.59 KB for
a thousand); a chain of a thousand sections about 280 bytes more a section (23.11 → 23.38 MB for 300,000 objects); a
stream whose `/Length` is wrong 20 to 30 bytes more (2.67 → 2.69 and 2.70 MB for a thousand); the rules about 140 bytes
more, and the scan for trailers about 220; the rest allocates what it did, to the last digit its table gives. The two
classes the batch adds, which `main` lacks, ran twice on the branch: 4 MB searched for a lost `endstream` in 399 to 403
µs over text lines, 35.0 to 36.1 ms over nested strings and 40.9 to 41.3 ms over one-byte tokens, the costliest shape in
these runs, allocating 7.2 KB, 7.6 KB where a keyword in a comment waits on what follows its line; 100,000 headers with
a comment between their tokens scanned in 44.8 to 45.1 ms and 17.8 MB, as many plain headers in 38.3 to 38.4 ms.
Measured as the batch went, on a shared machine: the search for a damaged stream's `endstream`, which now lexes from its
start a line that holds a `%`, costs what it did on text and on binary data, about 0.5 ms for 4 MB, and allocates 6.9 KB
against 6.4 KB, whatever the data (`StreamEndSearchBenchmarks`, ShortRun, twice, alternated with `main`, in the review's
first round); data built to cross such a line at every byte or two costs more, in time linear in its size — 4 MB of
one-byte tokens 36 to 39 ms, of comment lines 27 ms, of nested strings 44 ms, each about 0.5 ms on `main`, which took no
header with a comment —, and a timing test holds it so, 4 MB taking 3.99 times what 1 MB takes; the review's fourth
round halved what a keyword waiting on comment lines costs, 87.3 to 43.5 ms, and measured nested strings, the worst
shape, at 58 ms, some 14 ns a byte. The rebuild's scan for object headers costs what it did on sound files, 3.0 to 3.2
ms for 4 MB, and on plain headers, 32 to 34 ms against 34 to 36; lines that hold a `%` 6.9 to 7.5 ms against 1.3,
strings that hold one 12.7 to 13.7 ms against 2.8, and 100,000 headers with a comment between their tokens 40 to 43 ms
and 18 MB, indexed where `main` found none (`ObjectScanBenchmarks`, the same runs). The chain pays for the numbers it
refuses while it is read, about 60 bytes a number: 6.0 MB for 100,000 refused rows, and 1.01 GB for a stream whose every
row is refused at the default bound on the index's entries; 1,024 chained streams that cannot be read open in about four
times what 256 take, 197 to 201 ms against 47 to 53 under a `MaxTrailerLength` of 8 KB. A thousand tables naming one
stream of 100,000 rows read it once, 168 bytes more a naming. The white space before a named section is crossed once a
position, its probes reading less than ten times the bytes to the first token's end — 9.14 times at worst, 2,044 spaces
before `xref` —, and 84,288 bytes at most under the default `MaxTrailerLength`, 1.29 times the 65,568 they reach; a link
naming the start of a run of 65,530 spaces before a table reads 215,497 bytes where the file ends past the table, and
411,968 where 8 MB follow it, the table's windows reading the run again (measured at the batch's end, [#295]).

## Next concrete step

M12 — HTML → PDF engine (`docs/milestones/M12.md`): the record of its public API, which the maintainer settles, then its slices.

M11 — annotations and optional content (`docs/milestones/M11.md`), closed on 2027-01-01: its slices [#1433] to [#1445], the adversarial review [#1446]
(`docs/reviews/M11.md`), the issues that followed it and the debts found on the way.

M10 — barcodes (`docs/milestones/M10.md`), closed on 2026-12-31: its slices, the adversarial review [#1409] (`docs/reviews/M10.md`) and the seven issues that
followed it.

M09 — content on existing documents (`docs/milestones/M09.md`), closed on 2026-12-30: its slices [#1313] to [#1326], the debts found on the
way, the adversarial review [#1327] (`docs/reviews/M09.md`) and the ten issues that followed it.

M08 — fonts, text and content streams (`docs/milestones/M08.md`), closed on 2026-12-29: its slices [#1240] to [#1251] and [#1272];
the debts filed under it, [#34] and [#810], and those found on the way; the adversarial review [#1252] (`docs/reviews/M08.md`) and
the eight issues it filed; the `fonts` feature available.

M07 — case-file completion (`docs/milestones/M07.md`), closed on 2026-12-24: its slices [#1110] to [#1122]; the debts filed
under it and found on the way; the adversarial review [#1123] (`docs/reviews/M07.md`) and the twelve issues that followed it.

M06 — pages and case-file assembly (`docs/milestones/M06.md`), closed on 2026-12-18: its slices [#880] to [#891]; the
debts filed under it, [#815] and [#869] first, then those of its slices and of the stopped review; the adversarial review
[#892] (`docs/reviews/M06.md`) and the eight issues it filed under M06, [#1029] to [#1034] paid in [#1040] and [#1042],
[#1037] in [#1048] and [#1054], [#1038] in [#1041], [#1047], [#1049] and [#1060]; its exit criteria ticked, the remote
rows on `Remote corpus` run 258 after [#1063]; the `pages`, `merge-fidelity`, `attachments` and `cli` features available.

M05 — repair (`docs/milestones/M05.md`), closed on 2026-12-12: the twelve issues its review filed under it, [#817] to
[#828], paid in [#831], [#834], [#836], [#843] and [#845], and the debts their reviews and the referees found, [#832] to
[#872], paid in [#842] to [#874]; its exit criteria ticked, the remote row on `Remote corpus` run 249; the
`repair` feature available.

M04 — revisions and signature coverage (`docs/milestones/M04.md`), closed on 2026-12-10: the five issues its review filed
under it, [#757] and [#758] paid in [#766], [#759] in [#765], [#760] in [#770], [#761] in [#769], and the debts their reviews
filed, [#767], [#768], [#772], [#773], [#775], [#776] and [#777], paid in [#771], [#774], [#778] and [#781]; the
pre-existing minors shown on hand-made input alone filed under M23 ([#762], [#779], [#780], [#782], [#783]); its exit criteria
ticked, `Remote corpus` run 241 and CI run 2171 green at the head of `main`, and `features.json`'s revisions feature
available.

M03 — writing and round-trip fidelity (`docs/milestones/M03.md`), closed on 2026-12-08: the five issues its review filed
under it, [#666] to [#670], each paid in its pull request, and [#689], which the closing's review filed, paid in [#690];
its exit criteria ticked, `Remote corpus` run 229 and CI run 1986 green at the head of `main`, once [#692] had paid CI's
unit job running past its timeout ([#691]), and `features.json`'s four writing features available.

M02 — document validation (`docs/milestones/M02.md`), closed on 2026-12-05: every issue filed under the
[M02 milestone](https://github.com/AdCodicem/AdCodicem.Pdf/milestone/3) on GitHub closed; the maintainer settled on
2026-09-29 that each is paid in M02 rather than moved, [#123] aside, and on 2026-12-02 that a debt only a hand-made
input reaches goes under M23 (the `batch` skill).
One pull request per batch, each design question put to the maintainer after measuring, in this order:

1. The review of 2026-09-29 recorded, the specification brought up to date, the two [#47] documents held to every
   test but the laziness one, and the damaged trees' page counts held to qpdf — done, merged with [#133].
2. [#55] and [#120], one path in `PdfObjectParser.ReadStream` — done, merged with [#140] on 2026-09-30: a stream's
   `/Length` checked past the parser's window, and a `/Length` that gives no length said as the file wrote it.
3. [#56], with [#134] — done, merged with [#147] on 2026-09-30 (*Earlier, in brief*): what a damaged Flate stream
   decoded is kept, and a wrong checksum over whole data reported as `filter.checksum-mismatch`. The `Remote corpus`
   run [#134] asks for on the branch, run 17, was green; it closed with the merge.
4. The reader and validation debts, in fifty-two batches: thirty-two settled with the maintainer on 2026-10-01
   (journal of 2026-10-01), five added on 2026-11-17 for the debts batches 21 and 22 filed (journal of 2026-11-17),
   eight on 2026-11-25 for the thirty-three that batches 26, 27 and 33 filed and no batch held (journal of 2026-11-25),
   one on 2026-11-26 for two that batch 38 filed and no batch held (journal of 2026-11-26), and one on 2026-11-29 for
   the five batch 31's third pull request filed, its own batch closed (journal of 2026-11-29), and one on 2026-12-05
   for the four M02's review filed (journal of 2026-12-05).
   The ten agreed on 2026-09-29, with [#141] and [#144] placed on 2026-09-30, keep their order; the
   twenty-five the threat model filed under M02 and the nine of M01's review join them where they share code or where
   their dependencies let them, the denial-of-service debts brought forward. A batch is one pull request; its design
   questions are put to the maintainer when it starts, after measuring; one that can move what a remote document gives
   runs `Remote corpus` on its branch before it merges; [#158]'s tests are written in the batch that changes their
   code, and it closes last. Since 2026-11-11 a batch follows the `batch` skill and ADR 54: one that would pay more
   than six issues or change more than about 1,000 lines of code in `src/` is split by code area when it opens.
   1. [#117] — done, merged with [#203] on 2026-10-01, `Remote corpus` run 19 green on its branch (journal of
      2026-10-01).
   2. [#187], the reader's codes and positions — done, merged with [#211] on 2026-10-01, `Remote corpus` run 20 green
      on its branch (journal of 2026-10-01).
   3. [#159], what a message quotes of the file, bounded and escaped — done, merged with [#213] on 2026-10-02,
      `Remote corpus` run 21 green on its branch (journal of 2026-10-01).
   4. [#193], the memory and time budgets the index changes are measured against — done, merged with [#214] on
      2026-10-02, `Remote corpus` run 22 green on its branch (journal of 2026-10-02).
   5. [#157] and [#186], numbers read from the file; [#186] blocks M03's slice 1 — done, merged with [#217] on
      2026-10-02, `Remote corpus` run 24 green on its branch (journal of 2026-10-02).
   6. [#182], a cross-reference stream's dictionary read as written, with [#215] and [#216], which batch 5 filed —
      done, merged with [#225] on 2026-10-03, `Remote corpus` run 25 green on its branch (journal of 2026-10-03).
   7. [#118], a rebuilt index's generations — done, merged with [#226] on 2026-10-03, `Remote corpus` run 26 green on
      its branch (journal of 2026-10-03).
   8. [#119] and [#172], what the parser read in silence — done, merged with [#231] on 2026-10-04, `Remote corpus`
      run 28 green on its branch (journal of 2026-10-03).
   9. [#125] and [#126], offsets past what a long holds and where a trailer's finding goes — done, merged with [#238]
      on 2026-10-04, `Remote corpus` run 31 green on its branch (journal of 2026-10-04).
   10. [#190] and [#212], the reader's public surface — done, merged with [#248] on 2026-10-14, `Remote corpus` run
       44 green on its branch (journal of 2026-10-13).
   11. [#164] and [#183], the index's size, the first new guard — done, merged with [#249] on 2026-10-14, `Remote
       corpus` run 46 green on its branch (journal of 2026-10-14).
   12. [#165] and [#166], filter chains, with [#199], [#209], [#219] and [#247] — done, merged with [#252] on
       2026-10-15, `Remote corpus` run 51 green on its branch (journal of 2026-10-15).
   13. [#128], with [#237] and [#253], a report that does not depend on what was read before it — done, merged with
       [#258] on 2026-10-17, `Remote corpus` runs 59 and 60 green on its branch (journal of 2026-10-17).
   14. [#129] and [#175], with [#256] and [#259], page tree findings that say where and nothing judged that a limit
       cut — done, merged with [#265] on 2026-10-21, `Remote corpus` runs 63 to 65 green on its branch (journal of
       2026-10-18).
   15. [#160] and [#161], object-stream members, with [#200], [#202], [#255] and [#257], and [#273] to [#275], which the
       batch filed — done, merged with [#278] on 2026-10-22, `Remote corpus` runs 71 to 74 green on its branch, run 73
       at its one rerun (journal of 2026-10-22).
   16. [#174] and [#170], stream data, with [#220], [#224], [#230] and [#263] — done, in [#297], `Remote corpus` runs
       76 and 80 green on its branch (journal of 2026-10-25).
   17. [#155], numbers a file chooses to share a bucket, tables keyed by numbers dense or seeded (ADR 52) — done, merged
       with [#308] on 2026-10-30, `Remote corpus` runs 87, 89, 90 and 93 green on its branch (journal of 2026-10-28).
   18. [#167] and [#168], what a rebuild leaves a caller and what the validator's analyses cost, with [#201], [#277] and
       [#307], and [#312], which the batch filed — done, merged with [#318] on 2026-11-03, `Remote corpus` runs 98 and
       99, the second at its one rerun, green on its branch (journal of 2026-10-30).
   19. [#188], [#197] and [#156], where the chain's sections lie and what it reports of one it reads in part, with
       [#207], [#208], [#210], [#221], [#222], [#241], [#261] and [#264], and [#281] and [#317], placed with it — done,
       in [#344], `Remote corpus` run 109 green on its branch (journal of 2026-11-03).
   20. [#189], with [#276] and [#320] — done, in [#347], `Remote corpus` run 111 green on its branch (journal of
       2026-11-12).
   21. [#154] and [#171], with [#348] and [#350], which batch 20 filed, and [#327] — done, in two pull requests by area,
       as the maintainer chose on 2026-11-13: the rebuild in [#352], merged on 2026-11-13; the searches near an offset
       and a row in [#360], merged on 2026-11-16 (journal of 2026-11-16).
   22. [#132], with [#218], [#229] and [#260], and [#322], [#323] and [#325], which batch 19 filed — seven issues, in two
       pull requests by area, as the maintainer chose on 2026-11-16: the chain at opening, [#218], [#322], [#323] and
       [#325], in [#380], merged on 2026-11-16, `Remote corpus` run 118 green on its branch; then the catalog after a
       rebuild, [#132], [#229] and [#260], in [#382], merged on 2026-11-17, `Remote corpus` runs 119 and 120 green on its
       branch.
   23. [#141] — done in [#254], brought forward with [#144] at the maintainer's request on 2026-10-15 (journal of
       2026-10-15).
   24. [#169] — done, in [#384], `Remote corpus` run 122 green on its branch (journal of 2026-11-17); [#144], its batch's other
       half, done in [#254] with [#141]. It filed [#385], which the maintainer placed with batch 25 on 2026-11-20. Batch 33 follows it, brought forward by
       the maintainer on 2026-11-17 for the denial of service it pays ([#362]).
   25. [#181], with [#280], [#296], [#314], [#315] and [#385] — in two pull requests by area, as the maintainer chose on
       2026-11-20: the reader's paths of [#181] with [#280], [#296] and [#385] in [#398], merged on 2026-11-21,
       `Remote corpus` run 128 green on its branch, which filed [#395] to [#397] under M02; then the validator's walks,
       [#315] and what remains of [#181], with [#314] closed by its documentation, in [#400], merged on 2026-11-22,
       `Remote corpus` run 130 green on its branch (journal of 2026-11-21), which filed [#399] under M23.
   26. [#162], with [#250], [#283] and [#288], and [#326] and [#349] — six issues, in two pull requests by area, as the
       maintainer chose on 2026-11-22: decoding, [#162], [#250], [#283] and [#288], in [#404], merged on 2026-11-22,
       `Remote corpus` run 131 green on its branch (journal of 2026-11-22), which filed [#401] to [#403] under M02; then
       the messages and the probe, [#326] and [#349], in [#407], merged on 2026-11-23, `Remote corpus` run 133 green
       on its branch, which filed [#405] under M02, and closed [#406], its own regression, which the maintainer chose to
       fix there.
   27. [#163], `MaxDepth` and `MaxNestedLoads` made guards, as the maintainer decided, with [#262], and [#395] to
       [#397], which the maintainer placed here on 2026-11-22 — nineteen issues, in four pull requests by area, as the
       maintainer chose on 2026-11-23: the nesting guards and what a read keeps by its depth, [#163], [#395], [#396],
       [#397] and [#313], in [#409], merged on 2026-11-24, `Remote corpus` run 135 green on its branch, which filed
       [#410] to [#416] under M02 (journal of 2026-11-24); then the parser at its guards, [#262], [#279], [#282] and
       [#294], with [#415], which the maintainer chose to close there, in [#419], merged on 2026-11-24, `Remote corpus`
       run 137 green on its branch, which filed [#420] to [#426] under M02 (journal of 2026-11-24) and settled [#328]'s
       `/XRefStm` half; then the chain at its guards, [#289], [#295], [#328], [#329], [#292] and [#324], in [#427],
       merged on 2026-11-25, `Remote corpus` run 138 green on its branch, which filed [#428] to [#435] under M02
       (journal of 2026-11-25); then a hidden end's proofs and the definition a rebuild keeps, [#287], [#293], [#290]
       and [#351], in [#436], merged on 2026-11-25, `Remote corpus` run 142 green on its branch, which filed [#437]
       and [#438] under M02 (journal of 2026-11-25).
   28. [#185] — done, in [#457] (journal of 2026-11-26), which filed [#455] and [#456] under M02.
   29. [#173] — done, in [#458] (journal of 2026-11-27), which filed [#459] under M02.
   30. [#192], with [#374] — done, in [#462] (journal of 2026-11-27), with [#463], which it filed and the maintainer
       chose to pay there: `global.json` pins the SDK band 10.0.4xx, which sessions, CI and the releases compile with.
   31. [#107] and [#111], with [#381], and [#321], [#330], [#332] and [#333], placed below — seven issues, in three
       pull requests, the second split as the maintainer chose on 2026-11-28: the rules, [#107], [#111] and [#381], done,
       in [#464] (journal of 2026-11-28): `xref.entry-width-wrong` and `file.root-direct`, both warnings as the
       maintainer chose on 2026-11-27, and `file.root-invalid`'s words after a rebuild, `Remote corpus` run 149 green on
       its branch; then [#330] and [#332], in [#470] (journal of 2026-11-28): a stream an older table's `/Prev` reaches,
       which a newer table's `/XRefStm` read first, read again as that table's previous section where it starts before
       that table, the newer `/XRefStm` blamed, and the chain's sections told by their data, `Remote corpus` run 151
       green on its branch, which filed [#466] to [#469] under M02; then [#321] and [#333], with [#466] to [#469], done,
       in [#476] (journal of 2026-11-29): a stream named again two revisions late (`xref.hybrid-stream-stale`, a
       warning) and an older stream told by its table, as the maintainer chose on 2026-11-28, a revision's own stream
       told from an older one's by a row its table gives for the stream's number, as the maintainer chose on
       2026-11-29, the positional test on the three paths that skipped it, `xref.offset-imprecise` through white space
       before a stream read from inside its number, and a loop reported past a guard, `Remote corpus` run 153 green on
       its branch, which filed [#471] to [#475] under M02.
   32. What remains of [#158], with [#223], [#336], [#342] and [#426]: the tests' own debt — done, in [#480] (journal of
       2026-11-30): the parser fuzz target parses each object header of a mutant, as the maintainer chose on 2026-11-30;
       the text, header and limit properties draw over their named domains; the tests that held less than their names —
       the page cycle, `Open`'s late refusals, the inherited-key memo, the refused-range lookup, an `/XRefStm` many
       tables name — fail without their defenses; single-threaded time bounds read the thread's processor time, as the
       maintainer chose; the stack sweep, the stale-size allocation budgets and the stack-cut test's depth hold under
       load and JIT states; the seeded-comparer reading reads the library's image; five manifest entries corrected, as
       the maintainer chose, and held to their bytes. It filed [#479] under M02.
   33. [#362], [#361], [#363], [#365], [#366] and [#372]: the headers the rebuild's scan takes in stream data it cannot
       confirm, its memo's kinds and its read budget, the denial of service first — in two pull requests, as the
       maintainer chose on 2026-11-17: [#362] and [#361] in [#386] (journal of 2026-11-18), which filed [#387] to
       [#389] under M02 and [#390] under M23; then [#363], [#365], [#366] and [#372] in [#394], merged on 2026-11-19, `Remote
       corpus` run 125 green on its branch (journal of 2026-11-19), which filed [#391] to [#393] under M02.
   34. [#368], [#369], [#370], [#371] and [#392]: the searches near a row and near an offset, where a stream's data ends
       without `endstream`, and the memo's kinds near a lost one — done, in [#502] (journal of 2026-12-03), `Remote
       corpus` run 159 green on its branch, which filed [#503] to [#506] under M23.
   35. [#353], [#357], [#358], [#356], [#388] and [#432]: the rebuild's header walk, where its scan's pieces start and
       what their edges take, and the order of the object streams' expansion — done, in [#507] (journal of 2026-12-03),
       `Remote corpus` run 160 green on its branch, which filed [#508] to [#510] under M23.
   36. [#354] and [#355]: the trailer a rebuild merges from a cross-reference stream, and the encryption decided at
       opening — done, in [#511] (journal of 2026-12-03), `Remote corpus` run 161 green on its branch, which filed
       [#512] under M02, placed in batch 39, and [#513] and [#522] under M23.
   37. [#375], [#376], [#377], [#378] and [#379]: the chain's tables and trailers since [#322] — done, in [#524]
       (journal of 2026-12-03), `Remote corpus` run 164 green on its branch, which filed [#523] under M23.
   38. [#387], [#389] and [#438]: the rebuild's scan — values a window cuts, among headers in comment lines or strings,
       regrowing every load's window, in time the square of the lines; a header a stream's data hides once the
       confirming reads are spent; the verdict on a definition that holds no value. Brought forward as the maintainer
       chose on 2026-11-25, before batch 28 — done, in [#454] (journal of 2026-11-26), which filed [#449] to [#453]
       under M02.
   39. [#391], [#393], [#405] and [#512]: the indirect lengths a rebuild reads — one its scan does not find, one an
       object stream holds, as Ghostscript writes them —, the members an expansion takes in through a definition a later
       stream replaces, and, which batch 36 filed, an attached PDF a cut inside its data serves as the document — done,
       in [#530] (journal of 2026-12-04), `Remote corpus` run 198 green on its branch, which filed [#547] and [#548] under
       M23.
   40. [#411], [#424], [#425], [#416], [#456] and [#479]: an object stream's `/N`, `/First` and `/Type`, and a stream's
       `/Length`, `/Filter` and `/DecodeParms`, that a cut object holds whole or a nesting cut hides, a member read through
       a stack cut, and, which batch 28 filed, a member under another generation taken for one a guard cut, and, which
       batch 32 filed, the reports a read the stack cut leaves behind ([#479]) — done, in [#556] (journal of 2026-12-04),
       which filed [#557], [#558] and [#559] under M23.
   41. [#412], [#413], [#410], [#414], [#455] and [#459]: the nesting guards under `ThrowOnLimit`, the validator's walk
       and probe of object streams, the mutants of the nesting defenses [#409] left, and, which batch 28 filed, the
       validator's walks that key references by number, and, which batch 29 filed, the mutants of the chain-of-references
       defenses no test tells apart yet — done, in [#550] (journal of 2026-12-04), which filed [#552] to [#555]
       under M23.
   42. [#420], [#421], [#422], [#423], [#450] and [#451]: the parser at a guard's edge — a string or a delimiter left
       undecided, a whole token's syntax report, a signed generation —, a trailer `/Root` the guard parts, and, which
       batch 38 filed, the headers settling reads and a guard reported at a place several rows share — done, in [#541] (journal of
       2026-12-04), which filed [#544], [#545] and [#546] under M23.
   43. [#428], [#429], [#430], [#431], [#435] and [#449]: the chain and the loads at guards — white space before a
       header, a trailer cut not taken for a section, the chain's own stop, a deferred `/Length` after a rebuild, the
       first section's report — and, which batch 38 filed, the chain's stale rows a load counts after a rebuild — done,
       in [#572] (journal of 2026-12-04), `Remote corpus` run 206 green on its branch, which filed [#566] to
       [#571] under M23.
   44. [#433], [#434] and [#437]: classic tables read on past a fault, and the tally of the rows the chain does not take —
       done, in [#537] (journal of 2026-12-03); it filed [#538] and [#539] under M23.
   45. [#401], [#402] and [#403]: filter reports — two that depend on how much was decoded, the retake of a deferred
       cross-reference stream's data, an object stream whose filters decode nothing — done, in [#536] (journal of
       2026-12-03).
   46. [#452] and [#453]: the edges of [#387]'s bound — a header whose `obj` touches the window's edge, and the mutants
       of the memo of cut headers no test of batch 38 kills —, opened on 2026-11-26 for the two batch 38 filed and no
       batch held — done, in its pull request (journal of 2026-12-04), which filed [#561] under M23.
   47. [#471], [#472], [#473], [#474] and [#475]: what batch 31's third pull request left — a revision's own stream
       its table's rows do not tell (an `/XRefStm` copied past updates, a reading from inside its number), the table
       telling an older stream in the search near a `/Prev` (its side, its trailer's lexing, a dropped stream's
       reports), the stale rule in a linearized file and past a table older than the stream, the shapes the search near
       a `/Prev` leaves untried, and an imprecise naming tied past the reach of a header's number —, opened on
       2026-11-29 for the five it filed, its own batch closed — done, in [#565] (journal of 2026-12-04); [#474] left as
       the maintainer chose that day, [#475] on the record `main` held; it filed [#563] under M23.
   48. [#484]: the seeded-comparer reading swept again against .NET 11's shared framework — opened on 2026-11-30 by
       the move to `net11.0` (ADR 56), alone, no open batch sharing that test's code — done, in its pull request
       (journal of 2026-12-04), which filed nothing.
   49. [#516] and [#517]: the lengths of streams the stream rules of slice 4 ([#60]) judge wrongly or not at all — an
       object stream's or a cross-reference stream's `/Length` the file does not confirm, and a `stream` keyword whose
       spaces before its end of line make a sound `/Length` read as wrong —, both real-file shapes, opened on 2026-12-03
       for the two slice 4's pull request filed, no open batch sharing that code within six issues — done, in its pull
       request (journal of 2026-12-03), which filed [#531] under M02, placed in batch 50, and [#532], [#533] and [#534]
       under M23.
   50. [#531]: a rebuilt document's object streams and cross-reference streams, which the stream length rules batch 49
       widened do not reach once the index is rebuilt — a truncated object stream or cross-reference stream left without
       `stream.end-unconfirmed` —, a real-file shape, opened on 2026-12-03, alone: no open batch shares the list of judged
       streams batch 49 wrote, and batch 39, whose rebuild it follows, is under way — done, in its pull request (journal
       of 2026-12-03), which filed [#540] under M23.
   51. [#309]: the Arlington walk's queue holding the values written inside each object until their turn, past the
       reader's cache — opened on 2026-12-04, alone: no open batch holds it since #173's closed, and batch 41's
       validator walks keep clear of the Arlington walk — done, in its pull request (journal of 2026-12-04).
   52. [#574], [#575], [#576], [#577] and [#591], what M02's review filed under M02 (`docs/reviews/M02.md`, R-04,
       R-06, R-32, R-36, R-03): a font in a page's own `/Resources` located without its page, the navigation walk
       keeping every named destination, a referee that fails to start skipped in silence in CI, three font rules
       without a silent case, and an encrypted document's unread streams made visible in the report, as the
       maintainer decided on 2026-12-05 — done, in [#595] (journal of 2026-12-05), which filed [#593] and [#594]
       under M23.

   Slice 4's blockers, [#141] and [#144], are paid in [#254]; nothing else filed blocks it. The four defects the
   planning found outside every issue, [#199] to [#202], and the four batch 2 found, [#207] to [#210], are filed under
   M02 and paid in the batches above (journal of 2026-10-01). [#212], which batch 3 filed, is paid in batch 10, with
   [#190], as the maintainer placed it on 2026-10-02. The seven batch 6 filed are placed above: [#218] with [#132], as
   the maintainer placed it on 2026-10-02, the others with the batch whose code they share. The two batch 8 filed are
   placed likewise: [#229] with [#132], [#230] with [#174]; the one batch 9 filed, [#237], with [#128]; of the three
   batch 10 filed, [#241] with [#188], [#247] with [#165], and [#240] under M03, whose full rewrite it concerns; and of
   the two batch 12 filed, [#250] with [#162], whose code it shares, and [#251] under M23, which sizes the decoding it
   concerns. Of the three batch 13 filed, [#255] and [#257] go with [#160] and [#161], the reads of object streams they
   concern, and [#256], which the maintainer brought into batch 14 on 2026-10-17, its probe being the batch's. Of the
   six batch 14 filed, [#259] was paid in the batch at the maintainer's choice; [#260] goes with [#132], whose rule it
   words; [#261] with [#197], whose search near a row it shares; [#262] with [#163], the parser at its guards; [#263]
   with [#174], [#170] and [#224], the stream data it concerns; [#264] with [#188] and [#197], the chain's reading of
   where its sections lie. Of the five batch 15 filed, [#273] to [#275] were paid in the batch at the maintainer's
   choice; [#276] goes with [#189], whose choice of the definition a rebuild serves it depends on; [#277] with [#168],
   whose walk of the object streams' dependencies it concerns. Of the fourteen batch 16 filed, [#279], [#282], [#287],
   [#289], [#290] and [#292] to [#295] go with [#163], the reader at its guards; [#280] and [#296] with [#181], the work
   one document asks; [#281] with [#188], the chain's reading of where its sections lie; [#283] and [#288] with [#162], the
   filter reports they reword. Of the three batch 17 filed, [#305], the seeded hash the validator's walks pay, and
   [#306], the source reading's survivors, go under M23, which budgets what the library costs and hardens it; [#307],
   the test of a disposed document's memory that failed once on .NET 11, with [#168], the next batch, whose object
   streams it decodes, since the job it failed runs on every pull request. Of the eight batch 18 filed, [#312] was paid
   in the batch at the maintainer's choice; [#310], the objects the reader hands out, which a caller can change, goes
   under M03, blocking its slice 5, which plans objects read from a file to be read-only; [#311], the `/Kids` arrays a
   deep path of wide nodes holds, under M23, which budgets what the library costs and hardens it. Of the five left under
   M02, four go with the batch whose code they share: [#314], what [#312]'s closing leaves, and [#315], a waiting
   stream's walk made again, with [#181], the work one document asks, whose nests the same walk parses again; [#313],
   the probe's verdicts that depend on what was read before, with [#163], whose cut of nested loads also makes a report
   depend on it; and [#309], the Arlington walk's queue, with [#173], whose walk it shares; [#317], a timing test's
   flake on .NET 11, goes with [#188], the next batch, since the job it fails runs on every pull request, as [#307] went
   with [#168]. Batch 19 filed seventeen, fifteen under M02, one under M03 and one under M23: [#331], the search for a
   classic table's trailer that a source serving short reads sends round one window without end, goes under M03, with
   [#52], where the source's contract is written; [#343], the clamp of a section probe's reach to an array's greatest
   length, which only white space past 2 GB tells apart, under M23, which budgets what the library costs and hardens it.
   Of the fifteen under M02, twelve go with the batch whose code they share: [#320], the rows a relocation
   candidate leaves when it is dropped, with [#189], the next batch, whose fix settles which of a number's definitions
   the index keeps; [#327], a header whose number or generation carries a sign, with [#171], whose fix reads the byte
   before a header's number in the same method; [#322], a table whose `trailer` keyword no dictionary follows, [#323], a
   first section that cannot be read reported only as a rebuild, and [#325], `xref.section-malformed` silent where the
   trailer is at fault too, with [#132], [#218] and [#229], whose rebuilds at opening, search for the catalog and rule
   over the same records decide them; [#326], counts grouped in some messages and not others, with [#162], whose filter
   reports it rewords; [#324], a classic table mid-chain whose bad row ends the chain, [#328], a `/Prev` in a trailer
   `MaxTrailerLength` cut, and [#329], the `/Prev` of a stream at which a value's cut ends the chain, with [#163], the
   reader at its guards; [#321], an `/XRefStm` copied two revisions late, [#330], a sound `/Prev` reported as a loop
   where a newer `/XRefStm` read its stream first, and [#332], blocked by [#330], a `/Prev` a few bytes off a stream a
   newer `/XRefStm` read, with [#107] and [#111], whose rules the maintainer names. The maintainer placed the other
   three on 2026-11-11, their bodies naming no batch: [#333], an older revision's stream taken near a hybrid table's
   `/Prev` before its own revision's table, in batch 31, with [#332], [#330] and [#321], the other side of the same
   search; [#336], the test of the seeded comparer that fails under coverage on Windows, and [#342], the tests bound by
   the stack or a stopwatch that fail on a loaded machine, in batch 32, with what remains of [#158], the tests' own
   debt. Batch 20 filed four, all under M02: [#348], what a rebuild's expansion keeps of a definition a later object
   stream replaces, and [#350], the scan's window rented at twice its size, with [#171], the next batch, which decides
   which object streams the expansion takes in and reads the scan's pieces at their edges; [#349], the reasons and cases
   the probe's check of where a rebuild serves a member leaves, with [#162], whose findings' texts it rewords; and [#351],
   a last definition that reads as nothing, which the maintainer filed on 2026-11-12, with [#163], the reader at its
   guards and cuts. Batch 21's first pull request filed seven, all under M02: [#353],
   headers the walk refuses that a load reads; [#354], encryption's edges at opening; [#355], a cross-reference stream's
   dictionary read in a fixed window; [#356], the expansion's order; [#357], a string a cut leaves open closing on an
   update; [#358], where a piece starts still changing what the scan takes; and [#359], an encrypted document's
   references into its object streams called missing after a rebuild. Its second filed thirteen, all under M02: [#361],
   the reads past declared lengths, the one channel by which a length the scan cannot confirm still changes what it
   takes; [#362] and [#363], the data of a stream the scan cannot confirm read as the bytes give it — headers in
   comments there taken in time in their square, and a valid file read after a guard serving an attached file's object
   or merging its trailer —, both as on `main`; [#365] to [#372], the final passes' minors whose fixes change behavior;
   [#373], the memo's growth past 2^30 slots, which only a file of gigabytes tells; and [#374], the lexer the JIT no
   longer inlines in the scan's loop. Batch 22's first pull request filed five, all under M02: [#375], a stray dictionary taken for a table's trailer before the real one; [#376], a
   keyword-less trailer's syntax errors unjudged; [#377], what the reader says of tables read in part in three edge
   cases; [#378], the filter guards beside an empty chain and a hybrid table's own stream refused; [#379], a trailer
   parsed whole past `MaxTrailerLength`. Its second filed one, [#381], the words of `file.root-invalid` after a rebuild.
   The maintainer placed those twenty-six on 2026-11-17, by the code they share: twenty in batches 33 to 37 above;
   [#381] in batch 31, with [#111], whose rule it words; [#374] in batch 30, with [#192], the lexer's cost; [#359] in
   slice 5 ([#61]), the validator's encryption rule, as its body says; [#367] under M03, with [#52], whose short-read
   contract removes it, as [#331] went; and [#373] under M23, which only a file of over 10 GB tells, as [#343] went.
   Batch 25's first pull request filed three under M02, [#395] to [#397], what the reader says and keeps of a value a
   guard cut, which the maintainer placed in batch 27 on 2026-11-22, with [#163], the reader at its guards; its second
   filed [#399] under M23. Batch 26's first pull request filed three under M02: [#401], two
   filter reports that still depend on how much of the data was decoded; [#402], three edges of the retake of a
   deferred cross-reference stream's data without its carriage return; [#403], an object stream whose filters decode
   nothing reported as a header fault. Its second filed [#405] under M02: a rebuild that takes
   an object stream's members in through a value of its dictionary that a stream it expands later replaces.
   Batch 27's second pull request filed seven under M02: [#420], a string or a delimiter a
   guard's edge leaves undecided, kept as far as it was read; [#421], a whole token at a guard's edge that loses its
   syntax report, and a prefix of `stream` that still cuts a member; [#422], a signed generation cut after its sign;
   [#423], a `/Root` a trailer's guard hides reported as recovered; [#424], a header value a cut object holds whole
   but of the wrong kind taken for the guard's; [#425], whether a whole `/Length`, `/Filter` or `/DecodeParms` a cut
   object holds is the file's, for the maintainer; [#426], a stack-cut test whose 600 nested dictionaries ran short of
   its 1.5 MB thread once in CI. Its third filed eight under M02: [#428], white space before an
   object's header, which counts toward `MaxObjectLength`, [#289]'s other half; [#429], a cut of `MaxTrailerLength` the
   chain does not take for the guard's and sends to a search near the offset; [#430], the chain's own stop at a row
   that cuts a number, and its mark outliving direct reads; [#431], a deferred `/Length` after a rebuild reported as
   `stream.length-invalid`; [#432], the rebuild's scan taking a header whose `obj` a load's window cuts; [#433], rows
   misread past a table's first fault that still count; [#434], three edges of a faulted table read on — a name or a
   string that ends the search, the findings a cut trailer's `/Prev` loses, a hybrid's `/XRefStm` not followed —; and
   [#435], a section `startxref` names whose value is whole before a trailer guard's cut, given no
   `xref.section-missing`. Its fourth filed two under M02: [#437], four edges of the tally of
   rows the chain does not take — a proof made while a place a search tries is read, the bound's report hiding the
   index's own, a section read twice through [#156], the held list's storage — and three mutants of it no test kills;
   [#438], a rebuild taking an integer pair no load reads as a header for another header, a member's verdict read
   again for each listing, and the scan for the memo telling the verdict of every header it takes. The maintainer
   placed those twenty-one on 2026-11-25, with the six batch 33 filed, [#387] to [#389] and [#391] to [#393], and the
   six batch 27's first pull request filed, [#410] to [#414] and [#416], by the code they share: [#426] in batch 32,
   with the tests' own debt; [#392] in batch 34, with the search near a row; [#388] and [#432] in batch 35, with where
   the scan's pieces start; the twenty-nine others in batches 38 to 45 above. Batch 38 filed five under M02, placed
   by the code they share as it filed them: [#449], the chain's stale rows that count toward [#387]'s bound after a
   rebuild, in batch 43; [#450], the headers settling reads, which neither the rows' refusal nor the memo of cut headers
   reaches, and [#451], a guard at a place several rows share reported once, naming the object read there first, in
   batch 42; [#452], a header whose `obj` touches the window's edge, and [#453], four mutants of the memo, in batch 46.
   Batch 28 filed two under M02, placed likewise: [#455], the validator's walks of the page tree, the object streams and
   the Arlington model, which key references by number, in batch 41; [#456], a member named under another generation
   taken for one a guard cut while its object stream is unread, in batch 40. Batch 31's second pull request filed four
   under M02, [#466] to [#469], which its third paid; its third filed five under M02, [#471] to [#475], placed in batch
   47 above as it filed them, the code they share being batch 31's, closed with it. Batch 32 filed one under M02,
   [#479], what a read the stack cut leaves reported, in batch 40, whose stack-cut reads it shares.
5. Slice 4 ([#60]) in two pull requests, streams then fonts — the streams' pull request done on 2026-12-03 (journal of
   2026-12-03), ADR 57 recording the content rules and their guard, which filed [#516] and [#517] under M02, placed in
   batch 49; the fonts' pull request done on 2026-12-03 too, which closes the slice. Its public decisions, settled with the maintainer on
   2026-12-02: the stream rules `stream.length-wrong`, `stream.endstream-missing`, `stream.decode-parms-mismatch` and
   `stream.image-entry-wrong` (warnings), `stream.end-unconfirmed` (error), and three that read stream data,
   `stream.data-lost` (error), `stream.data-malformed` (warning, a checksum that disagrees with whole data among it) and
   `stream.checked-in-part` (information); the font rules `font.metrics-missing`, `font.widths-mismatch`,
   `font.descriptor-mismatch` (the subset tag compared), `font.encoding-invalid` and `font.subtype-invalid` (warnings),
   `font.not-embedded` (information, the exact standard 14 names) and `font.unicode-unmapped` (information: no method
   of ISO 32000-1 9.10.2, symbolic simple fonts left out), the AcroForm `/DR` fonts judged too; the rules that read
   stream data left out by `PdfValidatorOptions.IncludeContentRules`, listed by `ValidationProfile.ContentRuleIds` and
   shown in `PdfValidationReport.SkippedRuleIds`, recorded in an ADR with a document-wide guard on what they decode;
   an encrypted document left to M16, the content rules silent on it. Referees: qpdf for streams, poppler's `pdffonts`
   and `pdfimages` for fonts and images.
6. Slice 5 ([#61]) in three pull requests: security and the trailer's `/ID` (with [#359], a reference into an
   undecodable object stream left unjudged), annotations and destinations, metadata dates. Settled with the maintainer
   on 2026-12-02: the `/Info`–XMP check moves to M20's `pdfa-metadata`, so M02 opens no XML surface and needs no
   [#36]; dates in the forms poppler accepts; `/ID` required only with `/Encrypt` or in PDF 2.0; `/P` judged by Table 22
   as written; a `destination` family added to ADR 36's; the rules `security.encryption-invalid`,
   `security.encryption-incoherent`, `security.permissions-invalid`, `metadata.id-missing`, `metadata.id-invalid`,
   `metadata.date-malformed`, `annotation.widget-field-missing`, `destination.target-invalid` and
   `destination.name-unresolved` (warnings), `security.handler-unknown` (information).
   - The first pull request, security and the trailer's `/ID` with [#359], [#515]: the six
     `security.*` and `metadata.id-*` rules over the trailer's `/Encrypt` and `/ID`, held to qpdf's `--show-encryption`
     (`SecurityRefereeTests`); one corpus document, the IRS form Distiller 2 wrote in 1996, gains
     `security.permissions-invalid`; after a rebuild of an encrypted document, a reference to what an object stream the
     rebuild could not decode may hold is left unjudged, `xref.checked-in-part` counting such references. Its review, one
     round, filed [#514] under M02, placed in the third pull request, which shares its rules' files.
   - The second pull request, annotations and destinations, [#521]: `annotation.widget-field-missing`,
     `destination.target-invalid` and `destination.name-unresolved`, read by one navigation walk (`NavigationWalk`) over
     the outline, `/OpenAction`, `/AA`, the pages' annotations, actions and their `/Next`, the form's fields and the
     named destinations; the `destination` family added to ADR 36's. Six documents gain a finding, each checked against
     qpdf's uncompressed output and an independent walk: names no tree defines (two LaTeX articles), pages given as names
     (two Word theses through Quartz), a page number in a local destination (wkhtmltopdf), a page outside the tree.
   - The third pull request, metadata dates with [#514], on `claude/m02-slice-5`: `metadata.date-malformed` over every
     value the Arlington model types as a date and nothing else, read as poppler reads one (`DateSyntax`); an encrypted
     document's dates, or a rebuilt one's that may be ciphertext, left unjudged. [#514]'s faults of the first pull
     request's rules mended: guards honored in the encryption dictionary and `/ID`, Revision 2's permissions, AESV4 under
     Version 6, an update's trailer that drops the `/ID`. Three corpus documents gain the finding. The `/Info`–XMP check
     moved to M20 by ADR 36's amendment. Review: two rounds; mutation: [#543] filed under M23.
7. Slice 6 ([#62]): the report's JSON, its schema and documentation, the budgets restated, warmed once — done on
   2026-12-03 (journal of 2026-12-03). Settled with
   the maintainer on 2026-12-02: `PdfValidationReport.WriteJson(Utf8JsonWriter)` and `WriteJson(Stream)`, written by
   hand, its line ends fixed; the schema at `docs/website/static/schemas/validation-report-1.json`; the report holds the
   schema, the profile, the counts, the rules that reported, the rules skipped and the findings, and no time, path or
   version.
8. The threat model's first version, `docs/threat-model.md`, for the reader and the validator ([#135]) — done on
   2026-10-01 (journal of 2026-10-01).
9. M01's review after the fact ([#136]) — done on 2026-10-01 (journal of 2026-10-01, `docs/reviews/M01.md`). The
   nine issues it filed under M02, [#185] to [#190], [#192], [#193] and [#197], are among step 4's batches; [#186]
   comes before M03's slice 1, which it blocks.
10. M02's review, slice 7 ([#137]) — done on 2026-12-05 (`docs/reviews/M02.md`, journal of 2026-12-05); what it filed
   under M02 is batch 52 above, done with [#595] that day.
11. The closing — done on 2026-12-05 (journal of 2026-12-05): `Remote corpus` run 214 green at `ded6a7d`, the head of
   `main`; M02.md's exit criteria ticked; the roadmap and `features.json` set to done.

A stream, object or section the reader cut at one of its limits (`limit.*`, ADR 34) is the reader's limit,
not a fault of the file: the rules on it report at most, as information, that it was not checked whole.

## Journal

The history of every session and pull request is [`journal.md`](journal.md), newest first. An entry is short, about
thirty lines; the detail is in the pull request's body ([ADR 54](adr/0054-review-and-documentation-effort-follow-what-protects-the-library.md)).

## Debt and open points

Known debt is tracked as issues since 2026-09-27: the [open debt](https://github.com/AdCodicem/AdCodicem.Pdf/issues?q=is%3Aissue%20state%3Aopen%20label%3Adebt), each issue filed under the
milestone that will pay it, and among it [what only the maintainer can do](https://github.com/AdCodicem/AdCodicem.Pdf/issues?q=is%3Aissue%20state%3Aopen%20label%3Amaintainer) — a repository
setting or an account, not a change a pull request can make. What a session finds and leaves becomes an issue
labeled `debt` there and then, not a line here. What the corpus still wants stays in
`docs/corpus-contributions.md`, each row with a [`help wanted`](https://github.com/AdCodicem/AdCodicem.Pdf/issues?q=is%3Aissue%20state%3Aopen%20label%3A%22help%20wanted%22) issue.

### Former identifiers

Until 2026-09-27 this section was a table whose rows were numbered T01 to T40; the journal, the ADRs,
`docs/research`, `docs/corpus-sources.md` and the commits cite them so.

| Row | Now |
|---|---|
| T01, T02 | Fixed on 2026-09-13 by `7e47804`: warnings as errors, XML documentation required on the public API |
| T03 | Fixed on 2026-09-13 by `4154e11`: the corpus of real documents |
| T04 | [#34] |
| T05 | [#35] |
| T06 | [#36] |
| T07 | [#37] |
| T08 | Fixed on 2026-09-14 by `1f90e8f`: fuzzing of the reader and the parser, in the suite and nightly. Until 2026-11-30 the parser target parsed one value from a mutant's first byte; since batch 32 it parses the object at each of the mutant's headers ([#158]) |
| T09 | [#38] |
| T10 | The "still wanted" column of `docs/corpus-contributions.md`, each row with its `help wanted` issue |
| T11 | Done on 2026-09-19 (`d3a748d`): publishing observed, previews on nuget.org through trusted publishing |
| T12 | Done on 2026-09-19 (`a20570a`): the site published, and rendering since 2026-09-22 |
| T13 | [#39] |
| T14 | Done on 2026-09-27 ([#40]): the Codecov GitHub App is installed |
| T15 | [#41] |
| T16 | [#42] |
| T17 | [#43] |
| T18 | [#44] |
| T19 | [#45] |
| T20 | Done by 2026-09-26 (`35b232e`): the `AdCodicem.` prefix is reserved on nuget.org |
| T21, T23 | Fixed on 2026-09-26 by `11556f3`: a stream or an object longer than the parser's window |
| T22 | [#46] |
| T24 | [#47] |
| T25 | Fixed on 2026-09-26 by `3efb5e6` (#31): a cross-reference section `/Prev` misses is found nearby, or reported |
| T26 | Fixed on 2026-09-25 by `ebb35bd`: a remote document may be a member of a pinned archive (ADR 33) |
| T27 | Fixed on 2026-09-27 by `772b69d` (#31): a reference to an object the file lacks is null |
| T28 | [#48] |
| T29 | Fixed on 2026-09-26 by `d1bb4cb`: object loads nest at most 64 deep |
| T30 | [#49] |
| T31 | Fixed on 2026-09-26 by `2574f0f`: every filter keeps its bound, and says when it reached it |
| T32 | Fixed on 2026-09-26 by `8051bf6` (#31): a Flate stream that lost its tail, an LZW code never defined |
| T33 | Fixed on 2026-09-28 by `9a99b95`, closed with [#122]: decoded object streams kept to 32 MB in all ([#50]) |
| T34 | Fixed on 2026-09-29 by [#122]: an object stream that needs itself is reported, its null not cached ([#51]) |
| T35 | Done on 2026-09-26 by `beb0a4d`: CodeQL left to GitHub's default setup |
| T36 | [#52] |
| T37 | [#53] |
| T38 | [#54] |
| T39 | Fixed on 2026-09-30 by [#140]: a stream's length checked past the parser's window ([#55]) |
| T40 | Fixed on 2026-09-30 by [#147]: what a damaged Flate stream decoded is kept, and a wrong checksum reported ([#56]) |

[#34]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/34
[#35]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/35
[#36]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/36
[#37]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/37
[#38]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/38
[#39]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/39
[#40]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/40
[#41]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/41
[#42]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/42
[#43]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/43
[#44]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/44
[#45]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/45
[#46]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/46
[#47]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/47
[#48]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/48
[#49]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/49
[#50]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/50
[#51]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/51
[#52]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/52
[#53]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/53
[#54]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/54
[#55]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/55
[#56]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/56
[#60]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/60
[#61]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/61
[#62]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/62
[#107]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/107
[#111]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/111
[#117]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/117
[#118]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/118
[#119]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/119
[#120]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/120
[#123]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/123
[#125]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/125
[#126]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/126
[#128]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/128
[#129]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/129
[#132]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/132
[#133]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/133
[#134]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/134
[#135]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/135
[#136]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/136
[#137]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/137
[#140]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/140
[#141]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/141
[#144]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/144
[#147]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/147
[#148]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/148
[#154]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/154
[#155]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/155
[#156]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/156
[#157]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/157
[#158]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/158
[#159]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/159
[#160]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/160
[#161]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/161
[#162]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/162
[#163]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/163
[#164]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/164
[#165]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/165
[#166]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/166
[#167]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/167
[#168]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/168
[#169]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/169
[#170]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/170
[#171]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/171
[#172]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/172
[#173]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/173
[#174]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/174
[#175]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/175
[#177]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/177
[#178]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/178
[#179]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/179
[#181]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/181
[#182]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/182
[#183]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/183
[#185]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/185
[#186]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/186
[#187]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/187
[#188]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/188
[#189]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/189
[#190]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/190
[#192]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/192
[#193]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/193
[#197]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/197
[#199]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/199
[#200]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/200
[#201]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/201
[#202]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/202
[#203]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/203
[#204]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/204
[#207]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/207
[#208]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/208
[#209]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/209
[#210]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/210
[#211]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/211
[#212]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/212
[#213]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/213
[#214]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/214
[#215]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/215
[#216]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/216
[#217]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/217
[#218]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/218
[#219]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/219
[#220]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/220
[#221]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/221
[#222]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/222
[#223]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/223
[#224]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/224
[#225]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/225
[#226]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/226
[#227]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/227
[#229]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/229
[#230]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/230
[#231]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/231
[#235]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/235
[#237]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/237
[#238]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/238
[#240]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/240
[#241]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/241
[#247]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/247
[#248]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/248
[#249]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/249
[#250]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/250
[#251]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/251
[#252]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/252
[#253]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/253
[#254]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/254
[#255]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/255
[#256]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/256
[#257]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/257
[#258]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/258
[#259]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/259
[#260]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/260
[#261]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/261
[#262]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/262
[#263]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/263
[#264]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/264
[#265]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/265
[#273]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/273
[#274]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/274
[#275]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/275
[#276]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/276
[#277]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/277
[#278]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/278
[#279]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/279
[#280]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/280
[#281]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/281
[#282]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/282
[#283]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/283
[#287]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/287
[#288]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/288
[#289]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/289
[#290]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/290
[#291]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/291
[#292]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/292
[#293]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/293
[#294]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/294
[#295]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/295
[#296]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/296
[#297]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/297
[#300]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/300
[#305]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/305
[#306]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/306
[#307]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/307
[#308]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/308
[#309]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/309
[#310]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/310
[#311]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/311
[#312]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/312
[#313]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/313
[#314]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/314
[#315]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/315
[#317]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/317
[#318]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/318
[#320]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/320
[#321]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/321
[#322]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/322
[#323]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/323
[#324]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/324
[#325]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/325
[#326]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/326
[#327]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/327
[#328]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/328
[#329]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/329
[#330]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/330
[#331]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/331
[#332]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/332
[#333]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/333
[#336]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/336
[#342]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/342
[#343]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/343
[#344]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/344
[#347]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/347
[#348]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/348
[#349]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/349
[#350]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/350
[#351]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/351
[#352]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/352
[#353]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/353
[#354]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/354
[#355]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/355
[#356]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/356
[#357]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/357
[#358]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/358
[#359]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/359
[#360]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/360
[#361]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/361
[#362]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/362
[#363]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/363
[#365]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/365
[#366]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/366
[#367]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/367
[#368]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/368
[#369]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/369
[#370]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/370
[#371]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/371
[#372]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/372
[#373]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/373
[#374]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/374
[#375]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/375
[#376]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/376
[#377]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/377
[#378]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/378
[#379]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/379
[#380]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/380
[#381]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/381
[#382]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/382
[#384]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/384
[#385]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/385
[#386]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/386
[#387]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/387
[#388]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/388
[#389]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/389
[#390]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/390
[#391]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/391
[#392]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/392
[#393]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/393
[#394]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/394
[#395]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/395
[#396]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/396
[#397]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/397
[#398]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/398
[#399]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/399
[#400]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/400
[#401]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/401
[#402]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/402
[#403]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/403
[#404]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/404
[#405]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/405
[#406]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/406
[#407]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/407
[#409]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/409
[#410]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/410
[#411]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/411
[#412]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/412
[#413]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/413
[#414]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/414
[#415]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/415
[#416]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/416
[#419]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/419
[#420]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/420
[#421]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/421
[#422]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/422
[#423]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/423
[#424]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/424
[#425]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/425
[#426]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/426
[#427]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/427
[#428]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/428
[#429]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/429
[#430]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/430
[#431]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/431
[#432]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/432
[#433]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/433
[#434]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/434
[#435]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/435
[#436]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/436
[#437]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/437
[#438]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/438
[#439]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/439
[#440]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/440
[#449]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/449
[#450]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/450
[#451]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/451
[#452]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/452
[#453]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/453
[#455]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/455
[#456]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/456
[#454]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/454
[#457]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/457
[#458]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/458
[#459]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/459
[#462]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/462
[#463]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/463
[#464]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/464
[#466]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/466
[#467]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/467
[#468]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/468
[#469]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/469
[#470]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/470
[#471]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/471
[#472]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/472
[#473]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/473
[#474]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/474
[#475]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/475
[#476]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/476
[#479]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/479
[#480]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/480
[#482]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/482
[#483]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/483
[#481]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/481
[#484]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/484
[#491]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/491
[#446]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/446
[#485]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/485
[#486]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/486
[#502]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/502
[#503]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/503
[#504]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/504
[#505]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/505
[#506]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/506
[#507]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/507
[#508]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/508
[#509]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/509
[#510]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/510
[#511]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/511
[#512]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/512
[#513]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/513
[#522]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/522
[#523]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/523
[#524]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/524
[#514]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/514
[#516]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/516
[#517]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/517
[#531]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/531
[#532]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/532
[#533]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/533
[#534]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/534
[#541]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/541
[#544]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/544
[#545]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/545
[#546]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/546
[#540]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/540
[#537]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/537
[#538]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/538
[#539]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/539
[#536]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/536
[#550]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/550
[#552]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/552
[#553]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/553
[#554]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/554
[#555]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/555
[#556]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/556
[#557]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/557
[#558]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/558
[#559]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/559
[#521]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/521
[#543]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/543
[#561]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/561
[#530]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/530
[#547]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/547
[#548]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/548
[#565]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/565
[#563]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/563
[#566]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/566
[#567]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/567
[#568]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/568
[#569]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/569
[#570]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/570
[#571]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/571
[#572]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/572
[#574]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/574
[#575]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/575
[#576]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/576
[#577]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/577
[#578]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/578
[#586]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/586
[#587]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/587
[#589]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/589
[#591]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/591
[#593]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/593
[#594]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/594
[#595]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/595
[#191]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/191
[#598]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/598
[#610]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/610
[#599]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/599
[#611]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/611
[#612]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/612
[#609]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/609
[#600]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/600
[#613]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/613
[#618]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/618
[#619]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/619
[#645]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/645
[#614]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/614
[#615]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/615
[#616]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/616
[#601]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/601
[#633]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/633
[#638]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/638
[#632]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/632
[#603]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/603
[#617]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/617
[#620]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/620
[#607]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/607
[#621]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/621
[#622]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/622
[#624]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/624
[#636]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/636
[#634]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/634
[#602]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/602
[#625]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/625
[#626]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/626
[#627]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/627
[#628]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/628
[#635]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/635
[#605]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/605
[#606]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/606
[#643]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/643
[#648]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/648
[#630]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/630
[#637]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/637
[#644]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/644
[#639]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/639
[#604]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/604
[#641]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/641
[#647]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/647
[#608]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/608
[#646]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/646
[#642]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/642
[#654]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/654
[#678]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/678
[#662]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/662
[#653]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/653
[#652]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/652
[#658]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/658
[#659]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/659
[#660]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/660
[#665]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/665
[#666]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/666
[#667]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/667
[#675]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/675
[#676]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/676
[#677]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/677
[#668]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/668
[#669]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/669
[#670]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/670
[#671]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/671
[#672]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/672
[#681]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/681
[#684]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/684
[#685]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/685
[#686]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/686
[#687]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/687
[#122]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/122
[#515]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/515
[#689]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/689
[#690]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/690
[#691]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/691
[#692]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/692
[#693]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/693
[#674]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/674
[#694]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/694
[#695]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/695
[#696]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/696
[#697]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/697
[#698]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/698
[#699]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/699
[#700]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/700
[#701]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/701
[#702]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/702
[#703]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/703
[#704]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/704
[#705]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/705
[#706]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/706
[#761]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/761
[#708]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/708
[#710]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/710
[#65]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/65
[#713]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/713
[#714]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/714
[#715]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/715
[#716]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/716
[#717]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/717
[#723]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/723
[#721]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/721
[#724]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/724
[#725]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/725
[#728]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/728
[#729]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/729
[#720]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/720
[#734]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/734
[#736]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/736
[#744]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/744
[#747]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/747
[#749]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/749
[#750]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/750
[#740]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/740
[#741]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/741
[#738]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/738
[#739]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/739
[#748]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/748
[#757]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/757
[#758]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/758
[#759]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/759
[#760]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/760
[#762]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/762
[#763]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/763
[#768]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/768
[#775]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/775
[#776]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/776
[#765]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/765
[#767]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/767
[#771]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/771
[#772]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/772
[#773]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/773
[#777]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/777
[#766]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/766
[#769]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/769
[#770]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/770
[#774]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/774
[#778]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/778
[#779]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/779
[#780]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/780
[#781]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/781
[#783]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/783
[#709]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/709
[#732]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/732
[#782]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/782
[#109]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/109
[#142]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/142
[#143]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/143
[#786]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/786
[#787]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/787
[#788]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/788
[#789]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/789
[#790]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/790
[#791]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/791
[#792]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/792
[#793]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/793
[#66]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/66
[#794]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/794
[#797]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/797
[#798]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/798
[#799]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/799
[#800]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/800
[#801]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/801
[#804]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/804
[#805]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/805
[#806]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/806
[#807]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/807
[#808]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/808
[#809]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/809
[#810]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/810
[#811]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/811
[#812]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/812
[#813]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/813
[#814]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/814
[#815]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/815
[#817]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/817
[#818]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/818
[#819]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/819
[#820]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/820
[#821]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/821
[#822]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/822
[#823]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/823
[#824]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/824
[#825]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/825
[#826]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/826
[#827]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/827
[#828]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/828
[#829]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/829
[#803]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/803
[#831]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/831
[#832]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/832
[#834]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/834
[#836]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/836
[#842]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/842
[#843]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/843
[#845]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/845
[#847]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/847
[#850]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/850
[#852]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/852
[#854]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/854
[#857]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/857
[#860]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/860
[#865]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/865
[#867]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/867
[#868]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/868
[#869]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/869
[#871]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/871
[#872]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/872
[#873]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/873
[#874]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/874
[#875]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/875
[#876]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/876
[#880]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/880
[#881]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/881
[#882]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/882
[#883]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/883
[#891]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/891
[#894]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/894
[#909]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/909
[#947]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/947
[#954]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/954
[#963]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/963
[#967]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/967
[#1001]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1001
[#1002]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1002
[#1003]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1003
[#1013]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1013
[#892]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/892
[#903]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/903
[#885]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/885
[#929]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/929
[#930]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/930
[#936]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/936
[#937]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/937
[#886]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/886
[#887]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/887
[#889]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/889
[#925]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/925
[#928]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/928
[#918]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/918
[#919]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/919
[#934]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/934
[#943]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/943
[#945]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/945
[#956]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/956
[#957]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/957
[#958]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/958
[#959]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/959
[#890]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/890
[#906]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/906
[#884]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/884
[#935]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/935
[#922]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/922
[#888]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/888
[#921]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/921
[#939]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/939
[#944]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/944
[#977]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/977
[#972]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/972
[#976]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/976
[#983]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/983
[#1010]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1010
[#1011]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1011
[#1012]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1012
[#951]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/951
[#914]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/914
[#915]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/915
[#940]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/940
[#962]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/962
[#973]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/973
[#974]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/974
[#926]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/926
[#984]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/984
[#985]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/985
[#989]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/989
[#966]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/966
[#969]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/969
[#981]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/981
[#993]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/993
[#931]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/931
[#933]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/933
[#996]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/996
[#1014]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1014
[#1000]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1000
[#1007]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1007
[#1008]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1008
[#1009]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1009
[#1017]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1017
[#1022]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1022
[#1023]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1023
[#1025]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1025
[#1026]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1026
[#932]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/932
[#1004]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1004
[#1005]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1005
[#1019]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1019
[#1020]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1020
[#893]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/893
[#1027]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1027
[#1029]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1029
[#1030]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1030
[#1031]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1031
[#1032]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1032
[#1033]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1033
[#1034]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1034
[#1035]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1035
[#1036]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036
[#1037]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1037
[#1038]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1038
[#1040]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1040
[#1041]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1041
[#1042]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1042
[#1043]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1043
[#1044]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1044
[#1045]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1045
[#1046]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1046
[#1047]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1047
[#1048]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1048
[#1049]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1049
[#1050]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1050
[#1051]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1051
[#1052]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1052
[#1053]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1053
[#1054]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1054
[#1055]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1055
[#1056]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1056
[#1057]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1057
[#1058]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1058
[#1059]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1059
[#1060]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1060
[#1061]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1061
[#1062]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1062
[#63]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/63
[#70]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/70
[#72]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/72
[#81]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/81
[#88]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/88
[#992]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/992
[#1021]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1021
[#1063]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1063
[#1064]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1064
[#1066]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1066
[#1067]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1067
[#1068]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1068
[#1069]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1069
[#1070]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1070
[#1071]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1071
[#1072]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1072
[#1073]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1073
[#1074]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1074
[#1075]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1075
[#1076]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1076
[#1078]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1078
[#1079]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1079
[#1080]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1080
[#1081]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1081
[#1082]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1082
[#1083]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1083
[#1084]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1084
[#1085]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1085
[#1086]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1086
[#1088]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1088
[#1089]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1089
[#1090]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1090
[#1092]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1092
[#1093]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1093
[#1094]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1094
[#1095]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1095
[#1096]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1096
[#1097]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1097
[#1098]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1098
[#1099]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1099
[#1100]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1100
[#1101]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1101
[#1102]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1102
[#1103]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1103
[#1104]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1104
[#1105]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1105
[#1106]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1106
[#1107]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1107
[#1108]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1108
[#1110]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1110
[#1111]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1111
[#1112]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1112
[#1113]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1113
[#1114]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1114
[#1115]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1115
[#1116]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1116
[#1117]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1117
[#1118]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1118
[#1119]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1119
[#1120]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1120
[#1121]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1121
[#1122]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1122
[#1123]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1123
[#1126]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1126
[#1139]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1139
[#1140]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1140
[#1130]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1130
[#1151]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1151
[#1189]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1189
[#1193]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1193
[#1196]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1196
[#1209]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1209
[#1216]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1216
[#1217]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1217
[#1221]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1221
[#1222]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1222
[#1223]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1223
[#1224]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1224
[#1225]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1225
[#1226]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1226
[#1227]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1227
[#1231]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1231
[#1232]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1232
[#1233]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1233
[#1236]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1236
[#1237]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1237
[#1240]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1240
[#1241]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1241
[#1242]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1242
[#1243]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1243
[#1244]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1244
[#1245]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1245
[#1246]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1246
[#1247]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1247
[#1248]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1248
[#1249]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1249
[#1250]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1250
[#1251]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1251
[#1252]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1252
[#1254]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1254
[#1255]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1255
[#1267]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1267
[#1272]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1272
[#1277]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1277
[#1296]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1296
[#1303]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1303
[#1294]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1294
[#1304]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1304
[#1306]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1306
[#1309]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1309
[#1228]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1228
[#1313]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1313
[#1314]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1314
[#1315]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1315
[#1316]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1316
[#1317]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1317
[#1318]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1318
[#1319]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1319
[#1320]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1320
[#1321]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1321
[#1322]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1322
[#1323]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1323
[#1324]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1324
[#1325]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1325
[#1326]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1326
[#1327]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1327
[#1329]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1329
[#1334]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1334
[#1335]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1335
[#1361]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1361
[#1363]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1363
[#1374]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1374
[#1375]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1375
[#1377]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1377
[#1383]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1383
[#1391]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1391
[#1392]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1392
[#1394]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1394
[#1396]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1396
[#1398]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1398
[#1399]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1399
[#1400]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1400
[#1401]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1401
[#1402]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1402
[#1403]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1403
[#1404]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1404
[#1405]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1405
[#1406]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1406
[#1407]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1407
[#1408]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1408
[#1409]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1409
[#1422]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1422
[#1427]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1427
[#1428]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1428
[#1431]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1431
[#1432]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1432
[#1433]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1433
[#1434]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1434
[#1435]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1435
[#1436]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1436
[#1437]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1437
[#1438]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1438
[#1439]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1439
[#1440]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1440
[#1441]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1441
[#1442]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1442
[#1443]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1443
[#1444]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1444
[#1445]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1445
[#1446]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1446
[#1448]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1448
[#1455]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1455
[#1456]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1456
[#1473]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1473
[#1479]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1479
[#1481]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1481
[#1484]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1484
[#1488]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1488
[#1450]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1450
[#1486]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1486
[#1492]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1492
[#1493]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1493
[#1496]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1496
[#1498]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1498
[#1500]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1500
[#1509]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1509
[#1514]: https://github.com/AdCodicem/AdCodicem.Pdf/pull/1514
[#73]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/73
[#1517]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1517
[#1518]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1518
[#1519]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1519
[#1520]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1520
[#1521]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1521
[#1522]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1522
[#1523]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1523
[#1524]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1524
[#1525]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1525
[#1535]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1535
[#1536]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1536
[#1543]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1543
[#1537]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1537
[#1538]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1538
[#1539]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1539
[#1540]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1540
[#1541]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1541
[#1542]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1542
[#1544]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1544
[#1545]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1545
[#1546]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1546
[#1547]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1547
[#1585]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1585
[#1586]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1586
[#1587]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1587
[#1602]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1602
[#1615]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1615
[#1621]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1621
[#1596]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1596
[#1597]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1597
[#1603]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1603
[#1604]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1604
[#1628]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1628
[#1636]: https://github.com/AdCodicem/AdCodicem.Pdf/issues/1636
