---
title: List the revisions of a document
description: Tell how many times a document was saved, where each revision ends, and whether bytes follow the last one.
---

# List the revisions of a document

This guide shows how to list the revisions of a document you received — the original file and each incremental update
appended to it —, where each one ends, and what lies past the newest. It assumes you can open a document; if not, start
with the [tutorial](../tutorials/first-steps.md).

## List the revisions

```csharp
using AdCodicem.Pdf.Documents;

using var document = PdfDocument.Open("signed-contract.pdf");
var history = document.GetRevisions();

foreach (var revision in history.Revisions)
{
    // Index 0 is the original file; End is where the revision's bytes stop in the file, past its %%EOF.
    Console.WriteLine($"Revision {revision.Index}: ends at {revision.End?.ToString() ?? "unknown"}, {revision.Sections.Count} section(s)");
}
```

The first call reads a small window after each revision's last cross-reference section; the result is kept, and later
calls return it at once. A long history can be followed and canceled:

```csharp
var history = document.GetRevisions(new Progress<PdfProgress>(p => Console.WriteLine($"{p.Completed} sections read")), cancellationToken);
```

## Check that the history can be relied on

```csharp
if (!history.IsReliable)
{
    // The index was rebuilt as the document opened, the chain loops, a section is missing, or a limit ended the chain:
    // the revisions past that point are unknown, or the reader's reconstruction.
}

if (history.TrailingBytes > 0)
{
    // Bytes follow the newest revision — junk after %%EOF, or an update the file's chain does not reach.
}
```

A revision whose `End` is null has no end the reader could find: a `revision.end-not-found` entry in the document's
`Diagnostics` says so where its section was read and no `%%EOF` followed; a missing section has none. One
`revision.trailing-bytes` entry is there when bytes follow the newest revision.
[Diagnostics](../reference/diagnostics.md) lists both; `PdfRevisionHistory` and `PdfRevision` are in the
[API reference](../reference/api/AdCodicem.Pdf.Documents.PdfRevisionHistory.md).
