---
title: PDF versions
sidebar_position: 6
description: Why a save writes the version a document declares unless told otherwise, why it raises it rather than refuse, and why it never lowers it.
---

# PDF versions

Two families of standards pull a PDF writer apart. PDF/A-2, PDF/A-3 — and so Factur-X and ZUGFeRD — and PDF/UA-1 are
built on PDF 1.7; PDF/A-4, PDF/UA-2 and the ISO/TS 32001 to 32004 extensions on PDF 2.0. A library that wrote only one
would keep its callers from the other, so the caller chooses ([ADR 40](/project/adr/the-caller-chooses-pdf-1-7-or-2-0-output)):
`PdfSaveOptions.Version` is `Pdf17`, `Pdf20`, or nothing.

## Nothing chosen: the version the document declares

A document read from a file keeps the version it declares — the later of its header's and its catalog's `/Version`, as
`PdfDocument.Version` gives it — and a document that declares none is written as a new one is, in 1.7. That is the
default because a version is a promise other standards rest on: a file claiming PDF/A-1, 2 or 3 must read `%PDF-1.n`,
and written in 2.0 it would lose its claim. Left alone, a save changes no promise the caller did not ask it to change.

## Raised, never lowered

A document is never written below the version it needs. That minimum is the version it declares, the base version of
each developer extension its catalog names, and the version of each feature the save writes — a cross-reference stream
needs 1.5, a UTF-8 text string 2.0. The version written is the later of the one asked and that minimum, and when the
minimum wins the save says so, `write.version-raised`, naming what needed it: a raise is never silent.

Lowering a version would be the other way out, and the library does not take it: writing a 2.0 document as 1.7 needs an
analysis of every feature it uses and a way to drop or translate each, which nothing here has. Asked for 1.7, a 2.0
document stays 2.0, reported.

A raise reads only what the save knows before its first byte, since the header comes first and the output is written
forward only: the version the document declares, its catalog's `/Extensions`, the sections the save writes, and the
caller's own values in the change set. A UTF-8 string the file itself holds, in a file that declares 1.7, is written as
read: the file was invalid as read, which [validation](validation.md) reports, and a save does not repair what nobody
asked it to.

## Versions that do not exist

Files declare versions ISO 32000 never defined: PDFMaker 11 wrote `%PDF-1.8`. A save reads such a version as the nearest
that exists — 1.8 and 1.9 as 1.7, anything above 2.0 as 2.0 — and reports it, `write.version-unknown`; a catalog
`/Version` naming one is removed once read so, rather than carried into a file that would declare it again. A header that
names no version leaves the catalog's `/Version` the document's declaration; with neither, the document is written as a
new one is, in 1.7, reported the same way.

## The catalog's `/Version`

ISO 32000-1 counts the catalog's `/Version` only when it is later than the header, and poppler and PDFBox read it so; but
its 7.5.2 also says the catalog's version is used instead of the header's, and MuPDF, pdf.js and PDFium read it that way.
Kept below the header written, the entry would make half the readers see a file rewritten in 2.0 as 1.7, so a full
rewrite removes a lower one, `write.catalog-version-dropped`, and keeps one equal to the header
([#240](https://github.com/AdCodicem/AdCodicem.Pdf/issues/240)).

## Developer extensions

A developer extension says a file uses a vendor's additions to a base version — Adobe's extension levels over 1.7, ISO's
own extensions under the `ISO_` prefix over 2.0. A save writes the catalog's `/Extensions` as read, and the version it
writes is at least each extension's base version; an `ISO_` extension, which only PDF 2.0 defines, raises the output to
2.0. A merge of documents will write the union of their extensions, each prefix at its highest level.

## What is still to come

PDF 2.0 deprecates the document information dictionary in favor of XMP: a 2.0 output carries `/Info`'s values into the
XMP packet, and 1.7 output keeps the two in step when an edit touches one. That arrives with M03's slice 8; until then a
save in 2.0 writes the header and the minimum, and leaves the metadata as it was. An incremental update, which cannot
change the header, raises the version through the catalog's `/Version`; it arrives with slice 6.

The minimum versions, the extensions' model and the codes a save reports are listed in the
[PDF versions reference](../reference/pdf-versions.md).
