using PdfSharp;
using PdfSharp.Pdf.IO;
using SharpDocument = PdfSharp.Pdf.PdfDocument;
using SharpReader = PdfSharp.Pdf.IO.PdfReader;

namespace AdCodicem.Pdf.Benchmarks.Comparison.Libraries;

/// <summary>
/// Each scenario PDFsharp has a call for. It parses the whole file when it opens it, in every mode, and writes a full
/// rewrite only: it takes no part in the incremental updates.
/// </summary>
/// <remarks>
/// PDFsharp 6.5 refuses to read or write until a license is loaded: the AGPL one, under which this project, never
/// distributed, uses it (<c>Directory.Packages.props</c>).
/// </remarks>
internal static class PdfSharpScenarios
{
    static PdfSharpScenarios() => PdfSharpLicense.SetAgplLicense();

    public static int PageCount(byte[] bytes)
    {
        using var document = Open(bytes, PdfDocumentOpenMode.Import);
        return document.PageCount;
    }

    public static long DecodeContent(byte[] bytes)
    {
        using var document = Open(bytes, PdfDocumentOpenMode.Import);
        long total = 0;

        foreach (var page in document.Pages)
        {
            for (var index = 0; index < page.Contents.Elements.Count; index++)
            {
                total += page.Contents.Elements.GetDictionary(index)?.Stream?.UnfilteredValue.Length ?? 0;
            }
        }

        return total;
    }

    /// <summary>Imports every page of every part into a new document: pages and their resources, nothing of the catalog.</summary>
    public static long Merge(byte[][] inputs, Stream output)
    {
        using var merged = new SharpDocument();

        foreach (var bytes in inputs)
        {
            using var part = Open(bytes, PdfDocumentOpenMode.Import);

            foreach (var page in part.Pages)
            {
                merged.AddPage(page);
            }
        }

        merged.Save(output, closeStream: false);
        return output.Position;
    }

    public static long Split(byte[] bytes, Stream output)
    {
        using var source = Open(bytes, PdfDocumentOpenMode.Import);
        using var extract = new SharpDocument();

        for (var index = 0; index < source.PageCount; index += 2)
        {
            extract.AddPage(source.Pages[index]);
        }

        extract.Save(output, closeStream: false);
        return output.Position;
    }

    public static long Edit(byte[] bytes, Stream output)
    {
        using var document = Open(bytes, PdfDocumentOpenMode.Modify);
        var first = document.Pages[0];
        first.Rotate = (first.Rotate + 90) % 360;

        if (document.PageCount > 1)
        {
            document.Pages.RemoveAt(document.PageCount - 1);
        }

        document.Save(output, closeStream: false);
        return output.Position;
    }

    /// <summary>Opens the document to modify it and saves it as it is, which writes every object anew.</summary>
    public static long Rewrite(byte[] bytes, Stream output)
    {
        using var document = Open(bytes, PdfDocumentOpenMode.Modify);
        document.Save(output, closeStream: false);
        return output.Position;
    }

    private static SharpDocument Open(byte[] bytes, PdfDocumentOpenMode mode) =>
        SharpReader.Open(new MemoryStream(bytes, writable: false), mode);
}
