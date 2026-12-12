---
title: The adpdf command
description: Every verb, option, exit code and JSON document of adpdf, the command-line tool of AdCodicem.Pdf.
---

# The `adpdf` command

`adpdf` is the command-line tool of AdCodicem.Pdf: the package `AdCodicem.Pdf.Tool`, a .NET tool, and the same program
as a Native AOT binary for Linux (x64), Windows (x64) and macOS (Arm64). It makes no network call, sends no telemetry and
writes no clock time: the same file gives the same output. [Install the tool](../../guides/installing-the-tool.md) installs it; [Use the command-line tool](../../guides/use-the-command-line-tool.md)
shows it at work.

```
adpdf <verb> [options]
adpdf --help | --version
adpdf <verb> --help
```

An option is written `--name value`, `--name=value`, or by its short name, `-o value`. `--` ends the options, so that a
file whose name starts with a dash can follow it. Results go to the standard output, messages to the standard error, both
in UTF-8 with line feeds. A control character a file's text holds, such as an escape sequence in a title, is shown as
`\u` and four hexadecimal digits in text output: a terminal never obeys it.

## Verbs

| Verb | Synopsis | What it does |
|---|---|---|
| `info` | `adpdf info FILE [--json]` | Describes the file: version, encryption, document information, revisions, signatures and their coverage, and what the reader met. An encrypted file is described as far as it can be without decrypting it. |
| `validate` | `adpdf validate FILE [--profile NAME] [--no-content] [--json]` | Validates the file and lists every finding, as [`PdfValidator`](../validation.md) reports it. |
| `repair` | `adpdf repair IN -o OUT [--mode MODE] [--allow-invalidating-signatures] [--json]` | Repairs the file as [`PdfRepairer`](../../guides/repairing-a-document.md) does and writes it to `OUT`, which may be `IN`. |

`merge`, `pages` and `attachments` come with the rest of M06; `split`, `collate`, `images`, `outline` and `unpack` with M07.

### Options

| Verb | Option | Meaning |
|---|---|---|
| every verb | `--json` | Writes the result as the JSON document described below, instead of text. |
| every verb | `-h`, `--help` | Shows the verb's options. |
| `validate` | `--profile NAME` | The profile to validate against. This version has `structural`, the default; the name is read without regard to case. |
| `validate` | `--no-content` | Leaves out the content rules, which decode the streams: the validation reads objects and nothing more ([`IncludeContentRules`](../validation.md)). |
| `repair` | `-o`, `--output OUT` | The file to write. Required. It is written beside its final place and moved into it, so that a failure leaves it as it was. |
| `repair` | `--mode MODE` | `conservative`, the default, an incremental update that leaves the original bytes as they are; or `rebuild`, a full rewrite. |
| `repair` | `--allow-invalidating-signatures` | Writes a repair that voids a signature — a rebuild of a signed file, or a remedy a certification forbids —, which is otherwise refused with exit code 4. |

## Exit codes

One table for every verb. A later verb uses it and never gives a code a second meaning.

| Code | Meaning |
|---|---|
| 0 | The verb did what it was asked, and found nothing at error severity. |
| 1 | Findings at error severity: `validate` found one; `repair` left one it counts as a fault — one only a rebuild repairs, one that cannot be restored. |
| 2 | Usage: an unknown verb or option, a missing argument, a value outside its set. |
| 3 | The input could not be read: missing, not a PDF the reader can open, or encrypted where the verb needs to decrypt it (`repair`, until M16). |
| 4 | Refused by policy: a repair that would void a signature, without `--allow-invalidating-signatures`. |
| 5 | Undecided: nothing failed, and a verdict waits for a person, for missing material or for a check that could not run. No verb answers it yet. |
| 6 | Done at a lower level than asked, as the caller allowed. No verb answers it yet. |
| 7 | The input was read, and the output could not be written. |

## JSON

Every JSON document names its schema under `$schema`. Within a schema's version, members may be added — `info` gains the
pages, labels, outline, fields, attachments and conformance claims as M06 lands them —, never removed or given another
meaning: a reader ignores what it does not know. Each document ends with a line feed.

| Verb | Schema |
|---|---|
| `info` | [`adpdf-info-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-info-1.json) |
| `validate` | [`validation-report-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/validation-report-1.json), what `PdfValidationReport.WriteJson` writes ([Validation](../validation.md)) |
| `repair` | [`adpdf-repair-1.json`](https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-repair-1.json), the [`PdfRepairReport`](../api/AdCodicem.Pdf.Repair.PdfRepairReport.md) |

An enumeration's member is written by its name in camel case: `PdfRepairRemedyKind.RebuildIndex` is `rebuildIndex`,
`PdfSignatureCoverage.WholeFile` is `wholeFile`.

`adpdf info --json` on a signed contract of the corpus, `documents/signed/pyhanko-contract-fr-signed.pdf`:

```json
{
  "$schema": "https://adcodicem.github.io/AdCodicem.Pdf/schemas/adpdf-info-1.json",
  "version": "1.7",
  "encrypted": false,
  "objects": 74,
  "metadata": {
    "title": "Contrat de prestation de services",
    "creator": "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/141.0.0.0 Safari/537.36",
    "producer": "Skia/PDF m141; pyHanko 0.38.2",
    "creationDate": "D:20260913125214+00'00'",
    "modDate": "D:20260302100000Z"
  },
  "revisions": {
    "count": 2,
    "reliable": true,
    "trailingBytes": 0
  },
  "signatures": [
    {
      "kind": "approval",
      "field": "Signature1",
      "subFilter": "adbe.pkcs7.detached",
      "coverage": "wholeFile",
      "revision": 1,
      "signingTime": "D:20260302100000Z"
    }
  ],
  "reader": {
    "repaired": false,
    "diagnostics": []
  }
}
```
