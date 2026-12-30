# 69. Every options type has a fluent builder

Date: 2026-12-23

## Status

Accepted on 2026-12-23 by the maintainer, who asked for it and settled each point below through questions, the names included.
Complements [ADR 8](0008-facade-immutable-options-dependency-injection.md) (D07), which refused a fluent builder as the primary
API and left it to be layered on top, and [ADR 64](0064-every-service-is-an-interface-and-an-implementation.md). To be
implemented under M07, for the types that exist and for those M07 adds. Completed the same day with the names an ellipsis
stood for and with the insertion's overloads, which the maintainer settled too. Amended the same day by
[ADR 70](0070-an-invalid-state-is-not-written.md): no method takes null, and a verb goes back to a default. Amended on 2026-12-29 by
[ADR 74](0074-the-api-of-marks-page-geometry-and-imposition-of-m09.md): the save's verbs on signed documents, in the *Save* row.

## Context

Options are immutable records, set with an object initializer or a `with` expression. A caller that nests them — an assembly's
reader options, and their limits — writes a record inside a record, and an operation that takes options needs them built first.
Policies are enumerations, whose values say what they do only beside the property's name.

## Decision

- **A builder per options type**, `PdfSaveOptionsBuilder` for `PdfSaveOptions`: a mutable, sealed class in
  `AdCodicem.Pdf.Abstractions`, beside its record. `PdfSaveOptions.CreateBuilder()` starts from the defaults,
  `options.ToBuilder()` from an instance, and `Build()` gives the immutable record. Each method returns the builder.
- **The records stay as they are**, `init` and `with` included. The builder is layered on them and holds no rule of its own: a
  value the record refuses is refused by the call that gives it, with the record's exception.
- **Which types**: the eight options types — reader, its limits, save, validator, repair, assembly, assembly part, page
  insertion — and three values described the same way, `PdfViewerPreferences`, `PdfDocumentInformation` and
  `PdfAttachmentSpec`. An options type added later ships with its builder; a test holds every settable property of every
  such record to a method of its builder.
- **A lambda wherever options are taken.** A service's constructor has an overload that takes an
  `Action<PdfReaderOptionsBuilder>`; a method of an interface has an extension method that takes one and calls the interface's
  own, so that a substitute sees the call it knows. Nested options are set through a lambda too, which starts from what the
  builder holds.
- **`Pages.Insert` has three such overloads**: the part's lambda, the policies' lambda, and both. The policies alone are given by
  the argument's name, `Insert(3, annex, options: o => o.NestFields())`.
- **An attachment has no default**: the lambda forms of `Attachments.Add` and `Replace` take its name and its content first.
- **Dependency injection takes the builder.** `ConfigureReader` and its siblings take an `Action` over the builder, started from
  the options already set, in place of a function from options to options. A whole instance still goes through
  `AddPdfReader(options)`.
- **Methods are chosen verbs**, not `With` and the property's name:
  - an enumeration has **a verb per value**, and a value held in a variable goes through the record;
  - a boolean has **a verb each way**, so that a setting made earlier can be undone;
  - **no method takes null** (ADR 70): an option that may be absent has a verb that says what its absence means, `TakeEveryPage`,
    `KeepDocumentId`, `WithoutTitle`; the viewer preferences have one for all of them, `WithoutPreferences`, and one alone is
    undone through the record;
  - a limit is `Cap` and the property's name without `Max`, so that a diagnostic that names the property names the method.

The names the maintainer settled:

| Builder | Methods |
|---|---|
| Reader | `CacheObjects`, `KeepDiagnostics`, `AcceptEncrypted` / `RefuseEncrypted`, `ThrowOnLimit` / `ReportLimits`, `Limit(l => …)`, `WithoutLimits` |
| Reader limits | `Cap` and the property's name without `Max`, one per limit: `CapNestingDepth`, `CapStreamLength`, `CapDecodedStreamLength`, `CapXRefSectionCount`, … |
| Save | `WriteIncrementally` / `RewriteFully`, `WritePdf17` / `WritePdf20` / `KeepVersion`, `WriteCrossReferenceTable` / `WriteCrossReferenceStream` / `ChooseCrossReference`, `PackObjects` / `UnpackObjects` / `ChooseObjectPacking`, `SetDocumentId` / `KeepDocumentId`, `ProtectSignatures` / `AllowInvalidatingSignatures` / `RefuseSignedDocuments` (ADR 74), `SpillToDiskAfter` / `HoldInMemory`, `SpillInto` / `SpillBesideTarget`, `PruneResources` / `KeepUnusedResources` (M07) |
| Validator | `ValidateAgainst`, `KeepFindings`, `CheckContent` / `SkipContent` |
| Repair | `RepairConservatively` / `Rebuild`, and `AllowInvalidatingSignatures`, `ProtectSignatures`, `SetDocumentId`, `KeepDocumentId`, `CheckContent`, `SkipContent` as above |
| Assembly | `ReadWith(r => …)`, `SaveWith(s => …)`, `CarryPartsUnsigned` / `AttachSignedOriginals` / `RefuseSignedParts`, `RefuseCertifiedParts` / `TakeCertifiedParts`, `RenameCollidingFields` / `JoinCollidingFields` / `RefuseCollidingFields` / `NestFields`, `NestStructure` / `KeepStructure` / `DropStructure`, `KeepPageLabels` / `NumberContinuously` / `NumberEachPart` / `LabelPages`, `OpenWithOutlines` / `OpenWithThumbnails` / `OpenWithLayers` / `OpenWithAttachments` / `OpenWithoutPanel` / `OpenFullScreen` / `KeepPageMode`, `ShowSinglePage` / `ShowOneColumn` / `ShowTwoColumnLeft` / `ShowTwoColumnRight` / `ShowTwoPageLeft` / `ShowTwoPageRight` / `KeepPageLayout`, `OpenAt` / `KeepOpenAction`, `BaseOn`, `ShareDuplicates` / `KeepDuplicates`, `DescribedBy(i => …)` / `KeepInformation`, `CarryXmp` / `KeepXmp`, `ViewedWith(v => …)` / `KeepViewerPreferences`, `ReplaceOutline` / `CarryPartOutlines` (M07), `LinkPieces` / `LeavePieceLinks` (M07) |
| Outline JSON (M07) | `CapDepth`, `CapItems`, `CapTitleLength` |
| Split (M07) | `SplitByRanges` / `SplitByPageCount` / `SplitByLabels` / `SplitByOutline` / `SplitBySize` / `SplitBySeparator`, `NameFiles`, `AttachFilesToFirstPart` / `AttachFilesToEveryPart` / `LeaveFilesOut`, `LinkAcrossParts` / `DropCrossPartLinks`, `KeepFrontMatterApart` / `JoinFrontMatter`, `DropSeparators` / `KeepSeparators`, and the assembly's and the save's verbs for the same options |
| Unpacking (M07) | `TitleFromDescription` / `TitleFrom`, `AttachSignedOriginals` / `RefuseSignedMembers`, `KeepImagesAttached` / `MakeImagePages`, `DropCoverPages` / `KeepCoverPages`, `CapNestingDepth`, `CapMembers`, `CapScratchLength`, `SpillIntoTemporaryFiles` / `SpillInto`, `AssembleWith(a => …)` |
| Assembly's page order (M07) | `FollowParts` / `CollateParts` / `InterleaveBacks` |
| Assembly part | `Take` / `TakeEveryPage`, `Titled` / `WithoutTitle`, `NestOutline` / `KeepOutline` / `DropOutline`, `PrefixLabels` / `WithoutLabelPrefix`, `GroupFieldsUnder` / `WithoutFieldGroupName`, `KnownAs` / `WithoutOtherNames` (M07) |
| Image page (M07) | `LimitToA4` / `KeepTrueSize` / `FitTo`, `FollowExif` / `IgnoreExif`, `AssumeResolution`, `AllowLosslessRewrites` / `RefuseRewrites`, `KeepMetadata` / `StripMetadata` |
| Page insertion | the assembly's verbs for the same options, without `NumberEachPart`, which its options refuse, and `PruneResources` / `KeepUnusedResources` (M07) |
| Viewer preferences | `HideToolbar` / `ShowToolbar`, `HideMenubar` / `ShowMenubar`, `HideWindowUI` / `ShowWindowUI`, `FitWindow` / `KeepWindowSize`, `CenterWindow` / `KeepWindowPlace`, `ShowDocumentTitle` / `ShowFileName`, `ReadLeftToRight` / `ReadRightToLeft`, `PrintUnscaled` / `PrintScaled`, `PrintSimplex` / `PrintDuplexShortEdge` / `PrintDuplexLongEdge`, `PickTrayByPdfSize` / `KeepTray`, `PrintPages`, `PrintCopies`, `LeaveFullScreenWithOutlines` / `LeaveFullScreenWithThumbnails` / `LeaveFullScreenWithLayers` / `LeaveFullScreenWithoutPanel`, `Enforce`, `WithoutPreferences` |
| Document information | `Titled` / `WithoutTitle`, `WrittenBy` / `WithoutAuthor`, `About` / `WithoutSubject`, `IndexedUnder` / `WithoutKeywords`, `CreatedWith` / `WithoutCreator`, `ProducedBy` / `WithoutProducer`, `CreatedOn` / `WithoutCreationDate`, `ModifiedOn` / `WithoutModificationDate` |
| Attachment | `OfType` / `WithoutType`, `DescribedAs` / `WithoutDescription`, `FiledUnder` / `FiledUnderFileName`, `AsSource` / `AsData` / `AsAlternative` / `AsSupplement` / `AsEncryptedPayload` / `AsFormData` / `AsSchema` / `AsUnspecified` / `WithoutRelationship`, `CreatedOn` / `WithoutCreationDate`, `ModifiedOn` / `WithoutModificationDate`, `AsPdfA` / `NotPdfA`, `RenameOnCollision` / `RefuseCollision`, `Compress` / `StoreUncompressed` |

## Rejected alternatives

- **`With` methods on the records themselves**: no type to add, but a copy per call, and not the builder asked for.
- **The builder in place of the initializers**: one way to build options, at the price of every caller of the previews, and of
  the binding from configuration.
- **`With` and the property's name for every method**: predictable, and a generator could write it; the chosen verbs read as
  sentences, which is what the builder is for. They are written by hand.
- **One method per enumeration, taking its value**: fewer methods, and calls that read less well.
- **`Allow` for the limits**: it says better what a caller does, and loses the property's name a diagnostic gives.
- **A verb per viewer preference to leave it unset**: eleven methods for a case the record covers.
- **A null part for an insertion that sets the policies alone**: a rule of its own on null, where the argument's name says it.
- **Both forms in dependency injection**: two lambdas almost alike, and compiler errors that name the wrong one.
- **A builder for the list of an assembly's parts**: beyond options; the list stays the caller's (ADR 63).

## Consequences

- Eleven builders join the public API, and one with each options type to come: a new option needs a name, which the
  maintainer settles.
- `ConfigureReader(o => o with { … })` no longer compiles; `ConfigureReader(o => o.CacheObjects(2048))` takes its place.
- `new PdfReader(null)` and `PdfAssemblyPart.FromFile(path, null)` keep compiling, and mean the options: the members that take
  options have priority over those that take a lambda (`OverloadResolutionPriority`).
- What a full-screen window shows once left has a verb for the four values ISO 32000 allows there; the record takes the others.
- The documentation shows the builder beside the initializer, once per options type, and does not repeat what each option does.
