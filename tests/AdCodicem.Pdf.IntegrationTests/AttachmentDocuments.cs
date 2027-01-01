using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The documents M06's eighth slice holds to the referees: each committed document the library opens, and documents the
/// library wrote with a file at every level — a file pinned on a page from a stream among them —, in a full rewrite and in
/// an incremental update, which the referees must read back byte for byte.
/// </summary>
internal static class AttachmentDocuments
{
    /// <summary>
    /// The committed documents whose manifest names files, encrypted ones waiting for M16. That every other document lists
    /// none, as the manifest says, <c>CorpusAttachmentTests</c> holds without a referee: the step's time bound is the project's
    /// CPU budget.
    /// </summary>
    public static IReadOnlyList<string> Committed =>
        Corpus.PathsWhere(document => document.Origin != "remote" && document.Expect.Attachments is { Length: > 0 }
            && document.Expect.CatalogRecoverable && !document.Expect.Encrypted);

    /// <summary>
    /// Writes the documents the library makes into the output directory, their names starting with <paramref name="prefix"/>
    /// so that two referees running side by side write files of their own, and gives their paths.
    /// </summary>
    public static List<string> Written(RefereeOutput output, string prefix, CancellationToken cancellationToken)
    {
        var written = new List<string>();

        foreach (var mode in (PdfSaveMode[])[PdfSaveMode.FullRewrite, PdfSaveMode.Incremental])
        {
            using var document = new PdfReader().Open(Corpus.PathOf("documents/invoice/qpdf-invoice-with-facturx-xml.pdf"), cancellationToken: cancellationToken);
            var annotation = Annotate(document);

            _ = document.Attachments.Add(Spec("factur-x.xml", "invoice") with
            {
                Collision = PdfAttachmentCollision.Rename,
                MimeType = (PdfMediaType)"text/xml",
                Relationship = PdfAssociatedFileRelationship.Alternative,
                CreationDate = new DateTimeOffset(2026, 12, 13, 10, 0, 0, TimeSpan.FromHours(1)),
            });
            _ = document.Attachments.Add(Spec("données.csv", "a;b\n1;2\n") with { MimeType = (PdfMediaType)"text/csv", Description = "Données" });
            _ = document.Attachments.Add((PdfPageIndex)0, Spec("chart.bin", new string('x', 70_000)) with { Compress = false });
            _ = document.Attachments.Add(annotation, Spec("note.txt", "pinned") with { Relationship = PdfAssociatedFileRelationship.Supplement });

            // A file pinned over an area, its bytes lent as a stream the save reads and leaves open.
            using var lent = new MemoryStream(Encoding.UTF8.GetBytes("lent and pinned"));
            _ = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(40, 40, 60, 60), new PdfAttachmentSpec("pinned.txt", lent) { Description = "Pinned" });

            // Files attached together, more than a leaf of the name tree holds, two of them under each name.
            _ = document.Attachments.AddRange(Enumerable.Range(0, 70).Select(index =>
                Spec(string.Create(CultureInfo.InvariantCulture, $"exhibit-{index / 2}.txt"), string.Create(CultureInfo.InvariantCulture, $"exhibit {index}")) with
                {
                    Collision = PdfAttachmentCollision.Rename,
                }));

            var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"{prefix}-{mode}.pdf"));

            using (var stream = File.Create(path))
            {
                _ = document.Save(stream, new PdfSaveOptions { Mode = mode }, cancellationToken: cancellationToken);
            }

            written.Add(path);
        }

        return written;
    }

    /// <summary>Opens a document of the corpus or of the output directory.</summary>
    public static PdfDocument Open(string path, CancellationToken cancellationToken) =>
        Path.IsPathRooted(path)
            ? new PdfReader().Open(path, cancellationToken: cancellationToken)
            : new PdfReader(CorpusOptions.For(Corpus.Get(path))).Open(Corpus.PathOf(path), cancellationToken: cancellationToken);

    /// <summary>The SHA-256 of an attachment's bytes, as the library reads them, in lower-case hexadecimal.</summary>
    public static string Digest(PdfAttachment attachment)
    {
        using var stream = attachment.OpenRead();
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static PdfAttachmentSpec Spec(string name, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new PdfAttachmentSpec(name, () => new MemoryStream(bytes));
    }

    /// <summary>Adds a text annotation to the first page, and gives its object.</summary>
    private static PdfObjectId Annotate(PdfDocument document)
    {
        var annotation = new PdfDictionary(3);
        annotation.Set(PdfName.Type, PdfName.Get("Annot"));
        annotation.Set(PdfName.Subtype, PdfName.Get("Text"));
        annotation.Set(PdfName.Get("Rect"), new PdfArray([PdfInteger.Create(10), PdfInteger.Create(10), PdfInteger.Create(30), PdfInteger.Create(30)]));
        var reference = document.AddObject(annotation);

        var page = document.Pages[(PdfPageIndex)0];
        var edited = page.Dictionary.Clone();
        var annotations = edited.GetRaw(PdfName.Annots).AsArray()?.Clone() ?? new PdfArray(1);
        annotations.Add(reference);
        edited.Set(PdfName.Annots, annotations);
        document.SetObject(page.Id!.Value, edited);
        return reference.Id;
    }
}
