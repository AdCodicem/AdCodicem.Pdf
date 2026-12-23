---
title: Repair a damaged document
description: Plan the repair of a received PDF, read and narrow the plan, apply it conservatively or as a rebuild, read what was changed and what was lost, and repair a signed document without breaking its signatures.
---

# Repair a damaged document

This guide shows how to repair a PDF you received damaged — a file cut short, an index whose offsets are wrong, a stream
whose length lies — and how to read what the repair changed and what was lost. [Repair](../concepts/repair.md) explains the
model behind the calls; the API reference of
[`AdCodicem.Pdf.Repair`](../reference/api/AdCodicem.Pdf.Repair.IPdfRepairer.md) describes each type.

## Plan the repair

Create one repairer and keep it: it holds nothing but its options, so a single instance serves every thread. Open the
document and analyze it. Analyzing writes nothing:

```csharp
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Repair;

var repairer = new PdfRepairer();

using var document = new PdfReader().Open("received.pdf");
var plan = repairer.Analyze(document);

if (plan.IsEmpty)
{
    // Nothing to repair: a conservative repair would write the file as it is.
}
```

With ASP.NET Core, register it once and depend on the interface, which a test can substitute:

```csharp
builder.Services.AddSingleton<IPdfRepairer>(new PdfRepairer());
```

## Read the plan

Each remedy names the finding that justifies it, what it will change, and what it will lose. Each finding the plan leaves
alone comes with its reason:

```csharp
foreach (var remedy in plan.Remedies)
{
    Console.WriteLine(remedy);              // RebuildIndex for xref.section-shifted at …: …
    if (remedy.LossDescription is { } loss)
    {
        Console.WriteLine($"  loses: {loss}");
    }
}

foreach (var exclusion in plan.LeftAlone)
{
    Console.WriteLine(exclusion);           // font.not-embedded at … left alone: OutOfScope
}
```

The findings themselves are in `plan.Validation`, the structural profile's report
([Validate a document before accepting it](validate-a-received-document.md)). Filter on `remedy.Kind` and on
`finding.RuleId`, never on the descriptions, which are written for people and may be reworded.

## Leave a remedy out

To refuse a remedy, take it out of the plan. `Without` gives a new plan, and the finding is then reported as left alone
at your request:

```csharp
foreach (var remedy in plan.Remedies)
{
    if (remedy.Kind == PdfRepairRemedyKind.ReattachPage)
    {
        plan = plan.Without(remedy);
        break;
    }
}
```

Some remedies are one act and go out together: writing the index again goes with its trailer's `/Size`, `/Root` and
`/ID`, and deriving the page tree again goes with every node and with the pages it would attach. Read `plan.Remedies`
again after `Without` to see what is left. Take each remedy from the plan you are narrowing: one from another plan is
refused.

A rebuild writes the file anew, and so writes every stream under its real length, the header at the first byte, a fresh
index and trailer, each object as recovered, and null for each reference to nothing, whatever the plan says. In a plan a
rebuilding repairer made, those remedies are marked `IsInevitable`, and `Without` throws `ArgumentException` for them: only
the page tree's remedies can be left out of a rebuild. Check before narrowing:

```csharp
PdfRepairRemedy? optional = null;

foreach (var remedy in plan.Remedies)
{
    if (remedy.Kind == PdfRepairRemedyKind.ReattachPage && !remedy.IsInevitable)
    {
        optional = remedy;
        break;
    }
}

if (optional is not null)
{
    plan = plan.Without(optional);  // after the loop: the remedy comes from the plan being narrowed
}
```

To leave one of the others out, repair conservatively. A rebuild throws `InvalidOperationException` for a conservative
plan whose caller took one of them out.

## Apply the plan

Apply the plan to a path or to a stream. Writing to a path writes beside it under a temporary name and moves the file into
place, so a failed repair leaves the file that was there:

```csharp
var report = repairer.Apply(plan, "repaired.pdf");
```

```csharp
using var output = File.Create("repaired.pdf");
var report = repairer.Apply(plan, output);
```

Apply the plan to the document it was made from, unchanged since: a change made to the document after `Analyze` makes the
plan stale, and `Apply` throws `InvalidOperationException`. The document itself is left as it was, and the plan can be
applied again.

Save your own edits before you repair: `Analyze` throws `InvalidOperationException` for a document whose change set holds
edits, which the repair's save would otherwise write with no finding to justify them. Save the document, open the file you
saved, and repair that.

## Choose the mode

The default repair is conservative: it copies the file's bytes unchanged and appends the remedies as an incremental update,
so whatever depended on those bytes, a signature first, survives. To normalize the file instead — objects renumbered,
duplicates and unreferenced objects dropped, every remedy applied — repair it as a rebuild:

```csharp
var rebuilder = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
var report = rebuilder.Apply(rebuilder.Analyze(document), "repaired.pdf");
```

The same options, with a builder ([`PdfRepairOptionsBuilder`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairOptionsBuilder.md)):

```csharp
var rebuilder = new PdfRepairer(repairer => repairer.Rebuild());
```

A conservative repair leaves alone what needs bytes to move, and says so. Repair again as a rebuild when the report holds
such a finding and the document is not signed:

```csharp
var needsRebuild = false;

foreach (var exclusion in report.LeftAlone)
{
    needsRebuild |= exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild;
}
```

## Repair faster, without checking the streams

The analysis decodes every stream it reaches, so that a stream whose data does not decode is reported with the page it draws,
and checks what changed after each signature. Where time counts more than that report — a batch that only needs the files
readable again —, leave the content rules out
([`IncludeContentRules`](../reference/api/AdCodicem.Pdf.Repair.PdfRepairOptions.md#AdCodicem_Pdf_Repair_PdfRepairOptions_IncludeContentRules)):

```csharp
var quick = new PdfRepairer(new PdfRepairOptions { IncludeContentRules = false });
var report = quick.Apply(quick.Analyze(document), "repaired.pdf");
```

The plan answers the findings it keeps as it would, the content rules having no remedy. What changes is the report: a
stream whose data does not decode — its Flate data turned corrupt — is no longer among the losses, though one the file
cuts short still is, the structure telling; a change made after a signature is no longer left alone; and
`report.SkippedRuleIds` names the rules left out, so that a report read later says the content was not checked.

## Tell whether faults remain

`report.IsEmpty` says the repair changed nothing and lost nothing; it does not say the file is sound. `report.LeavesFaults`
says whether an error or a warning the repair could have answered, or reported as gone, is still in the file: one only a
rebuild puts right, one whose content cannot be restored, or one whose remedy you took out. An informational finding never
counts:

```csharp
if (report.LeavesFaults)
{
    // The repaired file still holds an error or a warning: read report.LeftAlone, and rebuild if the document is not signed.
}
```

A document no repair can make sound fails loudly: a rebuild of a file without a catalog throws `PdfWriteException`, and a
conservative repair of it reports the catalog lost and `LeavesFaults`.

## Read what was changed and what was lost

Keep the report beside the repaired file: it is the record of what the repair did.

```csharp
foreach (var remedy in report.Applied)
{
    Console.WriteLine($"changed: {remedy}");
}

foreach (var exclusion in report.LeftAlone)
{
    Console.WriteLine($"left alone: {exclusion}");
}

foreach (var loss in report.Losses)
{
    var page = loss.PageIndex is { } index ? $" (page {index + 1})" : string.Empty;
    Console.WriteLine($"lost: {loss.Kind}{page}: {loss.Description}");
}
```

A loss is what the damage had already taken, or what a remedy gave up: a stream cut short, an object read only up to its
damage, references set to `null`, pages readers counted that the page tree derived again dropped
(`PdfRepairLossKind.Page`). A page whose content could not be recovered is reported here, not written blank in
silence. `report.Diagnostics` holds what the save that wrote the file reported, and `report.Revision` the revision a
conservative repair appended, which every remedy landed in.

## Repair a signed document

Repair a signed document conservatively: the bytes each signature covers are kept, and the remedies follow them. A rebuild
rewrites those bytes, so it throws `PdfSignatureInvalidationException`; so does a conservative repair whose remedies a
certification or a field lock forbids:

```csharp
using AdCodicem.Pdf.Diagnostics;

try
{
    report = repairer.Apply(repairer.Analyze(document), "repaired.pdf");
}
catch (PdfSignatureInvalidationException refused)
{
    Console.WriteLine($"{refused.FieldName}: {refused.Message}");
}
```

Set `AllowInvalidatingSignatures` only when breaking the signatures is acceptable: the repair then goes on, and the
report's diagnostics record each signature it invalidates.

```csharp
var insisting = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild, AllowInvalidatingSignatures = true });
```

Each remedy says, in `remedy.Revision`, which revision holds what it changes; compare it with the revision each signature
closes ([List, open, extract and compare the revisions of a document](revisions.md)) to see a remedy that touches what a signature covers before you
apply it.

## Cancel a repair and show its progress

`Analyze` and `Apply` take a reporter and a token, last, as a save does. A canceled repair throws
`OperationCanceledException` and leaves the document as it was:

```csharp
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var progress = new Progress<PdfProgress>(step => Console.WriteLine($"{step.Stage} {step.Completed}/{step.Total}"));

var plan = repairer.Analyze(document, progress, cancellation.Token);
var report = repairer.Apply(plan, "repaired.pdf", progress, cancellation.Token);
```
