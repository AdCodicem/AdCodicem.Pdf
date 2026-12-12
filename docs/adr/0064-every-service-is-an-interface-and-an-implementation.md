# 64. Every service is an interface and an implementation

Date: 2026-12-12

## Status

Proposed on 2026-12-12, from the maintainer's answers of that day to the questions put when the rule was taken up, each
recorded below. Complements [ADR 8](0008-facade-immutable-options-dependency-injection.md) (D07). Implemented by #896
(`IPdfValidator`, `IPdfReader`), #897 (`PdfDocument.Open` withdrawn), #898 (the results a caller's test builds) and #899
(the `AdCodicem.Pdf.Extensions.DependencyInjection` package).

## Context

D07 drew one service, the HTML renderer, as a thread-safe singleton behind an interface, registered for dependency
injection. The operations written since took three shapes: opening a document is a set of static methods,
`PdfDocument.Open` and `OpenAsync`, taking the reader's options at each call; validation is a class built with its
options, `PdfValidator`, with no interface; repair is a service, `IPdfRepairer` and `PdfRepairer` (ADR 62), and so is
assembly, `IPdfAssembler` and `PdfAssembler` (ADR 63).

Accepting ADR 63, the maintainer made its first point a rule for the whole library: every service is an interface and an
implementation, never a static class, so that a container injects it and a caller's test substitutes it; the services
already written are brought to that shape. What counts as a service — a factory, a constant, an extension method, an
internal helper — had to be settled, as had the fate of the static API, what a substitute returns, and where the
registration lives.

## Decision

- **A public operation is a service.** What opens, validates, repairs, assembles — and later renders, signs or
  rasterizes — a document is reached through a public interface, `IPdf…`, and a sealed implementation, `Pdf…`, whose
  constructor takes its immutable options (D07) and which holds no other state: one instance serves any number of
  threads, and registers as a singleton. No public static class or static method performs an operation.
- **Reading is a service.** `IPdfReader` and `PdfReader(PdfReaderOptions?)` open a document from a path, bytes, a stream
  or a source, and `OpenAsync` from a stream read asynchronously, under the options the reader was built with.
  `PdfDocument.Open` and `PdfDocument.OpenAsync` are withdrawn: no stable release has shipped them (ADR 30), and one way to
  open a document is written once. **Validation** gains `IPdfValidator`, which `PdfValidator` implements.
- **What is not a service** stays as it is:
  - the operations of a document on itself — `Save`, `SaveAsync`, `GetRevisions`, `GetSignatures`, `ClassifyChanges`,
    the page edits of `Pages`, `PdfRevision.Open` and `CopyTo`, `PdfRevisionHistory.Compare` — methods of the entity the
    services take, as M04's decisions, ADR 61 and ADR 63 placed them; `PdfDocument` has no interface, and a caller's test
    opens a real one from bytes;
  - values and their factories — `PdfName.Get`, `PdfInteger.Create`, `PdfString.FromText`, `PdfStreamData.FromMemory`,
    `PdfFileSource.FromFile` and its siblings, each options record's `Default`, `ValidationProfile.Structural`;
  - catalogs of constants — `PdfDiagnosticCodes`, `PdfValidationRuleIds`;
  - extension methods — `PdfObjectExtensions`, `PdfStreamDecodingExtensions`, and the registration of the services —,
    which let one project add to the types of another, an abstraction in one and its implementation in the other;
  - internal code: a static helper a hot loop calls stays static (invariant 3), where an interface would cost a virtual
    call per byte, token or object, and no caller substitutes what it cannot see.
- **A substitute can return what the service returns.** The reports and findings a service returns are data with public
  constructors, so that a caller's test builds the result its substitute gives. A plan that a later call of the same
  service consumes — `PdfRepairPlan`, `PdfAssemblyPlan` — is made by that service only.
- **Registration lives in a satellite.** `AdCodicem.Pdf.Extensions.DependencyInjection` registers the core's services,
  as singletons, for any host — a console, a worker, a web application — in three forms, each a caller may use:
  `AddAdCodicemPdf(pdf => …)`, which registers them all, each with the options the callback gives; one method per
  service, `AddPdfReader(options)` and its siblings; and options bound from configuration through
  `Microsoft.Extensions.Options`, so that `appsettings.json` sets them. It depends on the `Microsoft.Extensions`
  abstractions that this takes and nothing else. The core stays dependency-free (invariant 1). `AdCodicem.Pdf.AspNetCore`
  (M12) keeps what is ASP.NET Core's own, the `IResult` integration, and builds on it.

## Rejected alternatives

- **The static methods kept beside the service**, `PdfDocument.Open` delegating to a default reader: two ways to open a
  document, each documented, and a caller that takes the shortcut has nothing to substitute.
- **The rule over every static member, public and internal**: a factory or a constant is not substituted in a test, and
  the parser's, the filters' and the writer's helpers would pay a virtual call in their hot loops.
- **The document's operations moved into services** (`IPdfWriter`, `IPdfSignatureInspector`), or an `IPdfDocument`: they
  are not static, M04 and ADR 63 placed them on the document, and every API that takes a document would change.
- **Results left internal to construct**: a substitute of `IPdfValidator` could return no report a test made, and the rule
  would serve a caller's tests only by half.
- **Registration in the core**, or left to M12's `AdCodicem.Pdf.AspNetCore`: the first breaks invariant 1; the second makes
  a console or a worker depend on a package named for ASP.NET Core, which brings the web framework from M12.

## Consequences

- A caller depends on `IPdfReader`, `IPdfValidator`, `IPdfRepairer` and, from M06, `IPdfAssembler`; a test substitutes
  them with NSubstitute or a hand-written fake, and builds the reports they return.
- The reader's options move from each call to the reader's construction: a caller that opened documents under different
  options keeps one reader per set of options, each holding only a reference to them.
- The tests, benchmarks, samples and documentation that call `PdfDocument.Open` are rewritten, a mechanical change made in
  one pull request of its own.
- Each later milestone names its operations as services under this rule; a milestone file that draws a static operation
  is corrected when the milestone opens.
- One more package to version, pack, document and publish, under the release process every satellite follows.
