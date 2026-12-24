---
title: Split a file from the command line
description: Split a PDF by page count, page labels, bookmarks, file size, blank pages or ranges with adpdf split, in a folder or a zip archive.
---

# Split a file from the command line

```bash
adpdf split case-file.pdf --by 'ranges=1-8;9-20;21-z' --dry-run
adpdf split case-file.pdf --by 'ranges=1-8;9-20;21-z' -o exhibits
adpdf split case-file.pdf --by outline -o chapters
adpdf split statements.pdf --by count=2 -o statements.zip --name 'statement-{index}'
adpdf split batch.pdf --by blank -o documents
```

`--dry-run` shows the parts, their names and their pages, and writes nothing. `-o` names a folder, or a zip archive where it
ends in `.zip`; no file already there is replaced. `--by outline` starts a part at each top
bookmark, `--by labels` where the page numbering changes its style or its prefix, and `--by size=10MB` before a part is
longer than a portal takes; a page longer by itself is in a longer part, which the text says. `--by blank` starts one after each
blank page, and leaves that page out unless you add `--keep-separators`. Keep the parts together, under their
names: a link from one to another finds it by its name; `--links drop` removes such links. Fonts and images a part's pages do not use are left out of it; `--keep-unused-resources`
keeps them. [Split a document](../splitting.md) says what each part carries.
