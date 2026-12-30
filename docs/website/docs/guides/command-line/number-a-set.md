---
title: Number a set of documents from the command line
description: Give every page of a set of PDF files a Bates number with adpdf bates, with a map of which file has which numbers.
---

# Number a set of documents from the command line

```bash
adpdf bates production/*.pdf -o numbered --prefix ABC --digits 6 --map numbered.json
```

The first page of the first file is `ABC000001`, and each file goes on where the one before ends. The files are numbered in the order given,
which for `*.pdf` is the shell's; each is written under its own name in `numbered`, and `numbered.json` says which numbers it has.

The last line says where the next set starts. Give it to `--start`:

```bash
adpdf bates more/*.pdf -o numbered-more --prefix ABC --digits 6 --start 4712 --map numbered-more.json
```

- `--labels` makes the numbers the pages' labels, so that a reader shows them and goes to `ABC000123` when asked.
- `--position top-right` puts them elsewhere than at the bottom right.
- `--barcode code128` puts each number in a code over its text, for a scanner to sort the pages by.
- **A signed file** among them: `--incremental` leaves its signed revision as it is.

If one file cannot be read or numbered, none is written: correct it, or leave it out, and run again. [The
reference](../../reference/tool/index.md#bates-writes-all-or-none) says what a failure can leave. Numbering a numbered file again replaces its numbers;
`adpdf stamp FILE -o OUT --remove bates` takes them out.

[Number a set of documents](../exhibits-and-bates-numbers.md) does the same from code.
