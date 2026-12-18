using UglyToad.PdfPig.Writer;
using PigDocument = UglyToad.PdfPig.PdfDocument;

namespace AdCodicem.Pdf.Benchmarks.Comparison.Libraries;

/// <summary>
/// Each scenario PdfPig has a call for. It has no page edit in place and no incremental update, so it takes no part in
/// those; it writes a document only by building a new one, page by page, which is how it merges, splits and rewrites.
/// </summary>
internal static class PdfPigScenarios
{
    public static int PageCount(byte[] bytes)
    {
        using var document = PigDocument.Open(bytes);
        return document.NumberOfPages;
    }

    /// <summary>Parses every page into operations and letters: PdfPig has no call that stops at the decoded content.</summary>
    public static long DecodeContent(byte[] bytes)
    {
        using var document = PigDocument.Open(bytes);
        long total = 0;

        for (var number = 1; number <= document.NumberOfPages; number++)
        {
            total += document.GetPage(number).Operations.Count;
        }

        return total;
    }

    public static long Merge(byte[][] inputs, Stream output)
    {
        var streams = new Stream[inputs.Length];

        for (var index = 0; index < inputs.Length; index++)
        {
            streams[index] = new MemoryStream(inputs[index], writable: false);
        }

        PdfMerger.Merge(streams, output);
        return output.Position;
    }

    public static long Split(byte[] bytes, Stream output)
    {
        int count;

        using (var document = PigDocument.Open(bytes))
        {
            count = document.NumberOfPages;
        }

        // PdfPig numbers pages from 1: pages 1, 3, 5… are the indexes 0, 2, 4… the others take.
        var pages = new int[(count + 1) / 2];

        for (var index = 0; index < pages.Length; index++)
        {
            pages[index] = (index * 2) + 1;
        }

        PdfMerger.Merge([new MemoryStream(bytes, writable: false)], output, [pages]);
        return output.Position;
    }

    /// <summary>Rebuilds the document page by page: the only way PdfPig writes one it read.</summary>
    public static long Rewrite(byte[] bytes, Stream output)
    {
        PdfMerger.Merge([new MemoryStream(bytes, writable: false)], output);
        return output.Position;
    }
}
