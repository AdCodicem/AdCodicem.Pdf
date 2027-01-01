---
title: Make pages of images
description: Turn scans and photographs into pages without re-encoding them, choose the page's size, the orientation and what becomes of the metadata, and read what was assumed.
---

# Make pages of images

An image file becomes a page, a TIFF file one for each of its frames, as a part of an assembly, or inserted in an open
document. Its compressed data is the file's own [wherever PDF can hold it](#allow-or-refuse-another-encoding), and no pixel
changes in any case. Memory follows the file's headers, or a few of its rows, rather than its size.

```csharp
var assembler = new PdfAssembler();

var plan = assembler.Analyze(
[
    PdfAssemblyPart.FromFile("statement.pdf"),
    PdfAssemblyPart.FromImage("photograph.jpg"),
    PdfAssemblyPart.FromImage("plan.jp2", new PdfImagePageOptions { PageSize = PdfImagePageSize.TrueSize }),
]);

using var output = File.Create("case-file.pdf");
var report = assembler.Write(plan, output);
```

`FromImage` also takes a factory of streams, which must read and seek: an image is read where it lies, never copied into
memory. The second argument says how the image becomes a page, and the third what the assembly takes of the part — its
title, its labels —, as for any part ([Assemble documents](assemble-documents.md)). A document of images alone declares the
version of PDF its images need, 1.4 at least.

The same options, with a builder
([`PdfImagePageOptionsBuilder`](../reference/api/AdCodicem.Pdf.Documents.PdfImagePageOptionsBuilder.md)):

```csharp
var plan = PdfAssemblyPart.FromImage("plan.jp2", image => image.KeepTrueSize().StripMetadata(), part => part.Titled("Site plan"));
```

In an open document, `InsertImage` puts the page at an index, and the next save writes it. The document opens the image
once and reads it until you dispose of the document, so leave the file as it is until then. An incremental save to a stream
holds what it appends in memory, the image with it: for a large one, save to a path, or set
`PdfSaveOptions.TemporaryDirectory` ([Saving](../reference/saving.md)).

```csharp
document.Pages.InsertImage((PdfPageIndex)2, PdfImageSource.FromFile("photograph.jpg"));
```

From a shell, [`adpdf images`](command-line/make-a-pdf-of-images.md) does the same with the options below.

## Know which files are taken

| File | What the page holds | Refused |
|---|---|---|
| JPEG, baseline or progressive, 8 bits, 1, 3 or 4 components | The file's bytes; gray, RGB or CMYK, or the file's ICC profile. The inverted inks of Adobe's applications are shown as they are meant | Lossless, hierarchical and arithmetic-coded JPEG, JPEG-LS, 12 bits a component, a height given only after the first scan (DNL) |
| JPEG 2000, a JP2 file or a raw codestream | The file's bytes; the colors the file states, and its transparency | A file that states no colors and has neither 1, 3 nor 4 components of color |
| TIFF, of one frame or many: CCITT Group 3, Group 4 and Modified Huffman; LZW, Deflate, PackBits and JPEG; black and white, gray, RGB, CMYK and palettes; strips or tiles | The strips' bytes, each an image of its own, one under another; the frame's colors, or its ICC profile. Some are [written otherwise, without loss](#allow-or-refuse-another-encoding) | BigTIFF, colors stored apart, transparency and other samples beside the colors, floating-point samples, 16-bit samples in PackBits with the least significant byte first, the LZW of TIFF 5.0 and the JPEG of TIFF 6.0 |
| PNG, of every color type and depth | The file's compressed data, its palette, its ICC profile and its transparency. An interlaced image, or one with a transparency of its own for each pixel, is [encoded otherwise](#allow-or-refuse-another-encoding), without loss | A damaged header, a missing or damaged palette, no data or far too little for a very large image, first bytes a transfer changed, or a chunk PNG does not define and says must be understood |

A file that cannot become a page throws `PdfImageException`, from `Analyze` or `InsertImage`, before anything is written.
Its `Fault` says whether the format is unknown, a feature of it is one PDF cannot hold, or the headers are damaged. An image
whose headers are sound and whose data is damaged or cut short becomes a page all the same, which a viewer shows as far as
it decodes. A raw JPEG 2000 codestream does not say what its colors are: four components are read as CMYK, so save an image
with transparency as a JP2 file, which does.

A JPX file, or one of high-throughput coding, uses features many viewers do not decode: it is carried unchanged and
reported (`image.extensions-carried`).

The transparency of a JPEG 2000 file is handed to the viewer, and some viewers do not apply it or show the image's colors
wrong with it: check the ones your readers use, or give such an image as a JPEG.

A PNG file that says what its colors are by a gamma, chromaticities or code points alone has them read as plain gray or RGB,
which is reported (`image.calibration-ignored`); most viewers of images do the same. The page of an animated one shows its
default image (`image.frames-skipped`).

## Allow or refuse another encoding

PDF has no interlaced images, and holds the opacity of each pixel apart from its color. A PNG file that is interlaced, or
that holds an opacity for each pixel, is decoded and compressed again a row at a time: every pixel is the file's, the bytes
are not, and the report says so (`image.rewritten`). One whose palette has partly transparent colors keeps its data, and gains
the opacity of its pixels beside it, reported the same. One transparent color needs neither.

PDF has no filter for some of what a TIFF file holds either. No sample changes, and each case is reported the same:

- samples that are not compressed are compressed with Flate;
- samples of 16 bits, the least significant byte first, are put in PDF's order and compressed with Flate;
- the bits of each byte are put in PDF's order, where the file has them reversed (`FillOrder` 2);
- the JPEG tables that strips share are put in each;
- PackBits data loses the bytes that do nothing, which would end it in a PDF.

Where the data of samples decoded so no longer decodes, what comes before is kept, the rest is zeros, and the report says so
(`image.data-truncated`). Damage that still decodes to as many samples, as a changed bit often does, is not told, nor is
that of data copied as it is.

Encoding an image otherwise takes the time of decoding it, once to check it and once to save it, and of compressing it, where
any other file is copied. An image, or a
strip of a TIFF file, whose samples pass `PdfReaderLimits.MaxDecodedStreamLength`, 256 MB unless you set it, is refused with
`PdfLimitExceededException`, and so is a PNG file whose rows are some millions of pixels long.

To have such a file refused instead, with `PdfImageException`, before anything is written:

```csharp
var options = new PdfImagePageOptions { AllowLosslessRewrites = false };
```

## Know what becomes of a TIFF file's frames

Each frame is a page, in the file's order: a scanner's file of forty sheets is forty pages. Frames that say they are a
smaller copy of another, a preview most often, or its mask are left out and reported (`image.frames-skipped`), and so is a
frame too damaged to read (`image.data-truncated`). `PdfAssemblyPartOptions.Pages` counts the pages made, not the frames of
the file. A file of nothing but smaller copies gives its first. One frame PDF cannot hold refuses the whole file, and the
message says which.

The tags of the file — its description, its date, the scanner's name — never reach the document, whatever the metadata
policy. What a JPEG strip holds itself, a comment or EXIF, follows the policy.

A page cut into strips is drawn as several images, one a strip. A viewer that smooths the edges of images can show a hairline
between two, and strips of a row or a few can nick the letters of a page shown much smaller than it is. The data is whole all
the same, and prints as it should. Where it matters, have the file written with one strip a page first (`tiffcp -r` with the
page's height).

## Choose the page's size

The image's true size is its pixels divided by the resolution its file states. `PdfImagePageOptions.PageSize` says what the
page makes of it:

| Size | The page |
|---|---|
| `PdfImagePageSize.TrueSizeUpToA4`, the default | The image's true size; one larger than an A4 sheet, upright or on its side, is scaled down to it and reported (`image.scaled-down`). A US Letter scan is one: take `TrueSize` or `Fit` to keep it |
| `PdfImagePageSize.TrueSize` | The image's true size, whatever it is |
| `PdfImagePageSize.Fit(box, margin)` | The box you give, the image as large as the margins let it, and centered |

```csharp
var options = new PdfImagePageOptions { PageSize = PdfImagePageSize.Fit(PdfRectangle.Letter, margin: 36) };
```

Scaling draws the image smaller or larger on the page: its pixels stay as they are.

A file that states no resolution, or one no image has, is sized at `FallbackResolution`, 96 dots an inch unless you set it,
and reported (`image.resolution-assumed`). Set it to what your scanner was set to when its files do not say:

```csharp
var options = new PdfImagePageOptions { FallbackResolution = (PdfResolution)300 };
```

## Choose the orientation

A photograph states which way up it was taken, and its page shows it that way: `Orientation` is
`PdfImageOrientation.Exif` by default. The page's drawing is turned or mirrored, not the image, and the page has no
rotation of its own. `PdfImageOrientation.AsStored` draws the rows as the file stores them.

## Keep or strip the metadata

A photograph's file can hold where and when it was taken, the camera's serial number, and a thumbnail of the picture before
it was edited. By default all of it stays in the document, since the image is then the file byte for byte, which evidence
asks for. To send the document to someone who must not have it, strip it:

```csharp
var options = new PdfImagePageOptions { Metadata = PdfImageMetadataPolicy.Strip };
```

A PNG file's metadata — its texts, its date, its EXIF data — is left out in both cases, and reported: a PDF stream holds the
samples of a PNG file alone. Attach the file itself where evidence asks for it
([Attachments](attachments.md)).

The pixels stay the same and the bytes no longer are, which is reported (`image.metadata-stripped`). What decodes the image
and its colors is kept, the ICC profile among it. In a JPEG 2000 file, comments written inside the coded data, past its main
header, are kept too, and so is what cannot be told from the image's data: in a damaged file, or after a JPEG 2000 image
whose last part leaves its length out.

## Read what was assumed

What a page could not take from its file, or took otherwise, is an entry of the report, with the page and the part:

```csharp
foreach (var entry in report.Entries.Where(entry => entry.Code == PdfOperationCode.ImageResolutionAssumed))
{
    Console.WriteLine($"Page {(int)entry.PageIndex! + 1}: {entry.Message}");
}
```

[Assembly report codes](../reference/assembly-report-codes.md#codes-an-image-made-a-page-reports) lists them. For
`InsertImage`, they are in the report of the save, `PdfSaveResult.Report`.
