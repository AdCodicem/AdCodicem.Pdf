using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Files whose chain holds a cross-reference section the reader keeps though it reads it only in part — a table the end of
/// the file cuts before its trailer (#207), a table whose row that is no row ends a subsection, a stream that holds fewer
/// rows than it declares (#210) — or one it cannot read, beside older revisions whose rows must not stand for what the
/// section lost; and tables that hold no subsection (#222). Offsets are counted from the header, which starts the file.
/// </summary>
internal static class PartialFiles
{
    /// <summary>
    /// #207's shape: the catalog, an empty page tree and object 4, <c>(object 4)</c>, then a table that indexes object 4
    /// alone, which nothing names; object 3, <c>(object 3)</c>; an update whose table indexes the catalog and the page tree
    /// and names through <c>/Prev</c> the table that ends the file, <c>xref:3</c>, of which the end of the file leaves
    /// <paramref name="rows"/>: its trailer, which would have named the older table, is lost.
    /// </summary>
    public static string CutUpdate(string rows = "3 1\n{row:3}\n") => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [] /Count 0 >>
        endobj
        4 0 obj
        (object 4)
        endobj
        xref
        4 1
        {row:4}
        trailer
        << /Size 5 >>
        3 0 obj
        (object 3)
        endobj
        xref
        0 3
        {free}
        {row:1}
        {row:2}
        trailer
        << /Size 5 /Root 1 0 R /Prev {xref:3} >>
        startxref
        {xref:2}
        %%EOF
        xref

        """ + rows;

    /// <summary>
    /// #207's shape where <c>startxref</c> names the table the end of the file cuts, <c>xref:2</c>, after the rows of objects
    /// 0 to 3: an older table, which nothing names, indexes the catalog, the page tree and object 4, and its trailer gives
    /// <c>/Root</c>; the cut table's trailer is lost.
    /// </summary>
    public const string CutFirst = """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [] /Count 0 >>
        endobj
        4 0 obj
        (object 4)
        endobj
        xref
        0 3
        {free}
        {row:1}
        {row:2}
        4 1
        {row:4}
        trailer
        << /Size 5 /Root 1 0 R >>
        3 0 obj
        (object 3)
        endobj
        startxref
        {xref:2}
        %%EOF
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}

        """;

    /// <summary>
    /// The catalog, an empty page tree, objects 3 and 4, and the only table, which <c>startxref</c> names and the end of the
    /// file cuts after the rows of objects 0 to 3: no trailer the file holds gives <c>/Root</c>.
    /// </summary>
    public const string CutAlone = """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [] /Count 0 >>
        endobj
        3 0 obj
        (object 3)
        endobj
        4 0 obj
        (object 4)
        endobj
        startxref
        {xref:1}
        %%EOF
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}

        """;

    /// <summary>
    /// #207's shape with its middle table whole: the catalog, an empty page tree and object 4, <c>(object 4)</c>, then a table
    /// that indexes object 4 alone; object 3, <c>(object 3)</c>, then a table that indexes it, followed by
    /// <paramref name="trailer"/>, whose <c>/Prev</c> names the older table; and an update whose table indexes the catalog and
    /// the page tree and names the middle table through <c>/Prev</c>.
    /// </summary>
    public static string MiddleTrailer(string trailer) => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [] /Count 0 >>
        endobj
        4 0 obj
        (object 4)
        endobj
        xref
        0 1
        {free}
        4 1
        {row:4}
        trailer
        << /Size 5 >>
        3 0 obj
        (object 3)
        endobj
        xref
        3 1
        {row:3}

        """ + trailer + """

        xref
        0 3
        {free}
        {row:1}
        {row:2}
        trailer
        << /Size 5 /Root 1 0 R /Prev {xref:2} >>
        startxref
        {xref:3}
        %%EOF

        """;

    /// <summary>
    /// Two catalogs: catalog 1, whose page tree holds one page, and catalog 3, whose page tree holds two; then a table that
    /// indexes objects 1 to 7, whose rows run into <paramref name="between"/> before the trailer keyword and its dictionary,
    /// whose <c>/Root</c> names catalog 1.
    /// </summary>
    public static string BeforeTrailerKeyword(string between) => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [4 0 R] /Count 1 >>
        endobj
        3 0 obj
        << /Type /Catalog /Pages 5 0 R >>
        endobj
        4 0 obj
        << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>
        endobj
        5 0 obj
        << /Type /Pages /Kids [6 0 R 7 0 R] /Count 2 >>
        endobj
        6 0 obj
        << /Type /Page /Parent 5 0 R /MediaBox [0 0 595 842] /Resources << >> >>
        endobj
        7 0 obj
        << /Type /Page /Parent 5 0 R /MediaBox [0 0 595 842] /Resources << >> >>
        endobj
        xref
        0 8
        {free}
        {row:1}
        {row:2}
        {row:3}
        {row:4}
        {row:5}
        {row:6}
        {row:7}

        """ + between + """
        trailer
        << /Size 8 /Root 1 0 R >>
        startxref
        {xref:1}
        %%EOF

        """;

    /// <summary>
    /// #207's shape where <c>startxref</c> names a whole table, of <paramref name="rows"/>, followed by
    /// <paramref name="trailer"/>, whose <c>/Prev</c> names an older table that indexes the catalog, the page tree and object 4,
    /// and gives <c>/Root</c>.
    /// </summary>
    public static string FirstTrailer(string rows, string trailer) => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [] /Count 0 >>
        endobj
        4 0 obj
        (object 4)
        endobj
        xref
        0 3
        {free}
        {row:1}
        {row:2}
        4 1
        {row:4}
        trailer
        << /Size 5 /Root 1 0 R >>
        3 0 obj
        (object 3)
        endobj
        xref

        """ + rows + trailer + """

        startxref
        {xref:2}
        %%EOF

        """;

    /// <summary>
    /// A document saved twice. The first revision writes the catalog, an empty page tree, object 3 <c>(old three)</c> and
    /// object 4 <c>(old four)</c>, and a table that indexes them. The update writes objects 3 and 4 again, <c>(new three)</c>
    /// and <c>(new four)</c>, and a table, which <c>startxref</c> names, of the subsections <c>0 1</c>, <c>3 1</c> and
    /// <c>4 1</c>, then its trailer, whose <c>/Prev</c> names the first table — the subsection <c>4 1</c> and the trailer
    /// keyword blanked when <paramref name="blanked"/>, as a damaged block that ends where a subsection starts leaves them,
    /// the rows then running into the trailer's dictionary; and <paramref name="trailer"/> written in the trailer's place.
    /// </summary>
    public static (byte[] File, long Update) BlankedSubsectionOverOlderRows(bool blanked, string? trailer = null)
    {
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var oldThree = file.Object(3, "(old three)");
        var oldFour = file.Object(4, "(old four)");
        var oldest = file.Table(5, new() { [1] = catalog, [2] = pages, [3] = oldThree, [4] = oldFour }, "/Size 5 /Root 1 0 R");
        var three = file.Object(3, "(new three)");
        var four = file.Object(4, "(new four)");
        var update = file.Position;
        var lost = string.Create(CultureInfo.InvariantCulture, $"4 1\n{four:D10} 00000 n \ntrailer\n");
        var rows = string.Create(CultureInfo.InvariantCulture, $"xref\n0 1\n0000000000 65535 f \n3 1\n{three:D10} 00000 n \n");
        file.Raw(rows + (blanked ? new string(' ', lost.Length) : lost));
        file.Raw((trailer ?? string.Create(CultureInfo.InvariantCulture, $"<< /Size 5 /Root 1 0 R /Prev {oldest} >>")) + "\n");
        file.Raw(string.Create(CultureInfo.InvariantCulture, $"startxref\n{update}\n%%EOF\n"));
        return (file.Bytes, update);
    }

    /// <summary>
    /// A one-page document whose classic table indexes objects 1 to 3, the page tree's, and object 5,
    /// <c>(only in the oldest)</c>, then <paramref name="update"/>: a section and the <c>startxref</c> that names it.
    /// </summary>
    public static string OverOldest(string update) => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [3 0 R] /Count 1 >>
        endobj
        3 0 obj
        << /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>
        endobj
        5 0 obj
        (only in the oldest)
        endobj
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}
        5 1
        {row:5}
        trailer
        << /Size 6 /Root 1 0 R >>
        startxref
        {xref:1}
        %%EOF

        """ + update;

    /// <summary>
    /// #210's shape: the catalog, an empty page tree, objects 3 and 4, and a table of their rows whose last, object 4's,
    /// ends in <c>x</c>, followed by its trailer; when <paramref name="updated"/>, an update's table that indexes nothing
    /// names it through <c>/Prev</c>, and <c>startxref</c> names it otherwise.
    /// </summary>
    public static string RowEndingInX(bool updated) => """
        %PDF-1.7
        1 0 obj
        << /Type /Catalog /Pages 2 0 R >>
        endobj
        2 0 obj
        << /Type /Pages /Kids [] /Count 0 >>
        endobj
        3 0 obj
        (object 3)
        endobj
        4 0 obj
        (object 4)
        endobj
        xref
        0 5
        {free}
        {row:1}
        {row:2}
        {row:3}
        {off:4} 00000 x
        trailer
        << /Size 5 /Root 1 0 R >>
        startxref
        {xref:1}
        %%EOF

        """ + (updated
            ? """
                xref
                0 1
                {free}
                trailer
                << /Size 5 /Root 1 0 R /Prev {xref:1} >>
                startxref
                {xref:2}
                %%EOF

                """
            : string.Empty);

    /// <summary>
    /// A one-page document, sound, saved once more by an update whose table holds <paramref name="subsections"/> between its
    /// <c>xref</c> keyword and its trailer, which names the first table through <c>/Prev</c>: none, as #222 found it, or
    /// <c>0 0</c>, which ISO 32000-1 allows. The trailer's dictionary follows <paramref name="keyword"/>: the
    /// <c>trailer</c> keyword, or nothing where the keyword is missing.
    /// </summary>
    public static string EmptyUpdate(string subsections, string keyword = "trailer\n") => PdfTemplate.Sound + $"""
        xref
        {subsections}{keyword}<< /Size 4 /Root 1 0 R /Prev {"{xref:1}"} >>
        startxref
        {"{xref:2}"}
        %%EOF

        """;

    /// <summary>
    /// A document saved twice. The first revision writes the catalog, an empty page tree, object 3
    /// <c>(only in the oldest)</c>, object 4 <c>(old four)</c> and object 5 <c>(old five)</c>, and a classic table at
    /// <c>Oldest</c> that indexes them. The second writes object 4 again, <c>(new four)</c>, and a table at <c>Middle</c>,
    /// which <c>startxref</c> names, of a subsection <c>4 <paramref name="count"/></c> holding one row, object 4's, which
    /// ends in <c>x</c>, then <paramref name="after"/>, and a trailer whose <c>/Prev</c> names the oldest table.
    /// </summary>
    public static (byte[] File, long Oldest, long Middle) LostRowOverOlderOnes(int count, string after = "")
    {
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(only in the oldest)");
        var oldFour = file.Object(4, "(old four)");
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 6\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}{Row(oldFour)}{Row(oldFive)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var newFour = file.Object(4, "(new four)");
        var middle = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f \n4 {count}\n{newFour:D10} 00000 x\n{after}trailer\n<< /Size 6 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{middle}\n%%EOF\n"));
        return (file.Bytes, oldest, middle);
    }

    /// <summary>
    /// A document saved twice. The first revision writes the catalog, an empty page tree, object 3
    /// <c>(only in the oldest)</c> and object 7 <c>(old seven)</c>, and a classic table at <c>Oldest</c> that indexes them.
    /// The second writes object 4 <c>(only in the stream)</c>, object 7 again, <c>(new seven)</c>, and cross-reference stream
    /// 5 at <c>Stream</c>, whose dictionary holds <paramref name="entries"/>, <c>/Size 8 /Root 1 0 R</c> and the
    /// <c>/Length</c> of its data, the first <paramref name="rows"/> of the rows of objects 4, 5 and 7 in fields of 1, 4 and
    /// 2 bytes. When <paramref name="hybrid"/>, a classic table at <c>Table</c> that indexes nothing names the stream through
    /// <c>/XRefStm</c> and the oldest table through <c>/Prev</c>, and <c>startxref</c> names it; otherwise the stream's
    /// dictionary names the oldest table through <c>/Prev</c>, and <c>startxref</c> names the stream.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Table) StreamOverOlderRows(
        string entries = "/Type /XRef /W [1 4 2] /Index [4 2 7 1]", int rows = 3, bool hybrid = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(only in the oldest)");
        var oldSeven = file.Object(7, "(old seven)");
        var oldest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));

        var four = file.Object(4, "(only in the stream)");
        var newSeven = file.Object(7, "(new seven)");
        var stream = file.Position;
        var data = StreamRows([(four, 0), (stream, 0), (newSeven, 0)], rows);
        var prev = hybrid ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {oldest}");
        file.Object(5, string.Create(
            CultureInfo.InvariantCulture,
            $"<< {entries} /Size 8 /Root 1 0 R{prev} /Length {data.Length} >>\nstream\n{data}\nendstream"));

        if (!hybrid)
        {
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"startxref\n{stream}\n%%EOF\n"));
            return (file.Bytes, oldest, stream, -1);
        }

        var table = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 8 /Root 1 0 R /Prev {oldest} /XRefStm {stream} >>\nstartxref\n{table}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, table);
    }

    /// <summary>
    /// A document saved three times. The first revision writes the catalog, an empty page tree and object 3
    /// <c>(only in the oldest)</c>, and a classic table that indexes them. The second writes object 4, <c>(four)</c>, and
    /// cross-reference stream 6 at <c>Stream</c>, whose <c>/Index</c> is <paramref name="index"/>, whose <c>/Prev</c> names
    /// the oldest table but where <paramref name="hybrid"/> says so, and whose data holds the first <paramref name="rows"/>
    /// of the rows of objects 4 and 6, in fields of 1, 4 and 2 bytes: object 4's places it, or, where
    /// <paramref name="refused"/> says so, gives it type 2 in object stream 0, which no entry holds, and the stream refuses
    /// it itself. The third writes object 5, <c>(five)</c>, and object 9, <paramref name="nine"/>, and a classic table at
    /// <c>Newest</c>, which <c>startxref</c> names, that indexes them — and object 4 first, which it gives generation 65536,
    /// which no entry holds, refusing it, where <paramref name="fourRefused"/> says so — and names the stream through
    /// <c>/Prev</c>, or, where <paramref name="hybrid"/> says so, through <c>/XRefStm</c>, and the oldest table through
    /// <c>/Prev</c>. An <c>/Index</c> that is or holds the reference <c>9 0 R</c> is read through the newest table's row,
    /// though ISO 32000-1 makes it direct (7.5.8.2).
    /// </summary>
    public static (byte[] File, long Stream, long Newest) NumberedThroughAReference(
        string index, string nine, int rows = 2, bool hybrid = false, bool refused = false, bool fourRefused = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(only in the oldest)");
        var oldest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}trailer\n<< /Size 4 /Root 1 0 R >>\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var data = new StringBuilder();

        foreach (var (type, offset) in new (int Type, long Offset)[] { (refused ? 2 : 1, refused ? 0 : four), (1, stream) }.Take(rows))
        {
            data.Append((char)type)
                .Append((char)((offset >> 24) & 0xFF)).Append((char)((offset >> 16) & 0xFF))
                .Append((char)((offset >> 8) & 0xFF)).Append((char)(offset & 0xFF))
                .Append('\0').Append('\0');
        }

        var prev = hybrid ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {oldest}");
        file.Object(6, string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /XRef /Size 10 /W [1 4 2] /Index {index} /Root 1 0 R{prev} /Length {data.Length} >>\nstream\n{data}\nendstream"));
        var five = file.Object(5, "(five)");
        var nineAt = file.Object(9, nine);
        var newest = file.Position;
        var refusedFour = fourRefused ? string.Create(CultureInfo.InvariantCulture, $"4 1\n{four:D10} 65536 n \n") : string.Empty;
        var links = hybrid
            ? string.Create(CultureInfo.InvariantCulture, $"/Prev {oldest} /XRefStm {stream}")
            : string.Create(CultureInfo.InvariantCulture, $"/Prev {stream}");
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f \n{refusedFour}5 1\n{Row(five)}9 1\n{Row(nineAt)}trailer\n<< /Size 10 /Root 1 0 R {links} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, newest);
    }

    /// <summary>
    /// The catalog, an empty page tree and object 3 <c>(only in the oldest)</c> in a classic table at <c>Oldest</c>; then a
    /// table, which <c>startxref</c> names and whose <c>/Prev</c> names the oldest, of <paramref name="lost"/> one-row
    /// subsections from 100, every other number when <paramref name="apart"/>, one after the other otherwise, each row ending
    /// in <c>x</c> — written from the highest number down when <paramref name="descending"/> —, and then a subsection of
    /// <paramref name="free"/> free rows from 20,000.
    /// </summary>
    public static byte[] LostSubsections(int lost, int free = 0, bool apart = true, bool descending = false)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var three = text.Length;
        text.Append("3 0 obj\n(only in the oldest)\nendobj\n");
        var oldest = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}trailer\n<< /Size 4 /Root 1 0 R >>\n");
        var newest = text.Length;
        text.Append("xref\n");

        for (var i = 0; i < lost; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{100 + ((apart ? 2 : 1) * (descending ? lost - 1 - i : i))} 1\n0 0 x\n");
        }

        if (free > 0)
        {
            text.Append(CultureInfo.InvariantCulture, $"20000 {free}\n");

            for (var i = 0; i < free; i++)
            {
                text.Append("0000000000 00000 f \n");
            }
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 30000 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{newest}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>
    /// The catalog, an empty page tree and object 3 <c>(only in the oldest)</c> in a classic table; then a table, at
    /// <c>Cut</c>, of object 0's free row and <paramref name="lost"/> one-row subsections from 100, every other number, each
    /// row ending in <c>x</c>, which the end of the file cuts before its trailer. The file ends with a comment that holds
    /// <c>startxref</c>, which the search for it finds, and the offset of that table, or, with <paramref name="prev"/>, of a
    /// table written before it, which indexes nothing and names it through <c>/Prev</c>.
    /// </summary>
    public static (byte[] File, long Cut) CutAfterLostSubsections(int lost, bool prev)
    {
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(only in the oldest)");
        file.Table(4, new Dictionary<int, long> { [1] = catalog, [2] = pages, [3] = three }, "/Size 4 /Root 1 0 R");
        var named = file.Position;

        if (prev)
        {
            // The table startxref names comes first, and names the cut table through /Prev, written past a comment that
            // brings it to an offset known in advance.
            var head = string.Create(CultureInfo.InvariantCulture, $"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 4 /Root 1 0 R /Prev {named + 200} >>\n");
            file.Raw(head + "%" + new string('-', 200 - head.Length - 2) + "\n");
        }

        var cut = file.Position;
        var rows = new StringBuilder();

        for (var i = 0; i < lost; i++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"{100 + (2 * i)} 1\n0 0 x\n");
        }

        file.Raw(string.Create(CultureInfo.InvariantCulture, $"xref\n0 1\n0000000000 65535 f \n{rows}% startxref {named}\n%%EOF\n"));
        return (file.Bytes, cut);
    }

    /// <summary>
    /// A document saved twice. The first revision writes the catalog, an empty page tree, object 3
    /// <c>(only in the oldest)</c>, object 5 <c>(old five)</c>, object 6 <c>(old six)</c> and object 7 <c>(old seven)</c>, and
    /// a classic table at <c>Oldest</c> that indexes them. The second writes object 6 again, <c>(new six)</c>, and a hybrid
    /// file's table that indexes nothing, names the oldest through <c>/Prev</c>, and through <c>/XRefStm</c> the table that
    /// ends the file, at <c>Cut</c>, whose subsections the end of the file leaves as <paramref name="rows"/> writes them: by
    /// default <c>5 2</c>, holding object 5's free row, before object 6's.
    /// </summary>
    public static (byte[] File, long Oldest, long Cut) CutTableAnXRefStmNames(string rows = "5 2\n0000000000 00000 f \n")
    {
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(only in the oldest)");
        var five = file.Object(5, "(old five)");
        var oldSix = file.Object(6, "(old six)");
        var seven = file.Object(7, "(old seven)");
        var oldest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}5 3\n{Row(five)}{Row(oldSix)}{Row(seven)}trailer\n<< /Size 8 /Root 1 0 R >>\n"));
        file.Object(6, "(new six)");
        var table = file.Position;
        string Hybrid(long cut) => string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 8 /Root 1 0 R /Prev {oldest} /XRefStm {cut:D10} >>\nstartxref\n{table}\n%%EOF\n");
        var cutAt = table + Hybrid(0).Length;
        file.Raw(Hybrid(cutAt));
        file.Raw("xref\n" + rows);
        return (file.Bytes, oldest, cutAt);
    }

    /// <summary>
    /// <see cref="CutTableAnXRefStmNames"/>'s shape, whose second revision writes object 7 again too, <c>(new seven)</c>,
    /// and whose last table, at <c>Table</c>, which the hybrid table names through <c>/XRefStm</c>, is written
    /// <paramref name="rows"/> after its <c>xref</c> keyword, <c>{six}</c> and <c>{seven}</c> standing for the rows that place
    /// the newer revisions of objects 6 and 7; the file ends with it. The <c>/XRefStm</c> names the table
    /// <paramref name="shift"/> bytes past where its <c>xref</c> keyword starts, where nothing is but the rest of that keyword
    /// when it is more than none, and where the table is found moved.
    /// </summary>
    public static (byte[] File, long Table) TableAnXRefStmNamesOverOlderRows(string rows, int shift = 0)
    {
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(only in the oldest)");
        var five = file.Object(5, "(old five)");
        var oldSix = file.Object(6, "(old six)");
        var oldSeven = file.Object(7, "(old seven)");
        var oldest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}5 3\n{Row(five)}{Row(oldSix)}{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\n"));
        var newSix = file.Object(6, "(new six)");
        var newSeven = file.Object(7, "(new seven)");
        var hybrid = file.Position;
        string Hybrid(long table) => string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 8 /Root 1 0 R /Prev {oldest} /XRefStm {table:D10} >>\nstartxref\n{hybrid}\n%%EOF\n");
        var at = hybrid + Hybrid(0).Length;
        file.Raw(Hybrid(at + shift));
        file.Raw("xref\n" + rows
            .Replace("{six}", Row(newSix), StringComparison.Ordinal)
            .Replace("{seven}", Row(newSeven), StringComparison.Ordinal));
        return (file.Bytes, at);
    }

    /// <summary>
    /// A document saved three times. The first revision writes the catalog, an empty page tree, objects 3 to 6,
    /// <c>(old three)</c> to <c>(old six)</c>, and a classic table at <c>Oldest</c> that indexes them. The second writes
    /// objects 3 and 4 again, <c>(new three)</c> and <c>(new four)</c>, and the section at <c>Middle</c>, whose <c>/Prev</c>
    /// names the oldest table: a classic table written <paramref name="table"/> after its <c>xref</c> keyword, its trailer
    /// included, <c>{three}</c> and <c>{four}</c> standing for the offsets of the newer revisions and <c>{oldest}</c> for the
    /// oldest table's; or, where <paramref name="table"/> is null, cross-reference stream 7, whose dictionary holds
    /// <paramref name="stream"/> — by default <c>/Index [3 3]</c> and a <c>/Prev</c> naming the oldest table —, and whose data
    /// holds the rows of the first <paramref name="streamRows"/> of the newer objects 3 and 4. The third writes
    /// cross-reference stream 9 at <c>Lost</c>, whose rows cannot be read — its <c>/W</c> gives a field a negative width —, of
    /// <c>/Index <paramref name="index"/></c>, whose <c>/Prev</c> names the middle section <paramref name="shift"/> bytes past
    /// where it starts, and a table, which <c>startxref</c> names, that indexes the catalog and the page tree and names the
    /// stream through <c>/Prev</c>. The stream the chain goes on past refuses to the older sections' rows the numbers its
    /// <c>/Index</c> declares, or every number where it is no array (#208).
    /// </summary>
    public static (byte[] File, long Middle, long Lost) PastALostStream(
        string index, string? table, int streamRows = 0, int shift = 0, string stream = "/Type /XRef /Size 12 /Index [3 3] /W [1 4 2] /Prev {oldest}")
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var oldThree = file.Object(3, "(old three)");
        var oldFour = file.Object(4, "(old four)");
        var oldFive = file.Object(5, "(old five)");
        var oldSix = file.Object(6, "(old six)");
        var oldest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 7\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(oldThree)}{Row(oldFour)}{Row(oldFive)}{Row(oldSix)}trailer\n<< /Size 7 >>\n"));
        var three = file.Object(3, "(new three)");
        var four = file.Object(4, "(new four)");
        var middle = file.Position;

        if (table is not null)
        {
            file.Raw("xref\n" + table
                .Replace("{three}", three.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{four}", four.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{oldest}", oldest.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        }
        else
        {
            var data = StreamRows([(three, 0), (four, 0)], streamRows);
            file.Object(7, string.Create(
                CultureInfo.InvariantCulture,
                $"<< {stream.Replace("{oldest}", oldest.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)} /Length {data.Length} >>\nstream\n{data}\nendstream"));
        }

        var lost = file.Object(9, string.Create(
            CultureInfo.InvariantCulture,
            $"<< /Type /XRef /Size 12 /Index {index} /W [1 -4 2] /Prev {middle + shift} /Length 0 >>\nstream\n\nendstream"));
        var newest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 12 /Root 1 0 R /Prev {lost} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, middle, lost);
    }

    /// <summary>
    /// A document saved twice. The first revision writes the catalog, an empty page tree, objects 3 and 4,
    /// <c>(old three)</c> and <c>(old four)</c>, and a classic table that indexes them. The second writes them again,
    /// <c>(new three)</c> and <c>(new four)</c>, and the section at <c>Section</c>, which <c>startxref</c> names: a classic
    /// table written <paramref name="table"/> after its <c>xref</c> keyword, its trailer included, <c>{three}</c> and
    /// <c>{four}</c> standing for the offsets of the newer revisions and <c>{oldest}</c> for the oldest table's; or, where
    /// <paramref name="table"/> is null, cross-reference stream 6, whose <c>/Prev</c> names the oldest table, whose
    /// <c>/Index</c> declares objects 3 on, <paramref name="declared"/> of them, and whose data holds the first
    /// <paramref name="held"/> rows of the newer objects 3 and 4, in fields of 1, 4 and 3 bytes: object 3's gives it
    /// generation 65536, which no entry holds, and the stream refuses it itself.
    /// </summary>
    public static (byte[] File, long Section) OwnRefusal(string? table, int held = 0, int declared = 0)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var oldThree = file.Object(3, "(old three)");
        var oldFour = file.Object(4, "(old four)");
        var oldest = file.Position;
        file.Raw(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 5\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(oldThree)}{Row(oldFour)}trailer\n<< /Size 5 /Root 1 0 R >>\n"));
        var three = file.Object(3, "(new three)");
        var four = file.Object(4, "(new four)");
        var section = file.Position;

        if (table is not null)
        {
            file.Raw("xref\n" + table
                .Replace("{three}", three.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{four}", four.ToString("D10", CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{oldest}", oldest.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        }
        else
        {
            var data = new StringBuilder();

            foreach (var (offset, generation) in new (long Offset, int Generation)[] { (three, 65536), (four, 0) }.Take(held))
            {
                data.Append((char)1)
                    .Append((char)((offset >> 24) & 0xFF)).Append((char)((offset >> 16) & 0xFF))
                    .Append((char)((offset >> 8) & 0xFF)).Append((char)(offset & 0xFF))
                    .Append((char)((generation >> 16) & 0xFF)).Append((char)((generation >> 8) & 0xFF)).Append((char)(generation & 0xFF));
            }

            file.Object(6, string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /XRef /Size 7 /Index [3 {declared}] /W [1 4 3] /Root 1 0 R /Prev {oldest} /Length {data.Length} >>\nstream\n{data}\nendstream"));
        }

        file.Raw(string.Create(CultureInfo.InvariantCulture, $"startxref\n{section}\n%%EOF\n"));
        return (file.Bytes, section);
    }

    /// <summary>
    /// A document whose table, which <c>startxref</c> names, gives object 3 twice. It writes the catalog, an empty page tree
    /// and object 3, <c>(three)</c>, then the table, whose first subsection places objects 0 to 3 and whose second gives
    /// object 3 again; where <paramref name="older"/> says so, object 3 is <c>(old three)</c>, which an older table names
    /// through its <c>/Prev</c> indexes beside the catalog and the page tree, written again as <c>(new three)</c>, and the
    /// table gives object 3 alone, in both subsections. One of its two rows for object 3 gives it generation 65536, which no
    /// entry holds — the first where <paramref name="refusedFirst"/> says so —, and the other places it.
    /// </summary>
    public static (byte[] File, long Table) GivenTwice(bool refusedFirst, bool older)
    {
        var file = new HandWrittenFile();
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, older ? "(old three)" : "(three)");
        var before = string.Create(CultureInfo.InvariantCulture, $"0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}");
        var prev = string.Empty;

        if (older)
        {
            var oldest = file.Position;
            file.Raw(string.Create(CultureInfo.InvariantCulture, $"xref\n{before}{Row(three)}trailer\n<< /Size 4 /Root 1 0 R >>\n"));
            three = file.Object(3, "(new three)");
            before = "3 1\n";
            prev = string.Create(CultureInfo.InvariantCulture, $" /Prev {oldest}");
        }

        var refused = string.Create(CultureInfo.InvariantCulture, $"{three:D10} 65536 n \n");
        var rows = refusedFirst ? refused + "3 1\n" + Row(three) : Row(three) + "3 1\n" + refused;
        var table = file.Position;
        file.Raw(string.Create(CultureInfo.InvariantCulture, $"xref\n{before}{rows}trailer\n<< /Size 4 /Root 1 0 R{prev} >>\nstartxref\n{table}\n%%EOF\n"));
        return (file.Bytes, table);
    }

    /// <summary>Writes a classic table's row placing an object in use at <paramref name="offset"/>.</summary>
    private static string Row(long offset) => string.Create(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");

    /// <summary>Writes the first <paramref name="count"/> of <paramref name="rows"/> as rows of type 1 in fields of 1, 4 and 2 bytes, a byte to a character.</summary>
    private static string StreamRows((long Offset, int Generation)[] rows, int count)
    {
        var data = new StringBuilder();

        foreach (var (offset, generation) in rows.Take(count))
        {
            data.Append((char)1)
                .Append((char)((offset >> 24) & 0xFF)).Append((char)((offset >> 16) & 0xFF))
                .Append((char)((offset >> 8) & 0xFF)).Append((char)(offset & 0xFF))
                .Append((char)((generation >> 8) & 0xFF)).Append((char)(generation & 0xFF));
        }

        return data.ToString();
    }
}
