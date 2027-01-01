---
title: List and add notes from the command line
description: List the comments of a PDF with adpdf annotations, as text or as JSON, and add them to another copy of the document.
---

# List and add notes from the command line

```bash
adpdf annotations reviewed.pdf list
```

Each annotation takes a line: its page, its kind, who wrote it and what it says. With `--json`, the list is one a program reads, `jq` for one:

```bash
adpdf annotations reviewed.pdf list --json | jq -r '.annotations[] | recurse(.replies[]?) | select(.by == "Me Martin") | .saying // empty'
```

An answer is under the comment it answers, hence `recurse`.

`add` writes such a list on a document. To carry the notes of a reviewer to a clean copy, keep those you want and add them:

```bash
adpdf annotations reviewed.pdf list --json \
  | jq '.annotations |= map(select(.type != "Link"))' > notes.json
adpdf annotations clean.pdf add notes.json -o annotated.pdf
```

The links are left out here because the clean copy has them already. What is not written, such as the stamp of a reviewer, is said with the reason. A free text is written anew in black 12-point
Helvetica, upright, and a dashed line without its dashes: the list does not say how they looked.

A list can be written by hand too: [Annotations as JSON](../../reference/tool/index.md#annotations-as-json) has an example and the members of each kind. On a signed
file, add `--incremental` to keep the signatures. To put a stamp a reviewer can move, use
[`adpdf stamp --as-annotation`](../../reference/tool/index.md#options).
