---
title: Make a PDF of images from the command line
description: Make a PDF of photographs and scans with adpdf images, and leave out their location and date.
---

# Make a PDF of images from the command line

```bash
adpdf images -o case-photos.pdf front.jpg rear.jpg plate.png
adpdf images -o case-photos.pdf --size a4 --margin 36 --strip-metadata front.jpg rear.jpg plate.png
```

Each image is a page, and each frame of a TIFF file one, at its true size up to an A4 sheet; `--size` gives every page one size instead. The image files' own
data goes in the document, metadata included: **a photograph's location stays in the PDF file unless you add
`--strip-metadata`**. The text counts by code what was assumed or changed, such as a resolution no file states, for which
`--resolution` gives yours.
