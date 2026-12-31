---
title: Substitute the services in your tests
description: Depend on the library's service interfaces, substitute them in a unit test, and build the reports a substitute returns.
---

# Substitute the services in your tests

This guide shows how to test your own code that validates or repairs PDFs without running the library's work in the test:
your code depends on the service interfaces, and the test hands it substitutes that return reports the test built.

The library's operations are services, each an interface and a sealed implementation built with its options
([ADR 64](/project/adr/every-service-is-an-interface-and-an-implementation)): `IPdfReader` and `PdfReader`,
`IPdfValidator` and `PdfValidator`, `IPdfRepairer` and `PdfRepairer`, `IPdfAssembler` and `PdfAssembler`, `IPdfSplitter`
and `PdfSplitter`, `IPdfImposer` and `PdfImposer`, `IPdfGenerator` and `PdfGenerator`, `IPdfStamper` and `PdfStamper`, `IPdfAnnotator` and `PdfAnnotator`. The interfaces, and the document, the plan, the
options and the reports they exchange, are in the package `AdCodicem.Pdf.Abstractions`, which has no dependency: a
project that only calls the services references it alone, and the application that registers them references
`AdCodicem.Pdf`, which brings the abstractions at its own version.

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
    PdfValidationRuleId.FileEofMissing,
    PdfValidationSeverity.Error,
    PdfValidationLocation.AtPosition(1024),
    "The file does not end with %%EOF.");
var report = new PdfValidationReport(ValidationProfile.Structural, [finding]);

var validator = Substitute.For<IPdfValidator>();
validator.Validate(Arg.Any<IPdfDocument>(), Arg.Any<IProgress<PdfProgress>?>(), Arg.Any<CancellationToken>())
    .Returns(report);
```

The report counts the findings by severity and keeps them all. It refuses a finding whose rule the profile does not run,
as a validation under that profile could not report it.

## Substitute the document

`IPdfReader.Open` returns an `IPdfDocument`: a substitute reader returns a substitute document, which answers what your
code reads of it.

```csharp
var document = Substitute.For<IPdfDocument>();
document.Version.Returns(PdfVersion.Pdf17);

var reader = Substitute.For<IPdfReader>();
reader.Open(Arg.Any<Stream>(), Arg.Any<IProgress<PdfProgress>?>(), Arg.Any<CancellationToken>()).Returns(document);
```

A real service refuses a document it did not open, with an `ArgumentException`: it reads the state the reader left in
the document. Substitute the services your code hands a substitute document to, or open a small real document with a
`PdfReader`, from bytes your test holds, and have the substitute reader return it.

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
repairer.Apply(Arg.Any<IPdfRepairPlan>(), Arg.Any<Stream>(), Arg.Any<IProgress<PdfProgress>?>(), Arg.Any<CancellationToken>())
    .Returns(report);
```

A plan is an `IPdfRepairPlan`: a substitute repairer's `Analyze` returns a substitute plan, whose `Remedies`,
`LeftAlone` and `Validation` your test sets. A real `PdfRepairer` applies only a plan its own `Analyze` made, since
`Apply` reads the document the plan was made from: it refuses any other with an `ArgumentException`.
