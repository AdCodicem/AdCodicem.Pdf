---
title: Merge fidelity
sidebar_position: 12
description: What an assembly carries from each document into the one it writes, what it changes so that they fit together, why it reports everything it could not carry, and what later milestones add.
---

# Merge fidelity

Keeping the pages is the easy half of a merge, and the half most merges stop at. A document is more than its pages: its
catalog holds the labels a viewer shows in place of page numbers, the named destinations its links lead to, its
bookmarks, its form, its layers, its attachments, its logical structure, and the claims it makes about its own
conformance. A merge that copies the pages and drops the rest writes a file that opens and shows the right pages, and has
lost what made them usable: the link to "Annex 2" goes nowhere, two forms that both called a field `Name` now share one
value, a layer that was hidden is printed.

An assembly is held to one rule: every structure of every document is either carried into the document written or named
in the report, never left out in silence. [`IPdfAssembler.Write`](../reference/api/AdCodicem.Pdf.Documents.IPdfAssembler.md)
returns a [`PdfOperationReport`](../reference/api/AdCodicem.Pdf.Documents.PdfOperationReport.md) for that;
[Assemble documents](../guides/assemble-documents.md) says how to read it, and
[Assembly report codes](../reference/assembly-report-codes.md) lists what it can say. A check that the output opens with
the right number of pages passes on the worst merge; the report is what tells a good one from it.

Pages inserted into a document in place ([Edit pages](../guides/edit-pages.md#insert-pages-of-another-document)) are an
assembly of two parts, the document the first and kept where it is: the same copy, the same policies and the same rule
hold, and the save's report says what the pages could not carry.

## What travels with a page

Copying a page copies what it needs — its content, its resources, its annotations and what they refer to —, renumbered
into the document written. Four choices keep that copy faithful and small.

- **Streams travel encoded.** Content, images and fonts are copied as their file wrote them, never compressed
  again: the pages show the bytes their producer wrote, and a copy costs what reading them costs.
- **Equal resources are written once.** Documents from one producer often embed the same font or logo. A resource is
  keyed by a hash of its bytes and of what it refers to, so that two equal copies, numbered differently in their files,
  are written once; a color profile is compared on its decoded bytes, one sRGB profile being the same profile however a
  producer compressed it, as far as `PdfReaderLimits.MaxProfileDecodeLength` lets a document's profiles decode
  ([Reader limits](../reference/reader-limits.md)). Pages, their content streams and what belongs to a document's
  logical structure are never shared: changing one page must never change another, and a structure key belongs to one
  document's structure. `PdfAssemblyOptions.Deduplicate` turns the sharing off, each part's objects then copied as its
  own — a larger file, for a caller who will edit one part's resources without touching another's.
- **Resources no content names stay behind.** A producer often gives every page one list of all the document's fonts and
  images. Where pages are taken out of their document, each is written with the resources its content can reach: any name
  the content writes, whatever it is written for, keeps the resource of that name, in the page and in the forms, patterns,
  glyphs, masks and annotation appearances it leads to. The content is decoded for this, which is what it adds to the cost of the copy, and still written as it was encoded.
  The rule errs on the side of keeping: a resource kept for nothing costs bytes, one lost would break the page. A page
  whose content does not decode keeps them all; once a form, a pattern or a font does not, so do that page and
  those after it.
- **What leads out of a page is rewritten, not followed.** A page points at the node above it, an annotation at its page,
  a link at another page. A copy never follows those: they would drag a whole page tree, or another document's pages, in
  with it. Every page of the document written is numbered before any is copied, so that each reference to a page leads to
  its copy, and a reference to a page not taken leads to nothing — which the structure that held it reports: the link
  removed, the bookmark left without a destination.

## The catalog, one policy per entry

Each entry a document's catalog can hold has a written policy for what an assembly does with it, chosen by what the entry
means once its document is a part of another. One part is the base — the first, unless the caller names another —: where
only one document's entry can stand, it is the base's, and so are the version and cross-reference format a save would
keep. [M06](/project/milestones/M06) gives the policy of every entry; they fall into five kinds.

| Kind | Entries | Why |
|---|---|---|
| Rebuilt for the document written | The page tree, the page labels, the version | They describe the whole document, so no part's can stand: the pages form one balanced tree; each page keeps its label, or the plan gives new ones; the version is raised to what any part needs |
| Merged by name, renamed where two collide | Named destinations, attachments, the other name trees, form fields, structure types, classes and identifiers | Two documents may give one name to two things. A name is the text it reads as, whatever its encoding, since that is what a viewer opens. The first keeps it; a later one takes a suffix (`~2`, `_2`) in its own encoding, and what names it in the document's objects is rewritten. A script that names it in its text is not |
| Unioned | Extensions, layers, output intents, requirements, document-level associated files | Each part's are true of its pages, and stay true in the document written. Two layers of one name stay two layers; two output intents that name different profiles for one purpose conflict, and the base's is kept |
| The base's | Viewer preferences, page mode and layout, open action, document actions, base URI, metadata and document information | They describe how one document opens, prints or names itself; another part's describe a document that no longer exists. The caller's own values replace the base's preferences, its open action, its document information and its metadata, the two forms of which are then kept in step as a save keeps them, and a case file opens on its bookmarks by default |
| Left out | Signature material, usage rights, a portfolio's collection, and any entry no policy names | They are true of a part as it was signed or packaged, or nothing says what they mean in another document. An entry no policy names is still the base's, and each other part's is reported by name |

Bookmarks follow their part: each part's outline is kept at the top level, put under a bookmark titled for the part — what
a case file wants, and the default —, or left out, as the caller chooses for each part. An outline the caller gives takes the
place of them all ([Edit bookmarks](../guides/outlines.md)).

## Forms

A form field is found by its full name, and two fields of one name in a document are one field: they share a value. Two
contracts that both call a field `Name`, merged as they are, would show one party's name in both. The later document's
field is renamed by default (`Name_2`); fields are joined only when the caller asks for it
([`PdfFieldCollisionPolicy`](../reference/api/AdCodicem.Pdf.Documents.PdfFieldCollisionPolicy.md)), and two fields of
different types never are. Values are carried untouched, and no appearance is drawn again. A document that asks viewers
to draw its fields' appearances again makes them do so for every document's fields, which the report says, since it
changes how the others look. An XFA form describes its whole document and cannot describe two: it goes, reported, and the
fields a hybrid form also has stay.

## Conformance claims

A PDF/A or PDF/UA claim is a promise in a document's metadata, which the next reader trusts or checks. A merge can break
it where no part's own check would show: an untagged part in a PDF/UA volume, two output intents that disagree, layers
that lose the names the standard asks for, a version the standard does not admit. The base's claim is kept only while
every part makes the same claim and the merge breaks none of the standard's rules it can check; otherwise it is removed,
and the report says which claim and why. A packet the caller gives stands in for the base's: its claims are held to the
same test, a claim the base made that it drops is reported too, and a PDF/UA claim falls with a title the caller's
document information leaves out. An assembly never brings a document into conformance
— that is [M20](/project/milestones/M20)'s —, and never leaves a claim it has reason to doubt.

## Signed and certified documents

A signature covers bytes: those of the file as it was signed. A merged document is new bytes, so no signature survives a
merge, and none is written as though it had. What becomes of a signed part is a policy,
[`PdfSignedPartPolicy`](../reference/api/AdCodicem.Pdf.Documents.PdfSignedPartPolicy.md): by default its pages are
carried with their signature fields and appearances, without the signatures, each reported — a signed widget an earlier
tool split from its form among them, which makes its part signed as a field does —; `AttachOriginal` attaches the
signed original to the part's first page as well, so that the evidence stays verifiable and travels with the pages it
covers; `Refuse` refuses the part. Usage rights, and what a signature's validation relies on (`/DSS`, `/Legal`), go with
the signatures, reported.

A certification is stronger: its author forbade the changes a merge makes. A certified part is refused before anything is
written ([`PdfCertifiedPartPolicy`](../reference/api/AdCodicem.Pdf.Documents.PdfCertifiedPartPolicy.md)), unless the
caller insists, and its certification is then reported void. [Revisions and signatures](revisions-and-signatures.md) says
what a signature covers and what it allows after it.

## Logical structure

A tagged document's structure says what its content is — headings, paragraphs, tables — for assistive technology and
extraction. An assembly recombines the parts' structures rather than dropping them
([ADR 17](/project/adr/conformance-actively-preserved-plus-a-built-in-validator)): one `Document` element, each part's
structure under a `Part` element titled for it by default
([`PdfStructurePolicy`](../reference/api/AdCodicem.Pdf.Documents.PdfStructurePolicy.md)), the types, classes and
identifiers two parts use differently renamed. Where a part's language differs from the base's, its `Part` element says
so, and no text loses its language. An untagged part among tagged ones leaves its content outside the structure, which
the report says, and a PDF/UA claim does not survive it.

## What later milestones add

An assembly copies pages and merges what documents hold; it changes nothing a page shows, and some structures wait for
later milestones.

- [M07](/project/milestones/M07) completes the work on a case file's pages: splitting a volume, the full grammar of page
  selection, editing bookmarks, links between documents (`GoToR`, `GoToE`) rewritten once their documents are one —
  the renames an assembly reports are what it rewrites them from —, resources no page uses pruned, and images made into
  pages. A portfolio given as a part carries its own pages alone;
  [unpacking it](../guides/portfolios.md) makes a volume of its members.
- [M09](/project/milestones/M09) acts on what pages show: stamps, headers and footers, page numbers and Bates numbers
  printed on the pages, overlays, several pages to a sheet, rotation flattened, pages fitted to a size. A case file's
  continuous numbering is printed then; until it is, the labels a viewer shows carry it.
- Other milestones lift the rest: an encrypted part is refused until [M16](/project/milestones/M16) decrypts it, which
  also fills and flattens forms; [M11](/project/milestones/M11) draws field and annotation appearances;
  [M23](/project/milestones/M23) joins the subsets of one font that several parts embed; and
  [M26](/project/milestones/M26) signs the volume an assembly wrote.
