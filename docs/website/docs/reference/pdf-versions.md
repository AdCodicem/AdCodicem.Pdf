---
title: PDF versions
description: The version a save writes, the minimum version each feature needs, and how developer extensions are read and written.
---

# PDF versions

What `PdfSaveOptions.Version` chooses, and what raises it. Why the policy is the one it is, is in
[PDF versions](../concepts/pdf-versions.md).

## The version written

| `PdfSaveOptions.Version` | Version asked |
|---|---|
| null (default) | The version the document declares, `PdfDocument.Version`: the later of its header's and its catalog's `/Version` — the change set's catalog where the caller changed it —; the catalog's when the header names none; 1.7 when neither does |
| `PdfOutputVersion.Pdf17` | 1.7 |
| `PdfOutputVersion.Pdf20` | 2.0 |

The version written, `PdfSaveResult.Version` and the header's, is the later of the version asked and the minimum below.
When the minimum is later, the save reports
[`write.version-raised`](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCodes.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCodes_WriteVersionRaised),
information, naming the two versions and the first feature met that needs the later — the declared version, then the
extensions in the order `/Extensions` names them, the sections written, the change set.

## Minimum versions

| What sets a minimum | Minimum | Source |
|---|---|---|
| The version the document declares | as declared | ISO 32000-2, 7.5.2 and 7.7.2 |
| A developer extension its catalog's `/Extensions` names | its `/BaseVersion` | 7.12 |
| A cross-reference stream or an object stream the save writes | 1.5 | 7.5.7, 7.5.8 |
| A developer extension under the `ISO_` prefix (ISO/TS 32001 to 32004) | 2.0 | 7.12 |
| A UTF-8 text string — a string whose bytes begin `EF BB BF` — in a value of the change set, whether the save then writes the object or not | 2.0 | 7.9.2.2 |

A full rewrite writes a cross-reference stream where `PdfSaveOptions.CrossReference` chooses one, which raises its version to 1.5 at least. Associated files
(`/AF`) set no minimum: PDF/A-3 brought them into 1.7-based files. A UTF-8 string the file holds is written as read and
sets none.

## Versions ISO 32000 does not define

A declared version that ISO 32000 does not define is read as the nearest one it does, reported as
[`write.version-unknown`](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCodes.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCodes_WriteVersionUnknown),
warning.

| Declared | Read as |
|---|---|
| 1.0 to 1.7, 2.0 | itself |
| 1.8, 1.9 | 1.7 |
| above 2.0 | 2.0 |
| below 1.0, or none | 1.7, as a new document |

A header that names no version leaves the catalog's `/Version`, when it is a version, the one the document declares,
reported as well. An extension's base version is read the same way — 1.8 as 1.7, 2.5 as 2.0, the message giving the base
version as written —, but for one below 1.0, which sets no minimum.

## The catalog's `/Version`

A full rewrite writes the version in the header and removes a catalog `/Version` that names another — a lower one, or a
later one ISO 32000 does not define, read as the version written —, reporting
[`write.catalog-version-dropped`](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCodes.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCodes_WriteCatalogVersionDropped);
one equal to the header stays. A `/Version` that is not a name of one digit, a period and one digit stays as it is.

## Developer extensions

A save writes the catalog's `/Extensions` as read. Its entries, `/Type` aside, name a prefix and hold a developer
extensions dictionary or, the form PDF 2.0 added, an array of them. A dictionary sets a minimum when its `/BaseVersion` is
a name of one digit, a period and one digit and its `/ExtensionLevel` an integer; any other sets none, and is written all
the same.

The union of two documents' extensions, which a merge writes, keeps for each prefix the extension of the highest level —
the first document's at equal levels —, or, where either names the prefix in the array form, each level once, in the order
of the levels; the prefixes ordered by their bytes.
