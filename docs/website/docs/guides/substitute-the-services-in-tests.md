---
title: Substitute the services in your tests
description: Depend on the library's service interfaces, substitute them in a unit test, and build the reports a substitute returns.
---

# Substitute the services in your tests

This guide shows how to test your own code that validates or repairs PDFs without running the library's work in the test:
your code depends on the service interfaces, and the test hands it substitutes that return reports the test built.

The library's operations are services, each an interface and a sealed implementation built with its options
([ADR 64](/project/adr/every-service-is-an-interface-and-an-implementation)): `IPdfReader` and `PdfReader`,
`IPdfValidator` and `PdfValidator`, `IPdfRepairer` and `PdfRepairer`.

## Depend on the interfaces

Take the services your code needs in its constructor, as interfaces:

```csharp
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

public sealed class UploadChecker(IPdfReader reader, IPdfValidator validator)
{
    public bool Accepts(Stream upload)
    {
        using var document = reader.Open(upload);
        return !validator.Validate(document).HasErrors;
    }
}
```

Register the implementations once, as singletons: each holds only its options.

```csharp
builder.Services.AddSingleton<IPdfReader>(new PdfReader());
builder.Services.AddSingleton<IPdfValidator>(new PdfValidator());
```

## Build the report a substitute returns

A report, its findings and their locations have public constructors. Build the report your test needs, and have the
substitute return it — here with NSubstitute:

```csharp
var finding = new PdfValidationFinding(
    PdfValidationRuleIds.FileEofMissing,
    PdfValidationSeverity.Error,
    PdfValidationLocation.AtPosition(1024),
    "The file does not end with %%EOF.");
var report = new PdfValidationReport(ValidationProfile.Structural, [finding]);

var validator = Substitute.For<IPdfValidator>();
validator.Validate(Arg.Any<PdfDocument>(), Arg.Any<IProgress<PdfProgress>?>(), Arg.Any<CancellationToken>())
    .Returns(report);
```

The report counts the findings by severity and keeps them all. It refuses a finding whose rule the profile does not run,
as a validation under that profile could not report it.

`IPdfReader.Open` returns a `PdfDocument`, which has no interface: open a small real document with a `PdfReader`, from
bytes your test holds, and have the substitute return it.

## Build a repair's report

`PdfRepairReport`, the remedies it lists, the findings it leaves alone and its losses have public constructors too:

```csharp
using AdCodicem.Pdf.Repair;

var report = new PdfRepairReport(
    PdfRepairMode.Conservative,
    applied: [],
    leftAlone: [new PdfRepairExclusion(finding, PdfRepairExclusionReason.NeedsRebuild)],
    losses: []);

var repairer = Substitute.For<IPdfRepairer>();
repairer.Apply(Arg.Any<PdfRepairPlan>(), Arg.Any<Stream>(), Arg.Any<IProgress<PdfProgress>?>(), Arg.Any<CancellationToken>())
    .Returns(report);
```

A `PdfRepairPlan` has no public constructor: only `IPdfRepairer.Analyze` makes one, since `Apply` reads the document it
was made from. A test of code that applies a plan has its substitute's `Analyze` return what a real `PdfRepairer` planned
for a small damaged document, or passes the plan along without reading it.
