---
title: Remove or flatten annotations from the command line
description: Take the comments of a PDF out with adpdf annotations remove, or draw them into the pages with adpdf flatten, all of them or those of a kind, an author or some pages.
---

# Remove or flatten annotations from the command line

Before a reviewed document goes out, take its comments away:

```bash
adpdf annotations reviewed.pdf remove -o final.pdf
```

Links and form fields stay. Take some of them only, by kind, by author, by page or by the day they were last changed:

```bash
adpdf annotations reviewed.pdf remove --type Highlight --type Text --by "Me Durand" --before 2026-12-18 -o final.pdf
```

The answers to a comment go with it, whoever wrote them, and so does the window that shows its text: the count includes them. A list, `adpdf annotations reviewed.pdf list`, says what there is.

To keep what the comments and stamps look like, but as part of the pages, draw them there:

```bash
adpdf flatten reviewed.pdf -o final.pdf
adpdf flatten reviewed.pdf --type Stamp --as printed -o final.pdf
```

A note keeps its icon and loses its text. `--as printed` draws those a printer shows, `--as shown` those a screen shows, and leaves the others as they are. Add `--layers` to flatten the
document's layers as well: what they show becomes ordinary content, and what they hide leaves the file. The exit code is 5 where a layer had to stay, because a page could not be read.

Do not add `--incremental` to a file you are about to send: an incremental update keeps the comments in the file. On a signed file, a full rewrite is refused unless you add
`--allow-invalidating-signatures`.

[Remove annotations](../remove-annotations.md) and [Flatten annotations](../flattening.md) do the same from code.
