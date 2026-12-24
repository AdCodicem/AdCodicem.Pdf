---
title: Make pages of images
description: Turn scans and photographs into pages without re-encoding them, choose the page's size, the orientation and what becomes of the metadata, and read what was assumed.
---

# Make pages of images

An image file becomes a page as a part of an assembly, or inserted in an open document. Its compressed data is the
file's own wherever PDF can hold it, and no pixel changes in any case. Memory follows the file's headers, or a few of its
rows, rather than its size.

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

## Know which files are taken

| File | What the page holds | Refused |
|---|---|---|
| JPEG, baseline or progressive, 8 bits, 1, 3 or 4 components | The file's bytes; gray, RGB or CMYK, or the file's ICC profile. The inverted inks of Adobe's applications are shown as they are meant | Lossless, hierarchical and arithmetic-coded JPEG, JPEG-LS, 12 bits a component |
| JPEG 2000, a JP2 file or a raw codestream | The file's bytes; the colors the file states, and its transparency | A file that states no colors and has neither 1, 3 nor 4 components of color |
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

Encoding an image otherwise takes the time of decoding and compressing it, where any other file is copied. An image
whose samples pass `PdfReaderLimits.MaxDecodedStreamLength`, 256 MB unless you set it, or whose rows are some millions of pixels long, is refused with
`PdfLimitExceededException`.

To have such a file refused instead, with `PdfImageException`, before anything is written:

```csharp
var options = new PdfImagePageOptions { AllowLosslessRewrites = false };
```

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
and reported (`image.resolution-assumed`). Set it to what your scanner was set to when its files do not say.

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
    Console.WriteLine($"Page {entry.PageIndex}: {entry.Message}");
}
```

[Assembly report codes](../reference/assembly-report-codes.md#codes-an-image-made-a-page-reports) lists them. For
`InsertImage`, they are in the report of the save, `PdfSaveResult.Report`.
