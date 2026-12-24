---
title: Take out or attach files from the command line
description: List, extract, add and remove the files a PDF carries with adpdf attachments, a Factur-X invoice's XML among them.
---

# Take out or attach files from the command line

```bash
adpdf attachments invoice.pdf list
adpdf attachments invoice.pdf extract -o invoice-files
adpdf attachments invoice.pdf add factur-x.xml --mime text/xml --relationship Alternative -o invoice.pdf
adpdf attachments invoice.pdf remove 2 -o invoice.pdf
```

`list` numbers the files the document carries — the document's, a page's, an annotation's —; `extract` and `remove`
take those numbers, `extract` every file without one. A file is written out under the last segment of its name, made safe
for the file system, and never over a file that exists. `--relationship` associates an attached file with the document,
as a Factur-X invoice's XML must be; `--page N` attaches it to a page instead. On a signed file, add `--incremental` to
keep the signatures; [The adpdf command](../../reference/tool/index.md) lists every option.
