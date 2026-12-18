using iText.Kernel.Pdf;
using iText.Kernel.Utils;
using TextDocument = iText.Kernel.Pdf.PdfDocument;
using TextReader = iText.Kernel.Pdf.PdfReader;

namespace AdCodicem.Pdf.Benchmarks.Comparison.Libraries;

/// <summary>
/// Each scenario as iText's kernel writes it. Its merger carries outlines and, into a tagged document, the structure;
/// forms only through a page copier of the forms add-on, which is not used here, so a field's widgets arrive without
/// the form that names them.
/// </summary>
internal static class ITextScenarios
{
    public static int PageCount(byte[] bytes)
    {
        using var document = Open(bytes);
        return document.GetNumberOfPages();
    }

    public static long DecodeContent(byte[] bytes)
    {
        using var document = Open(bytes);
        long total = 0;

        for (var number = 1; number <= document.GetNumberOfPages(); number++)
        {
            total += document.GetPage(number).GetContentBytes().Length;
        }

        return total;
    }

    /// <summary>
    /// Merges with <see cref="PdfMerger"/>: by default with the outlines and the structure; <paramref name="pagesOnly"/>
    /// leaves both out, as AdCodicem.Pdf's pages-only assembly does.
    /// </summary>
    public static long Merge(byte[][] inputs, Stream output, bool pagesOnly)
    {
        var counting = new PositionKeeper(output);

        using (var merged = new TextDocument(new PdfWriter(counting)))
        {
            var merger = pagesOnly
                ? new PdfMerger(merged, new PdfMergerProperties().SetMergeTags(false).SetMergeOutlines(false))
                : new PdfMerger(merged);

            foreach (var bytes in inputs)
            {
                using var part = Open(bytes);
                merger.Merge(part, 1, part.GetNumberOfPages());
            }
        }

        return counting.Written;
    }

    public static long Split(byte[] bytes, Stream output)
    {
        var counting = new PositionKeeper(output);

        using (var source = Open(bytes))
        using (var extract = new TextDocument(new PdfWriter(counting)))
        {
            var pages = new List<int>();

            for (var number = 1; number <= source.GetNumberOfPages(); number += 2)
            {
                pages.Add(number);
            }

            source.CopyPagesTo(pages, extract);
        }

        return counting.Written;
    }

    /// <summary>Edits the pages in stamping mode, saved in full, or as an incremental update in append mode.</summary>
    public static long Edit(byte[] bytes, Stream output, bool incremental)
    {
        var counting = new PositionKeeper(output);
        var stamping = incremental ? new StampingProperties().UseAppendMode() : new StampingProperties();

        using (var document = new TextDocument(Reader(bytes), new PdfWriter(counting), stamping))
        {
            var first = document.GetPage(1);
            first.SetRotation((first.GetRotation() + 90) % 360);

            if (document.GetNumberOfPages() > 1)
            {
                document.RemovePage(document.GetNumberOfPages());
            }
        }

        return counting.Written;
    }

    /// <summary>Opens the document in stamping mode and closes it: every object written anew, a damaged index rebuilt.</summary>
    public static long Rewrite(byte[] bytes, Stream output)
    {
        var counting = new PositionKeeper(output);

        using (new TextDocument(Reader(bytes), new PdfWriter(counting)))
        {
        }

        return counting.Written;
    }

    private static TextDocument Open(byte[] bytes) => new(Reader(bytes));

    private static TextReader Reader(byte[] bytes) => new(new MemoryStream(bytes, writable: false));

    /// <summary>
    /// Keeps the count of what iText wrote: its writer closes the stream it was given when the document closes, after which
    /// a file stream's position can no longer be read.
    /// </summary>
    private sealed class PositionKeeper(Stream inner) : Stream
    {
        public long Written { get; private set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => Written;

        public override long Position
        {
            get => Written;
            set => throw new NotSupportedException("The stream does not seek.");
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            Written += count;
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            inner.Write(buffer);
            Written += buffer.Length;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream does not read.");

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException("The stream does not seek.");

        public override void SetLength(long value) => throw new NotSupportedException("The stream does not seek.");
    }
}
