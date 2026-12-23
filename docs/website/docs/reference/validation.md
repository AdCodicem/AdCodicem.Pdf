---
title: Validation
description: The validator, its options and profiles, and the report it returns — findings, severities and locations.
---

# Validation

The types of `AdCodicem.Pdf.Validation`. Every rule the validator runs is in [Validation rules](validation-rules.md);
what validation is for, and how it differs from reading, is explained in [Validation](../concepts/validation.md).

:::info Preview

The structural profile is complete: the [M02 milestone](/project/milestones/M02) delivered it. Like everything in a
preview, the API may still change.

:::

## `PdfValidator`

| Member | What it is |
|---|---|
| `PdfValidator(options)` | A validator with these options; `PdfValidatorOptions.Default` when null |
| `Options` | The options it validates with |
| `Validate(document, progress, cancellationToken)` | Validates an open document against `Options.Profile`, and returns a `PdfValidationReport`; reports its progress to `progress`, and stops when `cancellationToken` is canceled, both optional ([cancellation and progress](../concepts/cancellation-and-progress.md)) |

`PdfValidator` implements `IPdfValidator`, which has `Options` and `Validate`: a caller depends on the interface, which
its tests substitute, returning a `PdfValidationReport` built with its public constructor
([substitute the services in your tests](../guides/substitute-the-services-in-tests.md)). A validator holds no state beyond its options: one instance serves every thread, and can be
registered as a singleton. The document stays open, and belongs to one thread at a time, validation included.

`Validate` reports on any document the reader could open, and throws only:

| Exception | When |
|---|---|
| `ArgumentNullException` | The document is null |
| `ObjectDisposedException` | The document was disposed |
| `InvalidOperationException` | A save or another validation runs on the document, or it is reading an object or rebuilding its index: the validation was started before the task of a `SaveAsync` completed, or from a callback — a progress reporter, the output stream, the caller's source |
| `PdfLimitExceededException` | Validation reached one of the document's [reader limits](reader-limits.md), and the document was opened with `ThrowOnLimit` |
| `OperationCanceledException` | `cancellationToken` was canceled; the document stays as usable as before |

Without `ThrowOnLimit`, a rule that meets an object the reader cut at a limit judges nothing of what it lacks or holds,
or reports at most, as information, that it could not check it whole. What the reader notices while validation reads joins `document.Diagnostics`.

Before its first rule, `Validate` has the reader rebuild the document's index when a later read still could — the
index is incomplete through damage, or an entry places its object neither at its offset nor near it —, so that a
document gives the same report whatever was read before validating it. A limit that rebuild reaches throws once, in the
first validation, the index rebuilt whole; a later validation reads that index, and throws only where its rules read
what the limit cut or left out. `Validate` judges the document as its file holds it: an edit recorded through
`SetObject`, `AddObject`, `RemoveObject`, `SetInfo` or `RemoveInfo` changes nothing of the report, and to judge one you save the
document and validate what was written ([The change set](../concepts/the-change-set.md)). A file
crafted for it can still make the report depend on what was read before, or on the thread:

- Where a damaged stream's data ends can depend on which stream was read first
  ([#138](https://github.com/AdCodicem/AdCodicem.Pdf/issues/138)).
- A walk of the library's own that reaches `MaxObjectStreamDecodePasses` cuts what depends on what the reader kept
  before it began, as that limit's reference says.
- On a thread with little stack, the reader's stack probe cuts sooner, and so does the probe the validator makes before
  each level of its walk of the object streams, which reads as null what it has no room to load and is reported under
  `limit.nested-loads` ([#312](https://github.com/AdCodicem/AdCodicem.Pdf/issues/312)): the report can then depend on the
  thread.

[Validation](../concepts/validation.md#reading-limits-and-exceptions) explains why.

## `PdfValidatorOptions`

An immutable record.

| Property | Default | What it is |
|---|---|---|
| `Profile` | `ValidationProfile.Structural` | The profile documents are validated against; null is refused with an `ArgumentNullException` |
| `FindingCapacity` | 1,000 | The most findings a report keeps; beyond it, findings are counted, not kept, and the walks that find them do not write them, so that the findings validation holds follow the capacity rather than the file. Zero keeps none and still counts them; a negative value is refused with an `ArgumentOutOfRangeException` |
| `IncludeContentRules` | `true` | Whether the profile's content rules run: those that decode stream data (`ValidationProfile.ContentRuleIds`). Left out, they read no stream data, and the report names them in `SkippedRuleIds`; what they decode across a document is bounded by `PdfReaderLimits.MaxContentCheckLength` ([ADR 57](/project/adr/content-rules-are-skippable-and-bounded-across-a-document)) |

The report is the same whatever the capacity, but for how many findings it keeps: the first ones, in the order a
report of every finding would give them, with every finding counted
([#168](https://github.com/AdCodicem/AdCodicem.Pdf/issues/168)).

## `ValidationProfile`

An ordered set of rules with a name and a version.

| Member | What it is |
|---|---|
| `ValidationProfile.Structural` | The rules that apply to any PDF, whatever it claims to conform to: named `structural`, version 1 |
| `Name` | The profile's name |
| `Version` | The profile's version |
| `RuleIds` | The identifiers of its rules, in the order they run |
| `ContentRuleIds` | The identifiers of its content rules, in the order they run: those that decode stream data, which `IncludeContentRules` leaves out — the structural profile's `stream.data-lost`, `stream.data-malformed`, `stream.checked-in-part`, `signature.forbidden-change`, `signature.unexplained-change` and `signature.checked-in-part` |
| `ToString()` | `Name Version`, such as `structural 1` |

The PDF/A and PDF/UA profiles will come with the `AdCodicem.Pdf.Conformance` package. You cannot yet write rules of
your own.

## `PdfValidationReport`

| Member | What it is |
|---|---|
| `ProfileName`, `ProfileVersion` | The profile the document was validated against |
| `Findings` | The findings kept, in the order they were found — rules run in the profile's order —, so two validations of the same document give the same report |
| `ErrorCount`, `WarningCount`, `InformationCount` | Every finding, by severity, kept or not; a count stays at 2,147,483,647, the greatest an `int` holds, past it, which billions of faulty values reach: a file of tens of kilobytes whose object streams decode to gigabytes can give them |
| `SuppressedCount` | How many findings were counted but not kept, past `FindingCapacity`; it is counted apart, and it too stays at 2,147,483,647 past it, however many findings were kept |
| `SkippedRuleIds` | The profile's rules that did not run, in its order: its content rules when `IncludeContentRules` left them out, none otherwise |
| `HasErrors`, `HasWarnings` | Whether any finding is an error, or a warning |
| `Contains(ruleId)` | Whether a rule reported anything |
| `WriteJson(writer)` | Writes the report as one JSON object to a `Utf8JsonWriter` of yours, with its options, and flushes it |
| `WriteJson(stream)` | Writes the report as JSON to a stream, left open: UTF-8 without a byte order mark, indented by two spaces, lines ended by a line feed on every platform |
| `ToString()` | `profile version: errors n, warnings n, information n` |

```text
structural 1: errors 1, warnings 1, information 0
```

### The report as JSON

`WriteJson` writes what the schema
[`validation-report-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/validation-report-1.json) describes, member by member and in this order:
`$schema`, the schema's address; `profile`, its `name` and `version`; `counts`: `errors`, `warnings` and `information`,
every finding counted, kept or not, and `suppressed`, those not kept; `rules`, the identifiers of the rules that reported, in the profile's
order; `skippedRules`, those that did not run; and `findings`, those kept, in the report's order. A finding gives its
`ruleId`, its `severity` — `error`, `warning` or `information` —, its `location` — `object` (`number`, `generation`),
`position` and `pageIndex`, from 0, each where it is known —, its `message` and, where the rule names one, its `remedy`. Nothing
depends on the time, the machine or the file's path: the same document validated twice writes the same bytes.

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/validation-report-1.json",
  "profile": {
    "name": "structural",
    "version": 1
  },
  "counts": {
    "errors": 0,
    "warnings": 1,
    "information": 0,
    "suppressed": 0
  },
  "rules": [
    "object.reference-missing"
  ],
  "skippedRules": [],
  "findings": [
    {
      "ruleId": "object.reference-missing",
      "severity": "warning",
      "location": {
        "object": {
          "number": 3,
          "generation": 0
        },
        "pageIndex": 0
      },
      "message": "Object 3 refers to object 9 0 under /Resources/XObject/Im0, which the file lacks: the reference reads as null.",
      "remedy": "Remove the reference, or add the object it names."
    }
  ]
}
```

A format that changes what a member means, or removes one, is a new schema, `validation-report-2.json`; the version in
`$schema` is the format's, not the profile's.

## `PdfValidationFinding`

What one rule found.

| Member | What it is |
|---|---|
| `RuleId` | The rule's identifier, such as `file.eof-missing`: stable, and what you filter on — a [`PdfValidationRuleId`](api/AdCodicem.Pdf.Validation.PdfValidationRuleId.md), the library's own rules its named values |
| `Severity` | A `PdfValidationSeverity`, always the same for a given rule |
| `Location` | Where it applies: a `PdfValidationLocation`, below |
| `Message` | What is wrong, for a person to read, quoting the file as [Diagnostics](diagnostics.md#how-a-message-quotes-the-file) says |
| `Remedy` | What would put it right, as a hint, or null — so that a report reads as a plan |
| `ToString()` | `Severity RuleId at Location: Message` |

```text
Warning object.type-value-wrong at page 1, object 3 0: Object 3 0, a PageObject in the Arlington model, has /Type /Font, where the model wants /Page or /Template.
```

Rule identifiers are `family.name`, both in lowercase kebab case: `file.eof-missing`, `xref.entry-shifted`,
`page-tree.count-mismatch`. They are public API: renaming one is a breaking change, so you can filter on them
safely. No rule identifier is ever a [diagnostic code](diagnostics.md#codes).

## `PdfValidationSeverity`

| Severity | Means | What to do |
|---|---|---|
| `Error` | The document is broken: the reader cannot vouch that it reads what was written — it rebuilt the index by scanning the file, lost part of it, or chose what the file does not designate | Refuse it, or repair it |
| `Warning` | It breaks the specification, and is read all the same as it was evidently meant: the reader reads it, and a stricter reader may not | Accept it, and keep the report |
| `Information` | Worth knowing; nothing is wrong, or something could not be checked | Nothing |

## `PdfValidationLocation`

A record struct; its default value designates the document as a whole.

| Member | What it is |
|---|---|
| `Object` | The object the finding concerns, a `PdfObjectId`, or null |
| `Position` | The byte offset in the file the finding relates to, or null; an offset equal to the file's length designates its end |
| `PageIndex` | The page the finding concerns, a `PdfPageIndex` counted from 0 in the order of the page tree, or null. A finding about what a page holds gives it: one about the page, or about a value written directly in it, such as a font in its own `/Resources`. An object the page names by reference, such as an annotation or a content stream, is located without it, and so is a page a cross-reference rule names |
| `IsDocument` | Whether the location designates the document as a whole |

`ToString()` counts pages from 1, as people do:

| Location | Written |
|---|---|
| An object | `object 12 0` |
| An object at an offset | `object 12 0, at offset 4810` |
| An offset | `offset 48213` |
| A page | `page 3, object 12 0` |
| The document | `the document` |

A finding on a value the trailer holds, written in it rather than as an object of its own, is located at the newest
trailer the reader merged: the first section's own when the chain read it — a table's `trailer` keyword, or a
cross-reference stream's object —, even when the index was rebuilt afterward; otherwise the newest trailer a rebuild
found, at its `trailer` keyword; and the document when there is none. A key only an older trailer gives is located
there too.
