---
title: Repair a file from the command line
description: Repair a damaged PDF with adpdf repair, keeping its original bytes or writing it anew.
---

# Repair a file from the command line

```bash
adpdf repair received.pdf -o repaired.pdf
```

The default is a conservative repair: the original bytes are kept and the remedies appended as an incremental update, so
that a signature over the original stays valid. `--mode rebuild` writes the file anew instead; on a signed file it is
refused with code 4 unless `--allow-invalidating-signatures` says the signature may go, and the refusal names the
conservative repair first. The output may be the input: it is replaced only once the repair is written whole. Any other
file that exists is refused, for this verb and the others that write one file, unless you add `--overwrite`.

The text lists the remedies applied, the findings left alone and why, and what was lost. `--json` gives the same
report for a program; [Repair a damaged document](../repairing-a-document.md) explains each part of it.
