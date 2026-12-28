# 73. The Liberation fonts in a package of their own, and one of them in the core

Date: 2026-12-28

## Status

Accepted on 2026-12-28 by the maintainer. Settles what [ADR 11](0011-fonts-an-explicit-registry-an-embedded-ofl-set-optional-web.md)
left open: which fonts the embedded set holds, where, and in what form. Closes #34.

## Context

A container has no fonts. For the first document to come out right, the library must carry some, under a license that allows it.

The set has a second use. A received document may leave out Helvetica, Arial, Times New Roman or Courier New; to give it a font it can
embed without moving a line break, the substitute must have the same widths.

The SIL Open Font License asks two things of whoever ships its fonts: the license and the copyright travel with them, and a modified
font does not keep a name its author reserved. "Liberation" is reserved. The license counts a change of format as a modification.

## Decision

1. **The set is Liberation 2.1.5**: Sans, Serif and Mono, each regular, bold, italic and bold italic. Its widths are Arial's, Times New
   Roman's and Courier New's.
2. **It ships in a package of its own, `AdCodicem.Pdf.Fonts`**, which `AdCodicem.Pdf.Html` will reference.
3. **The core carries one face, Liberation Sans Regular**, so that it can write a document with an embedded font alone.
4. **Each face is the release's own file, compressed with Brotli and nothing else.** A test holds each, once decompressed, to the
   release's SHA-256. The files come from the upstream release: a distribution's package is a rebuild, with other bytes.
5. **`NOTICE` gives the license and the copyright**, and goes with every package and executable that holds a face. The license
   expression of `AdCodicem.Pdf.Fonts` is `MIT AND OFL-1.1`; that of the core and the tool stays `MIT`, which is what nearly all of them
   is, as it does for the data they hold under other licenses.
6. **A font stands for another only where no font registered has its name.** Arial, Helvetica and `sans-serif` give Liberation Sans; Times
   New Roman, Times and `serif`, Liberation Serif; Courier New, Courier and `monospace`, Liberation Mono. A registry given no font holds
   the core's face.

What was checked and measured:

| | Release's files | As shipped |
|---|---:|---:|
| The twelve faces | 4,359,164 bytes | 1,949,264 bytes |
| The core's face | 410,712 bytes | 169,061 bytes |
| The package `AdCodicem.Pdf.Fonts` | | 1.97 MB |
| What the core's assembly gains | | 169 KB, for 2.72 MB in all |

- **Widths.** They are those Word, Distiller and PDFMaker wrote for these three families in six documents of the corpus, within a
  thousandth of the size.
- **Adobe's own Helvetica and Times differ** from Arial and Times New Roman, and so from the set, in five characters of
  `WinAnsiEncoding`: `¯`, `±`, `µ`, `·` and `÷`.
- **Embedding.** Every face states no restriction (`fsType` 0). The license's FAQ allows a document to embed a font whole or as a subset,
  without the terms on modification (1.12).
- **Compression.** The same FAQ says that a compressed structure around a font left intact inside asks for no change of name (5.9).

## Rejected alternatives

- **WOFF 2.0**, first chosen: 1.66 MB for the twelve, 147 KB for the core's. It rewrites the outlines and does not give the release's bytes
  back, so whether the font is unmodified is a question to argue. The FAQ accepts a WOFF whose font data is unchanged (2.2.1); Brotli
  alone, 0.29 MB heavier, leaves nothing to argue, and a hash proves it.
- **The whole set in the core**: 1.95 MB for every caller, most of whom read and assemble.
- **No font in the core**: a stamp on a PDF/A document would need a second package, or a font that is not embedded, which PDF/A forbids.
- **A subset of the faces, or fonts under another name**: a modified version to rename and maintain.

## Consequences

- A document written with no font registered embeds its font, in a container as anywhere.
- The set covers Latin, Greek and Cyrillic, and has the letters of Hebrew. Other scripts, Chinese, Japanese and Korean above all, need a
  font of the caller's.
- A registry built with the set holds its twelve files decompressed, 4.4 MB. The core's face is decompressed when it is read, and not held.
- Moving to another release of Liberation means running `tools/liberation-fonts/compress.cs`, changing the hashes the test holds, and
  comparing the widths again.
