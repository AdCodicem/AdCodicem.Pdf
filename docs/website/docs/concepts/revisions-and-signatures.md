---
title: Revisions and signatures
sidebar_position: 7
description: What a signature covers, how the library tells what a revision after it changed, which changes a certification or a field lock allows, and what it deliberately does not claim.
---

# Revisions and signatures

Every incremental update appends a revision to a file and leaves the earlier ones as they were
([revisions](../guides/revisions.md)). A signature covers the bytes of the revision it closes. Whatever later revisions
append is not covered, and it is where signed documents are attacked: a shadow attack carries content in the signed revision that no viewer shows, then shows it
in an update; an incremental saving attack appends content a viewer displays and no signature covers. Some later changes
are expected — a security store, a document time stamp, a form filled in, a countersignature —, and a certification says
which. `PdfDocument.ClassifyChanges` sets the signed revision against the newest, gives each change a class, and judges it
against the permissions the signed revision declares. It needs no cryptography: it says what changed, never whether a
signature is valid.

## Changes after signing

### A class for each change

The signed revision and the newest are compared object by object, as two revisions are
([revisions](../guides/revisions.md)). Each object added, defined again or freed is given a class from the structure that
reaches it in the newest revision. Only the structures a later revision may legitimately change are walked: the form's
field tree with its widgets, appearances, values and locks; each page's annotations with their appearances and pop-ups;
the document security store; `/Perms`; `/Info` and the metadata stream; and the containers that lead to them — the
catalog, the page tree, the form. A page's contents and resources are never walked, so a change there is *other*.

A container defined again is compared key by key, or item by item, and takes the class its changed keys have: a page whose
only change is its `/Annots` is an annotation change, a catalog whose only change is `/DSS` a security store change, and a
catalog that gains `/OpenAction` is *other*. An object the signed revision held in one use and a later revision puts to
another — a content stream turned into an annotation, a page's font named by a field's appearance and redefined there —
keeps no structure's class: the walk does not see page contents, so only what was a structure's in the signed revision
may stay one. What an appearance or a value refers to, below the structure itself, keeps its class only when it is
added.

The classes are those of [`PdfChangeClass`](../reference/api/AdCodicem.Pdf.Documents.PdfChangeClass.md): unchanged, security store,
document time stamp, form fill, new signature, annotation, metadata, unreferenced, other.

### What the permissions allow

The permissions in force are those the signed revision declares, read from it and never from the newest revision, which
an update may have rewritten: the certification its catalog's `/Perms /DocMDP` names, and the locks of its signed fields.

- A certification's `/P` 1 allows a security store and invisible document time stamps — ISO 32000-2 counts neither as a
  change —; 2 adds filling in forms and signing; 3 adds annotations. A `/P` outside 1 to 3 is read as 1.
- A field lock forbids changing the fields it names, from the signature that sets it.
- *Metadata* is allowed beside another change a save makes, since writers touch `/Info` and the XMP with every save; alone,
  it breaks a certification.
- An approval signature with neither a certification before it nor a lock allows every change, as the specification
  says. Each *other* change after it is still listed: content a viewer shows and no signature covers.

### Attacks it reports, and the ones only a rendering sees

The shadow attacks that redefine what the signed revision showed — a page given another content stream, a font redefined,
a page tree that shows a page the signed revision carried unseen — are *other* changes, forbidden by any certification.
An incremental saving attack after an approval signature is a list of *other* changes. A form field whose new appearance
lies over signed text is a fill of that field, which a certification at `/P` 2 allows: the library names the field and
leaves the overlap to a rendering, which it does not do. Signature wrapping and universal signature forgery give a coverage
that closes no revision, whose changes are not classified.

### When nothing is classified

The verdict is *not analyzed*, with its reason, when the document is encrypted — ciphertext carries random initialization
vectors, so two encryptions of the same value differ, and decryption comes later —, when the revision history is not
reliable, when the signature's coverage is undecidable, and when it closes no revision: with no signed revision there is
nothing to compare the later ones with.
