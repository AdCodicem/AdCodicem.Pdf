---
title: Pass a document to another program
description: Send the PDF adpdf writes into a pipe with -o /dev/stdout, and have the pipeline fail when it does.
---

# Pass a document to another program

```bash
set -o pipefail
adpdf merge -o /dev/stdout cover.pdf contract.pdf | gpg --encrypt --recipient archive > case-file.pdf.gpg
```

Named after `-o`, the standard output holds the document alone, and what the verb reports goes to the standard error. A run
that fails midway has already sent the start of a document: `pipefail` has the pipeline fail with it. [The output](../../reference/tool/index.md#the-output) says what else `-o` takes.
