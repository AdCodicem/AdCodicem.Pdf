---
title: Unpack a portfolio from the command line
description: Make one document of the files of a PDF portfolio with adpdf unpack.
---

# Unpack a portfolio from the command line

```bash
adpdf unpack received.pdf --dry-run
adpdf unpack received.pdf -o volume.pdf
```

A portfolio carries files and shows a page asking for a recent reader. `unpack` makes one document of its PDF members, a
bookmark for each; the others stay attached to it, and the text says why. A signed member's pages lose its signature, so its
original is attached to them: keep the portfolio received as well. [Unpack a portfolio](../portfolios.md) describes the volume.
