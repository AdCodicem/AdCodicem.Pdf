---
title: Edit bookmarks from the command line
description: Export the bookmarks of a PDF as JSON with adpdf outline, edit them, and import them again.
---

# Edit bookmarks from the command line

```bash
adpdf outline report.pdf export -o bookmarks.json
adpdf outline report.pdf import bookmarks.json -o report.pdf
```

`export` writes the bookmarks as JSON, to edit by hand or in a program, and `import` replaces the document's by those of
such a file; a page counts from 1. Without `-o`, `export` writes to the standard output, for `jq`:

```bash
adpdf outline report.pdf export | jq -r '.items[].title'
```

[Edit bookmarks](../outlines.md#carry-it-as-json) describes the format. On a signed file, add `--incremental` to `import` to
keep the signatures.
