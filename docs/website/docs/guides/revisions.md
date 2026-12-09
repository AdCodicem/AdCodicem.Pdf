---
title: List, open, extract and compare the revisions of a document
description: Tell how many times a document was saved, where each revision ends, open the document as it was at one of them, copy that revision out, see what changed between two, and read what each signature covers and what changed after it.
---

# List, open, extract and compare the revisions of a document

This guide shows how to list the revisions of a document you received — the original file and each incremental update
appended to it —, where each one ends, and what lies past the newest. It assumes you can open a document; if not, start
with the [tutorial](../tutorials/first-steps.md). [Revisions and signatures](../concepts/revisions-and-signatures.md)
explains what a revision is and how the library finds where each one ends.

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

## Open the document as it was at a revision

```csharp
var first = history.Revisions[0];

using (var original = first.Open())
{
    // A read-only PdfDocument over the bytes up to the revision's end: what the file held before any update.
    Console.WriteLine(original.IsReadOnly); // True
}
```

The view reads lazily, nothing past the revision's end, and shares the document's source: dispose of the view when you
are done, and keep the document open while you use it. `SetObject`, `AddObject`, `RemoveObject` and `SetInfo` throw on
it.

## Copy a revision out

```csharp
using var output = File.Create("as-signed.pdf");
first.CopyTo(output); // the file's first End bytes, verbatim: a PDF of its own
```

`Open` and `CopyTo` throw `InvalidOperationException` for a revision whose `End` is null.

## See what changed between two revisions

```csharp
var diff = history.Compare(history.Revisions[0], history.Revisions[^1]);

foreach (var id in diff.Changed)
{
    // An object a later save redefined to something else: diff.Added, diff.RewrittenUnchanged and diff.Freed list the rest.
    Console.WriteLine($"{id.Number} {id.Generation} changed");
}
```

An object rewritten identical, or recompressed to the same data, is in `RewrittenUnchanged`, not `Changed`; object
streams and cross-reference streams are never listed, their objects are. `diff.IsEmpty` is true for an update that
changes nothing. The comparison reports its progress under `PdfProgressStage.Comparing` and takes a cancellation token.

## List the signatures and what each covers

```csharp
foreach (var signature in document.GetSignatures())
{
    // Who signed is cryptography; what is covered is not: the field, the kind, the bytes covered and the revision closed.
    Console.WriteLine($"{signature.FieldName}: {signature.Kind}, {signature.Coverage}, closes revision {signature.Revision?.ToString() ?? "none"}");
}
```

`Coverage` is `WholeFile` when the signature covers everything but its own `/Contents`, and `WholeRevision` when later
revisions follow, which it does not cover — see what they changed below. `Partial`, `Malformed` and `Placeholder` are a
signature that does not cover what a reader shows, does not follow the specification, or was never made; `Undecidable`
one whose revision cannot be placed. `ByteRange` gives the range's first 64 integers as written and `ByteRangeCount` how
many it writes; `Contents` is where the signature value lies in the file, null when it could not be located.

What each signature allows after it is in `Permissions`:

```csharp
var permissions = signature.Permissions;

if (permissions.DocMdp is { } level)
{
    // A certification: 1, nothing but a security store and document time stamps; 2, form filling and signing too; 3, annotations too.
}

if (permissions.FieldLock is { } locked)
{
    // The fields the signature locks: All, or the names Include lists or Exclude leaves out.
    Console.WriteLine($"{locked.Action}: {string.Join(", ", locked.Fields)}");
}
```

The list is kept for the next call; the first call reports its progress under `PdfProgressStage.Enumerating` and takes a
cancellation token. Nothing here is cryptographic: a covered signature may still be invalid.

## See what changed after a signature

```csharp
var signature = document.GetSignatures()[0];
var changes = document.ClassifyChanges(signature);

Console.WriteLine(changes.Verdict); // Intact, AllowedChanges, ForbiddenChanges or NotAnalyzed

foreach (var change in changes.Changes)
{
    // Each object a later revision added, defined again or freed, its class, and the permission it breaks, if any.
    Console.WriteLine($"{change.Id} {change.Kind} {change.Class} {change.BrokenPermission} {change.FieldName}");
}
```

`ForbiddenChanges` means a change breaks the certification's DocMDP permission or a field lock the signed revision
declares; an approval signature that declares neither allows every change, and still lists each `Other` one. When the
verdict is `NotAnalyzed`, `changes.NotAnalyzedReason` says why: an encrypted document, an unreliable history, an
undecidable coverage, or a signature that closes no revision. The result is kept for the next call on the same signature;
progress is reported under `PdfProgressStage.Comparing`, and a cancellation token is taken.
[Revisions and signatures](../concepts/revisions-and-signatures.md) explains the classes and the permissions.

## When an end is unknown

A revision whose `End` is null has no end the reader could find: a `revision.end-not-found` entry in the document's
`Diagnostics` says so where its section was read and no `%%EOF` followed; a missing section has none. One
`revision.trailing-bytes` entry is there when bytes follow the newest revision.
[Diagnostics](../reference/diagnostics.md) lists both; `PdfRevisionHistory` and `PdfRevision` are in the
[API reference](../reference/api/AdCodicem.Pdf.Documents.PdfRevisionHistory.md).
