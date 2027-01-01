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
[`write.version-raised`](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCode.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCode_WriteVersionRaised),
information, naming the two versions and the first feature met that needs the later — the declared version, then the
extensions in the order `/Extensions` names them, the sections written, the change set.

## Minimum versions

| What sets a minimum | Minimum | Source |
|---|---|---|
| The version the document declares | as declared | ISO 32000-2, 7.5.2 and 7.7.2 |
| A developer extension its catalog's `/Extensions` names | its `/BaseVersion` | 7.12 |
| A cross-reference stream or an object stream the save writes | 1.5 | 7.5.7, 7.5.8 |
| A layer added, or a mark or an annotation put in one | 1.5 | 8.11 |
| The name every annotation an `IPdfAnnotator` adds has | 1.4 | 12.5.2 |
| The subject of an annotation | 1.5 | 12.5.6.2 |
| A caption written over a line | 1.7 | 12.5.6.7 |
| A mark seen on paper only, or on the screen only | 1.6 as an annotation, 1.5 in a layer | 12.5.6.22, 8.11 |
| A note, a highlight, a zigzag underline; an annotation less than opaque; the color inside a shape; a line's ending, but those below | 1.4 | 12.5.6 |
| A caret, a polygon, a line through several points; a square or a circle whose rectangle leaves room for its border; an annotation with its date of creation, in a layer or put in a tagged document; the endings `Butt`, `ROpenArrow` and `RClosedArrow` | 1.5 | 12.5.6 |
| A free text; an answer or a review state; a link over pieces of lines, or that opens an attachment; the lines that lead to a line; the ending `Slash` | 1.6 | 12.5.6, 12.6.4.4 |
| A developer extension under the `ISO_` prefix (ISO/TS 32001 to 32004) | 2.0 | 7.12 |
| A UTF-8 text string — a string whose bytes begin `EF BB BF` — in a value of the change set, whether the save then writes the object or not | 2.0 | 7.9.2.2 |

A full rewrite writes a cross-reference stream where `PdfSaveOptions.CrossReference` chooses one, which raises its version to 1.5 at least. Associated files
(`/AF`) set no minimum: PDF/A-3 brought them into 1.7-based files. A UTF-8 string the file holds is written as read and
sets none.

## Versions ISO 32000 does not define

A declared version that ISO 32000 does not define is read as the nearest one it does, reported as
[`write.version-unknown`](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCode.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCode_WriteVersionUnknown),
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
[`write.catalog-version-dropped`](api/AdCodicem.Pdf.Diagnostics.PdfDiagnosticCode.md#AdCodicem_Pdf_Diagnostics_PdfDiagnosticCode_WriteCatalogVersionDropped);
one equal to the header stays. A `/Version` that is not a name of one digit, a period and one digit stays as it is.

## Metadata

In 2.0 output, and in 1.7 output when the change set touches `/Info` or the catalog's metadata stream, a save carries
these entries between the document information dictionary and the XMP packet (ISO 32000-2, 14.3.3):

| `/Info` | XMP | Form in XMP | In 2.0 output |
|---|---|---|---|
| `/Title` | `dc:title` | language alternative, its `x-default` item, other languages kept | moved to XMP |
| `/Author` | `dc:creator` | ordered array, its items joined by `; `, split there again where the packet held more than one | moved to XMP |
| `/Subject` | `dc:description` | language alternative, its `x-default` item, other languages kept | moved to XMP |
| `/Keywords` | `pdf:Keywords` | text | moved to XMP |
| `/Creator` | `xmp:CreatorTool` | text | moved to XMP |
| `/Producer` | `pdf:Producer` | text | moved to XMP |
| `/Trapped` | `pdf:Trapped` | `True`, `False` or `Unknown` | moved to XMP |
| `/CreationDate` | `xmp:CreateDate` | date | kept in both |
| `/ModDate` | `xmp:ModifyDate` | date | kept in both |

| Situation | 2.0 output | 1.7 output |
|---|---|---|
| A round trip, nothing touched | Moved; the packet given what it lacks | Nothing changed |
| The packet holds another value | The packet's kept, `write.metadata-conflict`, the entry reported superseded; a date in `/Info` takes the packet's | Nothing changed |
| The caller changed `/Info` alone | The packet takes the values of the entries the caller changed — other than the file's — and loses those they removed (all of them for `/Info` removed whole), `write.metadata-synchronized`, then moved | The packet takes the values of the entries the caller changed and loses those they removed, `write.metadata-synchronized` |
| The caller changed the packet, or both | Each entry follows the form the caller changed it in, the packet given back what it lacks, then moved; one both forms changed differently keeps the packet's, `write.metadata-conflict` | Each entry follows the form the caller changed it in, the packet given back what it lacks; an untouched one that differs, or one both forms changed differently, keeps the packet's, `write.metadata-conflict` |
| The packet does not parse, or declares a document type | `/Info` kept whole, `write.metadata-not-moved` | Nothing brought in step, `write.metadata-not-moved` |
| A guard cuts the packet's decoding | As a packet that does not parse, the guard's `limit.*` report beside it | As a packet that does not parse, the guard's `limit.*` report beside it |
| A guard cuts the decoding of the file's packet the caller replaced | The guard's `limit.*` report; the caller's packet edited, each of its values taken as changed | The same |
| An entry that is no value of its kind, or text XML cannot hold | Kept where it is, `write.metadata-not-moved` | Kept where it is, `write.metadata-not-moved` |

An entry no edit touched is given to the form that lacks it. An empty value carries nothing in either form: an empty
text of `/Info` is not added to the packet, and an empty item, array or property element of the packet counts as no
value — it never displaces, contradicts or replaces a value of `/Info`, which takes its place. A value `/Info` gives a
language alternative replaces its `x-default` item and any item in another language that held the value replaced, other
languages kept — an assembly's `Information` replaces the base part's in every language —; an entry cleared or removed
takes the whole property out. A property the packet holds at several places, which XMP does not admit, is read at the
last that gives a value — more than white space, and a date where one is expected —, as a tool that adds a value without
finding the older one leaves it. A packet the file holds is edited, not rebuilt: what it held otherwise is kept as
written, a value it replaces taken out, and one description added before its `rdf:RDF` end tag, in the packet's own
encoding. A new packet is UTF-8, in its `xpacket` wrapper with 2 KB of padding, and holds nothing `/Info` did not give.
A value from XMP goes into `/Info` as a text string, PDFDocEncoding where every character has a code there and UTF-16BE
otherwise; a date as `D:YYYYMMDDHHmmSS` and its offset, as precise as XMP gave it. A document claiming PDF/A-1, 2 or 3
written in 2.0 is reported `write.conformance-lost`.

## Developer extensions

A save writes the catalog's `/Extensions` as read. Its entries, `/Type` aside, name a prefix and hold a developer
extensions dictionary or, the form PDF 2.0 added, an array of them. A dictionary sets a minimum when its `/BaseVersion` is
a name of one digit, a period and one digit and its `/ExtensionLevel` an integer; any other sets none, and is written all
the same.

The union of two documents' extensions, which a merge writes, keeps for each prefix the extension of the highest level —
the first document's at equal levels —, or, where either names the prefix in the array form, each level once, in the order
of the levels; the prefixes ordered by their bytes.
