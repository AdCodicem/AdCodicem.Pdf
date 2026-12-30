---
title: Fit pages to a size from the command line
description: Bring the pages of a PDF to A4, crop them or write them upright with adpdf normalize, and put several on a sheet with adpdf impose.
---

# Fit pages to a size from the command line

Bring every page to A4, with a margin of 20 points, pages of any size and rotation:

```bash
adpdf normalize received.pdf -o a4.pdf --flatten-rotation --fit a4 --margins 20
```

Links, form fields and annotations follow what they are on. Add `--scale only-shrink` to leave the pages smaller than A4 at their own
scale.

Cut 30 points off the top of the first page, as its reader sees it:

```bash
adpdf normalize scan.pdf -o cropped.pdf --crop 0,30,0,0 --pages 1
```

A crop hides, and removes nothing: what is cut stays in the file.

To print two pages on each sheet, or a booklet to fold:

```bash
adpdf impose report.pdf -o two-up.pdf --grid 2x1 --sheet 842x595 --margins 20 --spacing 10
adpdf impose report.pdf -o booklet.pdf --booklet --sheet 842x595
```

`842x595` is A4 lying, on which two pages standing side by side fill the sheet. `a4` is A4 standing: two pages side by side are half
as large there.

[Crop and fit pages](../crop-and-fit-pages.md) and [Put several pages on a sheet](../page-geometry.md) do the same from code; [the
reference](../../reference/tool/index.md#the-order-of-normalize) says in which order `normalize` makes its changes.
