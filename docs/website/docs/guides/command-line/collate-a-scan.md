---
title: Put the two sides of a scan together
description: Interleave the fronts and the backs a one-sided scanner gives in two files, with adpdf collate.
---

# Put the two sides of a scan together

```bash
adpdf collate -o scan.pdf fronts.pdf backs.pdf --by duplex
```

A scanner without a duplex feeder gives the fronts in one file and, the stack turned over, the backs in another, from the
last sheet to the first: `--by duplex` puts each back after its front. Add `=in-order` where the backs follow the order of
the sheets. Without `--by`, a page of each part is taken in turn, and `--by pages=2` takes two. To set the other options of
an assembly as well, give a plan with a `pageOrder` to `merge`.
