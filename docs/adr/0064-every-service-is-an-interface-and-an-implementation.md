# 64. Every service is an interface and an implementation

Date: 2026-12-12

## Status

Accepted on 2026-12-12 by the maintainer, as rewritten that day; it records his answers of that day to the questions put
when the rule was taken up, each below, those that revised earlier ones included. Complements [ADR 8](0008-facade-immutable-options-dependency-injection.md) (D07). Implemented by #896
(`IPdfValidator`, `IPdfReader`), #897 (`PdfDocument.Open` withdrawn), #898 (the results a caller's test builds), #899
(the registration for dependency injection) and #901 (the `AdCodicem.Pdf.Abstractions` package).

## Context

D07 drew one service, the HTML renderer, as a thread-safe singleton behind an interface, registered for dependency
injection. The operations written since took three shapes: opening a document is a set of static methods,
`PdfDocument.Open` and `OpenAsync`, taking the reader's options at each call; validation is a class built with its
options, `PdfValidator`, with no interface; repair is a service, `IPdfRepairer` and `PdfRepairer` (ADR 62), and so is
assembly, `IPdfAssembler` and `PdfAssembler` (ADR 63).

Accepting ADR 63, the maintainer made its first point a rule for the whole library: every service is an interface and an
implementation, never a static class, so that a container injects it and a caller's test substitutes it; the services
already written are brought to that shape. What counts as a service — a factory, a constant, an extension method, an
internal helper — had to be settled, as had the fate of the static API, what a substitute returns, where the
abstractions and the registration live, and what becomes of the document, which every service takes.

The three service interfaces expose, step by step, 61 of the library's 82 public types: the document first, then the
object model, the options, the reports and the diagnostics. A package of abstractions is therefore worth having only
if the document, and the few other types that carry an operation, stand behind an abstraction too.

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
    the page edits of `Pages`, `Open` and `CopyTo` on a revision, `Compare` on a history — members of the entity the
    services take, as M04's decisions, ADR 61 and ADR 63 placed them, now declared by its interface (below);
  - values and their factories — `PdfName.Get`, `PdfInteger.Create`, `PdfString.FromText`, `PdfStreamData.FromMemory`,
    `PdfFileSource.FromFile` and its siblings, each options record's `Default`, `ValidationProfile.Structural`;
  - catalogs of constants — `PdfDiagnosticCodes`, `PdfValidationRuleIds`;
  - extension methods — `PdfObjectExtensions`, `PdfStreamDecodingExtensions`, and the registration of the services —,
    which let one project add to the types of another, an abstraction in one and its implementation in the other;
  - internal code: a static helper a hot loop calls stays static (invariant 3), where an interface would cost a virtual
    call per byte, token or object, and no caller substitutes what it cannot see.
- **A substitute can return what the service returns.** The reports and findings a service returns are data with public
  constructors, so that a caller's test builds the result its substitute gives. A plan that a later call of the same
  service consumes — the repair plan, `PdfAssemblyPlan` — is made by that service only.
- **The abstractions are a package of their own.** `AdCodicem.Pdf.Abstractions` holds the service interfaces; the
  interfaces of the types that carry an operation, `IPdfDocument`, `IPdfRevision`, `IPdfRevisionHistory` and
  `IPdfRepairPlan`; the object model; the options, results and reports; the diagnostics, their codes and the
  exceptions; `PdfFileSource` and `PdfProgress`; and `ValidationProfile` as a descriptor — its name, version and rule
  identifiers —, whose rules stay with the validator. `AdCodicem.Pdf` implements them: the reader, the parser, the filters
  and the writer, `PdfDocument` and the revision types as the sealed implementations, the validation rules, the repair
  engine, the services, stream decoding as an extension method, and the registration. Namespaces do not change, only the
  assembly that holds a type.
  - **The document is an interface**, `IPdfDocument`, which the services take and `IPdfReader` returns. A real service
    given a document it did not open refuses it: it reads the state of the document it opened. A caller's test
    substitutes the service, or the document for its own code.
  - **The object model moves as concrete types.** `PdfObject` and its ten types are values a caller builds and reads; a
    reference already resolves through `IPdfObjectSource` and a stream's data through `PdfStreamData`, which is abstract.
  - **The two packages are bound tightly.** The abstractions show their internals to `AdCodicem.Pdf` — a document's
    diagnostics are added to, a stream is guarded, through members a caller never needs —, and `AdCodicem.Pdf` depends on
    exactly the version of the abstractions it was built with, which the shared version of every package (ADR 48)
    makes the version a caller references anyway.
- **Registration lives in `AdCodicem.Pdf`.** It registers the services, as singletons, for any host — a console, a
  worker, a web application — in three forms, each a caller may use: `AddAdCodicemPdf(pdf => …)`, which registers them
  all, each with the options the callback gives; one method per service, `AddPdfReader(options)` and its siblings; and
  options bound from configuration and exposed through `Microsoft.Extensions.Options`, so that `appsettings.json` sets
  them. .NET 11's shared framework holds `Microsoft.Extensions.DependencyInjection.Abstractions`,
  `Microsoft.Extensions.Options` and `Microsoft.Extensions.Configuration.Abstractions`, so this takes no NuGet package.
  The configuration is bound by the library's own code, without reflection: a key the options do not have is an error,
  not ignored. `AdCodicem.Pdf.AspNetCore` (M12) keeps what is ASP.NET Core's own, the `IResult` integration, and builds
  on it.

## Rejected alternatives

- **The static methods kept beside the service**, `PdfDocument.Open` delegating to a default reader: two ways to open a
  document, each documented, and a caller that takes the shortcut has nothing to substitute.
- **The rule over every static member, public and internal**: a factory or a constant is not substituted in a test, and
  the parser's, the filters' and the writer's helpers would pay a virtual call in their hot loops.
- **The document's operations moved into services** (`IPdfWriter`, `IPdfSignatureInspector`): they are not static, M04
  and ADR 63 placed them on the document, and the document's interface declares them.
- **The interfaces kept in the core, with no package of abstractions**: a caller's test substitutes them all the same,
  but a project that only depends on the contracts would take the reader and the writer with them.
- **A package of abstractions holding every type the interfaces use, the document included**: 61 of the 82 public types,
  the reader and the writer among them; the implementation package would keep three classes, and nothing would be
  separated.
- **An abstract `PdfDocument`** rather than an interface: its name would stay in every signature, and a member added
  later would not break an implementation outside the library; the services' shape, `IPdf…`, was preferred, and a
  preview (ADR 30) may still add members.
- **The object model behind interfaces** (`IPdfDictionary`, `IPdfArray`…): a virtual call on every access the parser
  and the writer make (invariant 3), and the closed hierarchy of `PdfObject` lost.
- **The packages bound by a floor version**, everything the implementation needs made public: members a caller has no
  use for — adding to a document's diagnostics, a stream's guard — would join the public API.
- **Results left internal to construct**: a substitute of `IPdfValidator` could return no report a test made, and the rule
  would serve a caller's tests only by half.
- **Registration in a satellite**, `AdCodicem.Pdf.Extensions.DependencyInjection`, as first decided: it was to keep the
  core free of the `Microsoft.Extensions` packages, which .NET 11's shared framework holds; it would be one more package
  to install, with no dependency of its own.
- **Registration left to M12's `AdCodicem.Pdf.AspNetCore`**: a console or a worker would depend on a package named for
  ASP.NET Core, which brings the web framework from M12.
- **Configuration bound by `Microsoft.Extensions.Configuration.Binder`**: its source generator skips init-only properties
  and leaves the defaults silently in force; its reflection binder is a NuGet package, is not compatible with trimming,
  and sets the properties of the default limits every reader shares in place.

## Consequences

- A caller depends on `IPdfReader`, `IPdfValidator`, `IPdfRepairer` and, from M06, `IPdfAssembler`, all in
  `AdCodicem.Pdf.Abstractions`; a test substitutes them with NSubstitute or a hand-written fake, and builds the reports
  they return. Every API that took a `PdfDocument` takes an `IPdfDocument`.
- The reader's options move from each call to the reader's construction: a caller that opened documents under different
  options keeps one reader per set of options, each holding only a reference to them.
- The tests, benchmarks, samples and documentation that call `PdfDocument.Open` are rewritten, and the types move to the
  abstractions, in one pull request made right after M06's slice 2 merges, while no other pull request touches `src/`.
  The reader's benchmarks and the lexer's inlining check (#374) are run before and after it: a call across assemblies is
  not inlined in ReadyToRun code outside its version bubble.
- Each later milestone names its operations as services under this rule; a milestone file that draws a static operation
  is corrected when the milestone opens.
- One more package, `AdCodicem.Pdf.Abstractions`, to version, pack, document and publish, under the release process
  every package follows; `PublicApiTests` holds a baseline for each.
- Invariant 1 reads the core as its two packages: the abstractions declare no dependency, and `AdCodicem.Pdf` the
  abstractions alone, at exactly its own version, which `ci.yml` checks in the packed nuspecs.
- `PdfReaderOptions.Limits` starts as an instance of its own rather than `PdfReaderLimits.Default`, so that a binder a
  caller uses, which sets properties in place, cannot change the limits of every other reader.
