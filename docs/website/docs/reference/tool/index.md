---
title: The adpdf command
description: Every verb, option, exit code and JSON document of adpdf, the command-line tool of AdCodicem.Pdf.
---

# The `adpdf` command

`adpdf` is the command-line tool of AdCodicem.Pdf: the package `AdCodicem.Pdf.Tool`, a .NET tool, Native AOT for Linux
x64 (glibc and musl), Windows x64 and macOS Arm64 and framework-dependent elsewhere, whose executables every release
since [#1036](https://github.com/AdCodicem/AdCodicem.Pdf/issues/1036) attaches too. It makes no network call, sends no telemetry and writes no clock time: the same file gives the same output. [Install the tool](../../guides/installing-the-tool.md) installs it; [Use the command-line tool](../../guides/use-the-command-line-tool.md)
shows it at work.

```
adpdf <verb> [options]
adpdf --help | --version
adpdf <verb> --help
```

An option is written `--name value`, `--name=value`, or by its short name, `-o value`. `--` ends the options, so that a
file whose name starts with a dash can follow it. Results go to the standard output, messages to the standard error, both
in UTF-8 with line feeds. A control character a file's text holds, such as an escape sequence in a title, is shown as
`\u` and four hexadecimal digits in text output: a terminal never obeys it.

## Verbs

| Verb | Synopsis | What it does |
|---|---|---|
| `info` | `adpdf info FILE [--no-limits] [--json]` | Describes the file: version, encryption, document information, pages and their labels, page mode and layout, how many bookmarks it has and how deep they nest, the files it carries, revisions, signatures and their coverage, and what the reader met. An encrypted file is described as far as it can be without decrypting it: neither its document information, its pages, its bookmarks nor its files. |
| `validate` | `adpdf validate FILE [--profile NAME] [--no-content] [--no-limits] [--json]` | Validates the file and lists every finding, as [`PdfValidator`](../validation.md) reports it. |
| `repair` | `adpdf repair IN -o OUT [--mode MODE] [--allow-invalidating-signatures] [--no-content] [--no-limits] [--json]` | Repairs the file as [`PdfRepairer`](../../guides/repairing-a-document.md) does and writes it to `OUT`, which may be `IN`. |
| `pages` | `adpdf pages IN -o OUT ACTION PAGES [options] [--no-limits] [--json]` | Edits the pages as [`PdfDocument.Pages`](../../guides/edit-pages.md) does and writes the result to `OUT`, which may be `IN`. `ACTION` is one of the actions below. |
| `merge` | `adpdf merge -o OUT [--plan PLAN] IN[:PAGES]... [--links POLICY] [--keep-unused-resources] [--allow-invalidating-signatures] [--no-limits] [--json]` | Makes one document of the parts, in the order given, as [`IPdfAssembler`](../../guides/assemble-documents.md) does: each part a file, whole or the pages `PAGES` names, and writes it to `OUT`, which may be one of the parts. A plan gives the parts and the assembly's options, or the options alone. |
| `stamp` | `adpdf stamp IN -o OUT --text TEXT\|--image FILE\|--pdf FILE[:PAGE]\|--barcode SPEC\|--plan PLAN [options] [--no-limits] [--json]`<br />`adpdf stamp IN -o OUT --piece N --firm FIRM [options] [--no-limits] [--json]`<br />`adpdf stamp IN -o OUT --header SLOT=TEXT... --footer SLOT=TEXT... [options] [--no-limits] [--json]` | Puts a mark on the pages, or every mark of a plan in one save, as [`IPdfStamper`](../../guides/stamps-and-watermarks.md) does, and writes the result to `OUT`, which may be `IN`. `adpdf stamp IN -o OUT --remove ID` takes a mark out. |
| `bates` | `adpdf bates IN... -o DIR --prefix TEXT --digits N [options] [--no-limits] [--json]` | Gives every page of a set of documents a number of its own, on from one document to the next in the order given, as [`IPdfStamper.Number`](../../guides/exhibits-and-bates-numbers.md) does, and writes each under its own name in the folder `DIR`: all of them, or none. |
| `barcode` | `adpdf barcode SYMBOLOGY --data TEXT -o OUT [options] [--json]` | Draws a code on a page of its size, its quiet zone included, for another program to place. `SYMBOLOGY` is one of those of a [barcode specification](../barcode-specification.md). |
| `normalize` | `adpdf normalize IN -o OUT [options] [--no-limits] [--json]` | Gives pages their boxes, crops them, writes them in points, upright and from the origin, and fits them to a size, as [the geometry of `PdfDocument.Pages`](../../guides/crop-and-fit-pages.md) does, and writes the result to `OUT`, which may be `IN`. |
| `impose` | `adpdf impose IN -o OUT --grid CxR\|--booklet [options] [--no-limits] [--json]` | Puts several pages on each sheet of a new document, as [`IPdfImposer`](../../guides/page-geometry.md) does, and writes it to `OUT`, which may be `IN`. |
| `attachments` | `adpdf attachments FILE list\|extract\|add\|remove [ARGS] [options] [--no-limits] [--json]` | Lists the files the document carries at every level, writes them out, attaches files or removes them, as [`PdfDocument.Attachments`](../../guides/attachments.md) does. `add` and `remove` write the result to `-o OUT`, which may be `FILE`. |
| `annotations` | `adpdf annotations FILE list [--no-limits] [--json]`<br />`adpdf annotations FILE add NOTES.json -o OUT [options] [--no-limits] [--json]`<br />`adpdf annotations FILE remove -o OUT [options] [--no-limits] [--json]` | Lists the annotations of the document, adds those a [JSON file](#annotations-as-json) describes, or takes some out, as [`PdfDocument.Annotations`](../../guides/annotations.md) and `IPdfAnnotator` do. `add` and `remove` write the result to `OUT`, which may be `FILE`. |
| `flatten` | `adpdf flatten FILE -o OUT [options] [--no-limits] [--json]` | Draws annotations into the pages they are on, as [`IPdfAnnotator.Flatten`](../../guides/flattening.md) does, and flattens the layers where that is asked, and writes the result to `OUT`, which may be `FILE`. |
| `layers` | `adpdf layers FILE list [--no-limits] [--json]`<br />`adpdf layers FILE remove NAME -o OUT [options] [--no-limits] [--json]` | Lists the layers of the document with what a viewer shows of each and what is printed, or removes every layer named `NAME` with all it holds, as [`PdfDocument.Layers`](../../guides/layers.md) does. `remove` writes the result to `OUT`, which may be `FILE`. |
| `collate` | `adpdf collate -o OUT IN[:PAGES]... [--by ORDER] [--links POLICY] [--keep-unused-resources] [--allow-invalidating-signatures] [--no-limits] [--json]` | Makes one document of the parts, as `merge` does, their pages interleaved or put back in order from the fronts and the backs of a scan, as [`PdfPageOrder`](../../guides/assemble-documents.md#collate-the-pages-of-the-parts) does. |
| `split` | `adpdf split FILE --by STRATEGY -o OUT [--name PATTERN] [--front-matter PART] [--keep-separators] [--links POLICY] [--attachments PARTS] [--keep-unused-resources] [--allow-invalidating-signatures] [--dry-run] [--no-limits] [--json]` | Makes several documents of one, as [`IPdfSplitter`](../../guides/splitting.md) does, in a folder or a zip archive. |
| `unpack` | `adpdf unpack FILE -o OUT [--title-field KEY] [--make-image-pages] [--keep-cover-pages] [--refuse-signed-members] [--dry-run] [--no-limits] [--json]` | Makes one document of a portfolio, a bookmark for each member, as [`IPdfUnpacker`](../../guides/portfolios.md) does; a member that gives no page stays attached. |
| `fonts` | `adpdf fonts FILE [--no-limits] [--json]` | Lists the fonts the file draws with, in the columns of poppler's `pdffonts`, as [the fonts](#fonts) below says. |
| `images` | `adpdf images -o OUT IMAGE... [options] [--no-limits] [--json]` | Makes one document of image files — JPEG, JPEG 2000, TIFF and PNG —, a page for each, or for each frame of a TIFF file, in the order given, as [an image part](../../guides/images-to-pdf.md) does. |
| `qrbill` | `adpdf qrbill BILL.json --language LANGUAGE -o OUT [--append-to FILE \| --page SIZE] [options] [--json]`<br />`adpdf qrbill BILL.json --check [--json]` | Draws the slip of a Swiss QR-bill, as [`DrawSwissQrBill`](../../guides/payment-codes.md#draw-the-slip-of-a-swiss-qr-bill) does, in a document of its own or on a page added to another, and writes it to `OUT`; or says what is wrong with the bill. [The bill](#qr-bill) is a JSON file. |
| `outline` | `adpdf outline FILE export [-o OUT] [--no-limits] [--json]`<br />`adpdf outline FILE import JSON -o OUT [options] [--no-limits] [--json]` | Writes the document's bookmarks as JSON, or replaces them by those of such a file, as [`PdfDocument.Outline`](../../guides/outlines.md) does. An import writes the document to `OUT`, which may be `FILE`. |

### Options

| Verb | Option | Meaning |
|---|---|---|
| every verb | `--json` | Writes the result as the JSON document described below, instead of text. |
| every verb | `-h`, `--help` | Shows the verb's options. |
| the verbs that write one file | `--overwrite` | Replaces `OUT` where it is a file that exists, as [the output](#the-output) says. |
| every verb but `barcode` | `--no-limits` | Reads the files under [`PdfReaderLimits.Unbounded`](../api/AdCodicem.Pdf.Documents.PdfReaderLimits.md#AdCodicem_Pdf_Documents_PdfReaderLimits_Unbounded): without the reader's guards, for a file you trust that reaches one. Without it, a guard reached is reported among the diagnostics and the run goes on with what the guard kept, unless the library cannot go on — a write that would lose what the guard cut —, which ends the run with exit code 3. A guard's message, among the diagnostics or in the error, names this option rather than a property of the library's options. |
| `validate` | `--profile NAME` | The profile to validate against. This version has `structural`, the default; the name is read without regard to case. |
| `validate` | `--no-content` | Leaves out the content rules, which decode the streams: the validation reads objects and nothing more ([`IncludeContentRules`](../validation.md)). |
| `repair` | `-o`, `--output OUT` | The file to write. Required; it may be `IN`. [The output](#the-output) says the rest. |
| `repair` | `--mode MODE` | `conservative`, the default, an incremental update that leaves the original bytes as they are; or `rebuild`, a full rewrite. |
| `repair` | `--allow-invalidating-signatures` | Writes a repair that voids a signature — a rebuild of a signed file, or a remedy a certification forbids —, which is otherwise refused with exit code 4. |
| `repair` | `--no-content` | Leaves the content rules out of the analysis: faster, the plan answering the findings it keeps as it would, but neither a stream whose data does not decode nor a change made after a signature is reported, and the report says the content was not checked ([`IncludeContentRules`](../api/AdCodicem.Pdf.Repair.PdfRepairOptions.md#AdCodicem_Pdf_Repair_PdfRepairOptions_IncludeContentRules)). A stream lost that way is then no fault, so the exit code can be 0 where the default gives 1. |
| `merge` | `-o`, `--output OUT` | The file to write. Required; it may be one of the parts. [The output](#the-output) says the rest. |
| `merge` | `--plan PLAN` | A JSON file giving the assembly's policies, and the parts with theirs, as [the plan](#merge-plan) below says. A plan that names its parts takes no `IN`; one that names none takes them from the command line. |
| `merge` | `--links POLICY` | What becomes of a link, a button or a bookmark that opens another part's file, found by its name: `internal`, the default, leads to that part's pages in `OUT`; `keep` leaves it as it is. A link made internal is reported, and so is one to a PDF file that is no part, which is kept. [Links between pieces](../../concepts/links-between-pieces.md) says which links count and where each leads. |
| `merge` | `--keep-unused-resources` | Keeps the fonts, images and other resources the pages do not use, which a part that takes only some of its document's pages otherwise leaves behind. |
| `merge` | `--allow-invalidating-signatures` | Merges a certified part, whose certification the copy of its pages voids, which is otherwise refused with exit code 4. A part's signatures are never carried, with the option or without: each is left out and reported. |
| `pages` | `-o`, `--output OUT` | The file to write. Required; it may be `IN`. [The output](#the-output) says the rest. |
| `pages` | `--degrees N` | `rotate` only: a multiple of 90, clockwise, or counterclockwise when negative. 90 by default. |
| `pages` | `--to N` | `move` and `insert`, and required: the page number the pages go before, or the page count plus one to put them last. |
| `pages` | `--from FILE` | `insert` only, and required: the file the pages named come from. It is read until the output is written, and may be `OUT`. |
| `pages` | `--size SIZE` | `insert-blank` only: `a4`, `letter`, or `WIDTHxHEIGHT` in points, each side up to 14,400. By default the size of the page the blank goes before, or of the last page. |
| `pages` | `--incremental` | Saves as an incremental update, which leaves the original bytes — and a signature over them — as they are. A full rewrite by default. |
| `pages` | `--allow-invalidating-signatures` | Writes an edit that voids a signature — any edit of a signed file saved as a full rewrite, any page edit of a certified one, an insertion of a certified file's pages, whose copy voids its certification —, which is otherwise refused with exit code 4. |
| `stamp` | `-o`, `--output OUT` | The file to write. Required; it may be `IN`, and is refused, with exit code 2, where it is a file the marks are drawn from or the plan. [The output](#the-output) says the rest. |
| `stamp` | `--text TEXT` | Stamps a line of text, of 12 points. `{page}`, `{pages}`, `{label}` and `{title}` are the page's number, their count, the page's label and the document's title; a brace of the text is written twice. |
| `stamp` | `--image FILE` | Stamps an image, JPEG, JPEG 2000, TIFF or PNG, at its true size. |
| `stamp` | `--pdf FILE[:PAGE]` | Stamps a page of another document, its first by default, at its true size: a letterhead, with `--under`. |
| `stamp` | `--barcode SPEC` | Stamps a code, the same on every page, on white: a [barcode specification](../barcode-specification.md), as `"qr?data=ABC-1&width=80"`, quoted for the shell. Braces of its `data` are braces: no field is read there. |
| `stamp` | `--header SLOT=TEXT`, `--footer SLOT=TEXT` | Writes a header, a footer or both, one mark; given once for each slot, `left`, `center` or `right`. `TEXT` is as for `--text`. |
| `stamp` | `--piece N`, `--firm FIRM` | Stamps the document, or the pages `--pages` names, as the piece `N` of a case file, as in `2.1` or `12 bis`: the firm, "Pièce n° 2.1" and "p. 1/12" in a frame on its first page, "p. 2/12" on the next. The two go together. A plan has the date, a wording of your own, the pieces of a volume and the pages that separate them. |
| `stamp` | `--plan PLAN` | Puts every mark a JSON file describes, as [the plan](#stamp-plan) below says: several marks, and their style, their frame, their sizes and their distances. |
| `stamp` | `--position PLACE` | Where a stamp goes: `top-left`, `top-center`, `top-right`, `middle-left`, `center`, the default, `middle-right`, `bottom-left`, `bottom-center` or `bottom-right`, as the page's reader sees it, 24 points from the edges; `top-right` by default for a piece. Not with a header or a footer. |
| `stamp` | `--pages PAGES` | The pages to mark, or those of the piece, a [page selection](../page-selection.md); every page by default. |
| `stamp` | `--under` | Puts the mark under what the page shows, instead of over it. |
| `stamp` | `--opacity N` | From 0, invisible, to 1, opaque, the default. |
| `stamp` | `--angle DEGREES` | How far a stamp is turned, counterclockwise. Not with a header, a footer or a piece. |
| `stamp` | `--id ID` | The name the mark is known by in the file; `stamp`, `header-footer` or `exhibit` by default. |
| `stamp` | `--as-annotation` | Puts one stamp, of `--text`, `--image`, `--pdf` or `--barcode`, as an annotation on each page instead of drawing it in the page: a reader lists it, moves it and can take it out. Such a stamp is over the page, replaces none and is not found by `--remove`: `--under`, `--id` and `--refuse-replacement` do not go with it. |
| `stamp` | `--print-only`, `--screen-only` | Shows the mark on paper alone, or on a screen alone. One of the two; everywhere by default. |
| `stamp` | `--layer NAME` | Puts the mark in the layer named `NAME`, which a reader can turn off; the layer is added where the document has none of that name. |
| `stamp` | `--by AUTHOR` | Who puts the stamp of `--as-annotation`, as a reader shows it. |
| `stamp` | `--remove-broken-claims` | Puts a mark that breaks the PDF/A or PDF/UA conformance the document claims, and takes the claim out, which is reported; refused with exit code 4 otherwise. |
| `stamp` | `--refuse-replacement` | Refuses, with exit code 4, a mark where a page has one of the same `ID`, whose place it otherwise takes: stamping a file again updates its marks. |
| `stamp` | `--remove ID` | Takes out the mark known as `ID`, one this tool or the library put, from every page that has it, and puts none: only `-o`, `--overwrite`, `--incremental`, `--allow-invalidating-signatures`, `--no-limits` and `--json` go with it. Where no page has it, nothing is written, the exit code is 2, and the message names the marks there are: a script that runs over many files meets it at each one without the mark. |
| `stamp` | `--incremental`, `--allow-invalidating-signatures` | As for `pages`. |
| `bates` | `-o`, `--output DIR` | The folder to write the files in, made if missing. Required. Two inputs of one name are refused, with exit code 2. [All or none](#bates-writes-all-or-none) says the rest. |
| `bates` | `--overwrite` | Replaces the files that exist in `DIR`, and `MAP`: the inputs too, where `DIR` is their folder. |
| `bates` | `--prefix TEXT` | The text before each number. Required; `--prefix ""` for none. |
| `bates` | `--digits N` | How many digits a number has, zeros before it, from 1 to 19. Required. A number that needs more has more, which is reported as `stamp.bates-widened`. |
| `bates` | `--start N` | The first page's number; 1 by default. |
| `bates` | `--position PLACE` | Where the numbers stand, one of the places of `stamp`; `bottom-right` by default. |
| `bates` | `--barcode SPEC` | Also puts each page's number in a code, over its text: a [barcode specification](../barcode-specification.md) without `data`, `code128`, `qr`, `datamatrix` or `pdf417`, as `code128` or `"code128?height=20&text=hide"`. An EAN and a UPC, the number of an article, are refused. The size left out is the first page's. |
| `bates` | `--map MAP` | Also writes which numbers each file was given, as [`bates-map-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/bates-map-1.json) describes. |
| `bates` | `--labels` | Makes the numbers the pages' labels too, in place of those the document has. |
| `bates` | `--remove-broken-claims`, `--refuse-replacement`, `--incremental`, `--allow-invalidating-signatures` | As for `stamp`, for each document. |
| `barcode` | `-o`, `--output OUT` | The file to write. Required. [The output](#the-output) says the rest. |
| `barcode` | `--data TEXT` | What the code says, as it is: nothing in it is escaped. Required. |
| `barcode` | `--width N`, `--height N`, `--correct LEVEL` | `width`, `height` and `correct` of a [barcode specification](../barcode-specification.md), with its defaults. The page's sides are from 3 to 14,400 points. |
| `barcode` | `--gs1`, `--hide-text` | Its `gs1=yes` and `text=hide`. |
| `normalize` | `-o`, `--output OUT` | The file to write. Required; it may be `IN`. [The output](#the-output) says the rest. |
| `normalize` | `--boxes BOXES` | Gives boxes, or removes them, separated by semicolons: `BOX=X0,Y0,X1,Y1`, two corners in the page's own units, or `BOX=remove`, `BOX` being `media`, `crop`, `bleed`, `trim` or `art`, as in `"trim=20,20,575,822;art=remove"`. The media box is given, never removed. |
| `normalize` | `--crop AREA` | Cuts margins off each page as its reader sees it: `N` on each side, or `LEFT,TOP,RIGHT,BOTTOM`, in points; or keeps `box=X0,Y0,X1,Y1`, two corners in the page's own units. |
| `normalize` | `--fold-user-unit` | Writes in points the pages that have a user unit, at the same size on paper. |
| `normalize` | `--flatten-rotation` | Writes the pages shown turned as their reader sees them, without a rotation. |
| `normalize` | `--move-origin` | Moves the lower left corner of each page to the origin. |
| `normalize` | `--fit SIZE` | Scales each page to `a4`, `letter`, or `WIDTHxHEIGHT` in points, and centers it. A page shown lying gets the size lying. |
| `normalize` | `--margins N` | With `--fit` only: the points left empty on each side; 0 by default. |
| `normalize` | `--scale SCALE` | With `--fit` only: `only-shrink`, a page smaller than the size keeps its own scale; `fill`, the page covers the size, and what passes it is cut. By default a page shrinks or grows until all of it fits. |
| `normalize` | `--pages PAGES` | The pages to change, a [page selection](../page-selection.md); every page by default. |
| `normalize` | `--incremental`, `--allow-invalidating-signatures` | As for `pages`. |
| `impose` | `-o`, `--output OUT` | The file to write. Required; it may be `IN`. [The output](#the-output) says the rest. |
| `impose` | `--grid CxR` | `C` columns and `R` rows of pages on each sheet, as in `2x1`. |
| `impose` | `--booklet` | Two pages on each side of a sheet, in the order that a stack of sheets printed on both sides, folded in the middle, reads in. |
| `impose` | `--sheet SIZE` | `a4` or `letter`, both standing, or `WIDTHxHEIGHT` in points: `842x595` is A4 lying, for two pages side by side. By default the size that holds the pages at their own. |
| `impose` | `--order ORDER` | With `--grid` only: `across`, the default, fills a row after another; `down`, a column after another. |
| `impose` | `--margins N`, `--spacing N` | The points left empty on each side of a sheet, and between two cells; 0 by default. |
| `impose` | `--borders` | Draws a thin line around each page. |
| `impose` | `--keep-upright` | Turns no page. By default a page is turned a quarter where it is then larger. |
| `impose` | `--allow-invalidating-signatures` | Imposes a certified document, which is otherwise refused with exit code 4. The sheets of a signed one never carry its signatures, which is reported. |
| `attachments` | `-o`, `--output OUT` | `extract`: the directory to write the files in, created if missing. `add`, `remove`: the file to write, required; it may be `FILE`, and `add` refuses, with exit code 2, one of the files to attach. [The output](#the-output) says the rest. |
| `attachments` | `--key KEY` | `add`, one file only: the file's key in the document's embedded files. Its name by default. |
| `attachments` | `--rename` | `add`: where the key is taken, takes the first free one, `name~2`, `name~3`; refused with exit code 2 otherwise. |
| `attachments` | `--mime TYPE` | `add`: the file's media type, as `text/xml`. None by default: the tool does not guess it. A document that claims PDF/A-3 or PDF/A-4 asks for one, and for `--relationship`. |
| `attachments` | `--description TEXT` | `add`: the file's description. |
| `attachments` | `--relationship NAME` | `add`: associates the file with the document, in its `/AF`, under this relationship — `Source`, `Data`, `Alternative`, `Supplement`, `Unspecified`, as ISO 32000-2 writes them, or any other name. A Factur-X invoice's XML is `Alternative`. |
| `attachments` | `--pdfa` | `add`: vouches that the files are PDF/A themselves, which a document that claims PDF/A-2 or PDF/A-4 asks; the tool reads none of them. |
| `attachments` | `--page N` | `add`: attaches the files to page `N`, in its `/AF`, rather than to the document; a page's files have no key, so `--key` and `--rename` go without it. |
| `attachments` | `--incremental`, `--allow-invalidating-signatures` | `add`, `remove`: as for `pages`. |
| `annotations` | `-o`, `--output OUT` | `add` and `remove`, and required: the file to write; it may be `FILE`, and is refused, with exit code 2, where it is `NOTES.json`. [The output](#the-output) says the rest. |
| `annotations` | `--remove-broken-claims` | `add`: writes an annotation that breaks the PDF/A or PDF/UA conformance the document claims, and takes the claim out, which is reported; refused with exit code 4 otherwise. |
| `annotations` | `--type T` | `remove`: takes the annotations of this kind, as `Highlight`, whatever its case; given again for another. Every kind but links by default: `--type Link` takes those. The face of a form field stays. |
| `annotations` | `--by AUTHOR` | `remove`: takes those of this author, as the annotations spell it; given again for another. |
| `annotations` | `--before DATE`, `--after DATE` | `remove`: takes those last changed before the date, or after it: a day, `2026-12-18`, which starts at midnight UTC, or a moment with its offset, `2026-12-18T10:30:00+01:00`. An annotation without a date is not taken. |
| `annotations` | `--pages PAGES` | `remove`: takes those of these pages, a [page selection](../page-selection.md); every page by default. An annotation is taken where it meets every condition given; a kind or an author no annotation has is named on the standard error, and the exit code stays 0. |
| `annotations` | `--incremental`, `--allow-invalidating-signatures` | `add`, `remove`: as for `pages`. An incremental update keeps in the file what was removed. |
| `annotations` | `--no-limits` | As for every verb, and for `add` it also lifts the bounds of `NOTES.json`: 64 MiB, 20,000 annotations with their replies, 1,000,000 points, 1,000,000 characters a text, and 200 layers named, of 250 characters each. |
| `flatten` | `-o`, `--output OUT` | Required: the file to write; it may be `FILE`. [The output](#the-output) says the rest. |
| `flatten` | `--as MODE` | `everything`, the default, draws the annotations a printer or a screen shows; `printed` those a printer shows; `shown` those a screen shows. The others stay annotations. |
| `flatten` | `--type T`, `--by AUTHOR`, `--pages PAGES` | Draws the annotations that meet these conditions, as `annotations remove` takes them. A link is refused: it has nothing to draw. |
| `flatten` | `--layers` | Flattens the layers of the document as well: what they show becomes ordinary content, what they hide is taken out, with the annotations in them, whatever `--type`, `--by` and `--pages` say: those are counted. They are taken as they are printed with `--as printed`, and as on a screen otherwise. Without it, an annotation in a layer is drawn in that layer. |
| `flatten` | `--remove-broken-claims` | Draws an annotation the file gives no appearance even where that breaks the PDF/A or PDF/UA conformance the document claims, and takes the claim out, which is reported; refused with exit code 4 otherwise. |
| `flatten` | `--incremental`, `--allow-invalidating-signatures` | As for `pages`. An incremental update keeps in the file what the annotations said. |
| `layers` | `-o`, `--output OUT` | `remove` only, and required: the file to write; it may be `FILE`. [The output](#the-output) says the rest. |
| `layers` | `--incremental`, `--allow-invalidating-signatures` | `remove`: as for `pages`. An incremental update keeps in the file what the layer held. |
| `layers` | `--no-limits` | As for every verb, and it also lifts the bound of `list --json`, which gives names of 16 Mi characters in all. |
| `collate` | `-o`, `--output OUT` | As for `merge`. |
| `collate` | `--by ORDER` | `pages=N`, `N` pages of each part in turn, `pages=1` by default; `duplex`, a front then its back, of two parts, the backs scanned from the last sheet to the first; `duplex=in-order`, the same with the backs in the order of the sheets. |
| `collate` | `--links POLICY` | As for `merge`. |
| `collate` | `--keep-unused-resources` | As for `merge`. |
| `collate` | `--allow-invalidating-signatures` | As for `merge`. |
| `images` | `-o`, `--output OUT` | The file to write. Required; refused, with exit code 2, where it is one of the images. [The output](#the-output) says the rest. |
| `images` | `--size SIZE` | `up-to-a4`, the default: the image's true size, scaled down where it is larger than an A4 sheet, upright or on its side. `true`: its true size. `a4`, `letter`, or `WIDTHxHEIGHT` in points: a page of that size, which does not turn to follow the image, the image drawn as large as it holds. |
| `images` | `--margin POINTS` | The margin on each side of the image; 0 by default. With a page of a given size only. |
| `images` | `--resolution DPI` | The resolution of an image whose file states none, from 10 to 20,000; 96 by default. Its use is reported. |
| `images` | `--ignore-exif` | Draws each image as it is stored, whatever its EXIF orientation says. |
| `images` | `--strip-metadata` | Leaves out each file's metadata. **Without it, a photograph's location, its date and its camera stay in the PDF file.** |
| `images` | `--no-rewrites` | Refuses, with exit code 4, an image that must be encoded otherwise, without loss, to be held by a page, as some PNG and TIFF files must. |
| `outline` | `-o`, `--output OUT` | `export`: the JSON file to write, refused where it is `FILE`; the standard output without it. `import`: the PDF file to write, required, refused where it is the JSON. [The output](#the-output) says the rest. |
| `outline` | `--incremental`, `--allow-invalidating-signatures` | `import`: as for `pages`. |
| `qrbill` | `--check` | Lists everything wrong with the bill, a line each, with the member at fault and the section of the guidelines, and writes no document. The exit code is 1 where there is something. Only `--json` goes with it. |
| `qrbill` | `-o`, `--output OUT` | The file to write. Required, but with `--check`; it may be the `FILE` of `--append-to`, and is refused, with exit code 2, where it is `BILL.json`. [The output](#the-output) says the rest. |
| `qrbill` | `--language LANGUAGE` | The language of the slip's headings, that of the invoice: `de`, `fr`, `it`, `rm` or `en`. Required, but with `--check`. |
| `qrbill` | `--append-to FILE` | Puts an A4 page after the last of `FILE`, and the slip at its bottom. The viewer preferences of `FILE` stay as they are. |
| `qrbill` | `--page SIZE` | The page of a slip alone: `a4`, the default, the slip at its bottom, or `slip`, a page of the slip's own size, 210 by 105 mm, with no line around it. Either way the document asks a viewer to print it unscaled (`/PrintScaling /None`). Not with `--append-to`. |
| `qrbill` | `--perforated` | Leaves out the lines and the scissors of an A4 page, for paper perforated where they are. |
| `qrbill` | `--remove-broken-claims`, `--incremental`, `--allow-invalidating-signatures`, `--no-limits` | As for `stamp`, with `--append-to` only. |
| `outline` | `--no-limits` | As for every verb, and for `import` it also lifts the bounds of the JSON: 64 MiB, 1,000 levels, a million bookmarks and 65,536 characters a title. |
| `split` | `--by STRATEGY` | Where a part starts. Required. `count=N`: every `N` pages. `labels`: where the style or the prefix of the page labels changes. `outline`: at each page a top bookmark leads to; `outline=N`: at each a bookmark of level `N` leads to. `size=32MB`: before a part's file is longer than that — a number of bytes, or of `KB`, `MB` or `GB`, a thousand, a million and a billion bytes —; a page longer by itself makes a longer part, reported as `split.page-over-size`, and the exit code is 0. `blank`: after each page blank by its content, which is left out; the scan of a blank sheet is an image, and so [no such page](../../guides/splitting.md#split-a-batch-at-its-separators). `'ranges=1-3;4-z'`: a part for each [page selection](../page-selection.md), separated by semicolons; a backslash before a semicolon keeps it in a label or a title. |
| `split` | `-o`, `--output OUT` | The folder to write the parts in, made if missing; or a zip archive where `OUT` ends in `.zip`. Required, but with `--dry-run`. A file already there under a part's name, or the archive, is never replaced: nothing is written, and the exit code is 7. Where `OUT` is a pipe, a device or a descriptor, as [the output](#the-output) says, it is given the archive. A split that fails halfway leaves the parts already written in the folder, each whole, and no archive. Where the standard output alone cannot be written, with exit code 7 as well, the parts are there. |
| `split` | `--name PATTERN` | The parts' file names, without their extension, of `{index}`, `{title}` and `{label}`; `{index}-{title}` by default ([`FileNames`](../api/AdCodicem.Pdf.Documents.PdfSplitOptions.md#AdCodicem_Pdf_Documents_PdfSplitOptions_FileNames)). |
| `split` | `--front-matter PART` | Where the pages before the first bookmark go: `own`, the default, a part of their own, or `first`, the part of the first bookmark. With `--by outline` alone; refused with any other strategy. |
| `split` | `--keep-separators` | Keeps the blank pages: each opens the part that follows it, or ends the last. With `--by blank` alone; refused with any other strategy. |
| `split` | `--links POLICY` | What becomes of a link, a button or a bookmark that leads to a page of another part: `remote`, the default, opens that part's file, which is to stay beside its own under the name it has; `drop` removes it. Either is reported. |
| `split` | `--attachments PARTS` | Which parts carry the files attached to the document: `first`, the default, `every` or `none`. A file a page holds follows its page. A portfolio's members are attached to no part, which is reported: `unpack` makes pages of them. |
| `split` | `--keep-unused-resources` | Keeps the fonts, images and other resources the pages do not use, which each part otherwise leaves behind. |
| `split` | `--allow-invalidating-signatures` | Splits a certified document, which is otherwise refused with exit code 4. The parts of a signed one never carry its signatures, which is reported. |
| `split` | `--dry-run` | Shows the parts, and writes nothing. |
| `unpack` | `-o`, `--output OUT` | The file to write. Required, but with `--dry-run`; refused, with exit code 2, where it is `FILE`, which the volume does not hold whole. [The output](#the-output) says the rest. |
| `unpack` | `--title-field KEY` | The key of the portfolio's field that titles the bookmarks. Each member's description by default, or its file name. A key no field has is refused with exit code 2, naming the fields. |
| `unpack` | `--make-image-pages` | Makes pages of the images, which stay attached by default. |
| `unpack` | `--keep-cover-pages` | Keeps the portfolio's own pages, which are dropped by default, and reported. |
| `unpack` | `--refuse-signed-members` | Refuses, with exit code 4, a portfolio with a signed or certified member. By default its pages are carried without the signature, and the signed original is attached to the first of them. |
| `unpack` | `--dry-run` | Shows what each member becomes, and writes nothing. |
| `unpack` | `--no-limits` | As for every verb, and it also lifts the bounds of an unpacking: 10,000 members, 8 GiB of temporary files and 8 levels of nested portfolios. The JSON then nests as deep as the portfolios do, two levels for each, which its reader may bound; past 32 levels of members it is on one line. |

### Page actions and ranges

`PAGES` is a [page selection](../page-selection.md): pages from 1, `z` for the last, runs, labels, bookmarks, odd and even
pages, exclusions, the items separated by commas, as in `1-3,7,z`. A page named twice counts once; `select`, `move` and `insert`, where its place would
be ambiguous, refuse it.

| Action | What it does |
|---|---|
| `select` | Keeps the pages named, in the order named, and removes the others. |
| `remove` | Removes the pages named; removing every page is refused. |
| `rotate` | Turns the pages named by `--degrees`. |
| `move` | Moves the pages named, in the order named, before page `--to`. |
| `insert` | Inserts the pages of `--from` named, in the order named, before page `--to`, with what they bring, as [`PdfDocument.Pages`](../../guides/edit-pages.md#insert-pages-of-another-document) inserts them. |
| `insert-blank` | Inserts a blank page before each page named; the page count plus one adds one at the end. |

In `merge`, `IN:PAGES` takes the pages of `IN` that `PAGES` names, in that order, each once; an argument that names an
existing file as it stands is that whole file, so that a path holding a colon is read as a path; otherwise the longest path
before a colon that names an existing file is the file, and what follows is `PAGES`. Pages taken from an input leave behind
the resources they do not use ([Assemble documents](../../guides/assemble-documents.md)). The assembly reports
what it left out of each part — a catalog entry a copy of pages does not carry, a conformance claim that no longer
holds —, and what reading each part and writing the file raised — an index rebuilt, a value repaired, the version
raised —, each counted by code in the text and listed in the JSON, by part where it comes from one.

In `insert`, `PAGES` names pages of `--from`. The pages bring their outline, named destinations, form fields, logical
structure and attachments into the document, under the policies a merge applies by default — a name that collides renamed,
a signed file's pages carried unsigned —, and the save reports each as a merge does.

A removal drops every reference to the pages it takes out — links, outline destinations, named destinations, structure
content, form widgets — and reports each as an entry of the save's report: the text counts them by code, the JSON lists
them, with the codes [Assembly report codes](../assembly-report-codes.md) describes. A page tree an edit cannot change in
place ends with exit code 3, asking for `adpdf repair` first, with `--mode rebuild` where the default repair is not enough.

### Merge plan

`--plan PLAN` reads a JSON file that follows
[`adpdf-merge-plan-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-plan-1.json): the parts, each
a `file` with its [`PdfAssemblyPartOptions`](../api/AdCodicem.Pdf.Documents.PdfAssemblyPartOptions.md), and the
[`PdfAssemblyOptions`](../api/AdCodicem.Pdf.Documents.PdfAssemblyOptions.md) of the assembly, each member named as the
property is, in camel case, and an enumeration's member by its name in camel case. A member left out keeps the library's
default; `null` for `pageMode`, `pageLayout`, `viewerPreferences` or `openAction` keeps the base part's, the first unless
`basePart` names another by its index, counted from 0. `openAction` gives a `pageIndex`, `PdfDestination.Page`: a page of
the document written, counted from 0; a `fit` — `Fit` when left out —, written as PDF writes it; and the numbers that fit
takes, a number it does not take refused; an opening past
the last page, or a base past the last part, ends with exit code 2 before anything is written. `information` gives the
`PdfDocumentInformation` written, each member a text but `creationDate` and `modificationDate`, RFC 3339 dates and times
with their offset — `2026-12-18T09:00:00+01:00` —, never the clock's, a leap second, an offset beyond ±14:00 and a text XML
cannot hold refused with exit code 2;
`metadata` names the file of an XMP packet, found as a relative `file` is, 16 MiB at most; `null` for either keeps the base
part's. A packet file that cannot be read, that is empty, or that the library cannot edit, ends with exit code 3 naming
it. A part's `pages` are written as
after `IN:`. `pageOrder` is `sequential`, `collate`, `duplex`, or an object giving the `kind` with its `groupSize` or its
`reverseBacks`; a relative `file` is found from the plan's folder, or from the working directory for a plan piped in or read from standard input. `pageLabels` is `keep`, `continuous`, `perPart`, or the
ranges of an explicit plan, in the shape `adpdf info --json` gives a document's; a page mode, a layout and the viewer
preferences' names are written as PDF writes them; `printPageRange` holds `[first, last]` pairs counted from 1. The reader
and save options are the tool's, as without a plan, `allowInvalidatingSignatures` aside. What the parts' links to one another become is `--links`' to say, with a plan too. A plan is UTF-8, a byte order
mark ignored; it may be piped in, as `--plan <(jq …)`.

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-plan-1.json",
  "parts": [
    { "file": "contract.pdf", "title": "Contract", "labelPrefix": "C-" },
    { "file": "annexes.pdf", "pages": "1-4", "title": "Annexes", "labelPrefix": "A-" }
  ],
  "pageLabels": "perPart",
  "fieldCollisions": "nest",
  "viewerPreferences": { "displayDocTitle": true, "fitWindow": true }
}
```

A member the schema does not name, a member given twice, or a value it does not allow is refused with exit code 2, the
message naming the member, as `parts[1].outline`, and so are a string escaping a lone surrogate, which is no text, and
explicit `pageLabels` with a range past the last page merged, and a part's `pages` past its end, naming its file; a plan that cannot be read, or longer than 1 MB, ends with
exit code 3.

### Stamp plan

`stamp --plan PLAN` reads a JSON file that follows [`adpdf-stamp-plan-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-plan-1.json): its `marks`,
put in that order, a later one over an earlier one, and written by one save. Each names its `kind`:

- `stamp`, a [`PdfStamp`](../api/AdCodicem.Pdf.Documents.PdfStamp.md): its `elements`, one under the other, with its `place`, its
  `angle` and its `frame`. An element is of the kind `text`, `rule`, `image`, `page` or `barcode`. The last has a `barcode`, a
  [barcode specification](../barcode-specification.md); an image and a page have a `size`: `trueSize`,
  `fitPage`, or a `width` or a `height` in points;
- `headerFooter`, a [`PdfHeaderFooter`](../api/AdCodicem.Pdf.Documents.PdfHeaderFooter.md): the texts `left`, `center` and `right` of its
  `header` and its `footer`, with its margins and `skipFirstPage`;
- `exhibit`, a [`PdfExhibitStamp`](../api/AdCodicem.Pdf.Documents.PdfExhibitStamp.md), and its `pieces`, each with its `number`, and its `title`
  and its `pages` where it has them. It says its `lines`, or what `french` writes with a `firm` and a `date`. `pageNumbers`, `extent`, `separators`,
  `place` and `frame` say the rest. A separator is a page more: a mark later in the plan counts the pages with it.

Each has an `id`, `under`, an `opacity`, a `layer`, a `visibility`, `everywhereAlike`, `onlyWhenPrinted` or `onlyOnScreen`, and a `style`, which a line may change in part; the first two have `pages`, written as `--pages` takes them. A member left out keeps the library's default. A color is `"#RRGGBB"`, or a gray from 0, black, to 1, white.

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-plan-1.json",
  "marks": [
    {
      "kind": "stamp",
      "elements": [
        { "kind": "text", "text": "RECEIVED" },
        { "kind": "rule" },
        { "kind": "text", "text": "3 March 2027", "style": { "size": 9 } }
      ],
      "style": { "color": "#CC0000" },
      "frame": { "color": "#CC0000", "corners": "rounded" },
      "place": "topRight",
      "pages": "1"
    },
    { "kind": "headerFooter", "footer": { "center": "Page {page} / {pages}" } }
  ]
}
```

A relative `file` is found, and the plan is bounded and may be piped in, as for [the merge plan](#merge-plan). A member the schema does
not name, or that goes with another kind, and a value it does not allow, a number past 1,000,000 among them, are refused with exit code 2, the message naming the
mark and the member, as `marks[0].elements[2]`; so are two marks of one `id` on a page, since the second would replace the first.

### QR-bill

`qrbill BILL.json` reads a JSON file that follows [`adpdf-qrbill-bill-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-qrbill-bill-1.json), its values as the bill prints them:

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-qrbill-bill-1.json",
  "account": "CH44 3199 9123 0008 8901 2",
  "creditor": { "name": "Max Muster & Söhne", "street": "Musterstrasse", "buildingNumber": "123", "postalCode": "8000", "town": "Seldwyla", "country": "CH" },
  "amount": 1949.75,
  "currency": "CHF",
  "debtor": { "name": "Simon Muster", "street": "Musterstrasse", "buildingNumber": "1", "postalCode": "8000", "town": "Seldwyla", "country": "CH" },
  "reference": "21 00000 00003 13947 14300 09017",
  "message": "Order of 15 June 2020"
}
```

`billingInformation`, a string, and `alternativeSchemes`, a list of them, hold the rest of what a bill can say. A member left out is left blank, the amount and
the debtor as a field to fill in by hand, and the currency is then `CHF`. The amount is a number of 28 characters at most, without an exponent. The kind of the reference follows from its text: one that starts with a letter is a creditor reference, any other a QR
reference.

A file that is not such JSON — a member the schema does not name, given twice or null, a value of another kind — is refused with exit code 2, and one longer than 1 MB with exit code 3. A value the guidelines of the
QR-bill refuse, or one they need and do not find, is a fault, and every fault is given at once, with `--check` or without:

```
creditor.town: The town is blank. (4.2.2)
currency: The currency is neither CHF nor EUR. (4.2.2)
bill.json: 2 faults.
```

The length of the whole, which the code bounds, is counted once nothing else is wrong.

A bill with a fault is not drawn: the exit code is 1, the faults go to the standard error, and `OUT` is left as it was. A bill `--check` finds no fault in is always drawn.

### `bates` writes all or none

Every document is numbered and written under a hidden name, `.adpdf.` and random letters, beside its place; the files, and the map, take
their names once the last is whole. A document that cannot be read or numbered, or that has no page, leaves nothing behind, nor `DIR` where the run made it. Two inputs `DIR`'s file
system would hold as one file, `a.pdf` and `A.pdf` on some, are refused before any is read.

Giving several files their names is not one step for the system. Where one cannot take its name, because a folder was put there meanwhile say, those named
before it are taken back, the files `--overwrite` had replaced are put back, and the exit code is 7. A file replaced is kept under a hidden name
until every other has its own: it is never lost. Three cases leave something: a file that cannot be taken back, which the message names, with where
the file it replaced is; a standard output that cannot be written once every file is in its place, which ends with exit code 7 too, as for
`split`; and a run killed while it names the files, which leaves some named, and beside them the hidden files, those replaced
among them. A `MAP` that is a pipe or a device is written before the files take their names, and cannot be taken back.

### The order of `normalize`

Whatever the order they are given in, `normalize` makes its changes in this one, each on the pages the one before left: `--boxes`,
`--crop`, `--fold-user-unit`, `--flatten-rotation`, `--move-origin`, `--fit`. The first two come first since what they are given is in
the page's own units, those a viewer or `adpdf info` tells, which the next ones change. The origin is moved after the rotation is
flattened, so that the corner at the origin is the lower left one a reader sees. The size is last: it is the one the file has.

### Attachment actions

| Action | What it does |
|---|---|
| `list` | Lists the files, numbered from 1 in the order the document gives them — the embedded files' tree in its keys' order, then the catalog's `/AF`, then page by page —, each with its level, its name, its key, and what the document records of it. |
| `extract [N...]` | Writes the files numbered, in the order given, or every file, in the directory `-o` names. A file the document names without embedding it is skipped and said so. |
| `add PATH...` | Attaches the files, the name of each its file name. |
| `remove N...` | Removes the files numbered, as `list` numbers them in `FILE`. |

A file's name comes from the document's author and may be a path: `extract` writes it under its last segment only, every
character a file system refuses — a control character, `: * ? " < > |` — replaced by `_`, a device name of Windows such as
`CON` prefixed with `_`, cut to 240 bytes in UTF-8 with its extension, and `attachment-N` when nothing is left. Two files of
one name are written `name.ext` and `name~2.ext`. A file the directory holds already is never replaced: nothing is
extracted, with exit code 7. A file that does not decode whole is written as far as it decodes, and the reader's
diagnostic says where it stopped.

### Bookmarks as JSON

`outline FILE export` writes the bookmarks as [`outline-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/outline-1.json)
describes, which `outline FILE import` reads; [Edit bookmarks](../../guides/outlines.md#carry-it-as-json) says what the
format holds. Without `-o` the standard output is that JSON and nothing more, with `--json` or without, and the reader's
diagnostics go to the standard error. A document without bookmarks gives an outline without items; importing one removes
the bookmarks. An import replaces every bookmark, and reports by code what the JSON names without holding it, such as a
script.

### Annotations as JSON

`annotations FILE list --json` writes the annotations as [`annotations-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/annotations-1.json)
describes, alone on the standard output, the reader's diagnostics going to the standard error; without `--json`, it writes a line for each, the windows of
notes left out. `annotations FILE add` reads the same form, written by hand too:

```json
{
  "version": 1,
  "annotations": [
    {
      "page": 1,
      "type": "Highlight",
      "area": [72, 700, 300, 712],
      "by": "Me Martin",
      "saying": "To be checked against the annex",
      "at": "2027-03-03T10:30:00+01:00",
      "replies": [
        { "page": 1, "by": "Me Durand", "saying": "Checked" },
        { "page": 1, "by": "Me Durand", "state": "Accepted" }
      ]
    },
    { "page": 2, "type": "FreeText", "area": [72, 600, 300, 640], "saying": "Draft of 3 March" },
    { "page": 2, "type": "Link", "area": [72, 500, 300, 512], "target": { "uri": "https://example.com" } }
  ]
}
```

An annotation gives its `page`, counted from 1, its `type` and where it lies, an answer what it says or its `state`; everything else is optional, `version` and the `page` of an answer included, and
what it leaves out is as the library writes it by default.

| `type` | Where it lies | Its own members |
|---|---|---|
| `Highlight`, `Underline`, `StrikeOut`, `Squiggly` | `quads`, a piece of a line each, or `area` | |
| `Text`, a note | the upper left corner of `area` | `icon`, `open` |
| `Caret` | `area` | `paragraph` |
| `FreeText` | `area`; `textArea` and the first point of `callout` for a text that shows a place, whose line the library draws | `typewritten`, `calloutEnding` |
| `Square`, `Circle` | `area` | `lineWidth`, `fill` |
| `Line`, `PolyLine` | `points` | `lineWidth`, `endings`, `fill`; `captioned` and `leaders` for a `Line` |
| `Polygon` | `points` | `lineWidth`, `fill` |
| `Ink` | `strokes` | `lineWidth` |
| `Link` | `area` or `quads` | `target`: a `page` with its `fit`, a `destination`, a `file` or an `attachment` with either, or a `uri` |

- **What is not written is left out and said**, with its place in the file and the reason, and the exit code stays 0: an annotation of another type, such as a form field, a stamp or an attached file,
  of which the list lacks what it would take; one that lies nowhere, or is neither shown nor printed; a link that leads nowhere, to a page the document lacks, or runs an
  action; a member that says what the library does not write, such as `modified`, or the color of an answer; and, in a list made of a document, a color or a type the document does not give. Where nothing is left to write, no file is written and the exit code is 2.
- **What the schema does not let the file say is refused**, with exit code 2 and its place, as `annotations[3].color`, before the document is opened: a member no annotation has, or not one of
  its type, a value of another type, a date without its offset, an annotation without its `page` or its `type`, a list whose `isComplete` is `false`, which a limit of the reader cut. What an annotation that is left out, or an answer, says of where it lies is not looked into. Refused
  too are a page the document lacks, and a `name` one of the page's annotations has:
  a list that names its annotations is not added twice.
- **`object`, `appearance` and the `Popup` windows** are passed over: the document gives its own. A look a list does not say, such as the font of a free text, its size or its turn, or the dashes of a line, is the library's.

### Fonts

`fonts` lists every font that a page, a form XObject, a tiling pattern, an annotation's appearance or a Type 3 font's glyph
names, once each, by object number. The fonts of the interactive form's default resources, which draw nothing as the file
stands, are left out.

```
NAME                 TYPE              ENCODING  EMB SUB UNI  OBJECT     PROGRAM
Arial                TrueType          WinAnsi   no  no  no   138 0      -
MPONNK+Arial,Bold    TrueType          Builtin   yes yes no   141 0      TrueType, 1296 glyphs

2 fonts, 1 not embedded
```

| Column | What it says |
|---|---|
| `NAME` | The font's `/BaseFont`, or the `/FontName` of its descriptor for a font without one, as a Type 3 font; `[none]` where neither names it |
| `TYPE` | What the font is, in the words of `pdffonts`: by the program it embeds where it embeds one, whatever its dictionary says; `CID` before the type of a composite font; `(OT)` after one in an OpenType font; `unknown` where neither its program nor its dictionary says a type there is, and for a composite font that embeds a Type 1 program, which none can |
| `ENCODING` | The encoding the font's dictionary names: a predefined one, such as `WinAnsi` or `MacRoman`; `Custom`, with `/Differences`; `Builtin`, the font's own, where it names none, and where `pdffonts` writes the one it takes itself; for a composite font, its CMap's name |
| `EMB` | Whether the file holds the glyphs. A font that is not embedded is drawn with a font of the reader's own |
| `SUB` | Whether the name starts with a subset's tag |
| `UNI` | Whether the font has a `/ToUnicode` map |
| `OBJECT` | The font's object number and generation; for a font written in a resource dictionary, the object that holds it and the font's name there |
| `PROGRAM` | What the embedded program is, by its own bytes, and how many glyphs it says it holds, unless it is a Type 1 one; the lines under a font are what reading it met, under the [`font-program.*` codes](../diagnostics.md) among others |

A name of more than 256 characters is cut. The programs are read until their data, encoded and decoded, comes to
[`MaxContentCheckLength`](../reader-limits.md), 1 GB, which `--no-limits` lifts; those left are `unknown`, and `limit.content-check` says so.

A font that is not embedded does not change the exit code; `validate` reports it as `font.not-embedded`.

## The output

For `repair`, `pages`, `stamp`, the `--map` of `bates`, `normalize`, `impose`, `merge`, `collate`, `images`, `barcode`, `qrbill`, `outline`, `unpack`, the `add` and `remove` of `attachments`, `flatten`, the `add` and `remove` of `annotations` and the `remove` of `layers`:

- **A file** is written beside its final place and moved into it once whole, so that a failure leaves what was there as it
  was. Where `OUT` is a link, the file takes the place of the link, and what the link leads to stays as it is.
- **A file that exists** is refused, with exit code 2, unless `--overwrite` is given: a shell runs `merge -o *.pdf` with the
  first file it finds as `OUT`. The document a verb edits, a part of an assembly and the file `pages insert` takes pages
  from need no option: naming one after `-o` is an edit in place.
- **A named pipe, a character device or a descriptor**, such as `/dev/stdout`, `/dev/fd/3` or what a shell gives for
  `>(command)`, is written into, and `--overwrite` is not asked. The document goes out as it is made: a run that fails
  midway leaves the reader with the start of one, and only the exit code says so. Opening a named pipe waits for its reader,
  and a reader that leaves before the end ends the run with exit code 7. A block device is refused, with exit code 2.
  An empty file you may not write cannot be told from a pipe: it is refused, with exit code 7, `--overwrite` or not.
- **The standard output**, named so, holds the document alone: what the verb reports, `--json` included, goes to the
  standard error. In a pipeline, the shell gives the last command's exit code unless `set -o pipefail` is on.

Windows names its pipes and devices otherwise, `\\.\pipe\name` or `NUL`: they are refused, and nothing is written.

## Exit codes

One table for every verb. A later verb uses it and never gives a code a second meaning.

| Code | Meaning |
|---|---|
| 0 | The verb did what it was asked, and found nothing at error severity. |
| 1 | Findings at error severity: `validate` found one; `repair` left one it counts as a fault — one only a rebuild repairs, one that cannot be restored; `qrbill` found a fault in the bill. |
| 2 | Usage: an unknown verb or option, a missing or empty argument, a value outside its set, an output that names a folder, a block device, a file that exists without `--overwrite`, or, whatever the options, a file `images`, `stamp`, `qrbill`, `outline`, `split`, `unpack`, `annotations add` or `attachments add` reads and would destroy, the plan of `stamp`, the bill of `qrbill`, or the plan of `merge` or the packet it names, or JSON `outline import` is given that is no outline, leads to a page the document lacks, or passes a bound on its levels, items or titles, which `--no-limits` lifts, or a list `annotations add` is given that does not follow its schema, passes the bound on its annotations or gives nothing that is written, or a name no layer has. |
| 3 | The input could not be read: missing, not a PDF the reader can open, encrypted where the verb needs to decrypt it (`repair`, `pages`, `stamp`, `bates`, `normalize`, `impose`, `merge`, `collate`, `split`, `unpack`, `qrbill`, `outline`, `annotations`, `flatten`, `layers` and `attachments`, until M16), a page tree `pages`, `stamp`, `bates`, `annotations`, `flatten`, `qrbill` or `normalize` cannot edit in place or a catalog `attachments`, `annotations`, `flatten`, `layers` and `outline` cannot, an edit `pages`, `attachments` or `outline`, or a conservative `repair`, cannot number its objects in — the input naming the last number there is —, a part `merge` or the file `pages insert` takes from finds no page in, pages of that file no copy can take — one page object its tree lists twice, named twice, or a value nesting past what the document reads back —, a file to attach that does not exist, a document `stamp`, `annotations add`, `annotations remove`, `flatten`, `bates`, `normalize`, `impose`, `qrbill` or `split` is given that has no page, a file `images` or `stamp --image` is given that is no image it reads or is damaged, a document `unpack` is given that is no portfolio, JSON to import or a list of annotations that is missing or longer than its bound, or a file that reaches one of the reader's guards where the library cannot go on past it — a write that would lose what the guard cut —, which `--no-limits` lifts. |
| 4 | Refused by policy: a repair, a page edit, a mark, a slip of `qrbill`, a change of `normalize`, an attachment edit, an import of bookmarks, an annotation added, removed or drawn, or the removal of a layer, that would void a signature, or a merge, a collation, a split, an imposition or an insertion of a certified file's pages, without `--allow-invalidating-signatures`; or an attachment, or a removal, that would break the document's PDF/A claim; or a mark, an annotation or a slip that would break its PDF/A or PDF/UA claim, without `--remove-broken-claims`; or one that would replace another, with `--refuse-replacement`; or an image that must be encoded otherwise, with `--no-rewrites`; or a signed member of a portfolio, with `--refuse-signed-members`. |
| 5 | Undecided: nothing failed, and a verdict waits for a person, for missing material or for a check that could not run: `layers remove` or `flatten --layers` found a page it could not read, and left a layer in the file. |
| 6 | Done at a lower level than asked, as the caller allowed. No verb answers it yet. |
| 7 | The output, a file, a pipe, a device or the standard output, could not be written whole, or `unpack` could not write a member to the temporary folder. |

## JSON

Every JSON document names its schema under `$schema`. Within a schema's version, members may be added — `info` gains the
form fields and the conformance claims when the library reads them through a public API —, never removed or given another
meaning: a reader ignores what it does not know. Each document ends with a line feed.

| Verb | Schema |
|---|---|
| `info` | [`adpdf-info-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-info-1.json) |
| `validate` | [`validation-report-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/validation-report-1.json), what `PdfValidationReport.WriteJson` writes ([Validation](../validation.md)) |
| `repair` | [`adpdf-repair-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-repair-1.json), the [`PdfRepairReport`](../api/AdCodicem.Pdf.Repair.PdfRepairReport.md) |
| `merge` | [`adpdf-merge-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-merge-1.json): each part's page counts, the file's size and the assembly's [`PdfOperationReport`](../api/AdCodicem.Pdf.Documents.PdfOperationReport.md), its entries under `report`, its diagnostics — what reading each part raised, then what the write did — under `diagnostics`, and those past what a record keeps counted under `suppressedDiagnostics` |
| `collate` | [`adpdf-collate-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-collate-1.json): the order, as a merge plan's `pageOrder` writes it, then what `merge` writes |
| `fonts` | [`adpdf-fonts-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-fonts-1.json): each font as the text lists it, the object of the program it embeds, its format, its `glyphs` and what reading it met, then how many are not embedded and what the reader met |
| `images` | [`adpdf-images-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-images-1.json): each image and the pages it gives, then the pages, the file's size and the report, as `merge` writes them |
| `qrbill` | [`adpdf-qrbill-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-qrbill-1.json): the faults of the bill, each with its member, its message and its section, empty where there is none; once a slip is drawn, its page, the file's size and the report, and with `--append-to` the save as `stamp` writes it |
| `outline` | [`adpdf-outline-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-outline-1.json): how many bookmarks were exported to a file or imported and how deep they nest, the file's size and, for an import, the save's numbers and its report |
| `split` | [`adpdf-split-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-split-1.json): the strategy, then each part's file name, title and pages, counted from 1, with its size and its report once written, and the plan's own report; `dryRun` says whether nothing was written |
| `unpack` | [`adpdf-unpack-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-unpack-1.json): what each member becomes — `pages`, `portfolio`, whose own members it nests, or `attached`, with the reason —, the pages, then the file's size and the report, as `merge` writes them, but with `--dry-run` |
| `stamp` | [`adpdf-stamp-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-stamp-1.json): each mark, by its kind and its identifier, how many pages it was put on, and where each piece of an exhibit now is, or, with `--as-annotation`, the author and how many pages have the stamp, or, with `--remove`, the mark taken out, the save's numbers and its [`PdfOperationReport`](../api/AdCodicem.Pdf.Documents.PdfOperationReport.md), whose `stamp.*` codes [Page content and geometry report codes](../stamp-report-codes.md) describes |
| `bates` | [`adpdf-bates-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-bates-1.json): each document's file, its first and last numbers, its save's numbers and its report, then the number that follows |
| `barcode` | [`adpdf-barcode-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-barcode-1.json): the symbology, the code's width and height in points, then the file's size and the report, as `merge` writes them |
| `normalize` | [`adpdf-normalize-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-normalize-1.json): the changes, in the order they were made, how many pages were named, the save's numbers and its report |
| `impose` | [`adpdf-impose-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-impose-1.json): each sheet, its size and the pages on it, then the file's size and the report, as `merge` writes them |
| `attachments` | [`adpdf-attachments-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-attachments-1.json): the files listed, written out or edited, and for an edit the save's numbers and its [`PdfOperationReport`](../api/AdCodicem.Pdf.Documents.PdfOperationReport.md) |
| `annotations` | `list`: [`annotations-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/annotations-1.json), what `PdfDocument.Annotations.WriteJson` writes. `add`: [`adpdf-annotations-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-annotations-1.json): how many annotations and replies were added, what was left out, each with its place and the reason, the save's numbers and its report. `remove`: the same schema, with how many annotations were taken out, windows and answers counted |
| `flatten` | [`adpdf-flatten-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-flatten-1.json): how many annotations were drawn, how many layers there were before and after with `--layers`, the save's numbers and its report |
| `layers` | [`adpdf-layers-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-layers-1.json): each layer with whether it is shown, printed, exported and locked; or how many of the name were removed and how many stayed hidden, the save's numbers and its report |
| `pages` | [`adpdf-pages-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-pages-1.json): the edit, the save's numbers and its [`PdfOperationReport`](../api/AdCodicem.Pdf.Documents.PdfOperationReport.md) |

An enumeration's member is written by its name in camel case: `PdfRepairRemedyKind.RebuildIndex` is `rebuildIndex`,
`PdfSignatureCoverage.WholeFile` is `wholeFile`.

`adpdf info --json` on a signed contract of the corpus, `documents/signed/pyhanko-contract-fr-signed.pdf`:

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-info-1.json",
  "version": "1.7",
  "encrypted": false,
  "objects": 74,
  "metadata": {
    "title": "Contrat de prestation de services",
    "creator": "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/141.0.0.0 Safari/537.36",
    "producer": "Skia/PDF m141; pyHanko 0.38.2",
    "creationDate": "D:20260913125214+00'00'",
    "modDate": "D:20260302100000Z"
  },
  "pages": 2,
  "outline": {
    "count": 0,
    "depth": 0
  },
  "attachments": {
    "count": 0,
    "associated": 0
  },
  "revisions": {
    "count": 2,
    "reliable": true,
    "trailingBytes": 0
  },
  "signatures": [
    {
      "kind": "approval",
      "field": "Signature1",
      "subFilter": "adbe.pkcs7.detached",
      "coverage": "wholeFile",
      "revision": 1,
      "signingTime": "D:20260302100000Z"
    }
  ],
  "reader": {
    "repaired": false,
    "diagnostics": []
  }
}
```
