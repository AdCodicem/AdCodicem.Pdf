---
title: Use the command-line tool
description: What adpdf, the command-line tool, does with a PDF today, a guide for each task.
---

# Use the command-line tool

[Install the tool](installing-the-tool.md) first; `adpdf --version` says it is there. Then take the guide of your task:

| Task | Verb |
|---|---|
| [Check a received file](command-line/check-a-received-file.md) | `info`, `validate` |
| [Repair a file](command-line/repair-a-file.md) | `repair` |
| [Edit pages](command-line/edit-pages.md) | `pages` |
| [Stamp pages](command-line/stamp-pages.md) | `stamp` |
| [Stamp exhibits](command-line/stamp-exhibits.md) | `stamp` |
| [Number a set of documents](command-line/number-a-set.md) | `bates` |
| [Draw a barcode](command-line/draw-a-barcode.md) | `barcode` |
| [Fit pages to a size](command-line/normalize-pages.md) | `normalize`, `impose` |
| [Merge files](command-line/merge-files.md) | `merge` |
| [Put the two sides of a scan together](command-line/collate-a-scan.md) | `collate` |
| [Make a PDF of images](command-line/make-a-pdf-of-images.md) | `images` |
| [Draw a QR-bill](command-line/draw-a-qr-bill.md) | `qrbill` |
| [Split a file](command-line/split-a-file.md) | `split` |
| [Unpack a portfolio](command-line/unpack-a-portfolio.md) | `unpack` |
| [Edit bookmarks](command-line/edit-bookmarks.md) | `outline` |
| [Take out or attach files](command-line/attach-files.md) | `attachments` |
| [List and add notes](command-line/carry-notes.md) | `annotations` |
| [Remove or flatten annotations](command-line/flatten-annotations.md) | `annotations`, `flatten` |
| [Remove a layer](command-line/remove-a-layer.md) | `layers` |
| [Pass a document to another program](command-line/pipe-a-document.md) | `-o /dev/stdout` |

A verb that writes one file refuses one that exists unless you add `--overwrite`, but for the document it edits; `split` replaces
none. [The adpdf
command](../reference/tool/index.md) lists every option, exit code and schema.
