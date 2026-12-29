---
title: Save a document
description: Write a document to a file or a stream, append your edits as an incremental update, check what the save changed, choose the PDF version and the cross-reference format, keep or set its identifier, and decide what to do with a signed document.
---

# Save a document

`PdfDocument.Save` writes the document anew, as a full rewrite, or appends your edits to its file as an incremental update.
This guide shows how to save to a file or a stream, how to read what the save changed, and what to do when the document
is signed. [Saving](../reference/saving.md) describes
everything a save writes.

## Save to a file

Give `Save` the path to write. The file is written beside it under a temporary name, then moved into place, so a save
that fails leaves the file that was there:

```csharp
using AdCodicem.Pdf.Documents;

using var document = new PdfReader().Open("received.pdf");
var result = document.Save("copy.pdf");
```

A document cannot be saved over the file it reads: save to another path, dispose of the document, then move the file.

## Save to a stream

Give `Save` a writable stream, a file's or a `MemoryStream`. The stream stays open:

```csharp
using var output = File.Create("copy.pdf");
var result = document.Save(output);
```

## Save into an ASP.NET Core response

A response body refuses synchronous writes by default. `SaveAsync` writes through `WriteAsync` alone, so the document goes
straight into the response, with no copy in memory; pass the request's token, so that a client that goes away stops the
save:

```csharp
app.MapGet("/copy", async (HttpContext context) =>
{
    using var document = new PdfReader().Open("received.pdf");
    context.Response.ContentType = "application/pdf";
    await document.SaveAsync(context.Response.Body, cancellationToken: context.RequestAborted);
});
```

## Cancel a save and show its progress

Every overload takes a reporter and a token, last. A canceled save throws `OperationCanceledException`, leaves the
document as it was, and, saving to a path, deletes the temporary file and leaves the file there untouched:

```csharp
using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var progress = new Progress<PdfProgress>(report => Console.WriteLine($"{report.Stage} {report.Completed}/{report.Total}"));

try
{
    document.Save("copy.pdf", progress: progress, cancellationToken: cancellation.Token);
}
catch (OperationCanceledException)
{
    Console.WriteLine("Not saved: copy.pdf is as it was.");
}
```

`Writing` counts objects, whose number is known once the last is written; `Copying` counts the bytes of a stream longer
than a megabyte. [Cancellation and progress](../concepts/cancellation-and-progress.md) explains what each check and report
costs.

## Check what the save changed

A full rewrite keeps the document's content and drops what nothing refers to. `result.Diagnostics` says what it
dropped or changed:

```csharp
foreach (var diagnostic in result.Diagnostics)
{
    Console.WriteLine($"{diagnostic.Severity} {diagnostic.Code}: {diagnostic.Message}");
}
```

```text
Information write.unreferenced-dropped: 2 objects, which nothing written refers to, were left out.
```

The [codes a save reports](../reference/diagnostics.md#codes-a-save-reports) lists them.

## Choose the PDF version

By default a save writes the version the document declares. To write PDF 1.7 or PDF 2.0, say so; the version written
is in the result:

```csharp
var result = document.Save("copy.pdf", new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 });
Console.WriteLine(result.Version);
```

```text
2.0
```

A document is never written below the version it needs: asked for 1.7, a document that declares 2.0, or whose catalog
names an extension of PDF 2.0, is written in 2.0, and the result reports `write.version-raised` with the reason. Why, and
what else raises a version, is in [PDF versions](../concepts/pdf-versions.md).

In PDF 2.0, which deprecates most of the document information dictionary, the save moves `/Title`, `/Author` and the
other entries with an XMP equivalent into the XMP metadata, and says so in `result.Diagnostics`
(`write.metadata-moved-to-xmp`); read them back from the packet, not from `/Info`. In 1.7, a save carries an edit of
`/Info` through `SetInfo` into the XMP metadata too. An incremental update does both, as a full rewrite does.

## Choose the cross-reference format

By default, the save locates its objects the way the document did: a classic table for a document read with one, a
cross-reference stream with object streams — smaller, readable from PDF 1.5 on — for one read with a stream. A document
claiming PDF/A-1 keeps a table. To choose, set `CrossReference` and `ObjectStreams`:

```csharp
// The most compact output, for readers from PDF 1.5 on.
var compact = new PdfSaveOptions
{
    CrossReference = PdfCrossReferenceFormat.Stream,
    ObjectStreams = PdfObjectStreamMode.Generate,
};

// The output every reader reads.
var classic = new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Table };

document.Save("copy.pdf", compact);
```

The same, with a builder ([`PdfSaveOptionsBuilder`](../reference/api/AdCodicem.Pdf.Documents.PdfSaveOptionsBuilder.md)):

```csharp
document.Save("copy.pdf", save => save.WriteCrossReferenceStream().PackObjects());
```

Object streams need a cross-reference stream: `Generate` with `Table` is refused. A PDF/A-1 document written with a
stream or object streams no longer conforms, which the result reports as `write.conformance-lost`.

## Keep or set the file identifier

The save keeps the document's permanent identifier, the first element of its `/ID`, and computes a new second one from
the bytes written. To write an identifier of your own, give both elements:

```csharp
var options = new PdfSaveOptions
{
    DocumentId = new PdfDocumentId(permanent: [0x01, 0x02], changing: [0x03, 0x04]),
};

document.Save("copy.pdf", options);
```

## Append your edits as an incremental update

An incremental update writes the file the document was read from as it is, then your edits after it. Nothing already in
the file moves, so what you did not change keeps its bytes:

```csharp
var info = document.Info?.Clone() ?? new PdfDictionary();
info.Set(PdfName.Get("Title"), PdfString.FromText("Reviewed"));
document.SetInfo(info);

var result = document.Save("reviewed.pdf", new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
```

With no edit, the file is written back exactly as it was read. Objects nothing refers to any more stay in the file, and a
removed object stays in its bytes: use a full rewrite when the file must not keep them.

An edit of `/Info` or of the XMP metadata appends the other form brought in step, as a full rewrite writes it: the
packet, written again or added with the catalog that names it, and `/Info`. In the example above, the revision holds the
new title in both.

## Save a signed document

An incremental update keeps every signature: each still covers the bytes it signed, and your edits follow them as a new
revision. Save a signed document so:

```csharp
document.Save("annotated.pdf", new PdfSaveOptions { Mode = PdfSaveMode.Incremental });
```

A signature may forbid the change, as a certification does marks on a page: the save then throws `PdfSignatureInvalidationException`, which
names the field and the permission. Where it allows the change, the save's report says so, under
[`signature.changed-after`](../reference/stamp-report-codes.md#codes-of-a-signed-document-an-extended-form-or-an-xfa-form).

To leave signed documents alone, refuse any change of them:

```csharp
document.Save("marked.pdf", save => save.WriteIncrementally().RefuseSignedDocuments());
```

A full rewrite breaks every signature the document holds, so `Save` refuses a signed document with
`PdfSignatureInvalidationException`, and writes nothing. When a copy whose signatures no longer hold is what you want,
say so, and read which signatures were broken:

```csharp
var options = new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };
var result = document.Save("unsigned-copy.pdf", options);

foreach (var broken in result.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteSignatureInvalidated))
{
    Console.WriteLine(broken.Message);
}
```
