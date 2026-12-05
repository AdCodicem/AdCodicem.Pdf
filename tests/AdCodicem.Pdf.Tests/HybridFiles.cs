using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Files whose hybrid tables name through <c>/XRefStm</c> what the chain reads anyway: a cross-reference stream two tables
/// name, as a writer that copies <c>/XRefStm</c> into the next trailer leaves it, or no cross-reference stream at all — a
/// classic table, the table itself among them, or a section the chain reads through <c>/Prev</c> or <c>startxref</c> (#156).
/// Offsets are counted from the header, which starts the file.
/// </summary>
internal static class HybridFiles
{
    /// <summary>The catalog, the page tree and its page, objects 1 to 3, after the header, in a <see cref="PdfTemplate"/>.</summary>
    private const string Objects = """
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

        """;

    /// <summary>
    /// A one-page document whose one table indexes the catalog and the page tree, and whose <c>/XRefStm</c> names the table
    /// itself, <c>xref:1</c>: the page, object 3, is indexed by no section.
    /// </summary>
    public static byte[] NamingItself() => PdfTemplate.Build(Objects + """
        xref
        0 3
        {free}
        {row:1}
        {row:2}
        trailer
        << /Size 4 /Root 1 0 R /XRefStm {xref:1} >>
        startxref
        {xref:1}
        %%EOF

        """);

    /// <summary>
    /// A one-page document saved three times, its tables at <c>xref:1</c>, <c>xref:2</c> and <c>xref:3</c>, each naming the
    /// one before through <c>/Prev</c>. The oldest indexes the catalog and the page tree, and its <c>/XRefStm</c> names
    /// <paramref name="named"/>: itself, <c>{xref:1}</c>; the table <c>/Prev</c> names, <c>{xref:2}</c>; or the one
    /// <c>startxref</c> names, <c>{xref:3}</c>. The others index objects 4 and 5, <c>(four)</c> and <c>(five)</c>: the page,
    /// object 3, is indexed by no section.
    /// </summary>
    public static byte[] OldestNaming(string named) => PdfTemplate.Build(Objects + """
        xref
        0 3
        {free}
        {row:1}
        {row:2}
        trailer
        << /Size 6 /Root 1 0 R /XRefStm {named} >>
        startxref
        {xref:1}
        %%EOF
        4 0 obj
        (four)
        endobj
        xref
        0 1
        {free}
        4 1
        {row:4}
        trailer
        << /Size 6 /Root 1 0 R /Prev {xref:1} >>
        startxref
        {xref:2}
        %%EOF
        5 0 obj
        (five)
        endobj
        xref
        0 1
        {free}
        5 1
        {row:5}
        trailer
        << /Size 6 /Root 1 0 R /Prev {xref:2} >>
        startxref
        {xref:3}
        %%EOF

        """.Replace("{named}", named, StringComparison.Ordinal));

    /// <summary>
    /// A one-page document, its first table at <c>xref:1</c> indexing it whole, updated by a table at <c>xref:3</c> that
    /// indexes object 9, <c>(nine)</c>, names the first through <c>/Prev</c> and, through <c>/XRefStm</c>, a classic table at
    /// <c>xref:2</c> no <c>/Prev</c> names, which indexes object 10, <c>(ten)</c>, with a trailer of its own: what follows its
    /// <c>xref</c> keyword is <paramref name="ten"/>, up to the trailer keyword. With <paramref name="firstNamesIt"/>, the first
    /// table names that table through <c>/XRefStm</c> too.
    /// </summary>
    public static byte[] NamingATableNeverRead(bool firstNamesIt = false, string ten = "10 1\n{row:10}\n") => PdfTemplate.Build(Objects + """
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}
        trailer
        << /Size 4 /Root 1 0 R{first} >>
        startxref
        {xref:1}
        %%EOF
        9 0 obj
        (nine)
        endobj
        10 0 obj
        (ten)
        endobj
        xref
        {ten}trailer
        << /Size 11 >>
        xref
        0 1
        {free}
        9 1
        {row:9}
        trailer
        << /Size 11 /Root 1 0 R /Prev {xref:1} /XRefStm {xref:2} >>
        startxref
        {xref:3}
        %%EOF

        """.Replace("{first}", firstNamesIt ? " /XRefStm {xref:2}" : string.Empty, StringComparison.Ordinal).Replace("{ten}", ten, StringComparison.Ordinal));

    /// <summary>
    /// A one-page document saved twice: the first table, at <c>xref:1</c>, indexes it whole and names the newest, at
    /// <c>xref:2</c>, through <c>/Prev</c> and through <c>/XRefStm</c> both; the newest indexes nothing and names the first
    /// through <c>/Prev</c>: the chain loops.
    /// </summary>
    public static byte[] FirstNamingTheNewestTwice() => PdfTemplate.Build(Objects + """
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}
        trailer
        << /Size 4 /Root 1 0 R /Prev {xref:2} /XRefStm {xref:2} >>
        xref
        0 1
        {free}
        trailer
        << /Size 4 /Root 1 0 R /Prev {xref:1} >>
        startxref
        {xref:2}
        %%EOF

        """);

    /// <summary>
    /// A one-page document, its first table at <c>xref:1</c> indexing it whole, updated by a table at <c>xref:2</c> that
    /// indexes object 4, <c>(four)</c>, and names the first through <c>/Prev</c>. A comment of 1,200 bytes lies between the
    /// page and the first table, and both tables name through <c>/XRefStm</c> <paramref name="hole"/>, which the test gives
    /// as the comment's start plus 600, in ten digits so that no offset moves with it: nothing lies there, nor within 512
    /// bytes of it.
    /// </summary>
    public static byte[] TablesNamingNothing(string hole) => PdfTemplate.Build((Objects + "%" + new string('-', 1200) + "\n" + """
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}
        trailer
        << /Size 4 /Root 1 0 R /XRefStm {hole} >>
        startxref
        {xref:1}
        %%EOF
        4 0 obj
        (four)
        endobj
        xref
        0 1
        {free}
        4 1
        {row:4}
        trailer
        << /Size 5 /Root 1 0 R /Prev {xref:1} /XRefStm {hole} >>
        startxref
        {xref:2}
        %%EOF

        """).Replace("{hole}", hole, StringComparison.Ordinal));

    /// <summary>
    /// A one-page document saved three times: the first table, at <c>xref:1</c>, alone indexes the page tree and its page;
    /// the second, at <c>xref:2</c>, indexes object 4, <c>(four)</c>, and names the first through <c>/Prev</c>; the newest,
    /// at <c>xref:3</c>, indexes object 5, <c>(five)</c>, and names the second through <c>/Prev</c> and through
    /// <c>/XRefStm</c> both.
    /// </summary>
    public static byte[] NamingThePreviousTable() => PdfTemplate.Build(Objects + """
        xref
        0 4
        {free}
        {row:1}
        {row:2}
        {row:3}
        trailer
        << /Size 4 /Root 1 0 R >>
        startxref
        {xref:1}
        %%EOF
        4 0 obj
        (four)
        endobj
        xref
        0 1
        {free}
        4 1
        {row:4}
        trailer
        << /Size 5 /Root 1 0 R /Prev {xref:1} >>
        startxref
        {xref:2}
        %%EOF
        5 0 obj
        (five)
        endobj
        xref
        0 1
        {free}
        5 1
        {row:5}
        trailer
        << /Size 6 /Root 1 0 R /Prev {xref:2} /XRefStm {xref:2} >>
        startxref
        {xref:3}
        %%EOF

        """);

    /// <summary>
    /// A one-page document saved three times: the first table, at <c>Oldest</c>, alone indexes the page tree and its page;
    /// the second, at <c>Middle</c>, indexes object 4, <c>(four)</c>, and names the first through <c>/Prev</c>; the newest,
    /// at <c>Newest</c>, indexes object 5, <c>(five)</c>, and names the second through <c>/Prev</c>. Both name through
    /// <c>/XRefStm</c>, as a writer that copies it into the next trailer leaves it, the place 7 bytes before the second
    /// table, in the <c>endobj</c> of object 4, where no section starts: the second table is the nearest one, and the first
    /// lies within 512 bytes of it.
    /// </summary>
    public static (byte[] File, long Oldest, long Middle, long Newest) CopyingAnXRefStmOffThePreviousTable()
    {
        var file = new HandWrittenFile();
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 1\n{Row(four)}trailer\n<< /Size 5 /Root 1 0 R /Prev {oldest} /XRefStm {middle - 7} >>\nstartxref\n{middle}\n%%EOF\n"));
        var five = file.Object(5, "(five)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R /Prev {middle} /XRefStm {middle - 7} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, middle, newest);
    }

    /// <summary>
    /// A one-page document saved three times: the first table, at <c>Oldest</c>, alone indexes the page tree and its page;
    /// cross-reference stream 5, at <c>Stream</c>, indexes object 4, <c>(four)</c>, and itself, and names the first table
    /// through <c>/Prev</c>; the newest table, at <c>Newest</c>, indexes object 6, <c>(six)</c>, and names the stream through
    /// <c>/Prev</c> and through <c>/XRefStm</c> both.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Newest) NamingThePreviousStream()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(5, Invariant($"<< /Type /XRef /Size 6 /W [1 4 2] /Index [4 2] /Root 1 0 R /Prev {oldest} /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(Invariant($"startxref\n{stream}\n%%EOF\n"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 7 /Root 1 0 R /Prev {stream} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, newest);
    }

    /// <summary>
    /// A one-page document saved twice: the first table, at <c>Table</c>, indexes the catalog and the page tree and names,
    /// through <c>/XRefStm</c>, cross-reference stream 6 at <c>Stream</c>, the newest section, which <c>startxref</c> names,
    /// which indexes object 5, <c>(five)</c>, and itself, and names the table through <c>/Prev</c>: the page, object 3, is
    /// indexed by no section.
    /// </summary>
    public static (byte[] File, long Table, long Stream) NamingANewerStream()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, _) = Page(file);
        var table = file.Position;

        // The table names the stream that follows it, whose offset is the table's length past it: written once with a
        // stand-in of the same length, then again with the offset found.
        var text = Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 7 /Root 1 0 R /XRefStm 0000000000 >>\nstartxref\n{table}\n%%EOF\n");
        var five = table + text.Length;
        var stream = five + "5 0 obj\n(five)\nendobj\n".Length;
        file.Raw(text.Replace("0000000000 >>", Invariant($"{stream:D10} >>"), StringComparison.Ordinal));
        file.Object(5, "(five)");
        var rows = StreamRows((1, five, 0), (1, stream, 0));
        file.Object(6, Invariant($"<< /Type /XRef /Size 7 /W [1 4 2] /Index [5 2] /Root 1 0 R /Prev {table} /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(Invariant($"startxref\n{stream}\n%%EOF\n"));
        return (file.Bytes, table, stream);
    }

    /// <summary>
    /// #156's shape: a one-page document whose first table, at <c>Oldest</c>, indexes objects 1 to 3, <c>/Size 4</c>; an
    /// update whose table, at <c>Older</c>, indexes object 4, <c>(four)</c>, and cross-reference stream 5, and gives
    /// <c>/Size</c> <paramref name="olderSize"/>, its <c>/XRefStm</c> naming that stream, at <c>Stream</c>, which indexes
    /// object 6, <paramref name="six"/>, alone and gives <c>/Size</c> <paramref name="streamSize"/>; and the newest table, at
    /// <c>Newest</c>, which indexes object 7, <c>(seven)</c>, <c>/Size 8</c>, and, when <paramref name="copied"/>, copies
    /// the update's <c>/XRefStm</c>. With <paramref name="between"/>, a table indexing object 8, <c>(eight)</c>, lies
    /// between the update and the newest, which is two revisions late with its copy; with <paramref name="olderEight"/>, the
    /// update's table indexes that object 8 itself, above what the stream numbers. Either way the newest gives
    /// <c>/Size 9</c>.
    /// </summary>
    public static (byte[] File, long Oldest, long Older, long Stream, long Newest) SharedStream(
        int olderSize, int streamSize = 7, bool copied = true, bool between = false, bool olderEight = false, string six = "(six)")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var sixth = file.Object(6, six);
        var eight = between || olderEight ? file.Object(8, "(eight)") : -1;
        var stream = file.Position;
        var rows = StreamRows((1, sixth, 0));
        file.Object(5, Invariant($"<< /Type /XRef /Size {streamSize} /W [1 4 2] /Index [6 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var older = file.Position;
        var olderRows = olderEight ? "8 1\n" + Row(eight) : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 2\n{Row(four)}{Row(stream)}{olderRows}trailer\n<< /Size {olderSize} /Root 1 0 R /Prev {oldest} /XRefStm {stream} >>\nstartxref\n{older}\n%%EOF\n"));
        var previous = older;

        if (between)
        {
            previous = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n8 1\n{Row(eight)}trailer\n<< /Size 9 /Root 1 0 R /Prev {older} >>\nstartxref\n{previous}\n%%EOF\n"));
        }

        var seven = file.Object(7, "(seven)");
        var newest = file.Position;
        var copy = copied ? Invariant($" /XRefStm {stream}") : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size {(between || olderEight ? 9 : 8)} /Root 1 0 R /Prev {previous}{copy} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, older, stream, newest);
    }

    /// <summary>
    /// A file as <see cref="SharedStream"/> writes it, of the right sizes, but for the offset the newest table gives the
    /// stream through <c>/XRefStm</c>: two bytes short of it, where two spaces precede its header, while the update's names
    /// the header itself.
    /// </summary>
    public static (byte[] File, long Stream) SharedStreamNamedShort()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var six = file.Object(6, "(six)");
        file.Raw("  ");
        var stream = file.Position;
        var rows = StreamRows((1, six, 0));
        file.Object(5, Invariant($"<< /Type /XRef /Size 7 /W [1 4 2] /Index [6 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var older = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 2\n{Row(four)}{Row(stream)}trailer\n<< /Size 7 /Root 1 0 R /Prev {oldest} /XRefStm {stream} >>\nstartxref\n{older}\n%%EOF\n"));
        var seven = file.Object(7, "(seven)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 8 /Root 1 0 R /Prev {older} /XRefStm {stream - 2} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream);
    }

    /// <summary>
    /// #156's shape, as a writer that copies <c>/XRefStm</c> into the next trailer and names a stream short of it leaves it:
    /// a one-page document whose first table, at <c>Oldest</c>, indexes objects 1 to 3; an update that writes objects 4, 6
    /// <c>(six)</c> and 8 <c>(eight)</c>, two spaces, and cross-reference stream 5 at <c>Stream</c>, of <c>/W</c>
    /// <paramref name="widths"/> and <c>/Size</c> <paramref name="size"/>, whose rows place object 6 and give object 8 type
    /// <paramref name="eightType"/>, at the offset of <c>(eight)</c> where that type is 1; the update's table, which indexes
    /// objects 4 and 5 and names the stream through <c>/XRefStm</c>; and the newest table, which indexes object 7,
    /// <c>(seven)</c>, and names the stream through <c>/XRefStm</c> too. Where <paramref name="headerFirst"/>, the newest
    /// table, read first, names the stream's header, and the update two bytes short of it, in the spaces; the other way
    /// round otherwise. Both tables give <c>/Size 9</c>.
    /// </summary>
    public static (byte[] File, long Stream) SharedStreamNamedTwice(bool headerFirst, string widths = "[1 4 2]", int size = 9, int eightType = 1)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var six = file.Object(6, "(six)");
        var eight = file.Object(8, "(eight)");
        file.Raw("  ");
        var stream = file.Position;
        var rows = StreamRows((1, six, 0), (eightType, eightType == 1 ? eight : 0, 0));
        file.Object(5, Invariant($"<< /Type /XRef /Size {size} /W {widths} /Index [6 1 8 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var older = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 2\n{Row(four)}{Row(stream)}trailer\n<< /Size 9 /Root 1 0 R /Prev {oldest} /XRefStm {(headerFirst ? stream - 2 : stream)} >>\nstartxref\n{older}\n%%EOF\n"));
        var seven = file.Object(7, "(seven)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 9 /Root 1 0 R /Prev {older} /XRefStm {(headerFirst ? stream : stream - 2)} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream);
    }

    /// <summary>
    /// #321's shape: a one-page document whose first table, at <c>Oldest</c>, indexes objects 1 to 3; an update that writes
    /// object 6, <c>(old six)</c>, cross-reference stream 5, at <c>Stream</c>, which places it alone, and a table, at
    /// <c>Older</c>, which indexes the stream and names it through <c>/XRefStm</c>; <paramref name="between"/> updates, each
    /// writing object 6 again, <c>(new six 1)</c> first, and a table that indexes it, at <c>Between</c>, newest first, each
    /// copying the update's <c>/XRefStm</c> where <paramref name="copiedBetween"/> says so; and the newest table, at
    /// <c>Newest</c>, which indexes object 7, <c>(seven)</c>, and copies the update's <c>/XRefStm</c>, one revision late
    /// where no update lies between. Where <paramref name="readAgain"/> says so, the update's table names the stream through
    /// <c>/Prev</c> rather than <c>/XRefStm</c>, gives the stream no row, and the stream names the oldest table through
    /// <c>/Prev</c>: the update's revision closes with a stream of its own, which the update's table's <c>/Prev</c> reads
    /// again (#330). A row for the stream would tell it the table's own revision's, as PDFMaker's layout gives it (#466,
    /// #471). Where
    /// <paramref name="shape"/> says so: <c>"its stream cannot be decoded"</c>, the stream's data, given
    /// <c>/FlateDecode</c>, holds no zlib data, so that its rows cannot be read; <c>"the newest /Prev 3 bytes off"</c>, the
    /// newest table names through <c>/Prev</c> the place 3 bytes past the table before it, which is found moved there;
    /// <c>"the newest /XRefStm 4 bytes off"</c>, the newest table names through <c>/XRefStm</c> the place 4 bytes into the
    /// stream's header, where it is found moved; <c>"the older /Prev a string"</c>, the update's table gives
    /// <c>/Prev (junk)</c>, no offset, and indexes the catalog, the page tree and the page too; or
    /// <c>"updates between as streams"</c>, each update between closes with cross-reference stream 8, 9 and on, oldest
    /// first, at <c>Between</c>, which indexes object 6 and itself and gives <c>/Root</c> and <c>/Prev</c>, and copies no
    /// <c>/XRefStm</c>; <c>"the newest update's table faulted"</c>, a name past the rows of the newest update's table, where a
    /// subsection or its trailer should start.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Older, long[] Between, long Newest) CopyingAnXRefStmPastUpdates(
        int between, bool copiedBetween = false, bool readAgain = false, string shape = "as written")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var six = file.Object(6, "(old six)");
        var stream = file.Position;
        var rows = shape == "its stream cannot be decoded" ? "x\u009c\u00ff\u00ff\u00ff\u00ff\0\u0001\u0002garbage" : StreamRows((1, six, 0));
        var filter = shape == "its stream cannot be decoded" ? "/Filter /FlateDecode " : string.Empty;
        var streamPrev = readAgain ? Invariant($"/Prev {oldest} ") : string.Empty;
        file.Object(5, Invariant($"<< /Type /XRef /Size 7 /W [1 4 2] /Index [6 1] {streamPrev}{filter}/Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var older = file.Position;
        var olderPrev = shape == "the older /Prev a string" ? "(junk)" : Invariant($"{oldest}");
        var links = readAgain ? Invariant($"/Prev {stream}") : Invariant($"/Prev {olderPrev} /XRefStm {stream}");
        var olderRows = shape == "the older /Prev a string" ? Invariant($"1 3\n{Row(catalog)}{Row(pages)}{Row(page)}") : string.Empty;
        var streamRow = readAgain ? string.Empty : Invariant($"5 1\n{Row(stream)}");
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n{olderRows}{streamRow}trailer\n<< /Size 7 /Root 1 0 R {links} >>\nstartxref\n{older}\n%%EOF\n"));
        var tables = new long[between];
        var previous = older;
        var copy = Invariant($" /XRefStm {stream}");

        for (var update = between - 1; update >= 0; update--)
        {
            var newSix = file.Object(6, Invariant($"(new six {between - update})"));
            tables[update] = file.Position;

            if (shape == "updates between as streams")
            {
                var number = 7 + between - update;
                var updateRows = StreamRows((1, newSix, 0), (1, tables[update], 0));
                file.Object(number, Invariant($"<< /Type /XRef /Size {number + 1} /W [1 4 2] /Index [6 1 {number} 1] /Root 1 0 R /Prev {previous} /Length {updateRows.Length} >>\nstream\n{updateRows}\nendstream"));
                file.Raw(Invariant($"startxref\n{tables[update]}\n%%EOF\n"));
            }
            else
            {
                var fault = update == 0 && shape == "the newest update's table faulted" ? "/Bad 1\n" : string.Empty;
                file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(newSix)}{fault}trailer\n<< /Size 7 /Root 1 0 R /Prev {previous}{(copiedBetween ? copy : string.Empty)} >>\nstartxref\n{tables[update]}\n%%EOF\n"));
            }

            previous = tables[update];
        }

        var seven = file.Object(7, "(seven)");
        var newest = file.Position;
        var size = shape == "updates between as streams" ? 8 + between : 8;
        var newestPrev = shape == "the newest /Prev 3 bytes off" ? previous + 3 : previous;
        var newestCopy = shape == "the newest /XRefStm 4 bytes off" ? Invariant($" /XRefStm {stream + 4}") : copy;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size {size} /Root 1 0 R /Prev {newestPrev}{newestCopy} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, older, tables, newest);
    }

    /// <summary>
    /// #472's first shape: a one-page document whose first table, at <c>Oldest</c>, indexes the catalog, its page tree and
    /// page, and object 5; an update that writes object 5, <c>(table five)</c>, and a table, at <c>Table</c>, that indexes it
    /// and names the first table through <c>/Prev</c>; a pure-stream update that writes object 5 again, <c>(stream five)</c>,
    /// and object 8, <c>(eight, only in the stream)</c>, and cross-reference stream 10, at <c>Older</c>, which indexes them and
    /// itself and names the first table through <c>/Prev</c>, as the update's table does; and a hybrid revision that writes
    /// object 7 and its own stream 11, at <c>Stream</c>, and a table, at <c>Newest</c>, that names stream 11 through
    /// <c>/XRefStm</c> and the place 12 bytes into stream 10's object through <c>/Prev</c>.
    /// </summary>
    public static (byte[] File, long Oldest, long Table, long Older, long Stream, long Newest) StreamUpdateCopyingAnOlderTablesPrev()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 9 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var tableFive = file.Object(5, "(table five)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(tableFive)}trailer\n<< /Size 9 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{table}\n%%EOF\n"));
        var streamFive = file.Object(5, "(stream five)");
        var eight = file.Object(8, "(eight, only in the stream)");
        var older = file.Position;
        var olderRows = StreamRows((1, streamFive, 0), (1, eight, 0), (1, older, 0));
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W [1 4 2] /Index [5 1 8 1 10 1] /Root 1 0 R /Prev {oldest} /Length {olderRows.Length} >>\nstream\n{olderRows}\nendstream"));
        file.Raw(Invariant($"startxref\n{older}\n%%EOF\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var seven = file.Object(7, "(seven)");
        var stream = file.Position;
        var rows = StreamRows((1, seven, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [7 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {older + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, table, older, stream, newest);
    }

    /// <summary>
    /// #473's shapes. Where <paramref name="linearized"/>, a one-page document whose first-page table, at <c>Older</c>, starts
    /// the file, indexes object 6, names through <c>/XRefStm</c> cross-reference stream 5, at <c>Stream</c>, written past it,
    /// which places object 6, <c>(old six)</c>, and through <c>/Prev</c> the main table at the end of that revision, which
    /// indexes objects 1 to 3 and the stream; otherwise a one-page document whose first table, at <c>Older</c>, indexes
    /// objects 1 to 3 and names stream 5 through <c>/XRefStm</c>, written past it, then the revision that writes the stream
    /// and its own table, which names the stream through <c>/XRefStm</c> and the first table through <c>/Prev</c>. Then an
    /// update writes object 6, <c>(new six)</c>, at <c>Between</c>, its table copying the <c>/XRefStm</c> and naming the
    /// first-page table, or the stream's own table, through <c>/Prev</c>; and the newest table, at <c>Newest</c>, indexes object
    /// 7 and copies the <c>/XRefStm</c>. Offsets in the first table are written in ten digits.
    /// </summary>
    public static (byte[] File, long Stream, long Older, long Between, long Newest) CopyingAnXRefStmNamedBeforeItsStream(bool linearized)
    {
        const string StreamAt = "SSSSSSSSSS";
        const string MainAt = "MMMMMMMMMM";
        var file = new HandWrittenFile(version: "1.5");
        var first = file.Position;
        var firstRows = linearized ? "6 1\nOOOOOOOOOO 00000 n \n" : "1 3\nCCCCCCCCCC 00000 n \nPPPPPPPPPP 00000 n \nGGGGGGGGGG 00000 n \n";
        var firstPrev = linearized ? $" /Prev {MainAt}" : string.Empty;
        file.Raw($"xref\n0 1\n0000000000 65535 f \n{firstRows}trailer\n<< /Size 8 /Root 1 0 R /XRefStm {StreamAt}{firstPrev} >>\n");
        var (catalog, pages, page) = Page(file);
        var six = file.Object(6, "(old six)");
        var stream = file.Position;
        var rows = StreamRows((1, six, 0));
        file.Object(5, Invariant($"<< /Type /XRef /Size 7 /W [1 4 2] /Index [6 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var own = file.Position;
        file.Raw(linearized
            ? Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(stream)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{first}\n%%EOF\n")
            : Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(stream)}trailer\n<< /Size 8 /Root 1 0 R /Prev {first} /XRefStm {stream} >>\nstartxref\n{own}\n%%EOF\n"));
        var newSix = file.Object(6, "(new six)");
        var between = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(newSix)}trailer\n<< /Size 8 /Root 1 0 R /Prev {(linearized ? first : own)} /XRefStm {stream} >>\nstartxref\n{between}\n%%EOF\n"));
        var seven = file.Object(7, "(seven)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 8 /Root 1 0 R /Prev {between} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes)
            .Replace(StreamAt, Invariant($"{stream:D10}"), StringComparison.Ordinal)
            .Replace(MainAt, Invariant($"{own:D10}"), StringComparison.Ordinal)
            .Replace("OOOOOOOOOO", Invariant($"{six:D10}"), StringComparison.Ordinal)
            .Replace("CCCCCCCCCC", Invariant($"{catalog:D10}"), StringComparison.Ordinal)
            .Replace("PPPPPPPPPP", Invariant($"{pages:D10}"), StringComparison.Ordinal)
            .Replace("GGGGGGGGGG", Invariant($"{page:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), stream, linearized ? first : own, between, newest);
    }

    /// <summary>
    /// <see cref="CopyingAnXRefStmPastUpdates"/> with the older link gone stale the other way: an update's table names,
    /// through <c>/XRefStm</c>, the stream the newest revision writes past it, object 6 again, which the newest table names
    /// as its own; <paramref name="between"/> updates past the older table write object 6 too. Every offset the older table
    /// gives is written in ten digits.
    /// </summary>
    public static (byte[] File, long Stream, long Older, long Newest) NamingANewerStreamFromAnOlderTable(int between)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var older = file.Position;
        const string Placeholder = "SSSSSSSSSS";
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {oldest} /XRefStm {Placeholder} >>\nstartxref\n{older}\n%%EOF\n"));
        var previous = older;

        for (var update = 1; update <= between; update++)
        {
            var newSix = file.Object(6, Invariant($"(new six {update})"));
            var table = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(newSix)}trailer\n<< /Size 7 /Root 1 0 R /Prev {previous} >>\nstartxref\n{table}\n%%EOF\n"));
            previous = table;
        }

        var six = file.Object(6, "(newest six)");
        var stream = file.Position;
        var rows = StreamRows((1, six, 0));
        file.Object(5, Invariant($"<< /Type /XRef /Size 7 /W [1 4 2] /Index [6 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(stream)}trailer\n<< /Size 7 /Root 1 0 R /Prev {previous} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace(Placeholder, Invariant($"{stream:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), stream, older, newest);
    }

    /// <summary>
    /// An empty document whose <paramref name="tables"/> tables, each naming the one before through <c>/Prev</c>, index the
    /// catalog and the page tree, and whose <c>/XRefStm</c> names, in every table when <paramref name="every"/> and in the
    /// newest alone otherwise, cross-reference stream 3, which declares <paramref name="rows"/> free rows from object 100,
    /// past <paramref name="spaces"/> spaces. The older tables that do not name it give its offset under <c>/XRefStx</c>, a
    /// key of the same length that names nothing, and every offset is written in ten digits: either file is as long as the
    /// other, each table where it is in both. Where <paramref name="shifted"/>, each table names the stream short of its
    /// header, in the spaces, by as many bytes as tables were written after it, as far as the spaces reach: the newest names
    /// the header itself.
    /// </summary>
    public static byte[] TablesNamingOneStream(int tables, int rows, bool every, int spaces = 0, bool shifted = false)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n").Append(' ', spaces);
        var stream = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"3 0 obj\n<< /Type /XRef /Size {100 + rows} /W [1 4 2] /Index [100 {rows}] /Length {7 * rows} >>\nstream\n")
            .Append('\0', 7 * rows)
            .Append("\nendstream\nendobj\n");
        var previous = -1;

        for (var table = 0; table < tables; table++)
        {
            var xref = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size {100 + rows} /Root 1 0 R");
            var named = shifted ? stream - ((tables - 1 - table) % (spaces + 1)) : stream;
            text.Append(CultureInfo.InvariantCulture, $" /{(every || table == tables - 1 ? "XRefStm" : "XRefStx")} {named:D10}");
            text.Append(previous < 0 ? string.Empty : Invariant($" /Prev {previous}"));
            text.Append(" >>\n");
            previous = xref;
        }

        text.Append(CultureInfo.InvariantCulture, $"startxref\n{previous}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table names both earlier sections a few hundred bytes off: the first
    /// table, at <c>Oldest</c>, indexes objects 1 to 3 and object 7, <c>(old seven)</c>; cross-reference stream 9, at
    /// <c>Stream</c>, right after it, indexes object 5, <c>(five)</c>, and object 7 again, <c>(new seven)</c>; object 8, a
    /// string, lies 360 bytes past the first table, and object 4, <paramref name="four"/>, 410 bytes past it, at <c>Four</c>;
    /// the newest table, at <c>Newest</c>, indexes object 6, <c>(six)</c>, and names through <c>/Prev</c> the place
    /// <paramref name="prevShortBy"/> bytes before object 4, in the spaces before it, and through <c>/XRefStm</c> the place
    /// <paramref name="xrefStmInto"/> bytes into object 8: 20 bytes in, inside its string, object 8 is the nearest place to
    /// it, then object 4, then the stream; 28 bytes in, still inside its string, object 4, 22 bytes off, is nearer than
    /// object 8. Where <paramref name="partedBy"/> is given, a comment of as many dashes parts object 4's header after its
    /// generation, <c>obj</c> beginning the next line. A long comment keeps the newest table more than 512 bytes from what
    /// each link names, whatever object 4's length.
    /// </summary>
    public static (byte[] File, long Oldest, long Four, long Stream, long Newest) NamingAnObjectBesideTheStream(
        string four, int prevShortBy = 0, int xrefStmInto = 20, int partedBy = 0)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldSeven = file.Object(7, "(old seven)");
        var five = file.Object(5, "(five)");
        var newSeven = file.Object(7, "(new seven)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, newSeven, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [5 1 7 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(new string(' ', (int)(oldest + 360 - file.Position)));
        var eight = file.Object(8, "(" + new string('x', 20) + ")");
        file.Raw(new string(' ', (int)(oldest + 410 - file.Position)));
        var fourAt = file.Position;

        if (partedBy > 0)
        {
            file.Raw("4 0 %" + new string('-', partedBy) + "\nobj\n" + four + "\nendobj\n");
        }
        else
        {
            file.Object(4, four);
        }

        file.Raw("%" + new string('-', 1200) + "\n");
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 10 /Root 1 0 R /Prev {fourAt - prevShortBy} /XRefStm {eight + xrefStmInto} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, fourAt, stream, newest);
    }

    /// <summary>
    /// The document <see cref="NamingAnObjectBesideTheStream"/> writes, with object 4, <paramref name="four"/> and no
    /// <c>endobj</c>, ending the file: the newest table, at <c>Newest</c>, comes before the first table, a comment of 1,200
    /// dashes between them, and the <c>startxref</c> that names it comes after object 8, right before object 4, at
    /// <c>Four</c>, 38 bytes past the place the newest table's <c>/XRefStm</c> names, 20 bytes into object 8, inside its
    /// string. The stream, at <c>Stream</c>, starts 212 bytes before that place, and the first table, at <c>Oldest</c>, 418
    /// bytes before object 4: the search near the <c>/XRefStm</c> comes to object 4 before the stream, and the one near the
    /// <c>/Prev</c> reaches the first table.
    /// </summary>
    public static (byte[] File, long Oldest, long Four, long Stream, long Newest) NamingAnObjectThatEndsTheFile(string four)
    {
        // Where object 4 and the place the /XRefStm names lie is read once, then written ten digits wide.
        var (_, _, at, _, _, named) = Write(0, 0);
        var (file, oldest, fourAt, stream, newest, _) = Write(at, named);
        return (file, oldest, fourAt, stream, newest);

        (byte[] File, long Oldest, long Four, long Stream, long Newest, long Named) Write(long previous, long xrefStm)
        {
            var file = new HandWrittenFile(version: "1.5");
            var (catalog, pages, page) = Page(file);
            var oldSeven = file.Object(7, "(old seven)");
            var five = file.Object(5, "(five)");
            var newSeven = file.Object(7, "(new seven)");
            var six = file.Object(6, "(six)");
            var newest = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 10 /Root 1 0 R /Prev {previous:D10} /XRefStm {xrefStm:D10} >>\n"));
            file.Raw("%" + new string('-', 1200) + "\n");
            var oldest = file.Position;
            file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
            var stream = file.Position;
            var rows = StreamRows((1, five, 0), (1, newSeven, 0));
            file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [5 1 7 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
            file.Raw(new string(' ', (int)(oldest + 360 - file.Position)));
            var eight = file.Object(8, "(" + new string('x', 20) + ")");
            file.Raw(Invariant($"startxref\n{newest}\n%%EOF\n"));
            var fourAt = file.Position;
            file.Raw("4 0 obj\n" + four);
            return (file.Bytes, oldest, fourAt, stream, newest, eight + 20);
        }
    }

    /// <summary>
    /// <paramref name="file"/>, whose newest table lies at <paramref name="newest"/>, saved once more as a hybrid file:
    /// object 11, at <c>Eleven</c>, the reference <c>12 0 R</c> followed by 1,100 spaces, which
    /// <see cref="Documents.PdfReaderLimits.MaxObjectLength"/> at 1 KB cuts past the whole reference; object 12,
    /// <c>[1 4 2]</c>; object 13, <c>(thirteen)</c>; cross-reference stream 14, at <c>Stream</c>, whose <c>/W</c> is
    /// <c>11 0 R</c> and which indexes object 13 and itself; and a table, at <c>Newest</c>, which indexes objects 11 and 12
    /// and names stream 14 through <c>/XRefStm</c> and the table at <paramref name="newest"/> through <c>/Prev</c>.
    /// </summary>
    public static (byte[] File, long Eleven, long Stream, long Newest) UnderAStreamWhoseWidthsACutObjectLeadsTo(byte[] file, long newest)
    {
        var text = new StringBuilder(Encoding.Latin1.GetString(file));

        long WriteObject(int number, string body)
        {
            var at = (long)text.Length;
            text.Append(Invariant($"{number} 0 obj\n{body}\nendobj\n"));
            return at;
        }

        var eleven = WriteObject(11, "12 0 R" + new string(' ', 1100));
        var twelve = WriteObject(12, "[1 4 2]");
        var thirteen = WriteObject(13, "(thirteen)");
        var stream = (long)text.Length;
        var rows = StreamRows((1, thirteen, 0), (1, stream, 0));
        WriteObject(14, Invariant($"<< /Type /XRef /Size 15 /W 11 0 R /Index [13 1 14 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var updated = (long)text.Length;
        text.Append(Invariant($"xref\n0 1\n0000000000 65535 f \n11 2\n{Row(eleven)}{Row(twelve)}trailer\n<< /Size 15 /Root 1 0 R /Prev {newest} /XRefStm {stream} >>\nstartxref\n{updated}\n%%EOF\n"));
        return (Encoding.Latin1.GetBytes(text.ToString()), eleven, stream, updated);
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table names through <c>/Prev</c> a cross-reference stream that reads,
    /// and through <c>/XRefStm</c> a place beside it, nearer it than the oldest table: the oldest table, at <c>Oldest</c>,
    /// indexes objects 1 to 3 and object 7, <c>(old seven)</c>; object 8, a string, follows it, and object 4, at
    /// <c>Four</c>, a stream whose dictionary begins with <paramref name="type"/> — entries written whole, a space after
    /// them, a <c>/Type</c> or a key given twice, or nothing —, then gives
    /// the <c>/W</c> <paramref name="widths"/> and an <c>/Index</c> whose one row places object 7's new revision,
    /// <c>(new seven)</c>, its data <paramref name="padding"/> dashes longer, written Flate-encoded where
    /// <paramref name="deflated"/> is set, then ASCIIHex-encoded <paramref name="hexed"/> times, each encoding ending with
    /// its <c>&gt;</c> end marker, names the oldest table through <c>/Prev</c>, gives the <c>/Filter</c>
    /// <paramref name="filter"/>, none when empty, and the <c>/Length</c> <paramref name="length"/>, the length of the data
    /// as written where none is given; the newest table, past a long comment, indexes object
    /// 6, <c>(six)</c>, and names object 4 through <c>/Prev</c> and, through <c>/XRefStm</c>, the place 20 bytes into object
    /// 8, inside its string, at <c>Named</c>, 28 bytes before object 4: object 8 is the nearest place to it, then object 4,
    /// then the oldest table. Where <paramref name="eightAStream"/> is set, object 8 is instead a stream that gives
    /// <c>/Size 10</c>, <c>/W [1 4 2]</c>, <c>/Index [7 1]</c>, the key <c>/A</c> twice and the <c>/Filter /Foo</c>, and no
    /// <c>/Type</c>, its data four bytes, and <c>Named</c>, 20 bytes into it, lies inside its dictionary: object 8, an
    /// object that only gives a <c>/W</c> and cannot be read, is still the nearest place to it, then object 4, then the
    /// oldest table. Where <paramref name="cut"/> names object 4's <c>/Size</c>, <c>/W</c> or <c>/Index</c>, that
    /// value is written as the reference <c>9 0 R</c> — the <c>/Size</c> with no <c>/Index</c> beside it, its one row then
    /// object 0's —, and object 9, past object 6, holds it, followed by 1,100 spaces: the newest table indexes it, and
    /// <see cref="Documents.PdfReaderLimits.MaxObjectLength"/> at 1 KB cuts it.
    /// </summary>
    public static (byte[] File, long Oldest, long Four, long Named) PrevNamingAStreamBesideTheOldestTable(
        string type, string widths = "[1 4 2]", int padding = 0, string filter = "", int? length = null, string? cut = null, bool deflated = false, int hexed = 0,
        bool eightAStream = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldSeven = file.Object(7, "(old seven)");
        var newSeven = file.Object(7, "(new seven)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var eight = file.Object(8, eightAStream
            ? "<< /Size 10 /W [1 4 2] /Index [7 1] /A 1 /A 2 /Filter /Foo /Length 4 >>\nstream\nwxyz\nendstream"
            : "(" + new string('x', 30) + ")");
        var rows = StreamRows((1, newSeven, 0)) + new string('-', padding);
        var data = deflated ? Deflate(rows) : rows;

        for (var encoding = 0; encoding < hexed; encoding++)
        {
            data = Convert.ToHexString(Encoding.Latin1.GetBytes(data)) + ">";
        }

        var filtered = filter.Length == 0 ? string.Empty : " /Filter " + filter;
        (string numbering, string? value) = cut switch
        {
            null => (Invariant($"/Size 10 /W {widths} /Index [7 1]"), null),
            "/Size" => (Invariant($"/Size 9 0 R /W {widths}"), "10"),
            "/W" => ("/Size 10 /W 9 0 R /Index [7 1]", widths),
            "/Index" => (Invariant($"/Size 10 /W {widths} /Index 9 0 R"), "[7 1]"),
            _ => throw new ArgumentOutOfRangeException(nameof(cut), cut, "No such key."),
        };
        var four = file.Object(4, Invariant($"<< {type}{numbering} /Prev {oldest}{filtered} /Length {length ?? data.Length} >>\nstream\n{data}\nendstream"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var six = file.Object(6, "(six)");
        var nine = value is null ? string.Empty : "9 1\n" + Row(file.Object(9, value + new string(' ', 1100)));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}{nine}trailer\n<< /Size 10 /Root 1 0 R /Prev {four} /XRefStm {eight + 20} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, four, eight + 20);
    }

    /// <summary>
    /// The document <see cref="PrevNamingAStreamBesideTheOldestTable"/> writes for a stream of no type, but for object 4's
    /// data, which a reading takes to a different length before the oldest table is read and after: object 4, at
    /// <c>Four</c>, gives the <c>/Filter</c> <c>[/ASCIIHexDecode /FlateDecode /Foo]</c> and the <c>/Length</c>
    /// <c>5 0 R</c>, and object 5, written before the oldest table, which alone indexes it, holds the length of the data up
    /// to the second of two <c>endstream</c> keywords. Its data, the row of object 7's new revision and 4,000 dashes,
    /// Flate-encoded and then ASCIIHex-encoded with no <c>&gt;</c> end marker, is followed by an end of line, a first
    /// <c>endstream</c>, an end of line and <c>zz qq</c>, which the <c>/Length</c> takes in. The newest table indexes
    /// object 4 too, and its trailer gives its <c>/Size</c> <paramref name="sizeGivenAgain"/> times more, first.
    /// </summary>
    public static (byte[] File, long Four) PrevNamingAStreamWhoseLengthOnlyTheOldestTablePlaces(int sizeGivenAgain = 0)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldSeven = file.Object(7, "(old seven)");
        var newSeven = file.Object(7, "(new seven)");
        var data = Convert.ToHexString(Encoding.Latin1.GetBytes(Deflate(StreamRows((1, newSeven, 0)) + new string('-', 4000)))) +
            "\nendstream\nzz qq";
        var five = file.Object(5, Invariant($"{data.Length}"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var eight = file.Object(8, "(" + new string('x', 30) + ")");
        var four = file.Object(4, Invariant($"<< /Size 10 /W [1 4 2] /Index [7 1] /Prev {oldest} /Filter [/ASCIIHexDecode /FlateDecode /Foo] /Length 5 0 R >>\nstream\n{data}\nendstream"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        var sizes = string.Concat(Enumerable.Repeat("/Size 10 ", sizeGivenAgain));
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 1\n{Row(four)}6 1\n{Row(six)}trailer\n<< {sizes}/Size 10 /Root 1 0 R /Prev {four} /XRefStm {eight + 20} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, four);
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table writes each offset <paramref name="shift"/> bytes too large: the
    /// first table, at <c>Oldest</c>, indexes objects 1 to 3 and object 7, <c>(old seven)</c>; cross-reference stream 9, at
    /// <c>Stream</c>, right after it, indexes object 5, <c>(five)</c>, and object 7 again, <c>(new seven)</c>; object 6,
    /// <c>(six)</c>, lies where the table's <c>/Prev</c> names, <paramref name="shift"/> bytes past the first table; the
    /// newest table, at <c>Newest</c>, indexes it and names the stream through <c>/XRefStm</c> <paramref name="shift"/> bytes
    /// past it.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Newest) WritingEveryOffsetTooLarge(int shift)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldSeven = file.Object(7, "(old seven)");
        var five = file.Object(5, "(five)");
        var newSeven = file.Object(7, "(new seven)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, newSeven, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [5 1 7 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(new string(' ', (int)(oldest + shift - file.Position)));
        var six = file.Object(6, "(six)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 10 /Root 1 0 R /Prev {oldest + shift} /XRefStm {stream + shift} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three or four times, whose newest table names through <c>/Prev</c> the <c>endobj</c> 7
    /// bytes before the table before it, at <c>Previous</c>, and through <c>/XRefStm</c> the place
    /// <paramref name="xrefStmShortBy"/> bytes before that table: 1, the end of line before it; 3, inside the
    /// <c>endobj</c>, where the search near it finds the table. The table before the newest indexes object 4, <c>(four)</c>,
    /// and names through <c>/Prev</c> the oldest table, at <c>Oldest</c>, which indexes objects 1 to 3, the page among them
    /// as <c>(three as the oldest has it)</c> — or, with <paramref name="middle"/>, a middle table, at <c>Middle</c>, which
    /// indexes object 3 as <c>(three as the middle revision has it)</c>, names the oldest through <c>/Prev</c> and, where
    /// <paramref name="middleXRefStm"/> is given, the place that many bytes before the table before the newest through
    /// <c>/XRefStm</c> — and, where <paramref name="middlePrev"/> is given, names the place that many bytes before that table
    /// through <c>/Prev</c> in place of the oldest. The middle table is written before the oldest, which lies nearer the
    /// table before the newest, both within reach of a search near it; without a middle table, the oldest lies 1,200 bytes
    /// before it, out of reach. The newest table indexes object 5, <c>(five)</c>.
    /// </summary>
    public static (byte[] File, long Oldest, long Middle, long Previous, long Newest) PrevFallingShortOfTheTableBefore(
        int xrefStmShortBy, bool middle, int? middleXRefStm = null, int? middlePrev = null)
    {
        var file = new HandWrittenFile();
        var (catalog, pages, _) = Page(file);
        var middleAt = -1L;

        // The middle table names the oldest, written after it, and the table before the newest through stand-ins of ten
        // characters, replaced once their places are known.
        if (middle)
        {
            var middleThree = file.Object(3, "(three as the middle revision has it)");
            middleAt = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n3 1\n{Row(middleThree)}trailer\n<< /Size 4 /Root 1 0 R /Prev @@OLDEST@@{(middleXRefStm is null ? string.Empty : " /XRefStm @@BEFORE@@")} >>\nstartxref\n{middleAt}\n%%EOF\n"));
        }

        var oldThree = file.Object(3, "(three as the oldest has it)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(oldThree)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));

        if (!middle)
        {
            file.Raw("%" + new string('-', 1200) + "\n");
        }

        var four = file.Object(4, "(four)");
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 1\n{Row(four)}trailer\n<< /Size 5 /Root 1 0 R /Prev {(middle ? middleAt : oldest)} >>\nstartxref\n{previous}\n%%EOF\n"));
        var five = file.Object(5, "(five)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R /Prev {previous - 7} /XRefStm {previous - xrefStmShortBy} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes)
            .Replace("@@OLDEST@@", Invariant($"{(middlePrev is { } before ? previous - before : oldest):D10}"), StringComparison.Ordinal)
            .Replace("@@BEFORE@@", Invariant($"{previous - middleXRefStm.GetValueOrDefault():D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, middleAt, previous, newest);
    }

    /// <summary>
    /// A document saved three times, whose newest table names through <c>/Prev</c> the <c>endobj</c> 7 bytes before
    /// cross-reference stream 6, at <c>Stream</c>, and through <c>/XRefStm</c> the stream itself. The stream indexes object 4,
    /// <c>(four)</c>, and itself, then gives object 7 <paramref name="seven"/>: <c>"no row"</c>; <c>"a reserved row"</c>, a row
    /// of type 3; <c>"a reserved row, one row short"</c>, that row, its <c>/Index</c> declaring object 8 after it, whose row
    /// its data does not hold; <c>"a reserved row after a refused one"</c>, a row of type 2 naming object stream 0, which
    /// no entry holds, then, in a subsection of its own, that row of type 3; or <c>"no row, its /Index holding a
    /// reference"</c>, its <c>/Index</c> declaring object 7 all the same through <c>[4 1 6 9 0 R]</c>, object 9 holding 2,
    /// which the newest table places, so that the stream holds 2 of the 3 rows it declares. It names through <c>/Prev</c>
    /// <paramref name="prev"/>: <c>"the oldest table"</c>, at <c>Oldest</c>, 1,200 bytes before it, out of reach of a search
    /// near it, which indexes objects 1 to 3, the page among them as <c>(three as the oldest has it)</c>, and, for
    /// <c>"a reserved row, one row short"</c> and <c>"a reserved row after a refused one"</c>, object 7,
    /// <c>(seven as the oldest has it)</c>; <c>"the stream itself"</c>; <c>"the table's /Prev"</c>, the <c>endobj</c> 7 bytes
    /// before it, which the newest table's <c>/Prev</c> names; <c>"outside the file"</c>, offset 99,999,999;
    /// <c>"a string"</c>, <c>(x)</c>; or <c>"null"</c>. The newest table indexes object 5, <c>(five)</c>, object 9 where the
    /// stream's <c>/Index</c> refers to it, and, where <paramref name="fourRefused"/> says so, gives object 4 generation
    /// 65536 before them, which no entry holds, so that the stream's row for object 4 does not stand.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Newest) PrevFallingShortOfTheStreamBefore(
        string seven = "no row", string prev = "the oldest table", bool fourRefused = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, _) = Page(file);
        var oldThree = file.Object(3, "(three as the oldest has it)");
        var olderSeven = seven is "a reserved row, one row short" or "a reserved row after a refused one";
        var oldSeven = olderSeven ? Invariant($"7 1\n{Row(file.Object(7, "(seven as the oldest has it)"))}") : string.Empty;
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(oldThree)}{oldSeven}trailer\n<< /Size {(olderSeven ? 8 : 4)} /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var (rows, index, size) = seven switch
        {
            "a reserved row" => (StreamRows((1, four, 0), (1, stream, 0), (3, 0, 0)), "[4 1 6 2]", 8),
            "a reserved row, one row short" => (StreamRows((1, four, 0), (1, stream, 0), (3, 0, 0)), "[4 1 6 3]", 9),
            "a reserved row after a refused one" => (StreamRows((1, four, 0), (1, stream, 0), (2, 0, 0), (3, 0, 0)), "[4 1 6 2 7 1]", 8),
            "no row, its /Index holding a reference" => (StreamRows((1, four, 0), (1, stream, 0)), "[4 1 6 9 0 R]", 10),
            _ => (StreamRows((1, four, 0), (1, stream, 0)), "[4 1 6 1]", 8),
        };
        var named = prev switch
        {
            "the stream itself" => Invariant($"{stream}"),
            "the table's /Prev" => Invariant($"{stream - 7}"),
            "outside the file" => "99999999",
            "a string" => "(x)",
            "null" => "null",
            _ => Invariant($"{oldest}"),
        };
        file.Object(6, Invariant($"<< /Type /XRef /Size {size} /W [1 4 2] /Index {index} /Root 1 0 R /Prev {named} /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var five = file.Object(5, "(five)");
        var nine = index.Contains("9 0 R", StringComparison.Ordinal) ? Invariant($"9 1\n{Row(file.Object(9, "2"))}") : string.Empty;
        var newest = file.Position;
        var newestRows = fourRefused ? Invariant($"4 2\n{four:D10} 65536 n \n") : "5 1\n";
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n{newestRows}{Row(five)}{nine}trailer\n<< /Size {size} /Root 1 0 R /Prev {stream - 7} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, newest);
    }

    /// <summary>
    /// The document <see cref="PrevFallingShortOfTheStreamBefore"/> writes, object 7 given no row, saved twice more:
    /// cross-reference stream 20, at <c>Lost</c>, whose <c>/Index</c> is no array, which holds no row and names through
    /// <c>/Prev</c> that document's newest table, the hybrid one, at <c>Hybrid</c>; then a classic table, at <c>Newest</c>,
    /// which indexes nothing and names stream 20 through <c>/Prev</c>.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Hybrid, long Lost, long Newest) PrevFallingShortOfTheStreamBeforeALostStream()
    {
        var (bytes, oldest, stream, hybrid) = PrevFallingShortOfTheStreamBefore();
        var text = new StringBuilder(Encoding.Latin1.GetString(bytes));
        var lost = text.Length;
        text.Append(Invariant($"20 0 obj\n<< /Type /XRef /Size 21 /Index /X /W [1 4 2] /Root 1 0 R /Prev {hybrid} /Length 0 >>\nstream\n\nendstream\nendobj\n"));
        var newest = text.Length;
        text.Append(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 21 /Root 1 0 R /Prev {lost} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (Encoding.Latin1.GetBytes(text.ToString()), oldest, stream, hybrid, lost, newest);
    }

    /// <summary>
    /// The document <see cref="PrevFallingShortOfTheStreamBefore"/> writes, object 7 given no row, with object 8,
    /// <c>(eight, which stream 6 frees)</c>, which the oldest table, at <c>Oldest</c>, indexes and stream 6, at
    /// <c>Stream</c>, gives a free row — stream 6's number written after <paramref name="streamSign"/>, the signs it is
    /// written with if any, from whose first byte its row and the newest table's <c>/XRefStm</c> name it —, and with the
    /// cross-reference stream of the newest revision's own, which nothing names:
    /// stream 11, at <c>Own</c>, written after object 5 and object 10, <c>(ten)</c>, which only it indexes. Stream 11 gives
    /// through <c>/Prev</c> <paramref name="ownPrev"/>, and stream 6 <paramref name="streamPrev"/>: <c>"nothing"</c>;
    /// <c>"the table's /Prev"</c>, the offset the newest table's <c>/Prev</c> names, written in ten digits in stream 6; or
    /// <c>"the oldest table"</c>, 1,200 bytes before stream 6, out of reach of a search near either. The newest table, at
    /// <c>Newest</c>, past a comment of 600 dashes, indexes object 5 and stream 11, and names through <c>/XRefStm</c> stream 6
    /// and through <c>/Prev</c> the <c>endobj</c> 7 bytes before stream 6 — or, where <paramref name="shortOfOwn"/> says so,
    /// the one 7 bytes before stream 11 —: both streams lie within reach of a search near it, stream 11 the last place there.
    /// The oldest table names through <paramref name="oldestNames"/>: <c>"nothing"</c>; <c>"/XRefStm"</c> or
    /// <c>"/Prev"</c>, stream 11, at its header, or <paramref name="into"/> bytes past its start, inside its object number;
    /// <c>"/Prev, 5 bytes short"</c>, the place 5 bytes before stream 11, inside the <c>endobj</c> before it, stream 11 the
    /// nearest place to it; or <c>"/Prev, 1 byte short"</c>, the end of line after that <c>endobj</c>, which a reading
    /// there crosses to stream 11. Stream 11 is written as object <paramref name="ownNumber"/>, 11 unless it says
    /// otherwise, its header written <paramref name="ownHeader"/> where one is given — that number written with signs, a
    /// comment parting its tokens, or a string before the header on its line, which <c>Own</c> is then the start of — and
    /// <c>N 0 obj</c> otherwise, and its dictionary and the newest table's trailer
    /// give a <c>/Size</c> one past the highest object number. Its dictionary starts with <paramref name="ownEntries"/>,
    /// <c>/Type /XRef</c> unless it says otherwise, and gives <paramref name="ownWidths"/> as its <c>/W</c>; where that
    /// is <c>12 0 R</c>, object 12, <c>[1 4 2]</c> and 1,100 spaces, follows the comment of 600 dashes, and the newest
    /// table indexes it. The newest table's row for stream 11 is <paramref name="ownRow"/>: <c>"in use"</c> at
    /// <c>Own</c>, <c>"free"</c>, or <c>"none"</c>, no row.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Own, long Newest) PrevFallingShortOfTheStreamBeforeTheTablesOwn(
        string ownPrev,
        bool shortOfOwn,
        string streamPrev = "the oldest table",
        string oldestNames = "nothing",
        string ownWidths = "[1 4 2]",
        string ownEntries = "/Type /XRef ",
        int into = 0,
        int ownNumber = 11,
        string? ownHeader = null,
        string streamSign = "",
        string ownRow = "in use")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, _) = Page(file);
        var oldThree = file.Object(3, "(three as the oldest has it)");
        var eight = file.Object(8, "(eight, which stream 6 frees)");
        var oldest = file.Position;
        var oldestLinks = oldestNames switch
        {
            "/XRefStm" => "/XRefStm @@@@OWN@@@ ",
            "/Prev" => "/Prev @@@@OWN@@@ ",
            "/Prev, 5 bytes short" or "/Prev, 1 byte short" => "/Prev @@@SHORT@@ ",
            _ => string.Empty,
        };
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(oldThree)}8 1\n{Row(eight)}trailer\n<< /Size 9 /Root 1 0 R {oldestLinks}>>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0), (0, 0, 1));

        // The offsets the newest table's /Prev and stream 11 lie at are known once stream 11's place is: stream 6, and the
        // oldest table, give stand-ins of ten characters for them, replaced then.
        var streamNames = streamPrev switch
        {
            "the table's /Prev" => "/Prev @@@NAMED@@ ",
            "the oldest table" => Invariant($"/Prev {oldest} "),
            _ => string.Empty,
        };
        file.Raw(streamSign);
        file.Object(6, Invariant($"<< /Type /XRef /Size 9 /W [1 4 2] /Index [4 1 6 1 8 1] /Root 1 0 R {streamNames}/Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var five = file.Object(5, "(five)");
        var ten = file.Object(10, "(ten)");
        var own = file.Position;
        var named = (shortOfOwn ? own : stream) - 7;
        var ownRows = StreamRows((1, ten, 0));
        var ownNames = ownPrev switch
        {
            "the table's /Prev" => Invariant($"/Prev {named} "),
            "the oldest table" => Invariant($"/Prev {oldest} "),
            _ => string.Empty,
        };
        var twelve = ownWidths == "12 0 R";
        var size = Math.Max(ownNumber, twelve ? 12 : 11) + 1;
        var ownBody = Invariant($"<< {ownEntries}/Size {size} /W {ownWidths} /Index [10 1] /Root 1 0 R {ownNames}/Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream");

        if (ownHeader is null)
        {
            file.Object(ownNumber, ownBody);
        }
        else
        {
            file.Raw(ownHeader + "\n" + ownBody + "\nendobj\n");
        }
        file.Raw("%" + new string('-', 600) + "\n");
        var twelveRow = twelve ? Invariant($"12 1\n{Row(file.Object(12, "[1 4 2]" + new string(' ', 1100)))}") : string.Empty;
        var newest = file.Position;
        var ownRowText = ownRow switch
        {
            "free" => Invariant($"{ownNumber} 1\n0000000000 00001 f \n"),
            "none" => string.Empty,
            _ => Invariant($"{ownNumber} 1\n{Row(own)}"),
        };
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}{ownRowText}{twelveRow}trailer\n<< /Size {size} /Root 1 0 R /Prev {named} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes)
            .Replace("@@@NAMED@@", Invariant($"{named:D10}"), StringComparison.Ordinal)
            .Replace("@@@@OWN@@@", Invariant($"{own + into:D10}"), StringComparison.Ordinal)
            .Replace("@@@SHORT@@", Invariant($"{own - (oldestNames == "/Prev, 1 byte short" ? 1 : 5):D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, stream, own, newest);
    }

    /// <summary>
    /// The document <see cref="PrevFallingShortOfTheStreamBeforeTheTablesOwn"/> writes, its newest table's <c>/Prev</c>
    /// falling 7 bytes short of stream 11, which gives no <c>/Prev</c>, saved once more: a newer table, at <c>Newer</c>,
    /// indexes nothing, and names through <c>/Prev</c> the table before it, at <c>Newest</c>, and through
    /// <c>/XRefStm</c> stream 11, at its header, or <paramref name="into"/> bytes past its start, inside its object number:
    /// a reading of stream 11 there comes before the search near the place the table before names through <c>/Prev</c>.
    /// Stream 11 gives through <c>/Prev</c> <paramref name="ownPrev"/>, and the table before the newer one gives stream 11
    /// <paramref name="ownRow"/>, as <see cref="PrevFallingShortOfTheStreamBeforeTheTablesOwn"/> writes them.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Own, long Newest, long Newer) NamingTheTablesOwnStreamFromANewerTable(
        int into, string ownPrev = "nothing", string ownRow = "in use")
    {
        var (bytes, oldest, stream, own, newest) = PrevFallingShortOfTheStreamBeforeTheTablesOwn(ownPrev, shortOfOwn: true, ownRow: ownRow);
        var text = new StringBuilder(Encoding.Latin1.GetString(bytes));
        var newer = text.Length;
        text.Append(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {newest} /XRefStm {own + into} >>\nstartxref\n{newer}\n%%EOF\n"));
        return (Encoding.Latin1.GetBytes(text.ToString()), oldest, stream, own, newest, newer);
    }

    /// <summary>
    /// A document saved twice. The oldest table, at <c>Oldest</c>, indexes the catalog and the page tree; 1,200 bytes
    /// past it, cross-reference stream 6, at <c>Stream</c>, indexes object 4, <c>(four)</c>, and itself, and names the
    /// oldest table through <c>/Prev</c>. Object 10, <c>(ten)</c>, follows, then, at <c>Near</c>,
    /// <paramref name="near"/>: <c>"stream 11"</c>, a cross-reference stream which nothing names and which indexes
    /// object 10, giving through <c>/Prev</c> <paramref name="streamPrev"/> — <c>"nothing"</c>, or
    /// <c>"the oldest table"</c> — after <paramref name="extra"/> in its dictionary, or before it where
    /// <paramref name="prevFirst"/> says so; or <c>"an outline item"</c>, object 12, whose dictionary gives
    /// <c>/Prev 13 0 R</c>, then <paramref name="extra"/>. The object's number is written after <paramref name="sign"/>,
    /// the signs it is written with if any, and <c>Near</c> is where its digits start. The newest table, at
    /// <c>Newest</c>, past a comment of 600 dashes, indexes what lies at <c>Near</c>, and names through <c>/XRefStm</c>
    /// stream 6 and through <c>/Prev</c> the place 7 bytes before <c>Near</c>, inside the <c>endobj</c> before it: a search
    /// near it comes to what lies there before stream 6.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Near, long Newest) PrevFallingShortOfAPlaceBesideTheStream(
        string near, string extra, string streamPrev = "nothing", bool prevFirst = false, string sign = "")
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(6, Invariant($"<< /Type /XRef /Size 7 /W [1 4 2] /Index [4 1 6 1] /Root 1 0 R /Prev {oldest} /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var ten = file.Object(10, "(ten)");
        var ownRows = StreamRows((1, ten, 0));
        var number = near == "stream 11" ? 11 : 12;
        var prev = streamPrev == "the oldest table" ? Invariant($"/Prev {oldest} ") : string.Empty;
        var entries = prevFirst ? prev + extra : extra + prev;
        file.Raw(sign);
        var at = near == "stream 11"
            ? file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [10 1] {entries}/Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"))
            : file.Object(12, Invariant($"<< /Title (a heading) /Parent 9 0 R /Prev 13 0 R {extra}>>"));
        file.Raw("%" + new string('-', 600) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n{number} 1\n{Row(at)}trailer\n<< /Size 14 /Root 1 0 R /Prev {at - 7} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, at, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table, at <c>Oldest</c>, indexes the first three objects and object 5,
    /// <c>(old five)</c>. The update writes object 4, <c>(four)</c>, and its stream, stream 21, at <c>Stream</c>, which
    /// indexes it and itself and gives no <c>/Prev</c>; then, at <c>Place</c>, <paramref name="place"/>, whose object 9
    /// gives <c>/W [1 1 1]</c>: <c>"a header in a comment"</c>, a comment line that writes the header of a stream of
    /// <c>/Type /XRef</c> and no <c>/Size</c>, its data running to the end of the file; <c>"a header in a string"</c>, the
    /// same in a string that object 8 opens on that line; <c>"a stream of no type"</c>, a stream that gives only that
    /// <c>/W</c>, its header beginning its line, and no <c>/Size</c>; <c>"a header on its line"</c>, a stream of
    /// <c>/Type /XRef</c> and no <c>/Size</c>, its header beginning its line, or written behind a string there, as below;
    /// <c>"a header on its line past a stream of no type"</c>, the same past object 10, a stream that gives only that
    /// <c>/W</c> and three bytes of data, its header beginning its line, no <c>/Size</c> and no <c>/Prev</c>;
    /// or, where it reads, <c>"a readable header in a comment"</c>, <c>"a readable stream of no type"</c> and <c>"a
    /// readable header on its line"</c>, which give <c>/Index [9 1]</c>, <c>/Size 10</c> and the one row of 3 bytes their
    /// data holds, freeing object 9; or <c>"a long header on its line"</c>, the readable one whose dictionary writes, right
    /// after its <c>/Type /XRef</c>, a <c>/Pad</c> of 300 bytes. A header on its line, readable or not, is written
    /// <paramref name="header"/>, <c>9 0 obj</c> unless it says otherwise — behind a string on its line where that writes
    /// one, which <c>Place</c> is then the start of —, and starts at <c>Place</c> otherwise; the comment line of <c>"a
    /// header in a comment"</c> runs on by <paramref name="runOn"/> dashes before its end of line. Then comes the update's
    /// table, at <c>Newest</c>, which indexes stream 21, and names it through
    /// <c>/XRefStm</c>, and through <c>/Prev</c> the place 20 bytes before <c>Place</c>: a search near it comes to the place
    /// first, then to stream 21, then to the oldest table — but where <paramref name="alone"/> says so, a comment of 700
    /// dashes before the update leaves the oldest table out of its reach.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Place, long Newest) PrevFallingShortOfAPlacePastTheStream(
        string place, bool alone = false, string header = "9 0 obj", int runOn = 0)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 22 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));

        if (alone)
        {
            file.Raw("%" + new string('-', 700) + "\n");
        }

        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(21, Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [4 1 21 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        const string Row9 = "/Size 10 /Index [9 1] /W [1 1 1] /Length 3";
        const string Data9 = "\n\u0000\u0000\u0000\nendstream\nendobj\n";
        const string NoType = "10 0 obj << /W [1 1 1] /Length 3 >> stream" + Data9;
        var line = file.Position;
        var (at, written) = place switch
        {
            "a header in a comment" => (line + 2, "% 9 0 obj << /Type /XRef /W [1 1 1] >> stream" + new string('-', runOn) + "\n"),
            "a header in a string" => (line + 9, "8 0 obj\n(9 0 obj << /Type /XRef /W [1 1 1] >> stream)\nendobj\n"),
            "a stream of no type" => (line, "9 0 obj << /W [1 1 1] >> stream\n"),
            "a header on its line" => (line, header + " << /Type /XRef /W [1 1 1] >> stream\n"),
            "a header on its line past a stream of no type" => (line + NoType.Length, NoType + header + " << /Type /XRef /W [1 1 1] >> stream\n"),
            "a readable header in a comment" => (line + 2, "% 9 0 obj << /Type /XRef " + Row9 + " >> stream" + Data9),
            "a readable stream of no type" => (line, "9 0 obj\n<< " + Row9 + " >>\nstream" + Data9),
            "a long header on its line" => (line, header + "\n<< /Type /XRef /Pad (" + new string('x', 298) + ") " + Row9 + " >>\nstream" + Data9),
            _ => (line, header + "\n<< /Type /XRef " + Row9 + " >>\nstream" + Data9),
        };
        file.Raw(written);
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n21 1\n{Row(stream)}trailer\n<< /Size 22 /Root 1 0 R /Prev {at - 20} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, at, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table, at <c>Oldest</c>, indexes the first three objects and object 5,
    /// <c>(old five)</c>. The update writes object 4, <c>(four)</c>; object 13, at <c>Padded</c>, its header written
    /// <paramref name="header"/>, a dictionary that gives <c>/W [1 1 1]</c> and no <c>/Type</c>, then a <c>/Pad</c> string
    /// of 100 bytes; stream 21, at <c>Stream</c>, which indexes object 4 and itself and gives no <c>/Prev</c>; then, at
    /// <c>Place</c>, the header of object 9, which begins its line, a stream of <c>/Type /XRef</c> that gives
    /// <c>/W [1 1 1]</c>, no <c>/Size</c> and no <c>/Prev</c>, its data running to the end of the file. The update's table,
    /// at <c>Newest</c>, indexes stream 21, and names it through <c>/XRefStm</c>, and through <c>/Prev</c> the place 20
    /// bytes before <c>Place</c>: a search near it comes to the place first, then to stream 21, then to object 13 and
    /// object 4, then to the oldest table.
    /// </summary>
    public static (byte[] File, long Oldest, long Padded, long Stream, long Place, long Newest) PrevFallingShortOfAPlacePastAPaddedDictionaryAndTheStream(
        string header = "13 0 obj")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 22 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var padded = file.Position;
        file.Raw(header + "\n<< /W [1 1 1] /Pad (" + new string('x', 100) + ") >>\nendobj\n");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(21, Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [4 1 21 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var place = file.Position;
        file.Raw("9 0 obj << /Type /XRef /W [1 1 1] >> stream\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n21 1\n{Row(stream)}trailer\n<< /Size 22 /Root 1 0 R /Prev {place - 20} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, padded, stream, place, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The update writes object 4, <c>(four)</c>, and its stream, stream 21, at
    /// <c>Stream</c>, which indexes it and itself and gives no <c>/Prev</c>; then a line that starts with object 8, a
    /// string of <paramref name="lead"/> <c>x</c>, followed by a space — or by an end of line, where
    /// <paramref name="lineBroken"/> says so, the next line starting at object 9 —, and holds the header of object 9, at
    /// <c>Place</c>, a stream of <c>/Type /XRef</c> that gives <c>/W [1 1 1]</c> and no <c>/Size</c>, its data three bytes;
    /// then a comment, object 5, <c>(old five)</c>, and the oldest table, at <c>Oldest</c>, which indexes the first three
    /// objects and object 5, within 512 bytes of object 9. The update's table, at <c>Newest</c>, indexes stream 21, and
    /// names it through <c>/XRefStm</c>, and through <c>/Prev</c> the place 20 bytes past <c>Place</c>: a search near it
    /// comes to object 9, which lies past stream 21 and may be the table's own, then to the oldest table. Where
    /// <paramref name="lead"/> is 600 or more, and the line is not broken, the line starts before the bytes that search
    /// reads; where it is 5,000, more than 4,096 bytes before them. Where <paramref name="comesBack"/> says so, object 9
    /// reads, giving <c>/Size 22</c> and <c>/Index [9 1]</c>, its row freeing object 9; the comment runs on to 600 dashes,
    /// which leaves object 5 and the oldest table out of the search's reach; and the update's table indexes the first three
    /// objects too: the search comes back to object 9 once no other place holds a section, and takes it. Where
    /// <paramref name="strayKeywords"/> says so, two lines that hold the <c>xref</c> keyword alone follow object 4.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Place, long Newest) PrevFallingInsideAStreamOnALongLine(
        int lead, bool lineBroken, bool comesBack = false, bool strayKeywords = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");

        if (strayKeywords)
        {
            file.Raw("xref\nxref\n");
        }

        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(21, Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [4 1 21 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var line = "8 0 obj (" + new string('x', lead) + ") endobj" + (lineBroken ? "\n" : " ");
        var at = file.Position + line.Length;
        var numbering = comesBack ? "/Size 22 /Index [9 1] " : string.Empty;
        file.Raw(line + "9 0 obj << /Type /XRef " + numbering + "/W [1 1 1] /Length 3 >> stream\n\u0000\u0000\u0000\nendstream\nendobj\n");
        file.Raw("%" + new string('-', comesBack ? 600 : 40) + "\n");
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 22 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var newest = file.Position;
        var first = comesBack ? Invariant($"1 3\n{Row(catalog)}{Row(pages)}{Row(page)}") : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n{first}21 1\n{Row(stream)}trailer\n<< /Size 22 /Root 1 0 R /Prev {at + 20} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, at, newest);
    }

    /// <summary>
    /// A document saved four times, each revision but the last a hybrid file's. The first writes the catalog, an empty page
    /// tree and object 7, <c>(seven)</c>, its stream, stream 9, at <c>First</c>, which indexes object 7 and itself, and
    /// its table, which indexes the catalog and the page tree and names stream 9 through <c>/XRefStm</c>. Past a comment of
    /// 1,200 dashes, the second writes object 4, <c>(four)</c>, its stream, stream 10, at <c>Second</c>, which indexes it
    /// and itself and gives no <c>/Prev</c>, and its table, at <c>Table</c>, which indexes the catalog and the page tree
    /// again, and names stream 10 through <c>/XRefStm</c> and the first table through <c>/Prev</c>. The third writes object
    /// 5, <c>(five)</c>, its stream, stream 11, which indexes it and itself, and its table, which indexes nothing, and names
    /// stream 11 and the second table. Past a comment of 600 dashes, the fourth writes object 6, <c>(six)</c>, and a table,
    /// at <c>Newest</c>, which indexes it, and names through <c>/XRefStm</c> stream 9, the first revision's, and through
    /// <c>/Prev</c> the place 5 bytes before stream 10: a search near it comes to stream 10 first, which lies past stream
    /// 9, then to the second revision's table, just past it.
    /// </summary>
    public static (byte[] File, long First, long Second, long Table, long Newest) NamingTheFirstStreamAndFallingShortOfTheSecond()
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var seven = file.Object(7, "(seven)");
        var first = file.Position;
        var firstRows = StreamRows((1, seven, 0), (1, first, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [7 1 9 1] /Length {firstRows.Length} >>\nstream\n{firstRows}\nendstream"));
        var firstTable = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 10 /Root 1 0 R /XRefStm {first} >>\nstartxref\n{firstTable}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var second = file.Position;
        var secondRows = StreamRows((1, four, 0), (1, second, 0));
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W [1 4 2] /Index [4 1 10 1] /Length {secondRows.Length} >>\nstream\n{secondRows}\nendstream"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 11 /Root 1 0 R /Prev {firstTable} /XRefStm {second} >>\nstartxref\n{table}\n%%EOF\n"));
        var five = file.Object(5, "(five)");
        var third = file.Position;
        var thirdRows = StreamRows((1, five, 0), (1, third, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {thirdRows.Length} >>\nstream\n{thirdRows}\nendstream"));
        var thirdTable = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {table} /XRefStm {third} >>\nstartxref\n{thirdTable}\n%%EOF\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 12 /Root 1 0 R /Prev {second - 5} /XRefStm {first} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, first, second, table, newest);
    }

    /// <summary>
    /// A document saved twice whose sections index nothing. Past a comment of 1,200 dashes after the catalog and an empty
    /// page tree, the oldest table, at <c>Oldest</c>, gives the subsection <c>0 0</c>, or, where
    /// <paramref name="oldestFreeRow"/> says so, the row that heads the free list. The update writes object 4,
    /// <c>(four)</c>, cross-reference stream 6, at <c>Stream</c>, of <c>/Index [4 0]</c> and no data, object 10,
    /// <c>(ten)</c>, and the cross-reference stream of its own revision, stream 11, at <c>Own</c>, which nothing names,
    /// gives no <c>/Prev</c>, and has <c>/Index [10 0]</c> and no data; then, past a comment of 600 dashes, its table, at
    /// <c>Newest</c>, which gives the subsection <c>0 0</c>, and names stream 6 through <c>/XRefStm</c> and, through
    /// <c>/Prev</c>, the place 7 bytes before stream 11: a search near it comes to stream 11 first, then to stream 6 and
    /// the oldest table.
    /// </summary>
    public static (byte[] File, long Oldest, long Own, long Newest) PrevFallingShortOfTheTablesOwnStreamInAChainOfEmptySections(bool oldestFreeRow)
    {
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        file.Raw("%" + new string('-', 1200) + "\n");
        var oldest = file.Position;
        file.Raw(oldestFreeRow ? "xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 3 /Root 1 0 R >>\n" : "xref\n0 0\ntrailer\n<< /Size 3 /Root 1 0 R >>\n");
        file.Object(4, "(four)");
        var stream = file.Position;
        file.Object(6, "<< /Type /XRef /Size 7 /W [1 4 2] /Index [4 0] /Root 1 0 R /Length 0 >>\nstream\n\nendstream");
        file.Object(10, "(ten)");
        var own = file.Position;
        file.Object(11, "<< /Type /XRef /Size 12 /W [1 4 2] /Index [10 0] /Root 1 0 R /Length 0 >>\nstream\n\nendstream");
        file.Raw("%" + new string('-', 600) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 0\ntrailer\n<< /Size 12 /Root 1 0 R /Prev {own - 7} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, own, newest);
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table, at <c>Newest</c>, indexes nothing, names through <c>/Prev</c>
    /// the place 3 bytes before the oldest table, at <c>Oldest</c>, inside the <c>endobj</c> before it, and through
    /// <c>/XRefStm</c> the place 12 bytes into object 6, inside its string, at <c>Named</c>. Objects 6 and 7, strings, lie
    /// past a comment of 1,200 dashes after the oldest table, and another such comment after them: a search near the place
    /// the <c>/XRefStm</c> names finds their headers alone, and one near the place the <c>/Prev</c> names the oldest table.
    /// </summary>
    public static (byte[] File, long Oldest, long Named, long Newest) NamingAStringAndFallingShortOfTheTableBefore()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 8 /Root 1 0 R >>\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var six = file.Object(6, "(six, a string)");
        file.Object(7, "(seven, a string)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 8 /Root 1 0 R /Prev {oldest - 3} /XRefStm {six + 12} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, six + 12, newest);
    }

    /// <summary>
    /// A one-page document whose newest table, at <c>Newest</c>, past a comment of 600 dashes, indexes the page tree
    /// and the page, and names through <c>/Prev</c> offset 0, the header, past which the catalog lies, and through
    /// <c>/XRefStm</c> cross-reference stream 6, at <c>Stream</c>, which indexes object 4, <c>(four)</c>, and itself,
    /// within reach of a search near offset 0. Stream 6 gives through <c>/Prev</c> <paramref name="streamPrev"/>:
    /// <c>"nothing"</c>, or <c>"offset 0"</c>, the offset the newest table's <c>/Prev</c> names, the newest table
    /// indexing the catalog too; or <c>"the first revision's stream"</c>, the offset of stream 11, at <c>First</c>, -1
    /// otherwise: the document is then saved twice, its first revision writing the catalog, object 10, <c>(ten)</c>,
    /// and right after them, nearer offset 0 than stream 6, cross-reference stream 11, which indexes them and itself
    /// and gives no <c>/Prev</c>, as a first revision's does.
    /// </summary>
    public static (byte[] File, long First, long Stream, long Newest) PrevOfZeroNearTheStream(string streamPrev)
    {
        var firstRevision = streamPrev == "the first revision's stream";
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var first = -1L;

        if (firstRevision)
        {
            var ten = file.Object(10, "(ten)");
            first = file.Position;
            var firstRows = StreamRows((1, catalog, 0), (1, ten, 0), (1, first, 0));
            file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [1 1 10 2] /Root 1 0 R /Length {firstRows.Length} >>\nstream\n{firstRows}\nendstream"));
            file.Raw(Invariant($"startxref\n{first}\n%%EOF\n"));
        }

        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        var prev = streamPrev switch
        {
            "the first revision's stream" => Invariant($"/Prev {first} "),
            "offset 0" => "/Prev 0 ",
            _ => string.Empty,
        };
        file.Object(6, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 6 1] /Root 1 0 R {prev}/Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw("%" + new string('-', 600) + "\n");
        var newest = file.Position;
        var catalogRow = firstRevision ? "0 1\n0000000000 65535 f \n2 2\n" : Invariant($"0 4\n0000000000 65535 f \n{Row(catalog)}");
        file.Raw(Invariant($"xref\n{catalogRow}{Row(pages)}{Row(page)}trailer\n<< /Size 12 /Root 1 0 R /Prev 0 /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, first, stream, newest);
    }

    /// <summary>
    /// A one-page document whose newest table, at <c>Newest</c>, past a comment of 600 dashes, indexes the catalog, the page
    /// tree and the page, and names through <c>/Prev</c> offset 0, the header, past which the catalog lies, and through
    /// <c>/XRefStm</c> cross-reference stream 6, at <c>Stream</c>, which indexes object 4, <c>(four)</c>, and itself and
    /// gives no <c>/Prev</c>. Past stream 6, within reach of a search near offset 0, lie object 5, <c>(five)</c>,
    /// cross-reference stream 11, at <c>Own</c>, which indexes it and itself and gives no <c>/Prev</c> either, and a table,
    /// at <c>Table</c>, which indexes the catalog and gives no <c>/Prev</c>, followed by the page tree and the page.
    /// </summary>
    public static (byte[] File, long Stream, long Own, long Table, long Newest) PrevOfZeroNearAStreamPastTheOneItsXRefStmRead()
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(6, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 6 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var five = file.Object(5, "(five)");
        var own = file.Position;
        var ownRows = StreamRows((1, five, 0), (1, own, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Root 1 0 R /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 2\n0000000000 65535 f \n{Row(catalog)}trailer\n<< /Size 12 /Root 1 0 R >>\n"));
        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        file.Raw("%" + new string('-', 600) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 12 /Root 1 0 R /Prev 0 /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, own, table, newest);
    }

    /// <summary>
    /// A one-page document saved three times, whose newest table, at <c>Newest</c>, names through <c>/XRefStm</c> the
    /// cross-reference stream of its own revision, stream 6, at <c>Stream</c>, which indexes object 4, <c>(four)</c>,
    /// and itself, and through <c>/Prev</c> the place 12 bytes into that stream's object, inside its dictionary. The
    /// stream names through <c>/Prev</c> <paramref name="ownPrev"/>: <c>"nothing"</c>; <c>"the table's /Prev"</c>, the
    /// place the table's names; <c>"the table's /Prev, as a real"</c>, that place written as a real with no fractional
    /// part; <c>"the table's /Prev, through a reference"</c>, object 20, which holds that place and which the newest
    /// table indexes, written after the stream; <c>"the table's /Prev, through two references"</c>, object 20, which
    /// holds <c>21 0 R</c>, object 21 holding that place, both indexed by the newest table and written after the
    /// stream; <c>"the table's /Prev, through a chain of 32 objects"</c> or <c>"... 33 objects"</c>, object 20, each of
    /// objects 20 to 50, or to 51, holding a reference to the next, and the last, 51 or 52, that place, all indexed by
    /// the newest table and written after the stream — as many objects as a section's offset is read through, or one
    /// more, past which it reads as no offset —; <c>"outside the file"</c>, offset 99,999,999,999;
    /// <c>"a negative offset"</c>, -1; <c>"a name"</c>, <c>/Nowhere</c>; or <c>"the table before"</c>, the table before
    /// the newest, at <c>Previous</c>, written before object 4, within reach of a search near that place, which indexes
    /// object 3 as
    /// <c>(three as the middle revision has it)</c> and names through <c>/Prev</c> the oldest table, at <c>Oldest</c>,
    /// 1,200 bytes before it, which indexes objects 1 to 3, the page among them as <c>(three as the oldest has it)</c>.
    /// </summary>
    public static (byte[] File, long Oldest, long Previous, long Stream, long Newest) PrevFallingInsideTheTablesOwnStream(string ownPrev)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, _) = Page(file);
        var oldThree = file.Object(3, "(three as the oldest has it)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(oldThree)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var middleThree = file.Object(3, "(three as the middle revision has it)");
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n3 1\n{Row(middleThree)}trailer\n<< /Size 4 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{previous}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        var prev = ownPrev switch
        {
            "the table's /Prev" => Invariant($"/Prev {stream + 12} "),
            "the table's /Prev, as a real" => Invariant($"/Prev {stream + 12}.0 "),
            "the table's /Prev, through a reference" or "the table's /Prev, through two references" or
                "the table's /Prev, through a chain of 32 objects" or "the table's /Prev, through a chain of 33 objects" => "/Prev 20 0 R ",
            "outside the file" => "/Prev 99999999999 ",
            "a negative offset" => "/Prev -1 ",
            "a name" => "/Prev /Nowhere ",
            "the table before" => Invariant($"/Prev {previous} "),
            _ => string.Empty,
        };
        var chain = ownPrev switch
        {
            "the table's /Prev, through a reference" => 1,
            "the table's /Prev, through two references" => 2,
            "the table's /Prev, through a chain of 32 objects" => 32,
            "the table's /Prev, through a chain of 33 objects" => 33,
            _ => 0,
        };
        var size = chain > 0 ? 20 + chain : 7;
        file.Object(6, Invariant($"<< /Type /XRef /Size {size} /W [1 4 2] /Index [4 1 6 1] /Root 1 0 R {prev}/Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var twenty = new StringBuilder(chain > 0 ? Invariant($"20 {chain}\n") : string.Empty);

        for (var link = 0; link < chain; link++)
        {
            twenty.Append(Row(file.Object(20 + link, link < chain - 1 ? Invariant($"{21 + link} 0 R") : Invariant($"{stream + 12}"))));
        }

        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(stream)}{twenty}trailer\n<< /Size {size} /Root 1 0 R /Prev {stream + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, previous, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three times, as <see cref="PrevFallingInsideTheTablesOwnStream"/> writes it with the
    /// stream's own <c>/Prev</c> naming nothing, but for object 7, at <c>Unreadable</c>, written right after stream 6, into
    /// whose dictionary the newest table's <c>/Prev</c> now names the place 12 bytes in. Object 7 is a stream that gives a
    /// <c>/W</c> of two widths and no <c>/Type</c>, rows no cross-reference stream can hold, and, through <c>/Prev</c>,
    /// object 20, the head of a chain of 33 objects, 20 to 52, each holding a reference to the next and the last the offset
    /// of the table before the newest, at <c>Previous</c>, all indexed by the newest table.
    /// </summary>
    public static (byte[] File, long Previous, long Stream, long Unreadable, long Newest) PrevFallingInsideAnUnreadableStreamPastTheTablesOwn()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, _) = Page(file);
        var oldThree = file.Object(3, "(three as the oldest has it)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(oldThree)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var middleThree = file.Object(3, "(three as the middle revision has it)");
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n3 1\n{Row(middleThree)}trailer\n<< /Size 4 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{previous}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(6, Invariant($"<< /Type /XRef /Size 53 /W [1 4 2] /Index [4 1 6 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var unreadable = file.Object(7, "<< /Size 53 /W [1 4] /Index [5 1] /Prev 20 0 R /Length 3 >>\nstream\nabc\nendstream");
        var twenty = new StringBuilder("20 33\n");

        for (var link = 0; link < 33; link++)
        {
            twenty.Append(Row(file.Object(20 + link, link < 32 ? Invariant($"{21 + link} 0 R") : Invariant($"{previous}"))));
        }

        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(stream)}{twenty}trailer\n<< /Size 53 /Root 1 0 R /Prev {unreadable + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, previous, stream, unreadable, newest);
    }

    /// <summary>
    /// A one-page document saved twice. Its first revision writes object 5, <c>(old five)</c>, and object 7,
    /// <c>(seven, which the update frees)</c>, and, at <c>First</c>, cross-reference stream 8, which indexes them, the
    /// first three objects and itself, and gives no <c>/Prev</c>, as a first revision's does. The update writes object
    /// 5 again, <c>(new five)</c>, and the cross-reference stream of its own revision, stream 9, at <c>Stream</c>,
    /// which indexes it and itself and gives through <c>/Prev</c> <paramref name="streamPrev"/>:
    /// <c>"the first revision's stream"</c>, the offset of stream 8; <c>"a reference"</c>, <c>99 0 R</c>, which no
    /// section places; <c>"a chain that loops"</c>, <c>20 0 R</c>, object 20 naming itself, which the update's table
    /// places; <c>"another offset"</c>, offset 9, where the catalog's object starts; or
    /// <c>"the table's /Prev, as a real"</c>, the offset the update's table names, written as a real with no fractional
    /// part. The update's table, at <c>Newest</c>, frees object 7, names stream 9 through <c>/XRefStm</c>, and through
    /// <c>/Prev</c> the place 12 bytes into stream 8's object: a search near it comes to stream 8, and to stream 9
    /// farther off.
    /// </summary>
    public static (byte[] File, long First, long Stream, long Newest) PrevFallingShortOfTheFirstRevisionsStream(string streamPrev)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var seven = file.Object(7, "(seven, which the update frees)");
        var first = file.Position;
        var rows = StreamRows((0, 0, 65535), (1, catalog, 0), (1, pages, 0), (1, page, 0), (0, 0, 1), (1, oldFive, 0), (0, 0, 1), (1, seven, 0), (1, first, 0));
        file.Object(8, Invariant($"<< /Type /XRef /Size 9 /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var five = file.Object(5, "(new five)");
        var stream = file.Position;
        var named = first + 12;
        var prev = streamPrev switch
        {
            "the first revision's stream" => Invariant($"/Prev {first} "),
            "a reference" => "/Prev 99 0 R ",
            "a chain that loops" => "/Prev 20 0 R ",
            "another offset" => "/Prev 9 ",
            _ => Invariant($"/Prev {named}.0 "),
        };
        var ownRows = StreamRows((1, five, 0), (1, stream, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [5 1 9 1] {prev}/Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var twenty = streamPrev == "a chain that loops" ? Invariant($"20 1\n{Row(file.Object(20, "20 0 R"))}") : string.Empty;
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n0000000000 00001 f \n9 1\n{Row(stream)}{twenty}trailer\n<< /Size {(twenty.Length > 0 ? 21 : 10)} /Root 1 0 R /Prev {named} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, first, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three times. The oldest table, at <c>Oldest</c>, indexes the first three objects and
    /// object 5, <c>(five)</c>. The middle revision writes object 7, <c>(seven, as the middle revision has it)</c>,
    /// and, at <c>Middle</c>, cross-reference stream 13, which indexes it and itself and gives no <c>/Prev</c>, though
    /// an older section stands before it, within reach of a search near it. The newest revision, past a comment of
    /// 1,300 dashes, writes object 4, <c>(four)</c>, and the cross-reference stream of its own revision, stream 11, at
    /// <c>Stream</c>, which indexes it and itself and gives no <c>/Prev</c>, then its table, at <c>Newest</c>, which
    /// indexes nothing and names stream 11 through <c>/XRefStm</c> and, through <c>/Prev</c>, the place 11 bytes before
    /// stream 13: a search near it comes to stream 13, and to the oldest table farther off.
    /// </summary>
    public static (byte[] File, long Oldest, long Middle, long Stream, long Newest) PrevFallingShortOfAMiddleRevisionsStream()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var seven = file.Object(7, "(seven, as the middle revision has it)");
        var middle = file.Position;
        var middleRows = StreamRows((1, seven, 0), (1, middle, 0));
        file.Object(13, Invariant($"<< /Type /XRef /Size 14 /W [1 4 2] /Index [7 1 13 1] /Root 1 0 R /Length {middleRows.Length} >>\nstream\n{middleRows}\nendstream"));
        file.Raw(Invariant($"startxref\n{middle}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1300) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 14 /W [1 4 2] /Index [4 1 11 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {middle - 11} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, middle, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three times, each update a hybrid file's whose table names its own revision's stream
    /// through <c>/XRefStm</c>. The oldest table, at <c>Oldest</c>, indexes the first three objects and object 5,
    /// <c>(old five)</c>. Past a comment of 1,200 dashes, the middle revision writes object 4, <c>(four)</c>, its stream,
    /// stream 10, at <c>Older</c>, which indexes it and itself, and its table, at <c>Previous</c>, as <paramref name="table"/>
    /// says. Where <paramref name="olderGivesPrev"/>, the middle revision also writes object 7,
    /// <c>(seven, only in the middle revision's table)</c>, before its stream, which its table alone indexes, and its
    /// stream names the oldest table through <c>/Prev</c> too; otherwise its table indexes nothing, and no stream gives a
    /// <c>/Prev</c>. The newest revision writes object 5 again, <c>(new five)</c>, its stream, stream 11, at
    /// <c>Stream</c>, which indexes it and itself, and its table, at <c>Newest</c>, which indexes nothing and names
    /// through <c>/Prev</c> the place 12 bytes into stream 10's object: a search near it comes to stream 10, and to the
    /// middle table farther off. The middle table's trailer <paramref name="table"/>: <c>"names the stream"</c>, the oldest
    /// table through <c>/Prev</c> and stream 10 through <c>/XRefStm</c>; <c>"gives no /XRefStm"</c>, the oldest table
    /// through <c>/Prev</c> alone; <c>"names the stream, quoted nearer"</c>, as the first, a copy of the table quoted in a
    /// string, object 12, written before it; <c>"unreadable"</c>, as the first, a name past the table's rows, where a subsection or
    /// its trailer should start; or, giving no <c>/Prev</c>, <c>"names the stream through a reference"</c>,
    /// <c>/XRefStm 99 0 R</c>; <c>"names the stream as a real"</c>, stream 10's offset with a fractional part of zero;
    /// <c>"names the stream 4 GiB past it"</c>, stream 10's offset plus 2<sup>32</sup>; <c>"names object 4's header"</c>,
    /// the offset of object 4, a number that ends where no stream's does; <c>"names the stream through a reference numbered
    /// by its offset"</c>, <c>/XRefStm N 0 R</c> where N is stream 10's offset; <c>"names the stream before a stray
    /// integer"</c>, as the first, a <c>0</c> past stream 10's offset; <c>"nests a dictionary before its links"</c> and
    /// <c>"gives an /ID before its links"</c>, as the first, an <c>/Info</c> dictionary or an <c>/ID</c> array before
    /// them; <c>"closes with a stray ]"</c>, as the first, a <c>]</c> and a <c>/Pad 1</c> entry before its <c>&gt;&gt;</c>;
    /// <c>"gives /Prev as a name's value"</c>, <c>/Type /Prev</c> then the oldest table's offset, and no link;
    /// <c>"nests 64 levels, a ] closing it"</c>, as the first, then a key <c>/A</c> whose value nests 63 arrays around an
    /// empty dictionary, and a <c>]</c> where its <c>&gt;&gt;</c> should be; <c>"gives the stream's /Prev inside a value"</c>, <c>/Prev</c> in a dictionary inside the array of an
    /// <c>/Extra</c> entry; <c>"gives a name for /Prev"</c>, <c>/Prev /Junk</c> and no <c>/XRefStm</c>; <c>"lost its keyword past a
    /// stream"</c>, as the first, but with no <c>xref</c> keyword and no rows, the trailer right past cross-reference
    /// stream 12, which indexes itself alone and gives no <c>/Prev</c>, written past a <c>startxref</c> that names stream 10; <c>"lost its trailer before another table"</c>, its
    /// rows followed by a second table, with no rows, whose trailer is the first's; <c>"lost its trailer before a quoted
    /// one"</c>, as <c>"lost its trailer"</c>, the data of stream 13, past it, quoting a trailer that names stream 10 through
    /// <c>/XRefStm</c>;
    /// <c>"names the stream inside a value"</c>, <c>/XRefStm</c> in a dictionary inside the array of an <c>/Extra</c>
    /// entry; <c>"opens no dictionary"</c>, its <c>trailer</c> keyword followed by the keys and the <c>&gt;&gt;</c> of a
    /// dictionary that names the stream through <c>/XRefStm</c>, but not by its <c>&lt;&lt;</c>; or <c>"lost its trailer"</c>,
    /// the table's rows followed by its <c>startxref</c>. Where
    /// <paramref name="trailerEndsPast"/> is given, a comment before the middle table ends its trailer's dictionary that
    /// many bytes past the 512 a search near the newest table's <c>/Prev</c> reads past the place it names. Where
    /// <paramref name="olderUnreadable"/>, stream 10's <c>/W</c> gives a field a negative width, its rows unreadable. Where
    /// <paramref name="copied"/>, a fourth revision writes a table, then at <c>Newest</c>, which indexes nothing and names
    /// the third revision's table through <c>/Prev</c> and stream 10 through <c>/XRefStm</c>, a copy: the chain reads
    /// stream 10 through it first. Where <paramref name="prevThroughCut"/>, stream 10 gives <c>/Prev 20 0 R</c> in place of
    /// the oldest table's offset, and indexes objects 20 and 21 too, written past the oldest table: object 20 holds
    /// <c>21 0 R</c> and a comment of 1,100 equals signs, which <c>MaxObjectLength</c> 1,024 cuts after the reference, and
    /// object 21 the oldest table's offset. Where <paramref name="olderPrevWritten"/> is given, stream 10's <c>/Prev</c> is
    /// written so. Where <paramref name="olderChecksumWrong"/>, stream 10's rows are Flate-compressed, the last byte of their
    /// checksum changed. Where <paramref name="prevsZero"/>, stream 10's <c>/Prev</c>, and the middle
    /// table's, give offset 0, where the header is, in place of the oldest table's. Where <paramref name="reachedBeside"/>, a
    /// table that indexes nothing and names the oldest table through <c>/Prev</c> lies right past stream 10, and a fourth
    /// revision writes a table, then at <c>Newest</c>, which indexes nothing and names the third revision's table through
    /// <c>/Prev</c> and that table through <c>/XRefStm</c>: the chain reads it in the stream's place first.
    /// </summary>
    public static (byte[] File, long Oldest, long Older, long Previous, long Stream, long Newest) PrevFallingShortOfAnOlderRevisionsStream(
        bool olderGivesPrev = false, string table = "names the stream", int? trailerEndsPast = null, bool olderUnreadable = false,
        bool copied = false, bool prevThroughCut = false, bool prevsZero = false, bool reachedBeside = false, string? olderPrevWritten = null,
        bool olderChecksumWrong = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var twenty = prevThroughCut ? file.Object(20, "21 0 R\n%" + new string('=', 1100)) : -1;
        var twentyOne = prevThroughCut ? file.Object(21, Invariant($"{oldest}")) : -1;
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var seven = olderGivesPrev ? Invariant($"7 1\n{Row(file.Object(7, "(seven, only in the middle revision's table)"))}") : string.Empty;
        var older = file.Position;
        var olderRows = prevThroughCut
            ? StreamRows((1, four, 0), (1, older, 0), (1, twenty, 0), (1, twentyOne, 0))
            : StreamRows((1, four, 0), (1, older, 0));
        var olderTarget = prevsZero ? 0 : oldest;
        var olderPrev = olderPrevWritten is not null ? $"/Prev {olderPrevWritten} "
            : prevThroughCut ? "/Prev 20 0 R " : olderGivesPrev ? Invariant($"/Prev {olderTarget} ") : string.Empty;
        var olderIndex = prevThroughCut ? "[4 1 10 1 20 2]" : "[4 1 10 1]";
        var olderWidths = olderUnreadable ? "[1 4 -2]" : "[1 4 2]";
        var olderFilter = string.Empty;

        if (olderChecksumWrong)
        {
            var compressed = Deflate(olderRows);
            olderRows = compressed[..^1] + (char)(compressed[^1] ^ 0x01);
            olderFilter = "/Filter /FlateDecode ";
        }

        file.Object(10, Invariant($"<< /Type /XRef /Size {(prevThroughCut ? 22 : 11)} /W {olderWidths} /Index {olderIndex} {olderPrev}{olderFilter}/Length {olderRows.Length} >>\nstream\n{olderRows}\nendstream"));
        var beside = file.Position;

        if (reachedBeside)
        {
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{beside}\n%%EOF\n"));
        }
        var trailer = table switch
        {
            "gives no /XRefStm" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Prev {olderTarget} >>\n"),
            "gives a name for /Prev" => "trailer\n<< /Size 11 /Root 1 0 R /Prev /Junk >>\n",
            "names the stream through a reference" => "trailer\n<< /Size 11 /Root 1 0 R /XRefStm 99 0 R >>\n",
            "names the stream as a real" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /XRefStm {older}.0 >>\n"),
            "names the stream 4 GiB past it" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /XRefStm {older + 4294967296L} >>\n"),
            "names object 4's header" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /XRefStm {four} >>\n"),
            "names the stream through a reference numbered by its offset" =>
                Invariant($"trailer\n<< /Size 11 /Root 1 0 R /XRefStm {older} 0 R >>\n"),
            "names the stream before a stray integer" =>
                Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} /XRefStm {older} 0 >>\n"),
            "nests a dictionary before its links" =>
                Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Info << /Producer (x) >> /Prev {oldest} /XRefStm {older} >>\n"),
            "gives an /ID before its links" =>
                Invariant($"trailer\n<< /Size 11 /Root 1 0 R /ID [<00> <00>] /Prev {oldest} /XRefStm {older} >>\n"),
            "closes with a stray ]" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} /XRefStm {older} ] /Pad 1 >>\n"),
            "nests 64 levels, a ] closing it" => Invariant(
                $"trailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} /XRefStm {older} /A {new string('[', 63)}<<>>{new string(']', 63)} ]\n"),
            "gives /Prev as a name's value" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Type /Prev {oldest} >>\n"),
            "gives the stream's /Prev inside a value" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Extra [<< /Prev {oldest} >>] >>\n"),
            "names the stream inside a value" => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Extra [<< /XRefStm {older} >>] >>\n"),
            "opens no dictionary" => Invariant($"trailer\n/Size 11 /Root 1 0 R /XRefStm {older} >>\n"),
            "lost its trailer" or "lost its trailer before a quoted one" => string.Empty,
            _ => Invariant($"trailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} /XRefStm {older} >>\n"),
        };
        var sevenRow = table == "unreadable" ? seven + "/Junk\n" : seven;
        var middle = table switch
        {
            "lost its keyword past a stream" => trailer,
            "lost its trailer before another table" =>
                Invariant($"xref\n0 1\n0000000000 65535 f \n{sevenRow}xref\n0 1\n0000000000 65535 f \n{trailer}"),
            _ => Invariant($"xref\n0 1\n0000000000 65535 f \n{sevenRow}{trailer}"),
        };

        if (table == "lost its keyword past a stream")
        {
            file.Raw(Invariant($"startxref\n{older}\n%%EOF\n"));
            var twelve = file.Position;
            var twelveRows = StreamRows((1, twelve, 0));
            file.Object(12, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [12 1] /Root 1 0 R /Length {twelveRows.Length} >>\nstream\n{twelveRows}\nendstream"));
        }

        if (table == "names the stream, quoted nearer")
        {
            file.Object(12, "(" + middle + ")");
        }

        if (trailerEndsPast is { } past)
        {
            var dashes = older + 12 + 512 + past - (middle.LastIndexOf(">>", StringComparison.Ordinal) + 2) - file.Position - 2;
            file.Raw("%" + new string('-', (int)dashes) + "\n");
        }

        var previous = file.Position;
        file.Raw(middle + Invariant($"startxref\n{previous}\n%%EOF\n"));

        if (table == "lost its trailer before a quoted one")
        {
            var quoted = Invariant($"trailer\n<< /Size 11 /Root 1 0 R /XRefStm {older} >>\n");
            file.Object(13, Invariant($"<< /Length {quoted.Length} >>\nstream\n{quoted}\nendstream"));
        }

        var five = file.Object(5, "(new five)");
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {older + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));

        if (copied || reachedBeside)
        {
            var third = newest;
            newest = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {third} /XRefStm {(copied ? older : beside)} >>\nstartxref\n{newest}\n%%EOF\n"));
        }

        return (file.Bytes, oldest, older, previous, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three times, as <see cref="PrevFallingShortOfAnOlderRevisionsStream"/> writes it where the
    /// middle revision's stream gives a <c>/Prev</c>, but with the middle revision's table, at <c>Table</c>, written before
    /// its stream, at the end of a line of 4,640 spaces in object 13's array, past its <c>endobj</c>: <c>xref 0 1 bad</c>, a
    /// row that is no row, then a trailer that names the oldest table through <c>/Prev</c> and stream 10, at
    /// <c>Older</c>, through <c>/XRefStm</c>. The rebuild's scan takes the keyword between objects; the line starts more
    /// than 4,096 bytes before the bytes a search near the newest table's <c>/Prev</c> reads, too far back to lex it from
    /// its start, and the table cannot be read: it declares no section. A comment of 60 dashes follows stream 10. Where
    /// <paramref name="copyPast"/>, a table at <c>Copy</c>, past stream 11, indexes object 7, <c>(seven, from the copy)</c>,
    /// and names the oldest table through <c>/Prev</c> and stream 10 through <c>/XRefStm</c>, as the middle table does; no
    /// link names it. <c>Copy</c> is -1 otherwise.
    /// </summary>
    public static (byte[] File, long Oldest, long Table, long Older, long Stream, long Copy, long Newest) PrevFallingShortOfAStreamWhoseTableOnALongLineCannotBeRead(
        bool copyPast = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var line = "13 0 obj [" + new string(' ', 4640) + "] endobj xref 0 1 bad\n";
        var table = file.Position + line.IndexOf("xref", StringComparison.Ordinal);
        file.Raw(line);
        file.Raw(Invariant($"trailer\n<< /Size 14 /Root 1 0 R /Prev {oldest} /XRefStm ########## >>\nstartxref\n{table}\n%%EOF\n"));
        var older = file.Position;
        var olderRows = StreamRows((1, four, 0), (1, older, 0));
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W [1 4 2] /Index [4 1 10 1] /Prev {oldest} /Length {olderRows.Length} >>\nstream\n{olderRows}\nendstream"));
        file.Raw("%" + new string('-', 60) + "\n");
        var five = file.Object(5, "(new five)");
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 14 /W [1 4 2] /Index [5 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var copy = -1L;

        if (copyPast)
        {
            var seven = file.Object(7, "(seven, from the copy)");
            copy = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 14 /Root 1 0 R /Prev {oldest} /XRefStm {older} >>\nstartxref\n{copy}\n%%EOF\n"));
        }

        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {older + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("##########", Invariant($"{older:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, table, older, stream, copy, newest);
    }

    /// <summary>
    /// A one-page document saved three times. The oldest table, at <c>Oldest</c>, indexes the first three objects and object
    /// 5, <c>(old five)</c>; objects 4, <c>(four)</c>, and 7, <c>(seven, only in the middle revision's table)</c>, follow
    /// it, then a comment of 1,200 dashes. The middle revision writes a comment of 200 bytes, at <c>Named</c>, then its
    /// stream, stream 10, at <c>Older</c>, which indexes object 4 and itself and names the oldest table through
    /// <c>/Prev</c>; past a comment, its table, at <c>Table</c>, 832 bytes past <c>Named</c>, which indexes object 7, gives no
    /// <c>/Prev</c>, and names <c>Named</c> through <c>/XRefStm</c>, the comment before stream 10. Past another comment, the
    /// newest revision writes object 5 again, <c>(new five)</c>, its stream, stream 11, at <c>Stream</c>, which indexes it
    /// and itself, and its table, at <c>Newest</c>, which indexes nothing, names stream 11 through <c>/XRefStm</c>, and
    /// through <c>/Prev</c> the place 512 bytes past <c>Named</c>: the bytes a search near it reads start at <c>Named</c>,
    /// and it comes to stream 10, 312 bytes off, then to the middle table, 320 bytes off.
    /// </summary>
    public static (byte[] File, long Named, long Older, long Table, long Stream, long Newest) PrevFallingFarPastAStreamItsTableNamesFromWhereTheBytesSearchedStart()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var seven = file.Object(7, "(seven, only in the middle revision's table)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var named = file.Position;
        file.Raw("%" + new string('-', 198) + "\n");
        var older = file.Position;
        var olderRows = StreamRows((1, four, 0), (1, older, 0));
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W [1 4 2] /Index [4 1 10 1] /Prev {oldest} /Length {olderRows.Length} >>\nstream\n{olderRows}\nendstream"));
        var table = named + 832;
        file.Raw("%" + new string('-', (int)(table - file.Position - 2)) + "\n");
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 11 /Root 1 0 R /XRefStm {named} >>\nstartxref\n{table}\n%%EOF\n"));
        file.Raw("%" + new string('-', 100) + "\n");
        var five = file.Object(5, "(new five)");
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {named + 512} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, named, older, table, stream, newest);
    }

    /// <summary>
    /// A one-page document saved four times. The oldest table, at <c>Oldest</c>, indexes the first three objects and object
    /// 5, <c>(old five)</c>. Past a comment of 1,200 dashes, two updates each write object 7 and a classic table that indexes
    /// it and names the oldest table through <c>/Prev</c>: <c>(seven, farther)</c> and a table at <c>Farther</c>, then
    /// <c>(seven, nearer)</c> and a table at <c>Nearer</c>. The newest revision writes object 5 again, <c>(new five)</c>, its
    /// stream, stream 11, at <c>Stream</c>, which indexes it and itself, and its table, at <c>Newest</c>, which indexes
    /// nothing, names stream 11 through <c>/XRefStm</c>, and through <c>/Prev</c> the place 3 bytes into the nearer table's
    /// keyword: a search near it comes to the nearer table, then to the farther one, both before stream 11.
    /// </summary>
    public static (byte[] File, long Farther, long Nearer, long Stream, long Newest) PrevFallingShortOfATableBesideAnotherWithTheSamePrev()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var fartherSeven = file.Object(7, "(seven, farther)");
        var farther = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(fartherSeven)}trailer\n<< /Size 8 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{farther}\n%%EOF\n"));
        var nearerSeven = file.Object(7, "(seven, nearer)");
        var nearer = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(nearerSeven)}trailer\n<< /Size 8 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{nearer}\n%%EOF\n"));
        var five = file.Object(5, "(new five)");
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {nearer + 3} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, farther, nearer, stream, newest);
    }

    /// <summary>
    /// A one-page document saved twice, its first revision a hybrid file's. The first revision writes the first three
    /// objects, object 4, <c>(four)</c>, and object 5, <c>(five, only in the first revision's table)</c>; its stream,
    /// stream 20, at <c>First</c>, which indexes the first four objects and itself and gives no <c>/Prev</c>, as a first
    /// revision's does; and its table, at <c>FirstTable</c>, which indexes object 5 alone and names stream 20 through
    /// <c>/XRefStm</c>. Past a comment of 600 dashes, the update writes object 6, <c>(six)</c>, its stream, stream 21, at
    /// <c>Stream</c>, which indexes it and itself and gives no <c>/Prev</c>, and its table, at <c>Newest</c>, which
    /// indexes nothing, names stream 21 through <c>/XRefStm</c>, and through <c>/Prev</c> the place 12 bytes into stream
    /// 20's object: a search near it comes to stream 20, and to the first table farther off.
    /// </summary>
    public static (byte[] File, long First, long FirstTable, long Stream, long Newest) PrevFallingShortOfAFirstHybridRevisionsStream()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var five = file.Object(5, "(five, only in the first revision's table)");
        var first = file.Position;
        var firstRows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, four, 0), (1, first, 0));
        file.Object(20, Invariant($"<< /Type /XRef /Size 21 /W [1 4 2] /Index [1 4 20 1] /Root 1 0 R /Length {firstRows.Length} >>\nstream\n{firstRows}\nendstream"));
        var firstTable = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}trailer\n<< /Size 21 /Root 1 0 R /XRefStm {first} >>\nstartxref\n{firstTable}\n%%EOF\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var six = file.Object(6, "(six)");
        var stream = file.Position;
        var rows = StreamRows((1, six, 0), (1, stream, 0));
        file.Object(21, Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [6 1 21 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 22 /Root 1 0 R /Prev {first + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, first, firstTable, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three times. Its first revision writes object 5, <c>(five, first revision)</c>, and, at
    /// <c>First</c>, a section that indexes the first three objects and object 5: cross-reference stream 20, which indexes
    /// itself too and gives no <c>/Prev</c>, as a first revision's does, or, where <paramref name="classic"/>, a classic
    /// table. The middle revision writes object 5 again, <c>(five, middle revision)</c>, and, at <c>Middle</c>, a classic
    /// table that indexes it and names the first revision's section through <c>/Prev</c>. The newest revision writes object
    /// 6, <c>(six)</c>, its stream, stream 21, at <c>Stream</c>, which indexes it and itself, and its table, at
    /// <c>Newest</c>, which indexes nothing, names stream 21 through <c>/XRefStm</c>, and through <c>/Prev</c> the place 3
    /// bytes short of halfway from the first revision's section to the middle table: a search near it comes to the first
    /// revision's section, and to the middle table farther off.
    /// </summary>
    public static (byte[] File, long First, long Middle, long Stream, long Newest) PrevFallingNearerTheFirstRevisionThanTheMiddleTable(bool classic)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(five, first revision)");
        var first = file.Position;

        if (classic)
        {
            file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 21 /Root 1 0 R >>\n"));
        }
        else
        {
            var firstRows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, oldFive, 0), (1, first, 0));
            file.Object(20, Invariant($"<< /Type /XRef /Size 21 /W [1 4 2] /Index [1 3 5 1 20 1] /Root 1 0 R /Length {firstRows.Length} >>\nstream\n{firstRows}\nendstream"));
        }

        file.Raw(Invariant($"startxref\n{first}\n%%EOF\n"));
        var five = file.Object(5, "(five, middle revision)");
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}trailer\n<< /Size 21 /Root 1 0 R /Prev {first} >>\nstartxref\n{middle}\n%%EOF\n"));
        var six = file.Object(6, "(six)");
        var stream = file.Position;
        var rows = StreamRows((1, six, 0), (1, stream, 0));
        file.Object(21, Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [6 1 21 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 22 /Root 1 0 R /Prev {((first + middle) / 2) - 3} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, first, middle, stream, newest);
    }

    /// <summary>
    /// A one-page document saved twice. Its first revision writes object 5, <c>(five)</c>, and, at <c>First</c>,
    /// cross-reference stream 20, which indexes the first three objects, object 5 and itself, and gives no <c>/Prev</c>.
    /// Past a comment of 258 dashes, the update writes object 7, <c>(seven)</c>, and its stream, stream 21, at
    /// <c>Stream</c>, which indexes it and itself and gives no <c>/Prev</c>; object 4,
    /// <c>(four, which only stream 22 indexes)</c>, and stream 22, at <c>Past</c>, which indexes it and itself, gives no
    /// <c>/Prev</c>, and which nothing names; then object 6, <c>(six)</c>, and its table, at <c>Newest</c>, which indexes
    /// it, names stream 21 through <c>/XRefStm</c>, and through <c>/Prev</c> the place 27 bytes into stream 21's object: a
    /// search near it comes to stream 21, which it passes over, to stream 22, and to stream 20, 482 bytes before it.
    /// </summary>
    public static (byte[] File, long First, long Stream, long Past, long Newest) PrevFallingIntoTheStreamItsXRefStmReadFarFromTheFirstRevisionsStream()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var first = file.Position;
        var firstRows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, five, 0), (1, first, 0));
        file.Object(20, Invariant($"<< /Type /XRef /Size 21 /W [1 4 2] /Index [1 3 5 1 20 1] /Root 1 0 R /Length {firstRows.Length} >>\nstream\n{firstRows}\nendstream"));
        file.Raw(Invariant($"startxref\n{first}\n%%EOF\n"));
        file.Raw("%" + new string('-', 258) + "\n");
        var seven = file.Object(7, "(seven)");
        var stream = file.Position;
        var rows = StreamRows((1, seven, 0), (1, stream, 0));
        file.Object(21, Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [7 1 21 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var four = file.Object(4, "(four, which only stream 22 indexes)");
        var past = file.Position;
        var pastRows = StreamRows((1, four, 0), (1, past, 0));
        file.Object(22, Invariant($"<< /Type /XRef /Size 23 /W [1 4 2] /Index [4 1 22 1] /Length {pastRows.Length} >>\nstream\n{pastRows}\nendstream"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 23 /Root 1 0 R /Prev {stream + 27} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, first, stream, past, newest);
    }

    /// <summary>
    /// A one-page document saved three or four times, whose writer copies <c>/XRefStm</c> into each later trailer. The
    /// oldest table, at <c>Oldest</c>, indexes the first three objects, object 5, <c>(old five)</c>, and object 7,
    /// <c>(seven, which the third revision frees)</c>. Past a comment of 1,200 dashes, the second revision writes
    /// object 4, <c>(four)</c>, its stream, stream 10, at <c>Stream</c>, which indexes it and itself and gives no
    /// <c>/Prev</c>, and its table, at <c>Previous</c>, which indexes stream 10 and names it through <c>/XRefStm</c>,
    /// and the oldest table through <c>/Prev</c>. The third writes object 5 again, <c>(new five)</c>, and the
    /// cross-reference stream of its own revision, stream 11, at <c>Own</c>, which nothing names, indexes it and
    /// itself, frees object 7, and gives through <c>/Prev</c> <paramref name="ownPrev"/> — <c>"nothing"</c>, or
    /// <c>"the table's /Prev"</c>, the offset its table names —; then, past a comment of 600 dashes, its table, at
    /// <c>Hybrid</c>, which indexes nothing, names stream 10 through <c>/XRefStm</c>, copied, and through <c>/Prev</c>
    /// the place 40 bytes before the end of the second revision's trailer: a search near it comes to stream 11, and to
    /// the second revision's table farther off. Where <paramref name="again"/> says so, a fourth revision, past a
    /// comment of 1,200 dashes, writes object 6, <c>(six)</c>, and a table, at <c>Newest</c>, which indexes it, names
    /// the third revision's table through <c>/Prev</c> and stream 10 through <c>/XRefStm</c>, copied again; otherwise
    /// <c>Newest</c> is the third revision's table. Each <c>/XRefStm</c> names stream 10 <paramref name="shortBy"/>
    /// bytes short of it, inside the <c>endobj</c> before it where that is 7. Where <paramref name="streamLost"/> says
    /// so, stream 10's <c>/W</c> gives a field a negative width: its rows cannot be read.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Previous, long Own, long Hybrid, long Newest) CopyingTheXRefStmIntoLaterTrailers(
        bool again, string ownPrev, int shortBy = 0, bool streamLost = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var seven = file.Object(7, "(seven, which the third revision frees)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}7 1\n{Row(seven)}trailer\n<< /Size 8 /Root 1 0 R >>\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        var widths = streamLost ? "[1 -4 2]" : "[1 4 2]";
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W {widths} /Index [4 1 10 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n10 1\n{Row(stream)}trailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} /XRefStm {stream - shortBy} >>\n"));
        var named = file.Position - 40;
        var five = file.Object(5, "(new five)");
        var own = file.Position;
        var ownRows = StreamRows((1, five, 0), (0, 0, 1), (1, own, 0));
        var prev = ownPrev == "the table's /Prev" ? Invariant($"/Prev {named} ") : string.Empty;
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 7 1 11 1] /Root 1 0 R {prev}/Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        file.Raw("%" + new string('-', 600) + "\n");
        var hybrid = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {named} /XRefStm {stream - shortBy} >>\n"));
        var newest = hybrid;

        if (again)
        {
            file.Raw("%" + new string('-', 1200) + "\n");
            var six = file.Object(6, "(six)");
            newest = file.Position;
            file.Raw(Invariant($"xref\n6 1\n{Row(six)}trailer\n<< /Size 12 /Root 1 0 R /Prev {hybrid} /XRefStm {stream - shortBy} >>\n"));
        }

        file.Raw(Invariant($"startxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, previous, own, hybrid, newest);
    }

    /// <summary>
    /// A one-page document saved twice or three times. The oldest table indexes the first three objects and object 8,
    /// <c>(eight, which stream 6 frees)</c>. Past a comment of 1,200 dashes, the update writes object 4, <c>(four)</c>;
    /// cross-reference stream 6, at <c>Stream</c>, which indexes it and itself, frees object 8 and gives no
    /// <c>/Prev</c>; objects 5, <c>(five)</c>, and 10, <c>(ten)</c>; <paramref name="objects"/> objects of one null
    /// each, numbered from 40, then as many again; between them, at <c>Own</c>, the cross-reference stream of its own
    /// revision, stream 11, which nothing names, gives no <c>/Prev</c>, and indexes the first three objects, object 10
    /// and itself; and, past a comment of 600 dashes, its table, at <c>Hybrid</c>, which indexes objects 5 and 11, and
    /// names stream 6 through <c>/XRefStm</c> and, through <c>/Prev</c>, the place 5 bytes before stream 11: a search
    /// near it comes to stream 11 first, then to the objects around it. Where <paramref name="spent"/> is not 0, the
    /// document is saved once more as <see cref="UnderPlacesSpent"/> saves it: a search near the newest table's
    /// <c>/Prev</c> tries <paramref name="spent"/> places, and takes the update's table. Otherwise <c>Newest</c> is the
    /// update's table.
    /// </summary>
    public static (byte[] File, long Stream, long Own, long Hybrid, long Newest) PrevFallingShortOfTheTablesOwnStreamAmongObjects(int objects, int spent)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var eight = file.Object(8, "(eight, which stream 6 frees)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}8 1\n{Row(eight)}trailer\n<< /Size 9 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0), (0, 0, 1));
        file.Object(6, Invariant($"<< /Type /XRef /Size 100 /W [1 4 2] /Index [4 1 6 1 8 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var five = file.Object(5, "(five)");
        var ten = file.Object(10, "(ten)");

        for (var i = 0; i < objects; i++)
        {
            file.Object(40 + i, "null");
        }

        var own = file.Position;
        var ownRows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, ten, 0), (1, own, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 100 /W [1 4 2] /Index [1 3 10 2] /Root 1 0 R /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));

        for (var i = 0; i < objects; i++)
        {
            file.Object(40 + objects + i, "null");
        }

        file.Raw("%" + new string('-', 600) + "\n");
        var hybrid = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}11 1\n{Row(own)}trailer\n<< /Size 100 /Root 1 0 R /Prev {own - 5} /XRefStm {stream} >>\nstartxref\n{hybrid}\n%%EOF\n"));

        if (spent == 0)
        {
            return (file.Bytes, stream, own, hybrid, hybrid);
        }

        var (spending, newest) = UnderPlacesSpent(file.Bytes, hybrid, spent);
        return (spending, stream, own, hybrid, newest);
    }

    /// <summary>
    /// A one-page document saved four times, whose writer copies <c>/XRefStm</c> into each later trailer. The oldest
    /// table, at <c>Oldest</c>, indexes the first three objects. Past a comment of 1,200 dashes, the second revision
    /// writes object 4, <c>(four)</c>, its stream, stream 10, at <c>Stream</c>, which indexes it and itself and gives
    /// no <c>/Prev</c>, and its table, at <c>Older</c>, which names stream 10 through <c>/XRefStm</c> and the oldest
    /// table through <c>/Prev</c>. The third writes object 5, <c>(five)</c>, and the cross-reference stream of its own
    /// revision, stream 11, at <c>Own</c>, which nothing names, indexes it and itself and gives no <c>/Prev</c>, then
    /// its table, at <c>Middle</c>, which names stream 10 through <c>/XRefStm</c> and, through <c>/Prev</c>, the place
    /// 5 bytes before stream 11. The fourth writes a table, at <c>Newest</c>, which names stream 10 through
    /// <c>/XRefStm</c> and, through <c>/Prev</c>, the place 40 bytes into stream 11's object: a search near either
    /// place comes to stream 11 first, and to the third revision's table, or the second's, farther off.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Older, long Own, long Middle, long Newest) PassingOverOneStreamTwice()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W [1 4 2] /Index [4 1 10 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var older = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} /XRefStm {stream} >>\n"));
        var five = file.Object(5, "(five)");
        var own = file.Position;
        var ownRows = StreamRows((1, five, 0), (1, own, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {own - 5} /XRefStm {stream} >>\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {own + 40} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, older, own, middle, newest);
    }

    /// <summary>
    /// A one-page document saved five times. The oldest table indexes the first three objects. Past a comment of 1,200
    /// dashes, the second revision writes object 4, <c>(four)</c>, its stream, stream 10, which indexes it and itself
    /// and gives no <c>/Prev</c>, and a classic table, at <c>Previous</c>, which names the oldest through <c>/Prev</c>
    /// and no stream. The third writes object 5, <c>(five)</c>, and stream 11, at <c>Own</c>, which nothing names,
    /// indexes it and itself and gives no <c>/Prev</c>; then a classic table, at <c>Middle</c>, which indexes the first
    /// three objects again, names no stream, and names through <c>/Prev</c> the place 5 bytes before stream 11: a
    /// search near it comes to stream 11 first, and to the second revision's table farther off. Past a comment of 600
    /// dashes, the fourth writes a table which names the third's through <c>/Prev</c>, and stream 10 through
    /// <c>/XRefStm</c>; the fifth a table, at <c>Newest</c>, which names the fourth's through <c>/Prev</c>, and stream
    /// 10 through <c>/XRefStm</c>.
    /// </summary>
    public static (byte[] File, long Previous, long Own, long Middle, long Newest) NamingAStreamAgainAboveATableThatNamesNone()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W [1 4 2] /Index [4 1 10 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 11 /Root 1 0 R /Prev {oldest} >>\n"));
        var five = file.Object(5, "(five)");
        var own = file.Position;
        var ownRows = StreamRows((1, five, 0), (1, own, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 12 /Root 1 0 R /Prev {own - 5} >>\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var hybrid = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {middle} /XRefStm {stream} >>\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {hybrid} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, previous, own, middle, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table indexes the first three objects. Past a comment of 1,200 dashes,
    /// the update writes object 4, <c>(four)</c>, and the cross-reference stream of its own revision, stream 13, at
    /// <c>Stream</c>, which indexes the first four objects and itself and gives no <c>/Prev</c>; then its table, at
    /// <c>Newest</c>, which indexes nothing, and names through <c>/XRefStm</c> the place 1 byte into the stream's object
    /// number, its digit 3, and through <c>/Prev</c> the place 7 bytes before the stream, inside the <c>endobj</c> before
    /// it: read from that digit, the stream is object 3, and a search near the place the <c>/Prev</c> names comes to the
    /// stream's header, 1 byte before where that reading started.
    /// </summary>
    public static (byte[] File, long Stream, long Newest) NamingAStreamOneByteIntoItsNumber()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, four, 0), (1, stream, 0));
        file.Object(13, Invariant($"<< /Type /XRef /Size 14 /W [1 4 2] /Index [1 4 13 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {stream - 7} /XRefStm {stream + 1} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table, at <c>Oldest</c>, indexes the first three objects and object 5,
    /// <c>(old five)</c>. The update writes object 4, <c>(four)</c>, and the cross-reference stream of its own revision,
    /// stream <paramref name="number"/>, 13 unless it says otherwise, at <c>Stream</c>, right after it, which indexes
    /// object 4 and itself — and the first three objects too where <paramref name="catalogInStream"/> —, gives a
    /// <c>/Size</c> one past its number, as its table does, the widths <paramref name="widths"/>, <c>[1 4 2]</c> unless
    /// it says otherwise, and the filter <paramref name="filter"/> where one is given — a negative width, or a filter the
    /// library cannot run, leaves its rows unread —, and gives through <c>/Prev</c> <paramref name="streamPrev"/>:
    /// <c>"nothing"</c>; <c>"the table's /Prev"</c>, the place the table's names; or <c>"the oldest table"</c>. The
    /// stream's header is written <paramref name="header"/>, <c>N 0 obj</c> where none is given — such as
    /// <c>+13 0 obj</c> or <c>++13 0 obj</c>, its number written with a sign or a run of signs, or <c>+13 0 %c</c> and
    /// <c>obj</c> on the next line, a comment parting its tokens as well. Past a comment of 600 dashes, its table, at
    /// <c>Newest</c>, indexes nothing — but object 5, which it frees, where <paramref name="fiveFreed"/> —, and names
    /// through <c>/Prev</c> the place <paramref name="prevFrom"/> bytes past the start of the stream's header, or before
    /// it where that is negative — 7 bytes before it, inside the <c>endobj</c> before it, unless it says otherwise —, and
    /// through <c>/XRefStm</c> the place <paramref name="into"/> bytes past the start of the stream's header: the
    /// header's first byte, at 0, a digit or a sign; or a place past it, a sign of the run its number is written with or
    /// a place inside the object number, from which the stream reads as an object whose number the bytes from there give,
    /// 13 or 3 for <c>13 0 obj</c>. A search near the place the <c>/Prev</c> names comes to the stream's header — at the
    /// digit past its signs, or at its first sign where the line its number is on, which an end of line ends before
    /// <c>obj</c>, holds a <c>%</c> —, and, where that place lies 7 bytes before the header or 7 or 30 bytes past it, to
    /// the oldest table farther off, within reach; 513 to 516 bytes past the header, the oldest table lies out of reach.
    /// The table's trailer ends with <paramref name="trailerTail"/> past its links, nothing unless it says otherwise. Where
    /// <paramref name="oldestPrevFrom"/> is given, the oldest table names through <c>/Prev</c> the place that many bytes
    /// past the start of the stream's header. Object 4 holds <paramref name="four"/>, <c>(four)</c> unless it says otherwise.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Newest) NamingTheUpdatesStreamAtOrInsideItsNumber(
        int into,
        string streamPrev,
        bool catalogInStream,
        string? header = null,
        int number = 13,
        string widths = "[1 4 2]",
        string filter = "",
        int prevFrom = -7,
        bool fiveFreed = false,
        string trailerTail = "",
        int? oldestPrevFrom = null,
        string four = "(four)")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(old five)");
        var oldest = file.Position;
        var oldestPrev = oldestPrevFrom is null ? string.Empty : " /Prev @@@@@@@@@@";
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R{oldestPrev} >>\nstartxref\n{oldest}\n%%EOF\n"));
        var fourAt = file.Object(4, four);
        var stream = file.Position;
        var rows = catalogInStream
            ? StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, fourAt, 0), (1, stream, 0))
            : StreamRows((1, fourAt, 0), (1, stream, 0));
        var prev = streamPrev switch
        {
            "the table's /Prev" => Invariant($"/Prev {stream + prevFrom} "),
            "the oldest table" => Invariant($"/Prev {oldest} "),
            _ => string.Empty,
        };
        var written = header ?? Invariant($"{number} 0 obj");
        var filtered = filter.Length > 0 ? "/Filter " + filter + " " : string.Empty;
        file.Raw(Invariant($"{written}\n<< /Type /XRef {filtered}/Size {number + 1} /W {widths} /Index {(catalogInStream ? "[1 4 " : "[4 1 ")}{number} 1] /Root 1 0 R {prev}/Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var newest = file.Position;
        var freed = fiveFreed ? "5 1\n0000000000 00001 f \n" : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n{freed}trailer\n<< /Size {number + 1} /Root 1 0 R /Prev {stream + prevFrom} /XRefStm {stream + into}{trailerTail} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{stream + oldestPrevFrom:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three times, whose writer copies <c>/XRefStm</c> into the next trailer. The oldest table,
    /// at <c>Oldest</c>, indexes the first three objects and object 5, <c>(old five)</c>. The second revision writes
    /// object 4, <c>(four)</c>, and the cross-reference stream of its own revision, stream 13, at <c>Stream</c>, right
    /// after it, which indexes the first four objects and itself and gives no <c>/Prev</c>, its header written
    /// <paramref name="header"/>, <c>13 0 obj</c> where none is given — such as <c>++13 0 obj</c>, its number written with
    /// a run of signs —, then its table, at <c>Middle</c>, which indexes nothing, and names through <c>/Prev</c> the place
    /// <paramref name="prevFrom"/> bytes past the start of the stream's header, or before it where that is negative — 7
    /// bytes before it, inside the <c>endobj</c> before it, unless it says otherwise —, and through <c>/XRefStm</c> the
    /// stream's header where not <paramref name="insideItsNumber"/>, or the place 1 byte into it: the digit 3 of
    /// <c>13 0 obj</c>, from which the stream reads as object 3, or the second sign of a run of signs, from which it reads
    /// as object 13. Past a comment of 600 dashes, the newest table, at
    /// <c>Newest</c>, indexes nothing, names the middle table through <c>/Prev</c>, and through <c>/XRefStm</c> the place
    /// the middle table's names: the newest table's <c>/XRefStm</c> reads the stream, and the middle table's names it again.
    /// A search near the place the middle table's <c>/Prev</c> names comes to the stream's header — at the digit past its
    /// signs —, and, where that place lies 7 bytes before the stream, to the oldest table farther off, within reach.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Middle, long Newest) NamingTheUpdatesStreamAgainAtOrInsideItsNumber(
        bool insideItsNumber, string header = "13 0 obj", int prevFrom = -7)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, four, 0), (1, stream, 0));
        file.Raw(Invariant($"{header}\n<< /Type /XRef /Size 14 /W [1 4 2] /Index [1 4 13 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var named = insideItsNumber ? stream + 1 : stream;
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {stream + prevFrom} /XRefStm {named} >>\nstartxref\n{middle}\n%%EOF\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {middle} /XRefStm {named} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, middle, newest);
    }

    /// <summary>
    /// A one-page document saved three times — four where <paramref name="olderTable"/> —, whose cross-reference stream 13,
    /// at <c>Stream</c>, indexes the first four objects and itself, its header written with 100 leading zeros, more digits
    /// than the chain looks at around a place inside a number; it gives no <c>/Prev</c>, or, where
    /// <paramref name="olderTable"/>, names through <c>/Prev</c> its own second zero. Where <paramref name="olderTable"/>,
    /// a table at <c>Older</c>, written past the stream, indexes nothing and names that second zero through <c>/Prev</c>;
    /// <c>Older</c> is -1 otherwise. The middle table, at <c>Middle</c>, indexes nothing and names the stream's second zero
    /// through <c>/XRefStm</c>, and through <c>/Prev</c> the older table, or the stream's third zero where there is none.
    /// The newest table, at <c>Newest</c>, indexes nothing and names the stream's first zero through <c>/XRefStm</c> and
    /// the middle table through <c>/Prev</c>. From each zero, a load reads object 13.
    /// </summary>
    public static (byte[] File, long Stream, long Older, long Middle, long Newest) NamingAStreamAtThreeZerosOfALongNumber(bool olderTable)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, four, 0), (1, stream, 0));
        var prev = olderTable ? Invariant($"/Prev {stream + 1} ") : string.Empty;
        file.Raw(new string('0', 100) + Invariant(
            $"13 0 obj\n<< /Type /XRef /Size 14 /W [1 4 2] /Index [1 4 13 1] /Root 1 0 R {prev}/Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var older = -1L;

        if (olderTable)
        {
            older = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {stream + 1} >>\nstartxref\n{older}\n%%EOF\n"));
        }

        var middle = file.Position;
        var middlePrev = olderTable ? older : stream + 2;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {middlePrev} /XRefStm {stream + 1} >>\nstartxref\n{middle}\n%%EOF\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev {middle} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, older, middle, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table, at <c>Oldest</c>, indexes the first three objects. The update writes
    /// object 4, <c>(four)</c>; the cross-reference stream of its own revision, stream 20, at <c>Stream</c>, its header
    /// written with 200 leading zeros, which indexes object 4 and itself and names the oldest table through <c>/Prev</c>;
    /// and, right after it, cross-reference stream 21, at <c>Other</c>, which indexes object 4 and gives no <c>/Prev</c>.
    /// Past a comment of 600 dashes, its table, at <c>Newest</c>, indexes nothing and names stream 20 through
    /// <c>/XRefStm</c> at its first zero, and through <c>/Prev</c> at the 0 of 20, from which a load reads object 0, no
    /// header. A search near that 0 finds stream 21 136 bytes past it, nearer than stream 20's header, which the search
    /// finds at its first zero, 201 bytes before it.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Other, long Newest) PrevNamingTheLastZeroOfALongNumberBesideAnotherStream()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Raw(new string('0', 200) + Invariant(
            $"20 0 obj\n<< /Type /XRef /Size 21 /W [1 4 2] /Index [4 1 20 1] /Root 1 0 R /Prev {oldest} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var other = file.Position;
        var otherRows = StreamRows((1, four, 0));
        file.Raw(Invariant($"21 0 obj\n<< /Type /XRef /Size 22 /W [1 4 2] /Index [4 1] /Root 1 0 R /Length {otherRows.Length} >>\nstream\n{otherRows}\nendstream\nendobj\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 21 /Root 1 0 R /Prev {stream + 201} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, other, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The first revision writes the catalog, the page tree, the page and object 4,
    /// <c>(four)</c>, then a <c>-</c> at the start of a line, at <c>Minus</c>, followed by <paramref name="spaces"/> spaces and
    /// an end of line, then its table, at <c>Table</c>, which indexes the first four objects and names through <c>/Prev</c>
    /// that <c>-</c>, and through <c>/XRefStm</c> the space right past it. The update writes cross-reference stream 11, at
    /// <c>Stream</c>, which <c>startxref</c> names, indexes itself and names the table through <c>/Prev</c>.
    /// </summary>
    public static (byte[] File, long Minus, long Table, long Stream) NamingAMinusBeforeARunOfSpaces(int spaces)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var minus = file.Position;
        file.Raw("-" + new string(' ', spaces) + "\n");
        var table = file.Position;
        file.Raw(Invariant(
            $"xref\n0 5\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}{Row(four)}trailer\n<< /Size 5 /Root 1 0 R /Prev {minus} /XRefStm {minus + 1} >>\nstartxref\n{table}\n%%EOF\n"));
        var stream = file.Position;
        var rows = StreamRows((1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [11 1] /Root 1 0 R /Prev {table} /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(Invariant($"startxref\n{stream}\n%%EOF\n"));
        return (file.Bytes, minus, table, stream);
    }

    /// <summary>
    /// A one-page document saved three times, its last revision written as a cross-reference stream. The oldest table
    /// indexes the catalog, the page tree and the page. The second revision writes object 4, <c>(four)</c>, the
    /// cross-reference stream of its own revision, stream 12, at <c>Own</c>, which indexes it and itself and names the
    /// oldest table through <c>/Prev</c>, and its table, at <c>Table</c>, which indexes nothing and names stream 12 through
    /// <c>/XRefStm</c> and, through <c>/Prev</c>, the place <paramref name="prevFrom"/> bytes past the start of the header
    /// of the third revision's stream, or before it where that is negative — 1 unless it says otherwise, its second digit,
    /// from which that stream reads as object 1. The third writes object 5, <c>(five)</c>, then
    /// <paramref name="whiteSpace"/> bytes of white space, an end of line and spaces, none unless it says otherwise, and
    /// cross-reference stream 11, at <c>Stream</c>, its header written <paramref name="header"/>, <c>11 0 obj</c> unless it
    /// says otherwise, which indexes the first three objects, object 5 and itself, and names the second revision's table
    /// through <c>/Prev</c>; <c>startxref</c> names the place <paramref name="startxrefFrom"/> bytes past the start of its
    /// header, its first byte unless it says otherwise. The chain reads stream 11 there, then that table and stream 12
    /// through its <c>/XRefStm</c>, before the table's <c>/Prev</c> names stream 11's header, or the white space before
    /// it — another stream than the one its <c>/XRefStm</c> read.
    /// </summary>
    public static (byte[] File, long Own, long Table, long Stream) PrevFallingInsideTheNumberOfTheStreamThatNamesIt(
        string header = "11 0 obj", int startxrefFrom = 0, int prevFrom = 1, int whiteSpace = 0)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var own = file.Position;
        var ownRows = StreamRows((1, four, 0), (1, own, 0));
        file.Object(12, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [4 1 12 1] /Prev {oldest} /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 /Root 1 0 R /Prev @@@@@@@@@@ /XRefStm {own} >>\nstartxref\n{table}\n%%EOF\n"));
        var five = file.Object(5, "(five)");
        file.Raw(whiteSpace > 0 ? "\n" + new string(' ', whiteSpace - 1) : string.Empty);
        var stream = file.Position;
        var rows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, five, 0), (1, stream, 0));
        file.Raw(Invariant($"{header}\n<< /Type /XRef /Size 13 /W [1 4 2] /Index [1 3 5 1 11 1] /Root 1 0 R /Prev {table} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        file.Raw(Invariant($"startxref\n{stream + startxrefFrom}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{stream + prevFrom:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), own, table, stream);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table, at <c>Oldest</c>, indexes the catalog, the page tree and the page;
    /// object 4, <c>(four)</c>, follows, then object 9, <paramref name="body"/>, at <c>Nine</c>. The newest table, at
    /// <c>Newest</c>, indexes objects 4 and 9 and names through <c>/XRefStm</c> the place <paramref name="xrefStmInto"/>
    /// bytes into that body, and through <c>/Prev</c> the place <paramref name="prevInto"/> bytes into it; the oldest table
    /// lies within reach of a search near either.
    /// </summary>
    public static (byte[] File, long Oldest, long Nine, long Newest) NamingTwoPlacesInsideAnObject(string body, int xrefStmInto, int prevInto)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var nine = file.Object(9, body);
        var at = nine + "9 0 obj\n".Length;
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 1\n{Row(four)}9 1\n{Row(nine)}trailer\n<< /Size 10 /Root 1 0 R /Prev {at + prevInto} /XRefStm {at + xrefStmInto} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, nine, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table, at <c>Oldest</c>, indexes the catalog, the page tree and the page.
    /// The update writes object 4, <c>(four)</c>; a classic table, at <c>Unnamed</c>, which indexes nothing and which no
    /// link names; right after it, a table, at <c>Previous</c>, which indexes object 4 and names the oldest table through
    /// <c>/Prev</c>; and the newest table, at <c>Newest</c>, which indexes nothing and names the table at <c>Previous</c>
    /// through <c>/Prev</c> and, through <c>/XRefStm</c>, the place 3 bytes before the unnamed table, inside the
    /// <c>endobj</c> before it: the search near that place comes to the unnamed table first, within reach of a header's
    /// number from the table the <c>/Prev</c> names.
    /// </summary>
    public static (byte[] File, long Oldest, long Unnamed, long Previous, long Newest) NamingATableBesideTheOneThePrevNames()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var unnamed = file.Position;
        file.Raw("xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 5 >>\n");
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 1\n{Row(four)}trailer\n<< /Size 5 /Root 1 0 R /Prev {oldest} >>\nstartxref\n{previous}\n%%EOF\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 5 /Root 1 0 R /Prev {previous} /XRefStm {unnamed - 3} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, unnamed, previous, newest);
    }

    /// <summary>
    /// A one-page document saved three times, whose second revision's cross-reference stream lies in the data of another
    /// stream, an embedded file's. The oldest table, at <c>Oldest</c>, indexes the catalog, the page tree, the page and
    /// object 5, <c>(five)</c>, and a comment of 1,200 dashes keeps it out of reach of a search near what follows. The
    /// second revision writes object 4, <c>(four)</c>, and object 30, a stream whose data holds a line of notes, then
    /// cross-reference stream 11, at <c>Stream</c>, which indexes object 4 and itself and names the oldest table through
    /// <c>/Prev</c>; then a table, at <c>Table</c>, which indexes nothing and names through <c>/Prev</c> the place 7 bytes
    /// before stream 11, among those notes. The newest table, at <c>Newest</c>, indexes object 6, <c>(six)</c>, and names
    /// the second revision's table through <c>/Prev</c> and stream 11 through <c>/XRefStm</c>, which the chain reads first.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Table, long Newest) NamingAnOlderRevisionsStreamInAnEmbeddedFile()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        const string notes = "Notes on the attached file.\n";
        var data = file.Position + "30 0 obj\n<< /Length 0000 >>\nstream\n".Length;
        var stream = data + notes.Length;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        var inner = notes + Invariant($"11 0 obj\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Root 1 0 R /Prev {oldest} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        file.Raw(Invariant($"30 0 obj\n<< /Length {inner.Length:D4} >>\nstream\n{inner}\nendstream\nendobj\n"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 31 /Root 1 0 R /Prev {stream - 7} >>\nstartxref\n{table}\n%%EOF\n"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 31 /Root 1 0 R /Prev {table} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, table, newest);
    }

    /// <summary>
    /// A document saved three times. The first revision writes the catalog, an empty page tree and object 3,
    /// <c>(three as the oldest has it)</c>, and a classic table, at <c>Oldest</c>, that indexes them. The second writes
    /// object 4, <c>(four)</c>, and cross-reference stream 6, at <c>Stream</c>, which indexes object 4, itself and objects
    /// 20 and 21, and gives <c>/Prev 20 0 R</c>; object 20, which holds <c>21 0 R</c> and a comment of 1,100 equals signs,
    /// which <c>MaxObjectLength</c> 1,024 cuts after the reference, whole; object 21, which holds the offset of the second
    /// revision's table; and that table, at <c>Table</c>, which indexes nothing and names through <c>/Prev</c> the place 7
    /// bytes before the stream, inside the <c>endobj</c> before it, near which the oldest table lies within reach. The
    /// newest table, at <c>Newest</c>, names the second revision's table through <c>/Prev</c> and the stream through
    /// <c>/XRefStm</c>: the chain reads the stream through it first, its <c>/Prev</c> unread.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Table, long Newest) PrevFallingShortOfANewerTablesStreamWhosePrevLeadsThroughALongObject()
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(three as the oldest has it)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;

        // Where objects 20 and 21 start is known before the stream is written: its rows have a fixed width.
        var twenty = "21 0 R\n%" + new string('=', 1100);
        string Body(long twentyAt, long twentyOneAt)
        {
            var rows = StreamRows((1, four, 0), (1, stream, 0), (1, twentyAt, 0), (1, twentyOneAt, 0));
            return Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [4 1 6 1 20 2] /Root 1 0 R /Prev 20 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream");
        }

        var twentyStart = stream + Invariant($"6 0 obj\n{Body(0, 0)}\nendobj\n").Length;
        var twentyOneStart = twentyStart + Invariant($"20 0 obj\n{twenty}\nendobj\n").Length;
        file.Object(6, Body(twentyStart, twentyOneStart));
        file.Object(20, twenty);
        file.Object(21, "@@@@@@@@@@");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 22 /Root 1 0 R /Prev {stream - 7} >>\nstartxref\n{table}\n%%EOF\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 22 /Root 1 0 R /Prev {table} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{table:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, stream, table, newest);
    }

    /// <summary>
    /// A one-page document saved three times, whose writer copies <c>/XRefStm</c> into the next trailer. The oldest table
    /// indexes the catalog, the page tree, the page and object 5, <c>(five)</c>, and a comment of 1,200 dashes keeps it out
    /// of reach of a search near what follows. The second revision writes object 4, <c>(four)</c>, and cross-reference
    /// stream 11, at <c>Stream</c>, its header written <paramref name="header"/>, which indexes object 4 and itself and
    /// names through <c>/Prev</c> the place <paramref name="prevFrom"/> bytes past the start of its header, or before it
    /// where that is negative, the place its table's <c>/Prev</c> names, as a hybrid table's own stream may; then a comment
    /// of 600 dashes, object 6, <c>(six)</c>, and its table, at <c>Table</c>, which indexes nothing and names stream 11
    /// through <c>/XRefStm</c>, at its first byte, and that place through <c>/Prev</c>. The newest table, at
    /// <c>Newest</c>, indexes object 7, <c>(seven)</c>, and names the second revision's table through <c>/Prev</c> and
    /// stream 11 through <c>/XRefStm</c>: the chain reads stream 11 through it first, and the second revision's table
    /// names it again.
    /// </summary>
    public static (byte[] File, long Stream, long Table, long Newest) NamingAgainAStreamWhosePrevNamesWhatTheTablesPrevNames(
        string header, int prevFrom)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Raw(Invariant($"{header}\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Prev {stream + prevFrom} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        file.Object(6, "(six)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {stream + prevFrom} /XRefStm {stream} >>\nstartxref\n{table}\n%%EOF\n"));
        var seven = file.Object(7, "(seven)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 12 /Root 1 0 R /Prev {table} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, table, newest);
    }

    /// <summary>
    /// A one-page document saved four times, whose writer copies <c>/XRefStm</c> into later trailers. The oldest table, at
    /// <c>Oldest</c>, indexes the catalog, the page tree, the page and object 5, <c>(five)</c>. The second revision writes
    /// object 4, <c>(four)</c>, and cross-reference stream 11, at <c>First</c>, which indexes it and itself and gives no
    /// <c>/Prev</c>; then object 6, <c>(six)</c>, and cross-reference stream 12, at <c>Second</c>, which indexes it and
    /// itself and names the oldest table through <c>/Prev</c>, and a table, at <c>Table</c>, which indexes nothing and names
    /// stream 11 through <c>/XRefStm</c> and, through <c>/Prev</c>, the <c>endobj</c> 7 bytes before stream 12. The third
    /// revision's table, at <c>Middle</c>, indexes object 7, <c>(seven)</c>, and names the second's through <c>/Prev</c>
    /// and stream 12 through <c>/XRefStm</c>; the newest, at <c>Newest</c>, indexes object 8, <c>(eight)</c>, and names
    /// the third's through <c>/Prev</c> and stream 11 through <c>/XRefStm</c>. The chain reads both streams through a newer
    /// table's <c>/XRefStm</c> before the second revision's table names the first again and its <c>/Prev</c> falls short of
    /// the second, past it.
    /// </summary>
    public static (byte[] File, long Oldest, long First, long Second, long Table, long Middle, long Newest) NamingAgainOneStreamAndFallingShortOfOnePastIt()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var first = file.Position;
        var firstRows = StreamRows((1, four, 0), (1, first, 0));
        file.Raw(Invariant($"11 0 obj\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Length {firstRows.Length} >>\nstream\n{firstRows}\nendstream\nendobj\n"));
        var six = file.Object(6, "(six)");
        var second = file.Position;
        var secondRows = StreamRows((1, six, 0), (1, second, 0));
        file.Raw(Invariant($"12 0 obj\n<< /Type /XRef /Size 13 /W [1 4 2] /Index [6 1 12 1] /Prev {oldest} /Length {secondRows.Length} >>\nstream\n{secondRows}\nendstream\nendobj\n"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 /Root 1 0 R /Prev {second - 7} /XRefStm {first} >>\nstartxref\n{table}\n%%EOF\n"));
        var seven = file.Object(7, "(seven)");
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 13 /Root 1 0 R /Prev {table} /XRefStm {second} >>\nstartxref\n{middle}\n%%EOF\n"));
        var eight = file.Object(8, "(eight)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n8 1\n{Row(eight)}trailer\n<< /Size 13 /Root 1 0 R /Prev {middle} /XRefStm {first} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, first, second, table, middle, newest);
    }

    /// <summary>
    /// A one-page document saved three times, whose newest table names through <c>/XRefStm</c> cross-reference stream 11, at
    /// <c>Stream</c>, an older revision's, which indexes object 4, <c>(four)</c>, and itself and names through <c>/Prev</c>
    /// the table at <c>Oldest</c>, written right after it, which indexes the catalog, the page tree and the page and names
    /// stream 11 again through <c>/Prev</c>. The middle table, at <c>Middle</c>, indexes object 5, <c>(five)</c>, and names
    /// stream 11 through <c>/Prev</c>; the newest table, at <c>Newest</c>, indexes object 6, <c>(six)</c>, and names the
    /// middle table through <c>/Prev</c>. The chain reads stream 11 through that <c>/XRefStm</c>, again through the middle
    /// table's <c>/Prev</c>, and comes back to it through the oldest table's.
    /// </summary>
    public static (byte[] File, long Stream, long Oldest, long Middle, long Newest) ReadingAgainAStreamWhosePrevLeadsBackToIt()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Root 1 0 R /Prev @@@@@@@@@@ /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 12 /Root 1 0 R /Prev {stream} >>\nstartxref\n{oldest}\n%%EOF\n"));
        var five = file.Object(5, "(five)");
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}trailer\n<< /Size 12 /Root 1 0 R /Prev {stream} >>\nstartxref\n{middle}\n%%EOF\n"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 12 /Root 1 0 R /Prev {middle} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{oldest:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), stream, oldest, middle, newest);
    }

    /// <summary>
    /// A one-page document whose oldest table, at <c>Oldest</c>, indexes the catalog, the page tree and the page, followed by
    /// a comment of 700 dashes and object 8, <c>(eight)</c>, saved again by <paramref name="path"/>, a table at
    /// <c>Table</c> naming through <c>/Prev</c> the place <c>Named</c>, near a cross-reference stream, at <c>Stream</c>,
    /// that only a newer table's <c>/XRefStm</c> names first, and that a newer table names through <c>/Prev</c>: <list type="bullet">
    /// <item><c>"another stream"</c>: stream 10, which indexes object 8 and itself, names through <c>/Prev</c> stream 11,
    /// written after object 9, <c>(nine)</c> and 600 spaces, more than 512 bytes past stream 10, which indexes object 9 and
    /// itself and names the oldest table; then the table,
    /// which indexes nothing and names the place 30 bytes into stream 10, inside its dictionary; a middle table, which names
    /// the table through <c>/Prev</c> and stream 11 through <c>/XRefStm</c>; and the newest, which names the middle table
    /// through <c>/Prev</c> and stream 10 through <c>/XRefStm</c>. <c>Stream</c> is stream 10, and stream 11 lies past
    /// it.</item>
    /// <item><c>"its table's copy"</c>: the table, which indexes nothing and names through <c>/Prev</c> the byte past its
    /// own first one, and through <c>/XRefStm</c> stream 10, written past it, after its <c>%%EOF</c>, which indexes object 8
    /// and itself and names through <c>/Prev</c> what the table's names; object 9; and the newest table, which indexes
    /// object 9 and names the table through <c>/Prev</c> and stream 10 through <c>/XRefStm</c>.</item>
    /// <item><c>"a long run of signs"</c>: the table, which indexes object 8 and names through <c>/Prev</c> the place 5 bytes
    /// into the run of 70 <c>+</c> signs that starts the header of stream 10, written past it, after its <c>%%EOF</c> and object 9, which
    /// indexes object 9 and itself and names the oldest table; and the newest table, which names the table through
    /// <c>/Prev</c> and stream 10, at its first sign, through <c>/XRefStm</c>.</item>
    /// </list>
    /// </summary>
    public static (byte[] File, long Oldest, long Table, long Stream, long Named, long Newest) StreamAnOlderTablesPrevReachesThroughAnotherPath(string path)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 12 /Root 1 0 R >>\n"));
        file.Raw("%" + new string('-', 700) + "\n");
        var eight = file.Object(8, "(eight)");
        long table, stream, named;

        if (path == "another stream")
        {
            stream = file.Position;
            file.Raw(XRefStream(10, [(8, eight), (10, stream)], "/Prev @@@@@@@@@@ "));
            var ninth = file.Object(9, "(nine)" + new string(' ', 600));
            var other = file.Position;
            file.Raw(XRefStream(11, [(9, ninth), (11, other)], Invariant($"/Prev {oldest} ")));
            named = stream + 30;
            table = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {named} >>\n"));
            var middle = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {table} /XRefStm {other} >>\n"));
            var last = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {middle} /XRefStm {stream} >>\nstartxref\n{last}\n%%EOF\n"));
            var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{other:D10}"), StringComparison.Ordinal);
            return (Encoding.Latin1.GetBytes(text), oldest, table, stream, named, last);
        }

        table = file.Position;
        named = path == "its table's copy" ? table + 1 : -1;

        if (path == "its table's copy")
        {
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {named:D10} /XRefStm @@@@@@@@@@ >>\nstartxref\n{table}\n%%EOF\n"));
            stream = file.Position;
            file.Raw(XRefStream(10, [(8, eight), (10, stream)], Invariant($"/Prev {named:D10} ")));
        }
        else
        {
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n8 1\n{Row(eight)}trailer\n<< /Size 12 /Root 1 0 R /Prev @@@@@@@@@@ >>\nstartxref\n{table}\n%%EOF\n"));
            var signed = file.Object(9, "(nine)");
            stream = file.Position;
            named = stream + 5;
            file.Raw(new string('+', 70) + XRefStream(10, [(9, signed), (10, stream)], Invariant($"/Prev {oldest} ")));
        }

        var nine = path == "its table's copy" ? file.Object(9, "(nine)") : -1;
        var newest = file.Position;
        var nineRow = nine >= 0 ? Invariant($"9 1\n{Row(nine)}") : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n{nineRow}trailer\n<< /Size 12 /Root 1 0 R /Prev {table} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var written = Encoding.Latin1.GetString(file.Bytes)
            .Replace("@@@@@@@@@@", Invariant($"{(path == "its table's copy" ? stream : named):D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(written), oldest, table, stream, named, newest);
    }

    /// <summary>
    /// Writes cross-reference stream <paramref name="number"/>, whose rows place each object it indexes, itself among them,
    /// at the offset given, in fields of 1, 4 and 2 bytes, its dictionary giving <paramref name="links"/> before its
    /// <c>/Length</c>.
    /// </summary>
    private static string XRefStream(int number, (int Number, long Offset)[] rows, string links)
    {
        var data = new StringBuilder();
        var index = new StringBuilder();

        foreach (var (indexed, offset) in rows)
        {
            data.Append(StreamRows((1, offset, 0)));
            index.Append(CultureInfo.InvariantCulture, $"{(index.Length > 0 ? " " : string.Empty)}{indexed} 1");
        }

        return Invariant($"{number} 0 obj\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [{index}] {links}/Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n");
    }

    /// <summary>
    /// A one-page document saved twice, its newest section, which <c>startxref</c> names, cross-reference stream 11 — or a
    /// classic table where not <paramref name="stream"/> —, which names through <c>/Prev</c> the place <c>Place</c>,
    /// <paramref name="into"/> bytes into <paramref name="body"/>. The oldest table indexes the catalog, the page tree and
    /// the page; then object 4, <c>(four)</c>, and object 9, <paramref name="body"/> — unless <paramref name="atTheEnd"/>,
    /// where that body is written past the newest section's <c>%%EOF</c>, the file's last bytes, and no object 9 is
    /// written. The newest section indexes objects 4 and 9 and, a stream, itself.
    /// </summary>
    public static (byte[] File, long Place) PrevNamingAPlaceInAnObject(string body, int into, bool stream = true, bool atTheEnd = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var nine = atTheEnd ? -1 : file.Object(9, body);
        var place = nine + "9 0 obj\n".Length + into;
        var newest = file.Position;

        if (stream)
        {
            var rows = atTheEnd ? StreamRows((1, four, 0), (1, newest, 0)) : StreamRows((1, four, 0), (1, nine, 0), (1, newest, 0));
            var index = atTheEnd ? "[4 1 11 1]" : "[4 1 9 1 11 1]";
            file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index {index} /Root 1 0 R /Prev @@@@@@@@@@ /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        }
        else
        {
            var ninth = atTheEnd ? string.Empty : Invariant($"9 1\n{Row(nine)}");
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 1\n{Row(four)}{ninth}trailer\n<< /Size 12 /Root 1 0 R /Prev @@@@@@@@@@ >>\n"));
        }

        file.Raw(Invariant($"startxref\n{newest}\n%%EOF\n"));

        if (atTheEnd)
        {
            place = file.Position + into;
            file.Raw(body);
        }

        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{place:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), place);
    }

    /// <summary>
    /// A one-page document with no header, saved once: its first bytes are cross-reference stream 13, written
    /// <c>+-13 0 obj</c>, which indexes the catalog, the page tree and the page, written after it, and itself, and gives no
    /// <c>/Prev</c>; then the catalog, the page tree and the page, and a table, at <c>Table</c>, which indexes nothing and
    /// names through <c>/Prev</c> offset 1, the <c>-</c> of that header, and through <c>/XRefStm</c> offset 30, inside the
    /// stream's dictionary, the search near which finds the stream.
    /// </summary>
    public static (byte[] File, long Table) NamingAStreamAtTheFirstByteOfAFileWithoutAHeader()
    {
        const string catalogObject = "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n";
        const string pagesObject = "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n";
        const string pageObject = "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>\nendobj\n";

        static string StreamObject(long catalog)
        {
            var rows = StreamRows(
                (1, catalog, 0), (1, catalog + catalogObject.Length, 0), (1, catalog + catalogObject.Length + pagesObject.Length, 0), (1, 0, 0));
            return Invariant($"+-13 0 obj\n<< /Type /XRef /Size 14 /W [1 4 2] /Index [1 3 13 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        }

        var text = new StringBuilder(StreamObject(StreamObject(0).Length)).Append(catalogObject).Append(pagesObject).Append(pageObject);
        var table = (long)text.Length;
        text.Append(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev 1 /XRefStm 30 >>\nstartxref\n{table}\n%%EOF\n"));
        return (Encoding.Latin1.GetBytes(text.ToString()), table);
    }

    /// <summary>
    /// A one-page document with no header, saved twice. Its first bytes are cross-reference stream 10, which indexes itself
    /// and gives no <c>/Prev</c>; then object 13, an embedded file whose <c>/Length</c> is <c>9 0 R</c> and whose data quote a
    /// table in a comment, <c>% xref 0 1 bad</c>, with a trailer that names offset 0 through <c>/XRefStm</c>; object 9, that
    /// length after a note, which the rebuild's scan cannot confirm, taking the data as the bytes give them; object 7,
    /// <c>(seven, from the second table)</c>, and a table, at <c>Second</c>, which indexes it and names offset 0 through
    /// <c>/XRefStm</c>. The update writes the catalog, the page tree and the page, its stream, stream 11, at <c>Stream</c>,
    /// which indexes them, objects 9 and 13, and itself, and its table, at <c>Newest</c>, which indexes nothing, names stream
    /// 11 through <c>/XRefStm</c>, and through <c>/Prev</c> offset 12, inside stream 10's dictionary: a search near it comes
    /// to stream 10, then to the quoted table, then to the second table.
    /// </summary>
    public static (byte[] File, long Second, long Stream, long Newest) PrevFallingInsideAStreamAtTheFirstByteBesideAQuotedTable()
    {
        var text = new StringBuilder();
        var tenRows = StreamRows((1, 0, 0));
        text.Append(Invariant($"10 0 obj\n<< /Type /XRef /Size 14 /W [1 4 2] /Index [10 1] /Length {tenRows.Length} >>\nstream\n{tenRows}\nendstream\nendobj\n"));
        var data = "% xref 0 1 bad\ntrailer\n<< /Size 14 /XRefStm 0 >>\n";
        var thirteen = (long)text.Length;
        text.Append(Invariant($"13 0 obj\n<< /Type /EmbeddedFile /Length 9 0 R >>\nstream\n{data}\nendstream\nendobj\n"));
        var nine = (long)text.Length;
        text.Append(Invariant($"9 0 obj\n% the length of object 13's data, which its writer filled in once it had written it\n{data.Length}\nendobj\n"));
        var seven = (long)text.Length;
        text.Append("7 0 obj\n(seven, from the second table)\nendobj\n");
        var second = (long)text.Length;
        text.Append(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 14 /Root 1 0 R /XRefStm 0 >>\nstartxref\n{second}\n%%EOF\n"));
        var catalog = (long)text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var pages = (long)text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        var page = (long)text.Length;
        text.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>\nendobj\n");
        var stream = (long)text.Length;
        var rows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, nine, 0), (1, stream, 0), (1, thirteen, 0));
        text.Append(Invariant($"11 0 obj\n<< /Type /XRef /Size 14 /W [1 4 2] /Index [1 3 9 1 11 1 13 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var newest = (long)text.Length;
        text.Append(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 14 /Root 1 0 R /Prev 12 /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (Encoding.Latin1.GetBytes(text.ToString()), second, stream, newest);
    }

    /// <summary>
    /// A one-page document saved three times, whose first revision is cross-reference stream 11 alone, at <c>Stream</c>,
    /// right past the header, which indexes object 4, <c>(four)</c>, written right after it, and itself, and gives no
    /// <c>/Prev</c>, as a first revision's does. The second revision writes the catalog, the page tree, the page and
    /// object 5, <c>(five)</c>, and a table, at <c>Table</c>, which indexes them and names through <c>/Prev</c> offset 0,
    /// the header, past which stream 11 lies. The third writes object 6, <c>(six)</c>, and a table, at <c>Newest</c>,
    /// which indexes it and names the second revision's table through <c>/Prev</c> and offset 0 through
    /// <c>/XRefStm</c>: the chain reads stream 11 through that <c>/XRefStm</c> first, past the header the offset falls
    /// short of it by, before the second revision's table names offset 0 again.
    /// </summary>
    public static (byte[] File, long Stream, long Table, long Newest) NamingTheFirstRevisionsStreamAtOffsetZero()
    {
        var file = new HandWrittenFile(version: "1.5");
        var stream = file.Position;

        string StreamObject(long four)
        {
            var rows = StreamRows((1, four, 0), (1, stream, 0));
            return Invariant($"11 0 obj\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        }

        file.Raw(StreamObject(stream + StreamObject(0).Length));
        file.Object(4, "(four)");
        file.Raw(Invariant($"startxref\n{stream}\n%%EOF\n"));
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 12 /Root 1 0 R /Prev 0 >>\nstartxref\n{table}\n%%EOF\n"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 12 /Root 1 0 R /Prev {table} /XRefStm 0 >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, table, newest);
    }

    /// <summary>
    /// A one-page document saved twice, or three times where <paramref name="newest"/> says so, whose later tables name one
    /// older revision's cross-reference stream. The first revision writes the catalog, the page tree and the page, and
    /// object 5, <c>(old five)</c>, indexed by a classic table at <c>Oldest</c>, then a comment of 1,200 dashes, which keeps
    /// that table out of reach of a search near what follows. The second writes object 4, <c>(four)</c>, and
    /// cross-reference stream 11, at <c>Stream</c>, which indexes object 4 and itself and names the oldest table through
    /// <c>/Prev</c>. The third writes object 5 again, <c>(new five)</c>, and, at <c>Table</c>, a table that names through
    /// <c>/Prev</c> the place <paramref name="prevFrom"/> bytes past the start of stream 11's header — its first byte, at 0;
    /// the digit 1 past it, at 1, from which the stream reads as object 1; 7 bytes before it, inside the <c>endobj</c>
    /// before it, at -7 —, and, by <paramref name="shape"/>: 1, its own stream, stream 12, written before it, which indexes
    /// object 5 and itself, gives no <c>/Prev</c> and which nothing names, the table indexing nothing and naming stream 11
    /// through <c>/XRefStm</c>, the previous revision's stream; 2, no stream, the table indexing object 5 and naming stream
    /// 11 through <c>/XRefStm</c>; 3, no stream, the table indexing object 5 and giving no <c>/XRefStm</c>. The fourth, where
    /// written, writes object 6, <c>(six)</c>, and a table, at <c>Newest</c>, which indexes it and names the third revision's
    /// table through <c>/Prev</c> and stream 11 through <c>/XRefStm</c>, as a writer that copies <c>/XRefStm</c> into the
    /// next trailer leaves it: the chain reads stream 11 through that <c>/XRefStm</c> before the third revision's table
    /// names it (#330, #332). Without the fourth, <c>Newest</c> is that table. Every <c>/XRefStm</c> of the file names the
    /// place <paramref name="xrefStmFrom"/> bytes past the start of stream 11's header, its first byte unless it says
    /// otherwise; 30 bytes past it, inside its dictionary, the search near that place finds the stream — but the fourth
    /// revision's, which names the place <paramref name="newestXRefStmFrom"/> bytes past it where given. Stream 11 names
    /// through <c>/Prev</c> <paramref name="streamPrev"/>: <c>"the oldest table"</c>, or <c>"itself"</c>, its own header.
    /// Where <paramref name="streamFault"/> says so, its own data is at fault, a row for object 7 added beside its others:
    /// <c>"a reserved row"</c>, of type 7; <c>"fewer rows"</c>, its data holding the rows of objects 4 and 7 alone;
    /// <c>"a malformed dictionary"</c>, a stray <c>)</c> among its keys; <c>"a real index"</c>, the count of its first
    /// subsection written <c>1.0</c>.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Table, long Newest) NamingAnOlderRevisionsStream(
        int shape,
        int prevFrom,
        bool newest,
        int xrefStmFrom = 0,
        string streamPrev = "the oldest table",
        string streamFault = "",
        int? newestXRefStmFrom = null)
    {
        var file = new HandWrittenFile();
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var faulted = streamFault.Length > 0;
        var rows = faulted
            ? StreamRows((1, four, 0), (streamFault == "a reserved row" ? 7 : 1, four, 0), (1, stream, 0))
            : StreamRows((1, four, 0), (1, stream, 0));
        rows = streamFault == "fewer rows" ? rows[..14] : rows;
        var index = (faulted, streamFault == "a real index") switch
        {
            (true, true) => "[4 1.0 7 1 11 1]",
            (true, false) => "[4 1 7 1 11 1]",
            _ => "[4 1 11 1]",
        };
        var stray = streamFault == "a malformed dictionary" ? ") " : string.Empty;
        var named = stream + xrefStmFrom;
        file.Raw(Invariant($"11 0 obj\n<< /Type /XRef {stray}/Size 12 /W [1 4 2] /Index {index} /Prev {(streamPrev == "itself" ? stream : oldest)} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var newFive = file.Object(5, "(new five)");
        var size = shape == 1 ? 13 : 12;
        long table;

        if (shape == 1)
        {
            var own = file.Position;
            var ownRows = StreamRows((1, newFive, 0), (1, own, 0));
            file.Raw(Invariant($"12 0 obj\n<< /Type /XRef /Size 13 /W [1 4 2] /Index [5 1 12 1] /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream\nendobj\n"));
            table = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 /Root 1 0 R /Prev {stream + prevFrom} /XRefStm {named} >>\n"));
        }
        else
        {
            table = file.Position;
            var link = shape == 2 ? Invariant($" /XRefStm {named}") : string.Empty;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(newFive)}trailer\n<< /Size 12 /Root 1 0 R /Prev {stream + prevFrom}{link} >>\n"));
        }

        file.Raw(Invariant($"startxref\n{table}\n%%EOF\n"));

        if (!newest)
        {
            return (file.Bytes, oldest, stream, table, table);
        }

        var six = file.Object(6, "(six)");
        var last = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size {size} /Root 1 0 R /Prev {table} /XRefStm {stream + (newestXRefStmFrom ?? xrefStmFrom)} >>\nstartxref\n{last}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, table, last);
    }

    /// <summary>
    /// A one-page document saved three times by a writer that writes each update's cross-reference stream first, right past
    /// the <c>%%EOF</c> that ends the file it updates, and closes the update with two classic tables, as Acrobat's PDFMaker
    /// and InDesign do. The first revision writes the catalog, the page tree and the page, and object 5, <c>(five)</c>,
    /// indexed by a table at <c>Oldest</c>. The second writes cross-reference stream 8, at <c>PreviousStream</c>, which
    /// indexes object 4 and itself and gives no <c>/Prev</c>, then object 4, <c>(four)</c>, and a table, at <c>Table</c>,
    /// which indexes nothing and names the oldest table through <c>/Prev</c> and stream 8 through <c>/XRefStm</c>. The third
    /// writes cross-reference stream 9, at <c>Stream</c>, right past the second revision's <c>%%EOF</c>, which indexes object
    /// 6 and itself and gives through <c>/Prev</c> <paramref name="streamPrev"/>: <c>"nothing"</c>; <c>"a section read"</c>,
    /// the third revision's first table, which the chain reads before it comes to the stream's place; <c>"itself"</c>, its
    /// own header; or <c>"the oldest table"</c>. Then objects 6, <c>(six)</c>, and 7, <c>(seven)</c>, and a table, at <c>Entries</c>, which indexes object
    /// 7 and names through <c>/Prev</c> the <c>startxref</c> keyword that ends the second revision's table, a writer's stale
    /// offset: the search near it comes to stream 9 nearer than to that table. Last, a table, at <c>Newest</c>, which indexes
    /// nothing and names the table at <c>Entries</c> through <c>/Prev</c> and stream 9 through <c>/XRefStm</c>, the chain
    /// reading stream 9 through it first.
    /// </summary>
    public static (byte[] File, long Oldest, long PreviousStream, long Table, long Stream, long Entries, long Newest)
        PrevFallingShortOfTheTableBeforeANewerRevisionsStream(string streamPrev)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var previousStream = file.Position;
        var four = previousStream + 140;
        var previousRows = StreamRows((1, four, 0), (1, previousStream, 0));
        var previousObject = Invariant($"8 0 obj\n<< /Type /XRef /Size 9 /W [1 4 2] /Index [4 1 8 1] /Length {previousRows.Length} >>\nstream\n{previousRows}\nendstream\nendobj\n");
        file.Raw(previousObject.PadRight((int)(four - previousStream)));
        file.Object(4, "(four)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 9 /Root 1 0 R /Prev {oldest} /XRefStm {previousStream} >>\n"));
        var stale = file.Position;
        file.Raw(Invariant($"startxref\n{table}\n%%EOF\n"));
        var stream = file.Position;
        var six = stream + 160;
        var rows = StreamRows((1, six, 0), (1, stream, 0));
        var prev = streamPrev switch
        {
            "a section read" => "/Prev @@@@@@@@@@ ",
            "itself" => Invariant($"/Prev {stream:D10} "),
            "the oldest table" => Invariant($"/Prev {oldest:D10} "),
            _ => string.Empty,
        };
        var streamObject = Invariant($"9 0 obj\n<< /Type /XRef /Size 10 /W [1 4 2] /Index [6 1 9 1] {prev}/Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        file.Raw(streamObject.PadRight((int)(six - stream)));
        file.Object(6, "(six)");
        var seven = file.Object(7, "(seven)");
        var entries = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 10 /Root 1 0 R /Prev {stale} >>\nstartxref\n{entries}\n%%EOF\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {entries} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{entries:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, previousStream, table, stream, entries, newest);
    }

    /// <summary>
    /// A one-page document saved three times by a writer that writes each update's cross-reference stream first, right past
    /// the <c>%%EOF</c> that ends the file it updates, as Acrobat's PDFMaker does. The first revision writes the catalog, the
    /// page tree and the page, and object 5, <c>(five)</c>, indexed by a table. The second writes
    /// cross-reference stream 8, which indexes object 4 and itself and gives no <c>/Prev</c>, then object 4, <c>(four)</c>,
    /// more than 512 bytes past the oldest table's end, and a table, at <c>Table</c>, which indexes nothing, names stream 8
    /// through <c>/XRefStm</c> — or the third revision's stream, where <paramref name="xrefStmToo"/> says so —, and through
    /// <c>/Prev</c> a stale offset, by <paramref name="prev"/>: <c>"a byte that holds nothing"</c>, the byte past its own
    /// first one; <c>"the next update's stream"</c>, the end of the file it closes, where the third revision's stream starts;
    /// <c>"its own %%EOF"</c>, the comment that ends it, before that stream — and gives object 9 a free row where
    /// <paramref name="freeNine"/> says so. The third writes cross-reference stream 9, at
    /// <c>Stream</c>, right past the second revision's <c>%%EOF</c>, which indexes object 6 and itself and gives no
    /// <c>/Prev</c> — or names the oldest table through it, where <paramref name="streamPrev"/> says so —, object 6,
    /// <c>(six)</c>, and a table, at <c>Newest</c>, which indexes nothing and names the second revision's table through
    /// <c>/Prev</c> and stream 9 through <c>/XRefStm</c>: the chain reads stream 9 through that <c>/XRefStm</c> first, and
    /// the search near the byte that holds nothing comes to stream 9, and to no other section.
    /// </summary>
    public static (byte[] File, long Table, long Stream, long Newest) PrevBeforeANewerRevisionsStream(
        string prev, bool xrefStmToo = false, bool streamPrev = false, bool freeNine = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var previousStream = file.Position;
        var four = previousStream + 700;
        var previousRows = StreamRows((1, four, 0), (1, previousStream, 0));
        var previousObject = Invariant($"8 0 obj\n<< /Type /XRef /Size 9 /W [1 4 2] /Index [4 1 8 1] /Length {previousRows.Length} >>\nstream\n{previousRows}\nendstream\nendobj\n");
        file.Raw(previousObject.PadRight((int)(four - previousStream)));
        file.Object(4, "(four)");
        var table = file.Position;
        var named = xrefStmToo ? "##########" : Invariant($"{previousStream:D10}");
        var nine = freeNine ? "9 1\n0000000000 00001 f \n" : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n{nine}trailer\n<< /Size 9 /Root 1 0 R /Prev @@@@@@@@@@ /XRefStm {named} >>\nstartxref\n{table}\n%%EOF\n"));
        var stream = file.Position;
        var six = stream + 160;
        var rows = StreamRows((1, six, 0), (1, stream, 0));
        var link = streamPrev ? Invariant($"/Prev {oldest} ") : string.Empty;
        var streamObject = Invariant($"9 0 obj\n<< /Type /XRef /Size 10 /W [1 4 2] /Index [6 1 9 1] {link}/Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        file.Raw(streamObject.PadRight((int)(six - stream)));
        file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {table} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var stale = prev switch
        {
            "the next update's stream" => stream,
            "its own %%EOF" => stream - "%%EOF\n".Length,
            _ => table + 1,
        };
        var text = Encoding.Latin1.GetString(file.Bytes)
            .Replace("@@@@@@@@@@", Invariant($"{stale:D10}"), StringComparison.Ordinal)
            .Replace("##########", Invariant($"{stream:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), table, stream, newest);
    }

    /// <summary>
    /// A one-page document saved twice by a writer that writes its update's cross-reference stream first, right past the
    /// <c>%%EOF</c> that ends the file it updates, and closes the update with two classic tables, as Acrobat's PDFMaker,
    /// Word and InDesign do. The first revision writes the catalog, the page tree and the page, and object 4, <c>(four)</c>,
    /// indexed by the oldest table, at <c>Oldest</c>, whose <c>%%EOF</c> the update follows — or, where
    /// <paramref name="near"/> is false, a comment of 700 dashes before that <c>%%EOF</c>, which puts the oldest table more
    /// than 512 bytes before the update. The update writes cross-reference stream 11, at <c>Stream</c>, which indexes object
    /// 5, <c>(five)</c>, and itself and gives no <c>/Prev</c>; objects 5 and 6, <c>(six)</c>; a table, at <c>Table</c>,
    /// which indexes object 6, gives object 11 a row by <paramref name="row"/> — <c>"free"</c>, <c>"in use"</c> at
    /// <c>Stream</c>, <c>"in use elsewhere"</c>, at object 6, or <c>"none"</c> —, and names through <c>/Prev</c> the place <paramref name="prevFrom"/> bytes past
    /// the start of stream 11's header, a stale offset where the oldest table is meant: its first byte, at 0; the end of line
    /// before it, at -1; the <c>%%EOF</c> before it, at -6; the second digit of its number, at 1, from which it reads as
    /// object 1 — its rows followed by <paramref name="rowsTail"/>, and its trailer ending with
    /// <paramref name="trailerTail"/> past that <c>/Prev</c>. Last, a table, at
    /// <c>Newest</c>, which indexes nothing and names through <c>/Prev</c> the place <paramref name="tableShortBy"/> bytes
    /// before that table, inside the <c>endobj</c> before it where not 0, and stream 11 through <c>/XRefStm</c>: the chain
    /// reads stream 11 through it first. Where <paramref name="copied"/>, a third revision writes object 7, <c>(seven)</c>,
    /// and a table, then at <c>Newest</c>, which indexes it and copies the <c>/XRefStm</c>: the chain reads stream 11
    /// through it first, and the table before it only names the stream again.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Table, long Newest) UpdateWritingItsStreamBeforeItsTables(
        int prevFrom, string row, bool near = true, int tableShortBy = 0, string trailerTail = "", string rowsTail = "", bool copied = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var oldest = file.Position;
        var gap = near ? string.Empty : "%" + new string('-', 700) + "\n";
        file.Raw(Invariant($"xref\n0 5\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}{Row(four)}trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n{oldest}\n{gap}%%EOF\n"));
        var stream = file.Position;
        var five = stream + 160;
        var rows = StreamRows((1, five, 0), (1, stream, 0));
        var streamObject = Invariant($"11 0 obj\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        file.Raw(streamObject.PadRight((int)(five - stream)));
        file.Object(5, "(five)");
        var six = file.Object(6, "(six)");
        var table = file.Position;
        var eleven = row switch
        {
            "free" => "11 1\n0000000000 00001 f \n",
            "in use" => "11 1\n" + Row(stream),
            "in use elsewhere" => "11 1\n" + Row(six),
            _ => string.Empty,
        };
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}{eleven}{rowsTail}trailer\n<< /Size 12 /Root 1 0 R /Prev {stream + prevFrom}{trailerTail} >>\nstartxref\n{table}\n%%EOF\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {table - tableShortBy} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));

        if (copied)
        {
            var seven = file.Object(7, "(seven)");
            var copy = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 12 /Root 1 0 R /Prev {newest} /XRefStm {stream} >>\nstartxref\n{copy}\n%%EOF\n"));
            newest = copy;
        }

        return (file.Bytes, oldest, stream, table, newest);
    }

    /// <summary>
    /// A one-page document saved three times by a writer that writes each update's cross-reference stream first, right past
    /// the <c>%%EOF</c> that ends the file it updates, and closes the update with two classic tables, as Acrobat's PDFMaker
    /// does. The first revision writes the catalog, the page tree and the page, and object 5, <c>(five)</c>, indexed by a
    /// table. The second writes cross-reference stream 8, which indexes object 4 and itself and gives no <c>/Prev</c>, then
    /// object 4, <c>(four)</c>, and a table, at <c>Table</c>, which indexes nothing and names the oldest table through
    /// <c>/Prev</c> and stream 8 through <c>/XRefStm</c>. The third writes cross-reference stream 9, at <c>Stream</c>, right
    /// past the second revision's <c>%%EOF</c>, which indexes object 6 and itself and gives no <c>/Prev</c>, then object 6,
    /// <c>(six)</c>, and a comment of 700 dashes; then a table, at <c>Entries</c>, which indexes nothing and names through
    /// <c>/Prev</c> the place <paramref name="past"/> bytes past the start of the second revision's table, a stale offset
    /// among those dashes; last, a table, at <c>Newest</c>, which indexes nothing and names the table at <c>Entries</c> through
    /// <c>/Prev</c> and stream 9 through <c>/XRefStm</c>, the chain reading stream 9 through it first. Past 512 bytes, the search near
    /// the stale offset comes to stream 9, and to no section the chain has not reached.
    /// </summary>
    public static (byte[] File, long Table, long Stream, long Entries, long Newest) PrevPastTheSearchRadiusNearItsOwnUpdatesStream(int past)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var previousStream = file.Position;
        var four = previousStream + 140;
        var previousRows = StreamRows((1, four, 0), (1, previousStream, 0));
        var previousObject = Invariant($"8 0 obj\n<< /Type /XRef /Size 9 /W [1 4 2] /Index [4 1 8 1] /Length {previousRows.Length} >>\nstream\n{previousRows}\nendstream\nendobj\n");
        file.Raw(previousObject.PadRight((int)(four - previousStream)));
        file.Object(4, "(four)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 9 /Root 1 0 R /Prev {oldest} /XRefStm {previousStream} >>\nstartxref\n{table}\n%%EOF\n"));
        var stream = file.Position;
        var six = stream + 160;
        var rows = StreamRows((1, six, 0), (1, stream, 0));
        var streamObject = Invariant($"9 0 obj\n<< /Type /XRef /Size 10 /W [1 4 2] /Index [6 1 9 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        file.Raw(streamObject.PadRight((int)(six - stream)));
        file.Object(6, "(six)");
        file.Raw("%" + new string('-', 700) + "\n");
        var entries = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {table + past} >>\nstartxref\n{entries}\n%%EOF\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {entries} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, table, stream, entries, newest);
    }

    /// <summary>
    /// A one-page document saved three times. The first revision writes the catalog, the page tree and the page, object 4,
    /// <c>(old four)</c>, and cross-reference stream 10, at <c>Stream</c>, which indexes them and itself, gives the catalog
    /// through <c>/Root</c>, and names through <c>/Prev</c> <paramref name="streamPrev"/>: <c>"the table"</c>, the second
    /// revision's, or <c>"the newest table"</c>, as a writer that copies a later trailer's <c>/Prev</c> leaves it. The second
    /// writes object 4 again, <c>(new four)</c>, and a table, at <c>Table</c>, which indexes it and names through
    /// <c>/Prev</c> the place <paramref name="prevFrom"/> bytes past the start of stream 10's header — its first byte, at 0;
    /// the digit 0 past it, at 1, from which no header reads, object 0 being none; 30 bytes past it, inside its dictionary,
    /// at 30 —, and, where <paramref name="tableNamesToo"/> says so, the place <paramref name="xrefStmFrom"/> bytes past it
    /// through <c>/XRefStm</c>. The third writes object 6, <c>(six)</c>, and a table, at <c>Newest</c>, which indexes it and
    /// names the second revision's table through <c>/Prev</c> and the place <paramref name="xrefStmFrom"/> bytes past the
    /// start of stream 10's header through <c>/XRefStm</c>, where the search near that place finds the stream at 30: the
    /// chain reads stream 10 through that <c>/XRefStm</c> before the second revision's table names it.
    /// </summary>
    public static (byte[] File, long Stream, long Table, long Newest) NamingAFirstRevisionsStreamFromTwoTables(
        int prevFrom, int xrefStmFrom, string streamPrev, bool tableNamesToo)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(old four)");
        var stream = file.Position;
        var rows = StreamRows((0, 0, 65535), (1, catalog, 0), (1, pages, 0), (1, page, 0), (1, four, 0), (1, stream, 0));
        var named = streamPrev == "the table" ? "@@@@@@@@@@" : "##########";
        file.Raw(Invariant($"10 0 obj\n<< /Type /XRef /Size 11 /W [1 4 2] /Index [0 5 10 1] /Root 1 0 R /Prev {named} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        file.Raw(Invariant($"startxref\n{stream}\n%%EOF\n"));
        var newFour = file.Object(4, "(new four)");
        var table = file.Position;
        var link = tableNamesToo ? Invariant($" /XRefStm {stream + xrefStmFrom}") : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n4 1\n{Row(newFour)}trailer\n<< /Size 11 /Root 1 0 R /Prev {stream + prevFrom}{link} >>\nstartxref\n{table}\n%%EOF\n"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 11 /Root 1 0 R /Prev {table} /XRefStm {stream + xrefStmFrom} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes)
            .Replace("@@@@@@@@@@", Invariant($"{table:D10}"), StringComparison.Ordinal)
            .Replace("##########", Invariant($"{newest:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), stream, table, newest);
    }

    /// <summary>
    /// A one-page document whose chain reaches its tables out of the order the file writes them. The first revision writes
    /// the catalog, the page tree and the page, and object 5, <c>(five)</c>, indexed by a table at <c>Oldest</c>, then a
    /// comment of 600 dashes, which keeps that table out of reach of a search near what follows. Then a table, at
    /// <c>First</c>, which indexes nothing and names through <c>/Prev</c> the place 30 bytes past the start of
    /// cross-reference stream 9, which follows it; stream 9, at <c>Stream</c>, which indexes object 6 and itself and names
    /// the oldest table through <c>/Prev</c>; object 6, <c>(six)</c>; a table, at <c>Second</c>, which indexes nothing and
    /// names through <c>/Prev</c> the place 31 bytes past the start of stream 9; last, a table, at <c>Newest</c>, which
    /// indexes nothing and names the first table through <c>/Prev</c> and stream 9 through <c>/XRefStm</c>. The search near
    /// the first table's <c>/Prev</c> comes to stream 9, which starts past that table, and to the second table; the search
    /// near the second table's comes to stream 9 again, which starts before that table.
    /// </summary>
    public static (byte[] File, long Oldest, long First, long Stream, long Second, long Newest) StreamPastOneTableAndBeforeAnother()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 600) + "\n");
        var first = file.Position;
        file.Raw("xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 10 /Root 1 0 R /Prev @@@@@@@@@@ >>\n");
        var stream = file.Position;
        var six = stream + 140;
        var rows = StreamRows((1, six, 0), (1, stream, 0));
        var streamObject = Invariant($"9 0 obj\n<< /Type /XRef /Size 10 /W [1 4 2] /Index [6 1 9 1] /Prev {oldest} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n");
        file.Raw(streamObject.PadRight((int)(six - stream)));
        file.Object(6, "(six)");
        var second = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {stream + 31} >>\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {first} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{stream + 30:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, first, stream, second, newest);
    }

    /// <summary>
    /// A document saved seven times whose newer tables read three cross-reference streams through <c>/XRefStm</c>, each
    /// stream's own <c>/Prev</c> naming the white space before the newest table, and whose older tables' <c>/Prev</c> fall
    /// short near those streams, past them: each of the three searches near such a <c>/Prev</c> comes to the three streams
    /// before any table, and passes them over. The first revision writes the catalog and an empty page tree, indexed by a
    /// classic table, and a comment of 700 dashes. Then cross-reference streams 10 to 12, each indexing itself; then three
    /// tables of no rows, the first two naming through <c>/Prev</c> a byte inside stream 10's dictionary, 13 and 14 bytes
    /// past its start, and the third the oldest table; then a table of no rows whose <c>/Prev</c> names a byte of stream
    /// 10's dictionary, 12 bytes past its start; then two tables of no rows naming streams 10 and 11 through
    /// <c>/XRefStm</c>, each the table before through <c>/Prev</c>; then 8 spaces, and the newest table, which names stream
    /// 12 through <c>/XRefStm</c> and the table before through <c>/Prev</c>. Streams 10 to 12 name through <c>/Prev</c> the
    /// first to the third of those spaces, at <c>Places</c>.
    /// </summary>
    public static (byte[] File, long[] Places) StreamsPassedOverBySearches()
    {
        const int Streams = 3;
        const int Tables = 3;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 3 /Root 1 0 R >>\n"));
        file.Raw("%" + new string('-', 700) + "\n");
        var zone = file.Position;
        var streams = new long[Streams];

        for (var stream = 0; stream < Streams; stream++)
        {
            streams[stream] = file.Position;
            var rows = StreamRows((1, streams[stream], 0));
            file.Raw(Invariant($"{10 + stream} 0 obj\n<< /Type /XRef /Size {11 + stream} /W [1 4 2] /Index [{10 + stream} 1] /Prev @@@@@@@@{stream:D2} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        }

        for (var table = 0; table < Tables; table++)
        {
            var named = table == Tables - 1 ? oldest : zone + 13 + table;
            file.Raw(Invariant($"xref\n0 0\ntrailer\n<< /Size 13 /Root 1 0 R /Prev {named:D10} >>\n"));
        }

        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 0\ntrailer\n<< /Size 13 /Root 1 0 R /Prev {zone + 12} >>\n"));

        for (var stream = 0; stream < Streams - 1; stream++)
        {
            var table = file.Position;
            file.Raw(Invariant($"xref\n0 0\ntrailer\n<< /Size 13 /Root 1 0 R /Prev {previous} /XRefStm {streams[stream]} >>\n"));
            previous = table;
        }

        var spaces = file.Position;
        file.Raw(new string(' ', 8));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 0\ntrailer\n<< /Size 13 /Root 1 0 R /Prev {previous} /XRefStm {streams[Streams - 1]} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes);
        var places = new long[Streams];

        for (var stream = 0; stream < Streams; stream++)
        {
            places[stream] = spaces + stream;
            text = text.Replace(Invariant($"@@@@@@@@{stream:D2}"), Invariant($"{places[stream]:D10}"), StringComparison.Ordinal);
        }

        return (Encoding.Latin1.GetBytes(text), places);
    }

    /// <summary>
    /// A one-page document saved twice, or three times where <paramref name="middle"/> says so, whose newer tables name one
    /// cross-reference stream at its header or at a place inside its object number (#332). The oldest table, at
    /// <c>Oldest</c>, indexes the catalog, the page tree, the page and object 5, <c>(old five)</c>; then object 4,
    /// <c>(four)</c>, and cross-reference stream 11, at <c>Stream</c>, which indexes object 4 and itself and names the
    /// oldest table through <c>/Prev</c>. Where <paramref name="middle"/>, a table at <c>Middle</c> indexes object 7,
    /// <c>(seven)</c>, and names the oldest table through <c>/Prev</c> and the place <paramref name="xrefStmFrom"/> bytes past
    /// the start of stream 11's header through <c>/XRefStm</c>; the newest table, at <c>Newest</c>, indexes object 6,
    /// <c>(six)</c>, and names the middle table through <c>/Prev</c> and through <c>/XRefStm</c> the place
    /// <paramref name="newestFrom"/> bytes past the start of stream 11's header, its first byte unless it says otherwise;
    /// the middle table's <c>/Prev</c> names the newest table where <paramref name="middleLoops"/>, a loop.
    /// Otherwise the newest table names through <c>/XRefStm</c> the place <paramref name="xrefStmFrom"/> bytes past the start
    /// of stream 11's header, and through <c>/Prev</c> the place <paramref name="prevFrom"/> bytes past it, and
    /// <c>Middle</c> is -1. A place 1 byte past it is the digit 1 of <c>11 0 obj</c>, from which the stream reads as
    /// object 1. Stream 11's header is written <paramref name="header"/>: <c>11 0 obj</c>, or that number written with a
    /// run of signs.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Middle, long Newest) NamingAStreamFromTwoPlaces(
        int xrefStmFrom, int prevFrom, bool middle, string header = "11 0 obj", int newestFrom = 0, bool middleLoops = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Raw(Invariant($"{header}\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Root 1 0 R /Prev {oldest} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var table = -1L;

        if (middle)
        {
            var seven = file.Object(7, "(seven)");
            table = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 12 /Root 1 0 R /XRefStm {stream + xrefStmFrom} /Prev {(middleLoops ? "@@@@@@@@@@" : Invariant($"{oldest}"))} >>\nstartxref\n{table}\n%%EOF\n"));
        }

        var six = file.Object(6, "(six)");
        var newest = file.Position;
        var links = middle ? Invariant($"/XRefStm {stream + newestFrom} /Prev {table}") : Invariant($"/XRefStm {stream + xrefStmFrom} /Prev {stream + prevFrom}");
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 12 /Root 1 0 R {links} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{newest:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, stream, table, newest);
    }

    /// <summary>
    /// A one-page document saved twice. The oldest table indexes the catalog, the page tree and the page; then object 4,
    /// <c>(four)</c>, and cross-reference stream 7, at <c>Stream</c>, its header written <paramref name="header"/>, which
    /// indexes object 4 and itself and names through <c>/Prev</c> the place <paramref name="streamPrevFrom"/> bytes past
    /// the start of its own header — the end of line before it at -1. The newest table, at <c>Newest</c>, indexes object 6,
    /// <c>(six)</c>, and names through <c>/Prev</c> the place <paramref name="tablePrevFrom"/> bytes past the start of stream
    /// 7's header: the chain reads the stream there, and its <c>/Prev</c> loops back to it.
    /// </summary>
    public static (byte[] File, long Stream, long Newest) StreamNamingItselfThroughPrev(string header, int tablePrevFrom, int streamPrevFrom)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Raw(Invariant($"{header}\n<< /Type /XRef /Size 8 /W [1 4 2] /Index [4 1 7 1] /Root 1 0 R /Prev {stream + streamPrevFrom} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 8 /Root 1 0 R /Prev {stream + tablePrevFrom} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, newest);
    }

    /// <summary>
    /// A one-page document saved five times, whose writer copies <c>/XRefStm</c> into later trailers. The oldest table, at
    /// <c>Oldest</c>, indexes the catalog, the page tree, the page and object 5, <c>(five)</c>. The second revision writes
    /// object 4, <c>(four)</c>, and cross-reference stream 11, at <c>First</c>, which indexes it and itself and names
    /// through <c>/Prev</c> the oldest table, or stream 12 where <paramref name="firstNamesSecond"/>; the third, object 6, <c>(six)</c>, and cross-reference stream 12, at
    /// <c>Second</c>, which indexes it and itself and gives no <c>/Prev</c>, then a table, at <c>Table</c>, which indexes
    /// nothing and names stream 12 through <c>/XRefStm</c> and, through <c>/Prev</c>, the <c>endobj</c> 7 bytes before
    /// stream 11. The fourth revision's table, at <c>Middle</c>, indexes object 7, <c>(seven)</c>, and names the third's
    /// through <c>/Prev</c> and stream 12 through <c>/XRefStm</c>; the fifth's, at <c>Newest</c>, indexes object 8,
    /// <c>(eight)</c>, and names the fourth's through <c>/Prev</c> and stream 11 through <c>/XRefStm</c>. The chain reads
    /// both streams through a newer table's <c>/XRefStm</c> before the third revision's table names one again and its
    /// <c>/Prev</c> falls short of the other.
    /// </summary>
    public static (byte[] File, long Oldest, long First, long Second, long Table, long Middle, long Newest) NamingAgainOneStreamAndFallingShortOfAnother(
        bool firstNamesSecond = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var first = file.Position;
        var firstRows = StreamRows((1, four, 0), (1, first, 0));
        var firstObject = Invariant($"11 0 obj\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Prev {(firstNamesSecond ? "@@@@@@@@@@" : Invariant($"{oldest:D10}"))} /Length {firstRows.Length} >>\nstream\n{firstRows}\nendstream\nendobj\n");
        file.Raw(firstObject);
        var six = file.Object(6, "(six)");
        var second = file.Position;
        var secondRows = StreamRows((1, six, 0), (1, second, 0));
        file.Raw(Invariant($"12 0 obj\n<< /Type /XRef /Size 13 /W [1 4 2] /Index [6 1 12 1] /Length {secondRows.Length} >>\nstream\n{secondRows}\nendstream\nendobj\n"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 /Root 1 0 R /Prev {first - 7} /XRefStm {second} >>\nstartxref\n{table}\n%%EOF\n"));
        var seven = file.Object(7, "(seven)");
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{Row(seven)}trailer\n<< /Size 13 /Root 1 0 R /Prev {table} /XRefStm {second} >>\nstartxref\n{middle}\n%%EOF\n"));
        var eight = file.Object(8, "(eight)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n8 1\n{Row(eight)}trailer\n<< /Size 13 /Root 1 0 R /Prev {middle} /XRefStm {first} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@@@@@@@", Invariant($"{second:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), oldest, first, second, table, middle, newest);
    }

    /// <summary>
    /// A document saved twice. The first revision writes the catalog, an empty page tree and object 3,
    /// <c>(three as the oldest has it)</c>, and a classic table, at <c>Oldest</c>, that indexes them; then, where not
    /// <paramref name="oldestWithinReach"/>, a comment of 700 bytes. The update writes object 4, <c>(four)</c>, and the
    /// cross-reference stream of its own revision, stream 6, at <c>Stream</c>, which indexes object 4, itself and objects
    /// 20 and 21, and gives <c>/Prev 20 0 R</c>; object 20, which holds <c>21 0 R</c> and a comment of 1,100 equals
    /// signs, which <c>MaxObjectLength</c> 1,024 cuts after the reference, whole; and object 21, which holds the place 7
    /// bytes before the stream, where <paramref name="streamPrev"/> is <c>"the table's /Prev"</c>, or the oldest table's
    /// offset, where it is <c>"the oldest table"</c>. Its table, at <c>Newest</c>, indexes nothing, and names the stream
    /// through <c>/XRefStm</c> and the place 7 bytes before it, inside the <c>endobj</c> before it, through <c>/Prev</c>:
    /// a search near that place comes to the stream, and to the oldest table farther off where it lies within reach.
    /// </summary>
    public static (byte[] File, long Oldest, long Stream, long Newest) PrevFallingShortOfAStreamWhosePrevLeadsThroughALongObject(
        bool oldestWithinReach, string streamPrev)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(three as the oldest has it)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(three)}trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw(oldestWithinReach ? string.Empty : "%" + new string('-', 698) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;

        // Where objects 20 and 21 start is known before the stream is written: its rows have a fixed width.
        var twenty = "21 0 R\n%" + new string('=', 1100);
        string Body(long twentyAt, long twentyOneAt)
        {
            var rows = StreamRows((1, four, 0), (1, stream, 0), (1, twentyAt, 0), (1, twentyOneAt, 0));
            return Invariant($"<< /Type /XRef /Size 22 /W [1 4 2] /Index [4 1 6 1 20 2] /Root 1 0 R /Prev 20 0 R /Length {rows.Length} >>\nstream\n{rows}\nendstream");
        }

        var twentyStart = stream + Invariant($"6 0 obj\n{Body(0, 0)}\nendobj\n").Length;
        var twentyOneStart = twentyStart + Invariant($"20 0 obj\n{twenty}\nendobj\n").Length;
        file.Object(6, Body(twentyStart, twentyOneStart));
        file.Object(20, twenty);
        file.Object(21, Invariant($"{(streamPrev == "the oldest table" ? oldest : stream - 7)}"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 22 /Root 1 0 R /Prev {stream - 7} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, stream, newest);
    }

    /// <summary>
    /// <paramref name="file"/>, whose newest table lies at <paramref name="newest"/>, saved once more:
    /// <paramref name="spent"/> less one objects of one null each, numbered from 70, past it, and a table, at
    /// <c>Newest</c>, which indexes nothing and names through <c>/Prev</c> the place among them halfway, within reach
    /// of that table, <paramref name="shift"/> bytes on: a search near it tries each of them, nearer than that table, then
    /// takes that table, <paramref name="spent"/> places in all, but for the header of one of them that place may be, which
    /// holds no section and is not counted.
    /// </summary>
    public static (byte[] File, long Newest) UnderPlacesSpent(byte[] file, long newest, int spent, int shift = 0)
    {
        var text = new StringBuilder(Encoding.Latin1.GetString(file));
        var first = (long)text.Length;

        for (var i = 0; i < spent - 1; i++)
        {
            text.Append(Invariant($"{70 + i} 0 obj\nnull\nendobj\n"));
        }

        var halfway = (first + text.Length) / 2;
        var spender = (long)text.Length;
        text.Append(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 100 /Root 1 0 R /Prev {halfway + shift} >>\nstartxref\n{spender}\n%%EOF\n"));
        return (Encoding.Latin1.GetBytes(text.ToString()), spender);
    }

    /// <summary>
    /// A document saved three times. The first revision writes the catalog, an empty page tree and object 6,
    /// <c>(old six)</c>, and a classic table at <c>Oldest</c> that indexes them. The second writes object 6 again,
    /// <c>(new six)</c>; a classic table at <c>Table</c>, which no <c>/Prev</c> names, whose subsection <c>6 2</c> holds the
    /// row of the newer revision, then <paramref name="rest"/>; and a hybrid file's table at <c>Hybrid</c> that indexes
    /// nothing and names that table through <c>/XRefStm</c> and the oldest through <c>/Prev</c>. The third writes
    /// cross-reference stream 9, whose rows cannot be read — its <c>/W</c> gives a field a negative width —, of
    /// <c>/Index <paramref name="index"/></c>, whose <c>/Prev</c> names the hybrid table, and a table, which <c>startxref</c>
    /// names, that indexes the catalog and the page tree and names the stream through <c>/Prev</c>.
    /// </summary>
    public static (byte[] File, long Table, long Hybrid) PastALostStream(string index, string rest)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var oldSix = file.Object(6, "(old six)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}6 1\n{Row(oldSix)}trailer\n<< /Size 7 >>\n"));
        var six = file.Object(6, "(new six)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n6 2\n{Row(six)}{rest}"));
        var hybrid = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 9 /XRefStm {table} /Prev {oldest} >>\n"));
        var lost = file.Object(9, Invariant($"<< /Type /XRef /Size 12 /Index {index} /W [1 -4 2] /Prev {hybrid} /Length 0 >>\nstream\n\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 12 /Root 1 0 R /Prev {lost} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, table, hybrid);
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table names through <c>/Prev</c> the first of <paramref name="run"/>
    /// line feeds before cross-reference stream 4: the oldest table, at <c>Oldest</c>, indexes objects 1 to 3 and object 7,
    /// <c>(old seven)</c>; the run starts at <c>Run</c>; stream 4, at <c>Four</c>, gives no type, the <c>/W</c>
    /// <c>[1 4 2]</c>, an <c>/Index</c> whose one row places object 7's new revision, <c>(new seven)</c>, a <c>/Pad</c> string
    /// of <paramref name="pad"/> dots before them where it is not 0, and names the oldest table through <c>/Prev</c>;
    /// cross-reference stream 9, of <c>/Type /XRef</c>, at <c>Stream</c>, 150 bytes past object 8, a string, indexes object 5,
    /// <c>(five)</c>; the newest table, past a long comment, indexes object 6, <c>(six)</c>, and names through
    /// <c>/XRefStm</c>, at <c>Named</c>, <paramref name="named"/>: <c>"inside a string past object 4"</c>, 25 bytes into
    /// object 8, written right after object 4, which is then the nearest place to it, the stream next;
    /// <c>"inside a string before the run"</c>, 25 bytes into object 8, written right before the run, 600 spaces past the
    /// oldest table, object 4 the nearest place to it and the oldest table and the stream out of reach; <c>"in the run"</c>,
    /// 7 bytes before object 4; or <c>"the stream"</c>, stream 9's header. But for the second, the oldest table lies within
    /// reach of a search near the run's start.
    /// </summary>
    public static (byte[] File, long Oldest, long Run, long Four, long Stream, long Named) PrevNamingARunBeforeAStream(
        int run, int pad, string named)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldSeven = file.Object(7, "(old seven)");
        var five = file.Object(5, "(five)");
        var newSeven = file.Object(7, "(new seven)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\n"));
        var before = named == "inside a string before the run";

        if (before)
        {
            file.Raw(new string(' ', 600));
        }

        var eight = before ? file.Object(8, "(" + new string('y', 30) + ")") : -1;
        var runAt = file.Position;
        file.Raw(new string('\n', run));
        var row = StreamRows((1, newSeven, 0));
        var padding = pad > 0 ? "/Pad (" + new string('.', pad) + ") " : string.Empty;
        var four = file.Object(4, Invariant($"<< {padding}/Size 10 /W [1 4 2] /Index [7 1] /Prev {oldest} /Length {row.Length} >>\nstream\n{row}\nendstream"));
        eight = before ? eight : file.Object(8, "(" + new string('y', 30) + ")");
        file.Raw(new string(' ', 150));
        var stream = file.Position;
        var rows = StreamRows((1, five, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [5 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        var at = named switch
        {
            "in the run" => four - 7,
            "the stream" => stream,
            _ => eight + 25,
        };
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 10 /Root 1 0 R /Prev {runAt} /XRefStm {at} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, runAt, four, stream, at);
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table indexes object 6, <c>(six)</c>, and names through <c>/XRefStm</c>
    /// the first of <paramref name="run"/> line feeds, at <c>Run</c>, before cross-reference stream 9, of <c>/Type /XRef</c>,
    /// at <c>Section</c> — or, with <paramref name="table"/>, before a classic table there —, which indexes object 5,
    /// <c>(five)</c>, and object 7's new revision, <c>(new seven)</c>; and through <c>/Prev</c> the oldest table, at
    /// <c>Oldest</c>, which indexes objects 1 to 3 and object 7, <c>(old seven)</c>.
    /// </summary>
    public static (byte[] File, long Oldest, long Run, long Section) XRefStmNamingARunBeforeItsSection(int run, bool table)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldSeven = file.Object(7, "(old seven)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}7 1\n{Row(oldSeven)}trailer\n<< /Size 10 /Root 1 0 R >>\n"));
        var five = file.Object(5, "(five)");
        var newSeven = file.Object(7, "(new seven)");
        var runAt = file.Position;
        file.Raw(new string('\n', run));
        var section = file.Position;

        if (table)
        {
            file.Raw(Invariant($"xref\n5 1\n{Row(five)}7 1\n{Row(newSeven)}trailer\n<< /Size 10 >>\n"));
        }
        else
        {
            var rows = StreamRows((1, five, 0), (1, newSeven, 0), (1, section, 0));
            file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [5 1 7 1 9 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        }

        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 10 /Root 1 0 R /Prev {oldest} /XRefStm {runAt} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, runAt, section);
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table names through <c>/XRefStm</c>, at <c>Bracket</c>, the
    /// <c>]</c> that closes the array of object 8, which <paramref name="run"/> line feeds follow before its <c>endobj</c>,
    /// and through <c>/Prev</c> the first of them, at <c>Bracket + 1</c>: cross-reference stream 9, of <c>/Type /XRef</c>,
    /// at <c>Stream</c>, which indexes object 7, <c>(seven)</c>, and gives no <c>/Prev</c>, lies just before object 8, within
    /// reach of a search near either. The newest table, past a long comment, indexes the catalog, the page tree and its
    /// page.
    /// </summary>
    public static (byte[] File, long Stream, long Bracket) NamingTheTokenBeforeARunOfWhiteSpace(int run)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var seven = file.Object(7, "(seven)");
        var stream = file.Position;
        var rows = StreamRows((1, seven, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [7 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var eight = file.Object(8, "[1 2]" + new string('\n', run));
        var bracket = eight + "8 0 obj\n[1 2".Length;
        file.Raw("%" + new string('-', 1200) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 10 /Root 1 0 R /Prev {bracket + 1} /XRefStm {bracket} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, bracket);
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table names two places in the <paramref name="run"/> line feeds that
    /// follow the <c>]</c> closing the array of object 8, before its <c>endobj</c>: through <c>/Prev</c> the first, at
    /// <c>Run</c>, and through <c>/XRefStm</c> the second, at <c>Run + 1</c>. Cross-reference stream 9, of
    /// <c>/Type /XRef</c>, at <c>Stream</c>, which indexes object 7, <c>(seven)</c>, and gives no <c>/Prev</c>, lies just
    /// before object 8, within reach of a search near either. The newest table, past a long comment, indexes the catalog,
    /// the page tree and its page.
    /// </summary>
    public static (byte[] File, long Stream, long Run) NamingTwoPlacesInARunOfWhiteSpace(int run)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var seven = file.Object(7, "(seven)");
        var stream = file.Position;
        var rows = StreamRows((1, seven, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Index [7 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var eight = file.Object(8, "[1 2]" + new string('\n', run));
        var runAt = eight + "8 0 obj\n[1 2]".Length;
        file.Raw("%" + new string('-', 1200) + "\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 10 /Root 1 0 R /Prev {runAt} /XRefStm {runAt + 1} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, runAt);
    }

    /// <summary>
    /// A one-page document whose one table, at <c>Newest</c>, indexes the catalog, the page tree and its page, and names
    /// through <c>/XRefStm</c> the <c>%%EOF</c> that ends the file, at <c>Marker</c>, a comment only its line feed follows,
    /// and through <c>/Prev</c> the file's length, the first offset past its last byte: the first token past the comment
    /// is the end of the file, where the <c>/Prev</c> names. Both offsets are written in ten digits.
    /// </summary>
    public static (byte[] File, long Newest, long Marker) NamingTheEndOfTheFile()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var newest = file.Position;
        var marker = newest + Table(0, 0).Length;
        file.Raw(Table(marker + "%%EOF\n".Length, marker) + "%%EOF\n");
        return (file.Bytes, newest, marker);

        string Table(long previous, long stream) => Invariant(
            $"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 4 /Root 1 0 R /Prev {previous:D10} /XRefStm {stream:D10} >>\nstartxref\n{newest}\n");
    }

    /// <summary>
    /// A one-page document saved twice, whose newest table names through <c>/Prev</c> the first of <paramref name="run"/>
    /// spaces before the oldest table — the table itself where it is 0. The update writes object 4, <c>(four)</c>, and
    /// two cross-reference streams that index it and themselves and give no <c>/Prev</c>, each of <c>/Type /XRef</c>, its
    /// header beginning its line: stream 11, at <c>Stream</c>, which the newest table names through <c>/XRefStm</c>, and
    /// stream 12, at <c>Own</c>, right after it, which may be that table's own. The run follows, at <c>Run</c>, then the
    /// oldest table, at <c>Oldest</c>, which indexes objects 1 to 3, and the newest table, at <c>Newest</c>, which indexes
    /// nothing. A search near the run's first space comes to stream 12, past stream 11, and to the oldest table, where the
    /// run is shorter than 512 bytes.
    /// </summary>
    public static (byte[] File, long Run, long Oldest, long Stream, long Own, long Newest) PrevNamingWhiteSpaceBeforeTheOldestTable(int run)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [4 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var own = file.Position;
        var ownRows = StreamRows((1, four, 0), (1, own, 0));
        file.Object(12, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [4 1 12 1] /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var runAt = file.Position;
        file.Raw(new string(' ', run));
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 13 /Root 1 0 R >>\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 /Root 1 0 R /Prev {runAt} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, runAt, oldest, stream, own, newest);
    }

    /// <summary>
    /// A one-page document saved three times. Objects 4, <c>(four)</c>, and 5, <c>(five)</c>, follow the first three, then
    /// two cross-reference streams that index object 4 and themselves and give no <c>/Prev</c>, each of <c>/Type /XRef</c>:
    /// stream 11, at <c>Stream</c>, its header beginning its line, and stream 12, at <c>Own</c>, right after it, its header
    /// beginning its line too — or, where <paramref name="runBefore"/> is <c>"the stream"</c>, past <paramref name="run"/>
    /// spaces, at <c>Run</c>, which start its line —, which a comment of dashes follows. The table past the comment, at
    /// <c>Older</c>, indexes objects 1 to 3, and names through <c>/Prev</c> the oldest table, at <c>Oldest</c> — or, where
    /// <paramref name="runBefore"/> is <c>"the oldest table"</c>, the first of <paramref name="run"/> spaces, at
    /// <c>Run</c>, written between the two —. Where <paramref name="unnamedTable"/> says so, a table that indexes nothing
    /// and gives no <c>/Prev</c>, at <c>Unnamed</c>, which no link names, follows the table past the comment right away, and
    /// what that table's <c>/Prev</c> names follows it in its place; <c>Unnamed</c> is -1 otherwise. The oldest table
    /// indexes object 5, and names through <c>/XRefStm</c> stream 12, or the first space of the run before it, where
    /// <paramref name="oldestNamesOwn"/> says so, and nothing otherwise. The newest table, at <c>Newest</c>, indexes
    /// nothing, and names through <c>/XRefStm</c> stream 11 and through <c>/Prev</c> the place 200 bytes past the start of
    /// stream 12, inside the comment, 240 bytes before the table past it: a search near that place comes to stream 12,
    /// which lies past stream 11 and may be the newest table's own, and to the table past the comment.
    /// </summary>
    public static (byte[] File, long Stream, long Own, long Run, long Older, long Unnamed, long Oldest, long Newest) PassingOverAStreamAnOlderTableNamesPastWhiteSpace(
        string runBefore, int run, bool oldestNamesOwn = true, bool unnamedTable = false)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var five = file.Object(5, "(five)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [4 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var runAt = file.Position;

        if (runBefore == "the stream")
        {
            file.Raw(new string(' ', run));
        }

        var own = file.Position;
        var ownRows = StreamRows((1, four, 0), (1, own, 0));
        file.Object(12, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [4 1 12 1] /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var named = own + 200;
        file.Raw("%" + new string('-', (int)(named + 240 - file.Position - 2)) + "\n");

        // The older table's /Prev, written in ten digits, names what follows the table, past the table no link names where
        // there is one: the run, or the oldest table.
        var older = file.Position;
        string Older(long previous) => Invariant(
            $"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 13 /Root 1 0 R /Prev {previous:D10} >>\n");
        var unnamed = unnamedTable ? "xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 >>\n" : string.Empty;
        var past = older + Older(0).Length + unnamed.Length;
        file.Raw(Older(past));
        var unnamedAt = unnamedTable ? file.Position : -1;
        file.Raw(unnamed);

        if (runBefore == "the oldest table")
        {
            runAt = past;
            file.Raw(new string(' ', run));
        }

        var oldest = file.Position;
        var link = oldestNamesOwn ? Invariant($"/XRefStm {(runBefore == "the stream" ? runAt : own)} ") : string.Empty;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}trailer\n<< /Size 13 {link}>>\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 /Root 1 0 R /Prev {named} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, own, runAt, older, unnamedAt, oldest, newest);
    }

    /// <summary>
    /// A one-page document saved three times, whose oldest section is cross-reference stream 7, at <c>Oldest</c>, its
    /// header written <paramref name="header"/>, which indexes objects 1 to 3 and object 8: its dictionary opens on 120
    /// spaces — or, where <paramref name="padding"/> is <c>"a string"</c>, on as many bytes of a <c>/Pad</c> string —
    /// before its <c>/Type</c>, followed by what <paramref name="type"/> writes — a name, a value that is no name, or a name
    /// then <c>/Type</c> and another, the key given twice —, its first byte <c>TypeAt</c> bytes past the stream's header,
    /// so that a trailer's window of <c>TypeAt + k</c> bytes holds the first <c>k</c> bytes from that first byte; and it
    /// names stream 11 through <c>/Prev</c> where <paramref name="oldestNamesOwn"/> says so, and nothing otherwise. Where
    /// <paramref name="data"/> is false, no stream data follows that dictionary, and object 7 is the dictionary alone.
    /// Object 8, right before it, a dictionary of <c>/Type /XObject</c>, opens on the same padding, its <c>/Type</c>'s value
    /// as far past its header. Where <paramref name="near"/> is <c>"nothing"</c>, stream 7, which then gives
    /// <c>/Root</c> and no <c>/Prev</c>, is the file's one section, which <c>startxref</c> names, at <c>Newest</c>, and
    /// nothing else follows it: <c>Stream</c>, <c>Own</c> and <c>Near</c> are -1. Otherwise a long comment follows stream
    /// 7, then object 4, <c>(four)</c>, and cross-reference stream 6, of <c>/Type /XRef</c>, at <c>Stream</c>, which
    /// indexes object 4 and itself and names stream 7 through <c>/Prev</c> — or, where <paramref name="near"/> is
    /// <c>"a table"</c>, gives no <c>/Prev</c>, and a classic table past a comment, which indexes object 9,
    /// <c>(nine)</c>, names stream 7 through <c>/Prev</c> in its place —. Objects 5, <c>(five)</c>, and 10,
    /// <c>(ten)</c>, follow, then stream 11, of <c>/Type /XRef</c>, at <c>Own</c>, which indexes object 10 and gives no
    /// <c>/Prev</c>, and, past a comment, the newest table, at <c>Newest</c>, which indexes objects 1 to 3, 5 and 11, and
    /// names stream 6 through <c>/XRefStm</c> and through <c>/Prev</c> the place 5 bytes before stream 11 — 4 where a table
    /// is near —: a search near that place passes stream 11 over as possibly that table's own, and takes what lies 140 to
    /// 180 bytes before it, stream 6 or the table, at <c>Near</c>.
    /// </summary>
    public static (byte[] File, int TypeAt, long Oldest, long Stream, long Own, long Near, long Newest) PassingOverAStreamAnOlderStreamWithAPaddedTypeNames(
        string near, bool oldestNamesOwn, string type = "/XRef", string padding = "spaces", bool data = true, string header = "7 0 obj")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var pad = padding == "a string" ? " /Pad (" + new string('p', 111) + ") " : new string(' ', 120);
        var eight = file.Object(8, "<<" + pad + "/Type /XObject >>");
        var oldest = file.Position;
        var oldestRows = StreamRows((1, catalog, 0), (1, pages, 0), (1, page, 0), (1, eight, 0));
        var head = header + "\n<<" + pad + "/Type ";

        // Stream 7's /Prev, written in ten digits, names stream 11, whose place is known once it is written: a stand-in of
        // ten characters is replaced then.
        var link = oldestNamesOwn ? "/Prev @@@@OWN@@@ " : string.Empty;
        var body = data ? Invariant($"\nstream\n{oldestRows}\nendstream") : string.Empty;

        if (near == "nothing")
        {
            file.Raw(head + Invariant($"{type} /Size 9 /W [1 4 2] /Index [1 3 8 1] /Root 1 0 R /Length {oldestRows.Length} >>{body}\nendobj\n"));
            file.Raw(Invariant($"startxref\n{oldest}\n%%EOF\n"));
            return (file.Bytes, head.Length, oldest, -1, -1, -1, oldest);
        }

        file.Raw(head + Invariant($"{type} /Size 9 /W [1 4 2] /Index [1 3 8 1] {link}/Length {oldestRows.Length} >>{body}\nendobj\n"));
        file.Raw("%" + new string('=', 1300) + "\n");
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        var streamLink = near == "a table" ? string.Empty : Invariant($"/Prev {oldest} ");
        file.Object(6, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 6 1] /Root 1 0 R {streamLink}/Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var taken = stream;

        if (near == "a table")
        {
            file.Raw("%" + new string('=', 900) + "\n");
            var nine = file.Object(9, "(nine)");
            taken = file.Position;
            file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n9 1\n{Row(nine)}trailer\n<< /Size 12 /Root 1 0 R /Prev {oldest} >>\n"));
        }

        var five = file.Object(5, "(five)");
        var ten = file.Object(10, "(ten)");
        var own = file.Position;
        var ownRows = StreamRows((1, ten, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [10 1] /Root 1 0 R /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        file.Raw("%" + new string('=', 700) + "\n");
        var newest = file.Position;
        var named = own - (near == "a table" ? 4 : 5);
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}11 1\n{Row(own)}trailer\n<< /Size 12 /Root 1 0 R /Prev {named} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("@@@@OWN@@@", Invariant($"{own:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), head.Length, oldest, stream, own, taken, newest);
    }

    /// <summary>
    /// A one-page document saved three times. Objects 4, <c>(four)</c>, and 5, <c>(five)</c>, follow the first three, then
    /// two cross-reference streams of <c>/Type /XRef</c> that index object 4 and themselves and give no <c>/Prev</c>: stream
    /// 11, at <c>Stream</c>, and stream 12, at <c>Own</c>, right after it, which a comment of dashes follows. The table past
    /// the comment, at <c>Older</c>, indexes objects 1 to 3, and names through <c>/Prev</c> the oldest table, at
    /// <c>Oldest</c>, which indexes object 5 and names nothing, and through <c>/XRefStm</c> cross-reference stream 9, at
    /// <c>Nine</c>, past the oldest table and a comment of 600 equals signs: stream 9, its header written
    /// <paramref name="header"/>, indexes object 4 and itself, gives no <c>/Prev</c>, and its dictionary opens on 120
    /// spaces before its <c>/Type</c>, which gives <paramref name="type"/>, the value's first byte <c>TypeAt</c> bytes past
    /// the stream's header, so that a trailer's window of <c>TypeAt + k</c> bytes holds the first <c>k</c> bytes from that
    /// first byte. The newest table, at <c>Newest</c>, indexes nothing, and names through <c>/XRefStm</c> stream 11 and
    /// through <c>/Prev</c> the place 200 bytes past the start of stream 12, at <c>Named</c>, inside the comment, whose
    /// dashes run on from there to the end of its line, 240 bytes before the table past it: a search near that place
    /// passes stream 12 over as possibly the newest table's own, and takes the table past the comment, and no link names
    /// stream 12.
    /// </summary>
    public static (byte[] File, int TypeAt, long Stream, long Own, long Named, long Older, long Oldest, long Nine, long Newest) PassingOverAStreamAnOlderTableNamesBesideAPaddedStreamItsXRefStmNames(
        string type = "/XRef", string header = "9 0 obj")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var five = file.Object(5, "(five)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [4 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var own = file.Position;
        var ownRows = StreamRows((1, four, 0), (1, own, 0));
        file.Object(12, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [4 1 12 1] /Length {ownRows.Length} >>\nstream\n{ownRows}\nendstream"));
        var named = own + 200;
        file.Raw("%" + new string('-', (int)(named + 240 - file.Position - 2)) + "\n");

        // The older table's /Prev and /XRefStm, written in ten digits, name what follows it, whose places are known once it
        // is written: stand-ins of ten characters are replaced then.
        var older = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}trailer\n<< /Size 13 /Root 1 0 R /Prev @@@@OLD@@@ /XRefStm @@@@NIN@@@ >>\n"));
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{Row(five)}trailer\n<< /Size 13 >>\n"));
        file.Raw("%" + new string('=', 600) + "\n");
        var nine = file.Position;
        var nineRows = StreamRows((1, four, 0), (1, nine, 0));
        var head = header + "\n<<" + new string(' ', 120) + "/Type ";
        file.Raw(head + Invariant($"{type} /Size 13 /W [1 4 2] /Index [4 1 9 1] /Length {nineRows.Length} >>\nstream\n{nineRows}\nendstream\nendobj\n"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 13 /Root 1 0 R /Prev {named} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes)
            .Replace("@@@@OLD@@@", Invariant($"{oldest:D10}"), StringComparison.Ordinal)
            .Replace("@@@@NIN@@@", Invariant($"{nine:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), head.Length, stream, own, named, older, oldest, nine, newest);
    }

    /// <summary>
    /// A one-page document saved twice, whose middle table's <c>/Prev</c> names what the newest table's <c>/Prev</c> named
    /// and found moved: object 12, <c>4</c>, and object 5, <c>(five)</c>, lie before cross-reference stream 9, of
    /// <c>/Type /XRef</c>, at <c>Stream</c>, which indexes object 5; object 8, a string, lies 150 bytes past it, and
    /// object 4, at <c>Four</c>, right after it — <paramref name="inWhiteSpace"/>, 6 spaces before it —, a stream of
    /// <paramref name="type"/> — written whole, a space after it, or nothing — whose <c>/W</c> gives its second width as the
    /// reference <c>12 0 R</c>, which only the middle table places, and whose one row places nothing. The middle table, at
    /// <c>Table</c>, right after object 4, indexes objects 1 to 3 and object 12, and names object 4 through <c>/Prev</c> and,
    /// through <c>/XRefStm</c>, at <c>Named</c>, the place 25 bytes into object 8, inside its string — or the first of the 6
    /// spaces before object 4 —, nearer object 4 than the stream. The newest table, past a long comment, at <c>Newest</c>,
    /// indexes object 6, <c>(six)</c>, and names object 4 through <c>/Prev</c>, where nothing places object 12 yet: object 4
    /// reads as no section there, and the middle table is the nearest one.
    /// </summary>
    public static (byte[] File, long Stream, long Named, long Four, long Table, long Newest) PrevLoopingBesideTheTablesStream(
        string type, bool inWhiteSpace)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(five)");
        var twelve = file.Object(12, "4");
        file.Raw("%" + new string('-', 900) + "\n");
        var stream = file.Position;
        var rows = StreamRows((1, five, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [5 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(new string(' ', 150));
        var eight = file.Object(8, "(" + new string('y', 30) + ")");
        var named = eight + 25;

        if (inWhiteSpace)
        {
            named = file.Position;
            file.Raw("      ");
        }

        var four = file.Object(4, Invariant($"<< {type}/Size 13 /W [1 12 0 R 2] /Index [6 1] /Length 7 >>\nstream\n{StreamRows((0, 0, 0))}\nendstream"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}12 1\n{Row(twelve)}trailer\n<< /Size 13 /Root 1 0 R /Prev {four} /XRefStm {named} >>\nstartxref\n{table}\n%%EOF\n"));
        file.Raw("%" + new string('-', 900) + "\n");
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 13 /Root 1 0 R /Prev {four} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, stream, named, four, table, newest);
    }

    /// <summary>
    /// The document <see cref="NamingAnObjectBesideTheStream"/> writes, with object 4 written as a stream that gives no type,
    /// whose <c>/W</c> gives its second width as the reference <c>12 0 R</c>, the <c>/Size</c> 10, the <c>/Length</c> 6 and
    /// <paramref name="filter"/>, nothing when empty, and whose <c>stream</c> keyword ends <paramref name="keywordEnd"/> bytes
    /// past its header, a <c>/Pad</c> string making up the length, followed by <paramref name="after"/> and 6 bytes of data;
    /// the newest table also indexes object 12, <c>4</c> after a comment of 3,000 dashes, which
    /// <see cref="Documents.PdfReaderLimits.MaxObjectLength"/> lowered below that cuts before its value. Object 4 lies at
    /// <c>Four</c>, the place the <c>/XRefStm</c> names at <c>Named</c>.
    /// </summary>
    public static (byte[] File, long Four, long Named) NamingAStreamWhoseKeywordEndsAt(int keywordEnd, string after, string filter = "")
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldSeven = file.Object(7, "(old seven)");
        var five = file.Object(5, "(five)");
        var newSeven = file.Object(7, "(new seven)");
        file.Raw("%" + new string('-', 1200) + "\n");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}7 1\n{Row(oldSeven)}trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, newSeven, 0));
        file.Object(9, Invariant($"<< /Type /XRef /Size 13 /W [1 4 2] /Index [5 1 7 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(new string(' ', (int)(stream + 400 - file.Position)));
        var eight = file.Object(8, "(" + new string('x', 20) + ")");
        var head = "4 0 obj\n<< /W [1 12 0 R 2] /Size 10 /Length 6 " + filter + "/Pad (";
        const string Tail = ") >>\nstream";
        var four = file.Position;
        file.Raw(head + new string('-', keywordEnd - head.Length - Tail.Length) + Tail + after + new string('\u0001', 6) + "\nendstream\nendobj\n");
        file.Raw("%" + new string('-', 1200) + "\n");
        var six = file.Object(6, "(six)");
        var twelve = file.Object(12, "%" + new string('-', 3000) + "\n4");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}12 1\n{Row(twelve)}trailer\n<< /Size 13 /Root 1 0 R /Prev {four} /XRefStm {eight + 20} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, four, eight + 20);
    }

    /// <summary>
    /// A one-page document saved twice whose cross-reference stream 11, at <c>Stream</c>, writes its header with a run of
    /// <paramref name="signs"/> <c>+</c> before <c>11 0 obj</c>. The oldest table, at <c>Oldest</c>, indexes the catalog,
    /// the page tree, the page and object 5, and names through <c>/XRefStm</c> the end of line before the stream's header;
    /// stream 11 indexes object 4 and itself and names the oldest table through <c>/Prev</c>. The newest table indexes
    /// object 6 and names the stream's first sign through <c>/XRefStm</c> and, through <c>/Prev</c>, the sign
    /// <paramref name="into"/> bytes on, from which the chain reads the stream again.
    /// </summary>
    public static (byte[] File, long Stream, long Oldest) NamingAStreamReadAgainFromALongRunOfSigns(int signs, int into)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var five = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(five)}trailer\n<< /Size 12 /Root 1 0 R /XRefStm SSSSSSSSSS >>\nstartxref\n{oldest}\n%%EOF\n"));
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Raw(Invariant($"{new string('+', signs)}11 0 obj\n<< /Type /XRef /Size 12 /W [1 4 2] /Index [4 1 11 1] /Root 1 0 R /Prev {oldest} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var six = file.Object(6, "(six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{Row(six)}trailer\n<< /Size 12 /Root 1 0 R /XRefStm {stream} /Prev {stream + into} >>\nstartxref\n{newest}\n%%EOF\n"));
        var text = Encoding.Latin1.GetString(file.Bytes).Replace("SSSSSSSSSS", Invariant($"{stream - 1:D10}"), StringComparison.Ordinal);
        return (Encoding.Latin1.GetBytes(text), stream, oldest);
    }

    /// <summary>
    /// A one-page document saved three times whose first update's cross-reference stream 10, at <c>Older</c>, is glued to
    /// the end-of-file marker before it, <c>%%EOF10 0 obj</c>. The oldest table, at <c>Oldest</c>, indexes the catalog, the
    /// page tree, the page and object 5; stream 10 indexes object 4 and itself and names the oldest table through
    /// <c>/Prev</c>. A table at <c>Previous</c> indexes nothing, gives no <c>/Prev</c>, and names through <c>/XRefStm</c>
    /// the <c>F</c> of the marker, the byte before the stream's header. Stream 11 indexes object 5 again and itself; the
    /// newest table, at <c>Newest</c>, names stream 11 through <c>/XRefStm</c> and, through <c>/Prev</c>, the place 12 bytes
    /// into stream 10's object.
    /// </summary>
    public static (byte[] File, long Oldest, long Older, long Previous, long Newest) NamingTheEndOfFileMarkerGluedToAStream()
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}5 1\n{Row(oldFive)}trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var four = file.Object(4, "(four)");
        file.Raw("%%EOF");
        var older = file.Position;
        var olderRows = StreamRows((1, four, 0), (1, older, 0));
        file.Object(10, Invariant($"<< /Type /XRef /Size 11 /W [1 4 2] /Index [4 1 10 1] /Prev {oldest} /Length {olderRows.Length} >>\nstream\n{olderRows}\nendstream"));
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 11 /Root 1 0 R /XRefStm {older - 1} >>\nstartxref\n{previous}\n%%EOF\n"));
        var five = file.Object(5, "(new five)");
        var stream = file.Position;
        var rows = StreamRows((1, five, 0), (1, stream, 0));
        file.Object(11, Invariant($"<< /Type /XRef /Size 12 /W [1 4 2] /Index [5 1 11 1] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {older + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, oldest, older, previous, newest);
    }

    /// <summary>
    /// A one-page document saved twice: the first table, at <c>Table</c>, gives the page's row, object 3, or none, as
    /// <paramref name="rowed"/> says — then <paramref name="lost"/>, where it is given, as the row of object 4 —, and its
    /// trailer keyword is followed by an array; the newest, at <c>Newest</c>, indexes the catalog and the page tree, and names
    /// the first table through <c>/XRefStm</c>, and through <c>/Prev</c> <paramref name="into"/> bytes into its <c>xref</c>
    /// keyword.
    /// </summary>
    public static (byte[] File, long Table, long Newest) NamingATableThatLosesItsTrailerAndPrevFallingInsideItsKeyword(
        bool rowed, int into, string lost = "")
    {
        var file = new HandWrittenFile();
        var (catalog, pages, page) = Page(file);
        var table = file.Position;
        var rows = lost.Length > 0 ? "3 2\n" + Row(page) + lost : rowed ? "3 1\n" + Row(page) : string.Empty;
        file.Raw("xref\n" + rows + "trailer\n[ /Size 4 ]\n");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}trailer\n<< /Size 4 /Root 1 0 R /XRefStm {table} /Prev {table + into} >>\nstartxref\n{newest}\n%%EOF\n"));
        return (file.Bytes, table, newest);
    }

    /// <summary>
    /// A one-page document saved once in a hybrid file: object 4, <c>(four)</c>, which only cross-reference stream 5, at
    /// <c>Stream</c>, indexes, with the stream itself; then the classic table, at <c>Table</c>, which <c>startxref</c> names,
    /// of a subsection <c>0 <paramref name="count"/></c> giving the rows of objects 0 to 3, then <paramref name="after"/>, then
    /// <paramref name="keyword"/> before the trailer, which gives <c>/Root</c> and names the stream through <c>/XRefStm</c>.
    /// </summary>
    public static (byte[] File, long Table) TableOverItsOwnStream(int count, string after, string keyword)
    {
        var file = new HandWrittenFile(version: "1.5");
        var (catalog, pages, page) = Page(file);
        var four = file.Object(4, "(four)");
        var stream = file.Position;
        var rows = StreamRows((1, four, 0), (1, stream, 0));
        file.Object(5, Invariant($"<< /Type /XRef /Size 6 /W [1 4 2] /Index [4 2] /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 {count}\n0000000000 65535 f \n{Row(catalog)}{Row(pages)}{Row(page)}{after}{keyword}<< /Size 6 /Root 1 0 R /XRefStm {stream} >>\nstartxref\n{table}\n%%EOF\n"));
        return (file.Bytes, table);
    }

    /// <summary>Writes the catalog, the page tree and its page, objects 1 to 3, and gives where each starts.</summary>
    private static (long Catalog, long Pages, long Page) Page(HandWrittenFile file) => (
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"));

    /// <summary>Writes a classic table's row placing an object in use at <paramref name="offset"/>.</summary>
    private static string Row(long offset) => Invariant($"{offset:D10} 00000 n \n");

    /// <summary>Compresses <paramref name="text"/>, one byte to a character, into Flate data, one byte to a character.</summary>
    private static string Deflate(string text)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(Encoding.Latin1.GetBytes(text));
        }

        return Encoding.Latin1.GetString(output.ToArray());
    }

    /// <summary>Writes cross-reference stream rows in fields of 1, 4 and 2 bytes, one byte to a character.</summary>
    private static string StreamRows(params (int Type, long Field2, int Field3)[] rows)
    {
        var data = new StringBuilder();

        foreach (var (type, field2, field3) in rows)
        {
            data.Append((char)type)
                .Append((char)((field2 >> 24) & 0xFF)).Append((char)((field2 >> 16) & 0xFF))
                .Append((char)((field2 >> 8) & 0xFF)).Append((char)(field2 & 0xFF))
                .Append((char)((field3 >> 8) & 0xFF)).Append((char)(field3 & 0xFF));
        }

        return data.ToString();
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
