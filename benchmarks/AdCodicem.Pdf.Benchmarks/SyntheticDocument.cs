using System.Text;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Builds a valid PDF of a chosen size, so the reader can be measured on something realistic.</summary>
internal static class SyntheticDocument
{
    /// <summary>Builds a document of <paramref name="pageCount"/> pages, each with a content stream of <paramref name="contentBytes"/>.</summary>
    /// <param name="pageCount">How many pages.</param>
    /// <param name="contentBytes">How many bytes each page's content stream holds.</param>
    /// <param name="lengthError">
    /// How many bytes each content stream's <c>/Length</c> declares more than it holds: 0 for a valid document, 2 for the
    /// lengths Acrobat Distiller 3 wrote, which run over the end-of-line before <c>endstream</c>.
    /// </param>
    public static byte[] Create(int pageCount, int contentBytes, int lengthError = 0)
    {
        using var stream = new MemoryStream();
        var offsets = new Dictionary<int, long>();

        Write(stream, "%PDF-1.7\n");
        stream.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        var pageNumbers = new List<int>();
        var next = 3;
        var content = new string('A', contentBytes);

        for (var i = 0; i < pageCount; i++)
        {
            var pageNumber = next++;
            var contentNumber = next++;
            pageNumbers.Add(pageNumber);

            offsets[pageNumber] = stream.Position;
            WriteObject(
                stream,
                pageNumber,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents {contentNumber} 0 R >>");

            offsets[contentNumber] = stream.Position;
            WriteObject(stream, contentNumber, $"<< /Length {content.Length + lengthError} >>\nstream\n{content}\nendstream");
        }

        offsets[1] = stream.Position;
        WriteObject(stream, 1, "<< /Type /Catalog /Pages 2 0 R >>");

        offsets[2] = stream.Position;
        var kids = string.Join(' ', pageNumbers.Select(number => $"{number} 0 R"));
        WriteObject(stream, 2, $"<< /Type /Pages /Count {pageCount} /Kids [{kids}] >>");

        var size = next;
        var xrefOffset = stream.Position;
        Write(stream, "xref\n");
        Write(stream, $"0 {size}\n");
        Write(stream, $"{0:D10} {65535:D5} f \r\n");

        for (var number = 1; number < size; number++)
        {
            var offset = offsets.GetValueOrDefault(number);
            Write(stream, $"{offset:D10} {0:D5} n \r\n");
        }

        Write(stream, "trailer\n");
        Write(stream, $"<< /Size {size} /Root 1 0 R >>\n");
        Write(stream, $"startxref\n{xrefOffset}\n%%EOF\n");

        return stream.ToArray();
    }

    /// <summary>
    /// Builds a tagged document of <paramref name="pageCount"/> pages, flat as a word processor writes one: a <c>Document</c>
    /// element listing <paramref name="perPage"/> <c>P</c> elements a page, each marking one piece of its page's content, and a
    /// parent tree of one array a page.
    /// </summary>
    public static byte[] Tagged(int pageCount, int perPage)
    {
        using var stream = new MemoryStream();
        var offsets = new Dictionary<int, long>();
        Write(stream, "%PDF-1.7\n");
        stream.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        // 1 catalog, 2 page tree, 3 structure root, 4 the Document element, 5 parent tree; then each page, its content, its elements.
        const int First = 6;
        var stride = 2 + perPage;
        var kids = new StringBuilder();
        var elements = new StringBuilder();
        var nums = new StringBuilder();

        for (var p = 0; p < pageCount; p++)
        {
            var page = First + (p * stride);
            var content = new StringBuilder();
            _ = kids.Append(page).Append(" 0 R ");
            _ = nums.Append(p).Append(" [");

            for (var e = 0; e < perPage; e++)
            {
                var number = page + 2 + e;
                _ = content.Append("/P <</MCID ").Append(e).Append(">> BDC BT /F1 10 Tf 10 ").Append(10 + (e * 30)).Append(" Td (x) Tj ET EMC\n");
                _ = elements.Append(number).Append(" 0 R ");
                _ = nums.Append(number).Append(" 0 R ");
                offsets[number] = stream.Position;
                WriteObject(stream, number, $"<< /Type /StructElem /S /P /P 4 0 R /Pg {page} 0 R /K {e} >>");
            }

            _ = nums.Append("] ");
            offsets[page] = stream.Position;
            WriteObject(
                stream,
                page,
                $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents {page + 1} 0 R /StructParents {p} /Resources << /Font << /F1 << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> >>");
            offsets[page + 1] = stream.Position;
            WriteObject(stream, page + 1, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }

        offsets[1] = stream.Position;
        WriteObject(stream, 1, "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 3 0 R /MarkInfo << /Marked true >> /Lang (en) >>");
        offsets[2] = stream.Position;
        WriteObject(stream, 2, $"<< /Type /Pages /Count {pageCount} /Kids [{kids}] >>");
        offsets[3] = stream.Position;
        WriteObject(stream, 3, $"<< /Type /StructTreeRoot /K 4 0 R /ParentTree 5 0 R /ParentTreeNextKey {pageCount} >>");
        offsets[4] = stream.Position;
        WriteObject(stream, 4, $"<< /Type /StructElem /S /Document /P 3 0 R /K [{elements}] >>");
        offsets[5] = stream.Position;
        WriteObject(stream, 5, $"<< /Nums [{nums}] >>");
        Trailer(stream, offsets, First + (pageCount * stride));
        return stream.ToArray();
    }

    private static void Trailer(Stream stream, Dictionary<int, long> offsets, int size)
    {
        var xrefOffset = stream.Position;
        Write(stream, "xref\n");
        Write(stream, $"0 {size}\n");
        Write(stream, $"{0:D10} {65535:D5} f \r\n");

        for (var number = 1; number < size; number++)
        {
            Write(stream, $"{offsets.GetValueOrDefault(number):D10} {0:D5} n \r\n");
        }

        Write(stream, "trailer\n");
        Write(stream, $"<< /Size {size} /Root 1 0 R >>\n");
        Write(stream, $"startxref\n{xrefOffset}\n%%EOF\n");
    }

    private static void WriteObject(Stream stream, int number, string body)
    {
        Write(stream, $"{number} 0 obj\n");
        Write(stream, body);
        Write(stream, "\nendobj\n");
    }

    private static void Write(Stream stream, string text)
    {
        var bytes = Encoding.Latin1.GetBytes(text);
        stream.Write(bytes, 0, bytes.Length);
    }
}
