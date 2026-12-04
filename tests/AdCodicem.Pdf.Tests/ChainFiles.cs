using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Files whose cross-reference chain refers to objects for what it needs to read itself — a cross-reference stream's
/// dictionary written with references, an indirect <c>/Length</c>, a <c>/Prev</c> or an <c>/XRefStm</c> written as a
/// reference —, which the reader reads without loading anything while the chain is read (#182).
/// </summary>
/// <remarks>
/// Rows of 7 bytes that spell <c>endstream</c> or an object header after an end-of-line — 10 bytes or more — always
/// hold a row's type byte, a letter or the end-of-line, of a type past 2: each such row reads as a reference to the
/// null object, its number indexed as a free one's is, and its section is reported once for the rows of reserved types
/// it gives (<see cref="Diagnostics.PdfDiagnosticCodes.XRefEntryReserved"/>, #221) wherever the chain reads them. A
/// file said valid below that holds such rows is valid but for them: ISO 32000-1 defines no type past 2, and reads one
/// as the null object.
/// </remarks>
internal static class ChainFiles
{
    /// <summary>The keys <see cref="UnderAnUpdate"/> writes as references, one shape each.</summary>
    public static readonly TheoryData<string> Keys =
        ["Type", "W", "W element", "Index", "Index element", "Size", "Filter", "DecodeParms", "Columns", "Length"];

    /// <summary>
    /// A file of two revisions. The first holds the catalog, the page tree and the page, objects 1 to 3, object 5, and
    /// cross-reference stream 7, which indexes objects 0 to 7 in rows of 7 bytes and writes <paramref name="key"/> as a
    /// reference to object 5, which holds the value. The second is a classic table that indexes object 5 again — where it
    /// is when <paramref name="placed"/>, at offset 99999, outside the file, otherwise — and names stream 7 through
    /// <c>/Prev</c>. Object 5's value is followed by <paramref name="padding"/> spaces. With <paramref name="reals"/>, the
    /// stream's <c>/Length</c> and the integers object 5 holds are written as reals with no fractional part. With
    /// <paramref name="prev"/>, the stream gives it as its <c>/Prev</c>, <c>{self}</c> standing for the stream's offset.
    /// </summary>
    public static byte[] UnderAnUpdate(
        string key, bool placed, string version = "1.5", int padding = 0, bool reals = false, string? prev = null)
    {
        var (entries, five, rows) = key switch
        {
            "Type" => ("/Type 5 0 R /Size 8 /W [1 4 2] /Length {length}", "/XRef", Rows.Raw),
            "W" => ("/Type /XRef /Size 8 /W 5 0 R /Length {length}", "[1 4 2]", Rows.Raw),
            "W element" => ("/Type /XRef /Size 8 /W [1 5 0 R 2] /Length {length}", "4", Rows.Raw),
            "Index" => ("/Type /XRef /Size 8 /W [1 4 2] /Index 5 0 R /Length {length}", "[0 8]", Rows.Raw),
            "Index element" => ("/Type /XRef /Size 8 /W [1 4 2] /Index [0 5 0 R] /Length {length}", "8", Rows.Raw),
            "Size" => ("/Type /XRef /Size 5 0 R /W [1 4 2] /Length {length}", "8", Rows.Raw),
            "Filter" => ("/Type /XRef /Size 8 /W [1 4 2] /Filter 5 0 R /Length {length}", "/FlateDecode", Rows.Flate),
            "DecodeParms" => (
                "/Type /XRef /Size 8 /W [1 4 2] /Filter /FlateDecode /DecodeParms 5 0 R /Length {length}",
                "<< /Predictor 12 /Columns 7 >>",
                Rows.PngFlate),
            "Columns" => (
                "/Type /XRef /Size 8 /W [1 4 2] /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 5 0 R >> /Length {length}",
                "7",
                Rows.PngFlate),
            "Length" => ("/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R", "56", Rows.Raw),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "No such shape."),
        };

        if (reals)
        {
            entries = entries.Replace("/Length {length}", "/Length {length}.0", StringComparison.Ordinal);
            five = five.Replace("/Predictor 12 /Columns 7", "/Predictor 12.0 /Columns 7.0", StringComparison.Ordinal);
        }

        entries += prev is null ? string.Empty : " /Prev " + prev;
        return UnderAnUpdate(entries, five + new string(' ', padding), rows != Rows.Raw, rows == Rows.PngFlate, placed, version: version);
    }

    /// <summary>
    /// A file as the other <see cref="UnderAnUpdate(string, bool, string, int, bool, string)"/> writes it: stream 7's
    /// dictionary holds <paramref name="entries"/>, <c>{length}</c> standing for its data's length and <c>{self}</c> for its
    /// offset, and object 5 holds <paramref name="five"/>. Object 6, when <paramref name="six"/> gives it, is indexed by
    /// stream 7 alone; the objects of <paramref name="placedToo"/> by the newer table alone.
    /// </summary>
    public static byte[] UnderAnUpdate(
        string entries,
        string five,
        bool compressed,
        bool predicted,
        bool placed,
        string? six = null,
        IReadOnlyDictionary<int, string>? placedToo = null,
        string version = "1.5")
    {
        using var file = new Writer(version);
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(5, five);

        if (six is not null)
        {
            file.Object(6, six);
        }

        foreach (var (number, body) in placedToo ?? new Dictionary<int, string>())
        {
            file.Object(number, body);
        }

        var stream = file.Position;
        var data = Encode(
            [
                (0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (0, 0, 0),
                (1, file.OffsetOf(5), 0), six is null ? (0, 0, 0) : (1, file.OffsetOf(6), 0), (1, stream, 0),
            ],
            predicted ? Rows.PngFlate : compressed ? Rows.Flate : Rows.Raw);
        file.Stream(
            7,
            entries
                .Replace("{length}", data.Length.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("{self}", stream.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) + " /Root 1 0 R",
            data);
        var xref = file.Position;
        var rows = new StringBuilder(string.Create(
            CultureInfo.InvariantCulture, $"xref\n0 1\n0000000000 65535 f\r\n5 1\n{(placed ? file.OffsetOf(5) : 99999):D10} 00000 n\r\n"));
        var size = 8;

        foreach (var number in (placedToo ?? new Dictionary<int, string>()).Keys)
        {
            rows.Append(CultureInfo.InvariantCulture, $"{number} 1\n{file.OffsetOf(number):D10} 00000 n\r\n");
            size = Math.Max(size, number + 1);
        }

        file.Text(rows.ToString());
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"trailer\n<< /Size {size} /Root 1 0 R /Prev {stream} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of one cross-reference stream, object 5, whose <c>/Length</c> names an object which only that stream
    /// indexes — object 4, or with <paramref name="lengthLast"/> the one its last row places, object 4 then free —: valid,
    /// since ISO 32000-1 lets a stream's <c>/Length</c> be indirect, and 7.5.8.2 does not except a cross-reference stream's.
    /// The length gives the data's length, plus <paramref name="lengthOff"/>. After the rows of objects 0 to 5 come
    /// <paramref name="padding"/> free rows; with <paramref name="endingInCarriageReturn"/>, a row that gives the next
    /// object free with generation 13, so that it ends in a carriage return; then, with <paramref name="spellingEndStream"/>,
    /// two rows of reserved types that spell <c>endstream</c> after an end-of-line, or with
    /// <paramref name="spellingHeader"/> an object header. The rows are compressed when <paramref name="compressed"/>, the
    /// data loses its last <paramref name="dropped"/> bytes, and it ends with <paramref name="endOfLine"/> before its
    /// <c>endstream</c>, which its <c>endobj</c> and the <c>startxref</c> follow. The object that holds the length holds
    /// <paramref name="lengthPadding"/> spaces before it, and <paramref name="lengthTail"/> after it. With
    /// <paramref name="direct"/>, the <c>/Length</c> is written direct, as wide as the reference it stands for: every offset
    /// is the file's whose <c>/Length</c> is indirect. <paramref name="after"/> is written between the stream's object and
    /// the <c>startxref</c>, and <paramref name="tail"/> after the rows, in the data, as no row. <paramref name="filters"/>,
    /// when given, is the stream's <c>/Filter</c>, whatever <paramref name="compressed"/> says of the data, and
    /// <paramref name="encode"/>, when given, encodes the rows as they are written in their place.
    /// </summary>
    public static byte[] AloneWithIndirectLength(
        int lengthOff = 0,
        bool spellingEndStream = false,
        bool compressed = false,
        bool endingInCarriageReturn = false,
        string endOfLine = "\n",
        int padding = 0,
        bool lengthLast = false,
        bool spellingHeader = false,
        int dropped = 0,
        int lengthPadding = 0,
        bool direct = false,
        int lengthTail = 0,
        string after = "",
        string tail = "",
        string? filters = null,
        Func<byte[], byte[]>? encode = null)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var spelled = spellingEndStream ? "\nendstream\0\0\0\0"u8.ToArray() : spellingHeader ? "\n1 0 obj\0\0\0\0\0\0"u8.ToArray() : [];
        var size = 6 + padding + (endingInCarriageReturn ? 1 : 0) + (spelled.Length / 7) + (lengthLast ? 1 : 0);
        var lengthNumber = lengthLast ? size - 1 : 4;
        var encoding = compressed ? Rows.Flate : Rows.Raw;

        // Uncompressed rows, or stored in blocks of their own, take as many bytes whatever they hold.
        var length = Data(0, 0).Length + lengthOff;
        file.Object(lengthNumber, new string(' ', lengthPadding) + length.ToString(CultureInfo.InvariantCulture) + new string(' ', lengthTail));
        var stream = file.Position;
        var filter = filters is not null ? " /Filter " + filters : compressed ? " /Filter /FlateDecode" : string.Empty;
        var reference = string.Create(CultureInfo.InvariantCulture, $"{lengthNumber} 0 R");
        var written = direct ? length.ToString(CultureInfo.InvariantCulture).PadRight(reference.Length) : reference;
        file.Stream(
            5,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {size} /W [1 4 2]{filter} /Root 1 0 R /Length {written}"),
            Data(file.OffsetOf(lengthNumber), stream),
            endOfLine);
        file.Text(after);
        file.StartXRef(stream);
        return file.ToArray();

        byte[] Data(long lengthAt, long streamAt)
        {
            var rows = new List<(int Type, long Second, int Third)>
            {
                (0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0),
                lengthLast ? (0, 0, 0) : (1, lengthAt, 0), (1, streamAt, 0),
            };

            rows.AddRange(Enumerable.Repeat((0, 0L, 0), padding));

            if (endingInCarriageReturn)
            {
                rows.Add((0, 0, 13));
            }

            // Types 10 and 101 or 106, reserved: the rows read as references to the null object, and their bytes read
            // "\nendstream", or "\n1 0 obj". The length's row past them is written as they are, uncompressed.
            var data = new List<byte>(encode is null ? Encode([.. rows], encoding) : encode(Encode([.. rows], Rows.Raw)));
            data.AddRange(spelled);

            if (lengthLast)
            {
                data.AddRange(Encode([(1, lengthAt, 0)], Rows.Raw));
            }

            data.RemoveRange(data.Count - dropped, dropped);
            data.AddRange(Encoding.Latin1.GetBytes(tail));
            return [.. data];
        }
    }

    /// <summary>
    /// A file of one cross-reference stream, object 5, whose <c>/Length</c> names object 4, which only that stream indexes,
    /// in a row before two rows of reserved types that spell <c>endstream</c> after an end-of-line; the page's row comes
    /// after them. With <paramref name="reservedRowFirst"/>, the <c>/Index</c> numbers object 4 twice: first in a row of a
    /// reserved type, which ISO 32000-1 reads as a reference to the null object and which stands, though its fields give
    /// object 4's offset and generation, then in the row that places it. With <paramref name="stored"/>, the data is
    /// compressed in stored blocks, which show the rows as written, <paramref name="layers"/> times over, each layer a
    /// Flate filter. The file is valid.
    /// </summary>
    public static byte[] AloneWithIndirectLengthBeforeSpelledRows(bool reservedRowFirst, bool stored = false, int layers = 1)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long four, long stream)
        {
            // The row of a reserved type keeps the fields of the one that places object 4: they place nothing.
            (int, long, int)[] reserved = reservedRowFirst ? [(3, four, 0)] : [];
            var data = new List<byte>(Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), .. reserved, (1, four, 0), (1, stream, 0)], Rows.Raw));
            data.AddRange("\nendstream\0\0\0\0"u8.ToArray());
            data.AddRange(Encode([(1, file.OffsetOf(3), 0)], Rows.Raw));
            byte[] bytes = [.. data];

            for (var layer = 0; stored && layer < layers; layer++)
            {
                bytes = Compress(bytes);
            }

            return bytes;
        }

        file.Object(4, Data(0, 0).Length.ToString(CultureInfo.InvariantCulture));
        var stream = file.Position;
        var index = reservedRowFirst ? "0 3 4 1 4 2 6 2 3 1" : "0 3 4 2 6 2 3 1";
        var filter = stored ? " /Filter [" + string.Join(' ', Enumerable.Repeat("/FlateDecode", layers)) + "]" : string.Empty;
        file.Stream(5, $"/Type /XRef /Size 8 /W [1 4 2] /Index [{index}]{filter} /Root 1 0 R /Length 4 0 R", Data(file.OffsetOf(4), stream));
        file.StartXRef(stream);
        return file.ToArray();
    }

    /// <summary>
    /// A file of one cross-reference stream, object 5, whose rows have no type field — <c>/W [0 4 2]</c>, every row of type 1
    /// —, whose <c>/Length</c> names object 4, which only that stream indexes, and whose rows of objects 6 and 7 spell
    /// <c>endstream</c> after an end-of-line, before the page's row. The file is valid.
    /// </summary>
    public static byte[] AloneWithIndirectLengthAndNoTypeField()
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(4, "42");
        var stream = file.Position;
        var data = new List<byte>();

        foreach (var offset in new[] { file.OffsetOf(1), file.OffsetOf(2), file.OffsetOf(4), stream })
        {
            data.AddRange([(byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 0]);
        }

        data.AddRange("\nendstream\0\0"u8.ToArray());
        var page = file.OffsetOf(3);
        data.AddRange([(byte)(page >> 24), (byte)(page >> 16), (byte)(page >> 8), (byte)page, 0, 0]);
        file.Stream(5, "/Type /XRef /Size 8 /W [0 4 2] /Index [1 2 4 2 6 2 3 1] /Root 1 0 R /Length 4 0 R", [.. data]);
        file.StartXRef(stream);
        return file.ToArray();
    }

    /// <summary>
    /// A file of two sections: a classic table that indexes the catalog, the page tree, the page and object 4, then
    /// cross-reference stream 5, whose <c>/Prev</c> names the table and whose <c>/Length</c> is <paramref name="length"/>.
    /// The stream's one row, one byte wide under <c>/W [0 1 0]</c>, places the catalog where it is, at offset 65, the
    /// letter <c>A</c>; its data then spells <c>endstream</c> after an end-of-line, before its own: the chain, which reads
    /// it before object 4, takes one byte of data. Object 4 holds the whole data's length, 13.
    /// </summary>
    public static byte[] OneByteRowBeforeASpelledEndStream(string length)
    {
        using var file = new Writer("1.5");
        file.Text("%" + new string('-', 54) + "\n");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        byte[] data = [(byte)file.OffsetOf(1), .. "\nendstream\0\0"u8];
        file.Object(4, data.Length.ToString(CultureInfo.InvariantCulture));
        var table = file.Position;
        var rows = new StringBuilder("xref\n0 5\n0000000000 65535 f\r\n");

        for (var number = 1; number <= 4; number++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"{file.OffsetOf(number):D10} 00000 n\r\n");
        }

        file.Text(rows + "trailer\n<< /Size 5 /Root 1 0 R >>\n");
        var stream = file.Position;
        file.Stream(
            5,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 6 /W [0 1 0] /Index [1 1] /Prev {table} /Root 1 0 R /Length {length}"),
            data);
        file.StartXRef(stream);
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions. The first writes object 8 as <c>(old)</c> and indexes it in cross-reference stream 7. The
    /// second writes it again as <c>(new)</c>, and indexes it in cross-reference stream 10, whose <c>/Length</c> names
    /// object 4, which only that stream indexes, and whose rows of objects 5 and 6, of reserved types, spell
    /// <c>endstream</c> after an end-of-line when <paramref name="spellingEndStream"/>. With
    /// <paramref name="olderIndirect"/>, stream 7's <c>/Length</c> names object 9, which only stream 7 indexes. Object 4 holds
    /// <paramref name="four"/>, in which <c>{length}</c> stands for the length. The file is valid. With
    /// <paramref name="nine"/>, the update writes object 9 again, holding it, and stream 10 indexes it there. A comment of
    /// <paramref name="gap"/> bytes, where one is given, sets the update that much further from stream 7: with none, stream
    /// 10 lies within 512 bytes of it.
    /// </summary>
    public static byte[] UpdateWithIndirectLength(
        bool spellingEndStream,
        bool olderIndirect = false,
        string four = "{length}",
        string? nine = null,
        int gap = 0)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(8, "(old)");
        var olderRows = olderIndirect ? 10 : 9;

        if (olderIndirect)
        {
            file.Object(9, (olderRows * 7).ToString(CultureInfo.InvariantCulture));
        }

        var first = file.Position;
        (int Type, long Second, int Third)[] older =
            [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (0, 0, 0), (0, 0, 0), (0, 0, 0), (1, first, 0), (1, file.OffsetOf(8), 0)];
        var rows = Encode(olderIndirect ? [.. older, (1, file.OffsetOf(9), 0)] : older, Rows.Raw);
        var olderLength = olderIndirect ? "9 0 R" : rows.Length.ToString(CultureInfo.InvariantCulture);
        file.Stream(7, string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {olderRows} /W [1 4 2] /Root 1 0 R /Length {olderLength}"), rows);
        file.StartXRef(first);

        if (gap > 0)
        {
            file.Text("%" + new string('x', gap - 2) + "\n");
        }

        file.Object(8, "(new)");

        if (nine is not null)
        {
            file.Object(9, nine);
        }

        var spelled = spellingEndStream ? "\nendstream\0\0\0\0"u8.ToArray() : Encode([(0, 0, 0), (0, 0, 0)], Rows.Raw);
        var after = nine is null ? 14 : 21;
        file.Object(4, four.Replace("{length}", (7 + spelled.Length + after).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        var second = file.Position;
        var data = new List<byte>(Encode([(1, file.OffsetOf(4), 0)], Rows.Raw));
        data.AddRange(spelled);
        data.AddRange(Encode(nine is null ? [(1, file.OffsetOf(8), 0), (1, second, 0)] : [(1, file.OffsetOf(8), 0), (1, file.OffsetOf(9), 0), (1, second, 0)], Rows.Raw));
        var index = nine is null ? "4 3 8 1 10 1" : "4 3 8 3";
        file.Stream(
            10,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 11 /W [1 4 2] /Index [{index}] /Root 1 0 R /Prev {first} /Length 4 0 R"),
            [.. data]);
        file.StartXRef(second);
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions. The first writes object 8 as <c>(old)</c> and indexes it in cross-reference stream 7, whose
    /// <c>/Length</c> names object 4, which only that stream indexes; its rows of objects 5 and 6, of reserved types, spell
    /// <c>endstream</c> after an end-of-line when <paramref name="spellingEndStream"/>. The second writes object 8 again as
    /// <c>(new)</c> and indexes it in cross-reference stream 9. The file is valid.
    /// </summary>
    public static byte[] OlderWithIndirectLength(bool spellingEndStream)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(8, "(old)");
        file.Object(4, "63");
        var first = file.Position;
        var data = new List<byte>(Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, file.OffsetOf(4), 0)], Rows.Raw));
        data.AddRange(spellingEndStream ? "\nendstream\0\0\0\0"u8.ToArray() : Encode([(0, 0, 0), (0, 0, 0)], Rows.Raw));
        data.AddRange(Encode([(1, first, 0), (1, file.OffsetOf(8), 0)], Rows.Raw));
        file.Stream(7, "/Type /XRef /Size 9 /W [1 4 2] /Root 1 0 R /Length 4 0 R", [.. data]);
        file.StartXRef(first);

        file.Object(8, "(new)");
        var second = file.Position;
        var rows = Encode([(1, file.OffsetOf(8), 0), (1, second, 0)], Rows.Raw);
        file.Stream(
            9,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 10 /W [1 4 2] /Index [8 2] /Root 1 0 R /Prev {first} /Length {rows.Length}"),
            rows);
        file.StartXRef(second);
        return file.ToArray();
    }

    /// <summary>
    /// A file of <paramref name="count"/> revisions, each a cross-reference stream whose <c>/Length</c> names an object only
    /// that stream indexes, written before it, and whose rows give that object, the stream, and
    /// <paramref name="padding"/> free objects after them; the first indexes the catalog, the page tree and the page as
    /// well. The file is valid.
    /// </summary>
    public static byte[] UpdatesWithIndirectLengths(int count, int padding)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var previous = -1L;

        for (var i = 0; i < count; i++)
        {
            var length = 4 + (i * (padding + 2));
            var rows = new List<(int Type, long Second, int Third)>();

            if (i == 0)
            {
                rows.AddRange([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0)]);
            }

            file.Object(length, ((rows.Count + padding + 2) * 7).ToString(CultureInfo.InvariantCulture));
            var stream = file.Position;
            rows.AddRange([(1, file.OffsetOf(length), 0), (1, stream, 0)]);
            rows.AddRange(Enumerable.Repeat((0, 0L, 0), padding));
            var index = i == 0 ? $"0 {length + padding + 2}" : $"{length} {padding + 2}";
            var prev = previous < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {previous}");
            file.Stream(
                length + 1,
                string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {length + padding + 2} /W [1 4 2] /Index [{index}] /Root 1 0 R{prev} /Length {length} 0 R"),
                Encode([.. rows], Rows.Raw));
            file.StartXRef(stream);
            previous = stream;
        }

        return file.ToArray();
    }

    /// <summary>
    /// A hybrid file: a classic table indexes the catalog, the page tree and object 6, which holds the offset of
    /// cross-reference stream 7; its trailer's <c>/XRefStm</c> is <paramref name="xrefStm"/>, in which <c>{offset}</c>
    /// stands for that offset. Only the stream indexes the page, object 3. Object 6's value comes after
    /// <paramref name="padding"/> spaces. With <paramref name="older"/>, an older revision writes object 3 as
    /// <c>(old three)</c>, indexed by an older table the hybrid table's <c>/Prev</c> names.
    /// </summary>
    public static byte[] HybridNamingItsStream(string xrefStm, int padding = 0, bool older = false)
    {
        using var file = new Writer("1.5");
        var prev = string.Empty;

        if (older)
        {
            file.Object(3, "(old three)");
            var oldest = file.Position;
            file.Text(string.Create(
                CultureInfo.InvariantCulture,
                $"xref\n0 1\n0000000000 65535 f\r\n3 1\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 4 >>\n"));
            prev = string.Create(CultureInfo.InvariantCulture, $" /Prev {oldest}");
        }

        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The stream's offset is written in object 6 with a fixed width, so that it can be known before the stream is.
        var six = file.Position;
        var streamAt = six + padding + "6 0 obj\n0000000000\nendobj\n".Length;
        file.Object(6, new string(' ', padding) + streamAt.ToString("D10", CultureInfo.InvariantCulture));
        var stream = file.Position;
        var data = Encode([(1, file.OffsetOf(3), 0)], Rows.Raw);
        file.Stream(7, string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 7 /W [1 4 2] /Index [3 1] /Length {data.Length}"), data);
        var xref = file.Position;
        var named = xrefStm.Replace("{offset}", stream.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 3\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n6 1\n{six:D10} 00000 n\r\ntrailer\n<< /Size 7 /Root 1 0 R /XRefStm {named}{prev} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of two classic tables: the first indexes the catalog, the page tree and the page; the second, an update,
    /// indexes object 4 and object 9, which holds the first table's offset, and names that table through
    /// <paramref name="prev"/>, in which <c>{offset}</c> stands for the offset. Object 9's value comes after
    /// <paramref name="padding"/> spaces; with <paramref name="real"/>, it is written as a real with no fractional part.
    /// </summary>
    public static byte[] UpdateNamingItsPrevious(string prev, int padding = 0, bool real = false)
    {
        using var file = new Writer("1.4");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var first = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{first}\n%%EOF\n"));
        file.Object(4, "(an update)");
        file.Object(9, new string(' ', padding) + first.ToString(CultureInfo.InvariantCulture) + (real ? ".0" : string.Empty));
        var second = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n4 1\n{file.OffsetOf(4):D10} 00000 n\r\n9 1\n{file.OffsetOf(9):D10} 00000 n\r\ntrailer\n<< /Size 10 /Root 1 0 R /Prev {prev.Replace("{offset}", first.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)} >>\nstartxref\n{second}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions. The first holds the catalog, the page tree and the page, and cross-reference stream 7, whose
    /// <c>/Length</c> names object 5, which holds the data's length after 3,000 spaces; or, when <paramref name="chained"/>,
    /// object 4, which holds <c>9 0 R</c>, object 9 holding the length so. Its rows of objects 8 and 9 — 10 and 11 when
    /// <paramref name="chained"/> —, of reserved types, spell <c>endstream</c> after an end-of-line, and the page's row
    /// comes after them. The second is a classic table that indexes object 5 — 9 when <paramref name="chained"/> — again,
    /// where it is, and names stream 7 through <c>/Prev</c>. The file is valid, unless <paramref name="lengthOff"/> is added
    /// to the length; <paramref name="padding"/> spaces come before it. With <paramref name="spelledFirst"/>, the rows that
    /// spell <c>endstream</c> come first: chained, stream 7's row of object 4 then lies past the data taken to that
    /// <c>endstream</c>, and the file is read whole only by rebuilding its index. With <paramref name="lengthFirst"/>, the
    /// spaces come after the length instead. Without <paramref name="spelling"/>, no row spells <c>endstream</c>; the page's
    /// row gives <paramref name="generation"/>, the data loses its last <paramref name="dropped"/> bytes, and it ends with
    /// <paramref name="endOfLine"/> before its <c>endstream</c>.
    /// </summary>
    public static byte[] UpdatePlacingAPaddedLength(
        bool chained,
        int padding = 3000,
        int lengthOff = 0,
        bool spelledFirst = false,
        bool lengthFirst = false,
        bool spelling = true,
        int generation = 0,
        int dropped = 0,
        string endOfLine = "\n")
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var lengthNumber = chained ? 9 : 5;
        var spelled = spelling ? "\nendstream\0\0\0\0"u8.ToArray() : [];
        var length = (6 * 7 + spelled.Length - dropped + lengthOff).ToString(CultureInfo.InvariantCulture);
        file.Object(lengthNumber, lengthFirst ? length + new string(' ', padding) : new string(' ', padding) + length);

        if (chained)
        {
            file.Object(4, "9 0 R");
        }

        var stream = file.Position;
        var rows = Encode(
            [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(chained ? 4 : 5), 0), (1, stream, 0)],
            Rows.Raw);
        var data = new List<byte>(spelledFirst ? spelled : rows);
        data.AddRange(spelledFirst ? rows : spelled);
        data.AddRange(Encode([(1, file.OffsetOf(3), generation)], Rows.Raw));
        data.RemoveRange(data.Count - dropped, dropped);
        var (spelledRows, lengthRow) = chained ? ("10 2", "4 1") : ("8 2", "5 1");
        var index = !spelling ? $"[0 3 {lengthRow} 7 1 3 1]" : spelledFirst ? $"[{spelledRows} 0 3 {lengthRow} 7 1 3 1]" : $"[0 3 {lengthRow} 7 1 {spelledRows} 3 1]";
        file.Stream(
            7,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {(chained ? 12 : 10)} /W [1 4 2] /Index {index} /Root 1 0 R /Length {(chained ? 4 : 5)} 0 R"),
            [.. data],
            endOfLine);
        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n{lengthNumber} 1\n{file.OffsetOf(lengthNumber):D10} 00000 n\r\ntrailer\n<< /Size {(chained ? 12 : 10)} /Root 1 0 R /Prev {stream} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions. The first holds the catalog, the page tree and the page, object 5, which holds the data's
    /// length, 210, after 1,014 spaces — a <c>MaxObjectLength</c> of 1,024 parts it after its 21 —, and cross-reference
    /// stream 7, whose <c>/Length</c> names object 5 and whose rows spell <c>endstream</c> after an end-of-line twice, 7 and
    /// 21 bytes in, before the rows of objects 1 to 3, 5 and 7 and <paramref name="free"/> free ones. With
    /// <paramref name="compressed"/>, the rows are compressed in a stored block, which shows them as written 7 bytes in: the
    /// data is 284 bytes with 29 free rows, which the same bound parts after its 28, where the second <c>endstream</c> is,
    /// and 221 with 20, parted after its 22, where none is. The second is a classic table that indexes object 5 again, where
    /// it is, and names stream 7 through <c>/Prev</c>. The file is valid.
    /// </summary>
    public static byte[] UpdatePlacingAPartedLength(int free = 20, bool compressed = false)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long five, long stream)
        {
            var spelled = "\nendstream\0\0\0\0"u8.ToArray();
            var data = new List<byte>(Encode([(0, 0, 65535)], Rows.Raw));
            data.AddRange(spelled);
            data.AddRange(spelled);
            data.AddRange(Encode([(1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, five, 0), (1, stream, 0)], Rows.Raw));
            data.AddRange(Encode([.. Enumerable.Repeat((0, 0L, 0), free)], Rows.Raw));
            return compressed ? Compress([.. data]) : [.. data];
        }

        file.Object(5, new string(' ', 1014) + Data(0, 0).Length.ToString(CultureInfo.InvariantCulture));
        var stream = file.Position;
        var size = 30 + free;
        file.Stream(
            7,
            string.Create(
                CultureInfo.InvariantCulture,
                $"/Type /XRef /Size {size} /W [1 4 2] /Index [0 1 20 2 22 2 1 3 5 1 7 1 30 {free}]{(compressed ? " /Filter /FlateDecode" : string.Empty)} /Root 1 0 R /Length 5 0 R"),
            Data(file.OffsetOf(5), stream));
        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n5 1\n{file.OffsetOf(5):D10} 00000 n\r\ntrailer\n<< /Size {size} /Root 1 0 R /Prev {stream} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions. The first holds the catalog, the page tree and the page, object 4, and cross-reference stream
    /// 5, whose rows of objects 0 to 5, none spelling <c>endstream</c>, are compressed in a stored block and written in
    /// hexadecimal after a stray <c>x</c>, which encodes nothing: <c>/Filter [/ASCIIHexDecode /FlateDecode]</c>. Its
    /// <c>/Length</c> names object 4, which holds it and which only the stream indexes — or, unless
    /// <paramref name="deferred"/>, is written direct. The second is a classic table that indexes objects 1 to 3 and names
    /// stream 5 through <c>/Prev</c>.
    /// </summary>
    public static byte[] UpdateOverAStrayHexByte(bool deferred)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long four, long stream) => Encoding.ASCII.GetBytes(
            "x" + Convert.ToHexString(Compress(Encode(
                [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, four, 0), (1, stream, 0)],
                Rows.Raw))) + ">");

        var length = Data(0, 0).Length.ToString(CultureInfo.InvariantCulture);
        file.Object(4, length);
        var at = file.Position;
        file.Stream(
            5,
            $"/Type /XRef /Size 6 /W [1 4 2] /Filter [/ASCIIHexDecode /FlateDecode] /Root 1 0 R /Length {(deferred ? "4 0 R" : length)}",
            Data(file.OffsetOf(4), at));
        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 6 /Root 1 0 R /Prev {at} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of one cross-reference stream, object 5, <c>/Filter /ASCIIHexDecode</c>, whose <c>/Index [4 2 0 1 1 3]</c>
    /// gives the rows of objects 4 and 5 first: its hexadecimal data is a stray <c>x</c>, which encodes nothing, the digits
    /// of the rows of objects 4, 5 and 0, an end-of-line, <c>endstream</c> and another, which hold 6 more bytes that encode
    /// nothing, then the digits of the rows of objects 1 to 3 and a <c>&gt;</c>. Its <c>/Length</c> names object 4, which
    /// holds it and which only the stream indexes — or, unless <paramref name="deferred"/>, is written direct, as wide as
    /// the reference: every offset is the deferred file's. With <paramref name="lengthPast"/>, the rows before the
    /// <c>endstream</c> are those of objects 5 and 0, and object 4's comes last, after those of objects 1 to 3; with
    /// <paramref name="oddDigit"/> as well, the digits before the <c>endstream</c> lack their last.
    /// </summary>
    public static byte[] AloneOverAStrayHexByteBeforeASpelledEndStream(bool deferred, bool lengthPast = false, bool oddDigit = false)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long four, long stream) => Encoding.ASCII.GetBytes(lengthPast
            ? "x" + Convert.ToHexString(Encode([(1, stream, 0), (0, 0, 65535)], Rows.Raw))[..^(oddDigit ? 1 : 0)] + "\nendstream\n" +
                Convert.ToHexString(Encode([(1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, four, 0)], Rows.Raw)) + ">"
            : "x" + Convert.ToHexString(Encode([(1, four, 0), (1, stream, 0), (0, 0, 65535)], Rows.Raw)) + "\nendstream\n" +
                Convert.ToHexString(Encode([(1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0)], Rows.Raw)) + ">");

        var length = Data(0, 0).Length;
        file.Object(4, length.ToString("D4", CultureInfo.InvariantCulture));
        var stream = file.Position;
        var written = deferred ? "4 0 R" : length.ToString("D5", CultureInfo.InvariantCulture);
        file.Stream(
            5,
            $"/Type /XRef /Size 6 /Index {(lengthPast ? "[5 1 0 1 1 4]" : "[4 2 0 1 1 3]")} /W [1 4 2] /Filter /ASCIIHexDecode /Root 1 0 R /Length {written}",
            Data(file.OffsetOf(4), stream));
        file.StartXRef(stream);
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions. The first writes object 8 as <c>(old)</c>, and object 4, which holds the length of the
    /// second's stream, and indexes them in cross-reference stream 7. The second writes object 8 again as <c>(new)</c>, and
    /// indexes it in cross-reference stream 10, whose rows are compressed in a stored block that loses its last
    /// <paramref name="dropped"/> bytes, and end with <paramref name="endOfLine"/> before its <c>endstream</c>. Stream 10's
    /// <c>/Length</c> names object 4, which only the older section places — or, unless <paramref name="deferred"/>, is
    /// written direct, as wide as the reference: every offset is the deferred file's. <paramref name="entries"/> gives
    /// stream 10's filters, and their parameters; <paramref name="lengthValue"/>, when given, what object 4 holds; and
    /// <paramref name="olderLengthOff"/> how far stream 7's <c>/Length</c> is off its data's length. <paramref name="index"/> is
    /// stream 10's <c>/Index</c>, which declares both its rows unless told otherwise.
    /// </summary>
    public static byte[] UpdateWithALengthAnOlderSectionPlaces(
        bool deferred, int dropped, string endOfLine, string entries = "/Filter /FlateDecode", string? lengthValue = null, int olderLengthOff = 0, string index = "[8 1 10 1]")
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(8, "(old)");

        // Stored, the data's length does not depend on the offsets its rows hold.
        byte[] Data(long eight, long stream) => Encode([(1, eight, 0), (1, stream, 0)], Rows.Flate)[..^dropped];

        var length = Data(0, 0).Length;
        file.Object(4, lengthValue ?? length.ToString(CultureInfo.InvariantCulture));
        var first = file.Position;
        var rows = Encode(
            [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, file.OffsetOf(4), 0), (0, 0, 0), (0, 0, 0), (1, first, 0), (1, file.OffsetOf(8), 0)],
            Rows.Raw);
        file.Stream(7, string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 9 /W [1 4 2] /Root 1 0 R /Length {rows.Length + olderLengthOff}"), rows);
        file.StartXRef(first);

        file.Object(8, "(new)");
        var second = file.Position;
        var written = deferred ? "4 0 R" : length.ToString(CultureInfo.InvariantCulture).PadRight("4 0 R".Length);
        file.Stream(
            10,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 11 /W [1 4 2] /Index {index} {entries} /Root 1 0 R /Prev {first} /Length {written}"),
            Data(file.OffsetOf(8), second),
            endOfLine);
        file.StartXRef(second);
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions, as <see cref="UpdateOverAStrayHexByte"/> writes it, but stream 5's hexadecimal rows hold no
    /// stray byte. With <paramref name="compressed"/>, the rows and <paramref name="padding"/> zero bytes after them are
    /// compressed, the zero bytes to a few, and written with no <c>&gt;</c>: <c>/Filter [/ASCIIHexDecode /FlateDecode]</c>. Without,
    /// the rows are written as they are, <c>/Filter /ASCIIHexDecode</c>, and an end-of-line, <c>endstream</c> and another
    /// follow the digits of 14 bytes and one more: the deferred search stops there. The data ends with
    /// <paramref name="endOfLine"/> before its <c>endstream</c>.
    /// </summary>
    public static byte[] UpdateOverHexRows(bool deferred, bool compressed, int padding = 0, string endOfLine = "\n")
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // Compressed, the data's length depends on the offsets its rows hold: written in four digits, it does not move them.
        byte[] Data(long four, long stream)
        {
            var rows = Encode(
                [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, four, 0), (1, stream, 0)],
                Rows.Raw);

            if (compressed)
            {
                using var output = new MemoryStream();

                using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
                {
                    zlib.Write([.. rows, .. new byte[padding]]);
                }

                return Encoding.ASCII.GetBytes(Convert.ToHexString(output.ToArray()));
            }

            var hex = Convert.ToHexString(rows);
            return Encoding.ASCII.GetBytes(hex[..29] + "\nendstream\n" + hex[29..] + ">");
        }

        var four = file.Position;
        var at = four + "4 0 obj\n0000\nendobj\n".Length;
        var data = Data(four, at);
        var length = data.Length.ToString("D4", CultureInfo.InvariantCulture);
        file.Object(4, length);
        file.Stream(
            5,
            $"/Type /XRef /Size 6 /W [1 4 2] /Filter {(compressed ? "[/ASCIIHexDecode /FlateDecode]" : "/ASCIIHexDecode")} /Root 1 0 R /Length {(deferred ? "4 0 R" : length)}",
            data,
            endOfLine);
        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 6 /Root 1 0 R /Prev {at} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions, as <see cref="UpdateOverAStrayHexByte"/> writes it, but stream 5 is
    /// <c>/Filter [/RunLengthDecode /FlateDecode]</c>: literal runs of RunLength, of 128 bytes but the last, hold the Flate
    /// data, which decodes to its rows and 1,000 zero bytes, and a last one the bytes of an end-of-line, <c>endstream</c>,
    /// another end-of-line and <c>XYZ</c>, where a deferred search stops. With <paramref name="stored"/>, the Flate data
    /// holds them in a stored block — 7 bytes of header, then the rows —, so that what a cut of it leaves does not depend on
    /// how a platform's zlib compresses. Its <c>/Length</c> names object 4, which only the stream's own row places, unless
    /// <paramref name="deferred"/> is false: written direct. The file is valid.
    /// </summary>
    public static byte[] UpdateOverRunsSpellingAnEndStream(bool deferred, bool stored = false)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // Compressed, the data's length depends on the offsets its rows hold: written in four digits, it does not move them.
        byte[] Data(long four, long stream)
        {
            var rows = Encode(
                [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, four, 0), (1, stream, 0)],
                Rows.Raw);
            using var output = new MemoryStream();

            using (var zlib = new ZLibStream(output, stored ? CompressionLevel.NoCompression : CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write([.. rows, .. new byte[1000]]);
            }

            var flate = output.ToArray();
            var data = new List<byte>();

            for (var i = 0; i < flate.Length; i += 128)
            {
                var count = Math.Min(128, flate.Length - i);
                data.Add((byte)(count - 1));
                data.AddRange(flate.AsSpan(i, count).ToArray());
            }

            var spelled = "\nendstream\nXYZ"u8.ToArray();
            data.Add((byte)(spelled.Length - 1));
            data.AddRange(spelled);
            data.Add(128);
            return [.. data];
        }

        var four = file.Position;
        var at = four + "4 0 obj\n0000\nendobj\n".Length;
        var data = Data(four, at);
        var length = data.Length.ToString("D4", CultureInfo.InvariantCulture);
        file.Object(4, length);
        file.Stream(
            5,
            $"/Type /XRef /Size 6 /W [1 4 2] /Filter [/RunLengthDecode /FlateDecode] /Root 1 0 R /Length {(deferred ? "4 0 R" : length)}",
            data);
        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 6 /Root 1 0 R /Prev {at} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of one cross-reference stream, object 5, whose <c>/Length</c> names object 4, which only the stream's own row
    /// places and which holds the length after 1,100 spaces — a <c>MaxObjectLength</c> of 1,024 cuts it before its value.
    /// Its rows, of objects 0 to 2, 4, 5 and 8, then 3 (<c>/Index [0 3 4 2 8 1 3 1]</c>), lose their last 3 bytes: the page's
    /// row lacks, the file's fault. With <paramref name="objectAfter"/>, object 8, which its row places, follows the stream,
    /// and the <c>startxref</c> otherwise.
    /// </summary>
    public static byte[] AloneWithACutLengthLackingItsLastRow(bool objectAfter)
    {
        // Every row and offset is as wide whatever it holds: where object 8 lies is read once, then written.
        _ = Build(0, out var eight);
        return Build(eight, out _);

        byte[] Build(long eightAt, out long eight)
        {
            using var file = new Writer("1.5");
            file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
            var four = file.Position;
            var at = four + ("4 0 obj\n" + new string(' ', 1100) + "46\nendobj\n").Length;
            var rows = Encode(
                [
                    (0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, four, 0), (1, at, 0), (1, eightAt, 0),
                    (1, file.OffsetOf(3), 0),
                ],
                Rows.Raw);
            file.Object(4, new string(' ', 1100) + "46");
            file.Stream(5, "/Type /XRef /Size 9 /W [1 4 2] /Index [0 3 4 2 8 1 3 1] /Root 1 0 R /Length 4 0 R", rows[..^3]);
            eight = file.Position;

            if (objectAfter)
            {
                file.Object(8, "(eight)");
            }

            file.StartXRef(at);
            return file.ToArray();
        }
    }

    /// <summary>
    /// A file as <see cref="AloneWithACutLengthLackingItsLastRow"/> writes it, object 4 cut before its value and the page's
    /// row lacking, but for objects 8, 9 and 10, which follow the stream in that order and which only its rows place, in the
    /// order its <c>/Index</c> gives — 9, 8, 10 —: the nearest has the second of those rows. Without
    /// <paramref name="typeField"/>, the rows have none — <c>/W [0 4 2]</c>, every row of type 1 — and object 0 has no row.
    /// </summary>
    public static byte[] AloneWithACutLengthBeforeObjectsItsRowsPlace(bool typeField)
    {
        // Every row and offset is as wide whatever it holds: where objects 8 to 10 lie is read once, then written.
        _ = Build([0, 0, 0], out var after);
        return Build(after, out _);

        byte[] Build(long[] placed, out long[] written)
        {
            using var file = new Writer("1.5");
            file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
            var four = file.Position;
            var at = four + ("4 0 obj\n" + new string(' ', 1100) + "00\nendobj\n").Length;
            (int Type, long Second, int Third)[] rows =
            [
                (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, four, 0), (1, at, 0), (1, placed[1], 0), (1, placed[0], 0),
                (1, placed[2], 0), (1, file.OffsetOf(3), 0),
            ];
            var data = (typeField ? Encode([(0, 0, 65535), .. rows], Rows.Raw) : Untyped(rows))[..^3];
            file.Object(4, new string(' ', 1100) + data.Length.ToString("D2", CultureInfo.InvariantCulture));
            file.Stream(
                5,
                $"/Type /XRef /Size 11 /W [{(typeField ? "1" : "0")} 4 2] /Index [{(typeField ? "0 3" : "1 2")} 4 2 9 1 8 1 10 1 3 1] /Root 1 0 R /Length 4 0 R",
                data);
            written = [file.Position, 0, 0];
            file.Object(8, "(eight)");
            written[1] = file.Position;
            file.Object(9, "(nine)");
            written[2] = file.Position;
            file.Object(10, "(ten)");
            file.StartXRef(at);
            return file.ToArray();
        }

        static byte[] Untyped((int Type, long Second, int Third)[] rows)
        {
            var bytes = new List<byte>();

            foreach (var (_, second, third) in rows)
            {
                bytes.AddRange([(byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third]);
            }

            return [.. bytes];
        }
    }

    /// <summary>
    /// A file of one cross-reference stream, object 7, in ASCII85, whose <c>/Length</c> names object 5, which only the
    /// stream's own row places, holding the length after 1,015 spaces: a <c>MaxObjectLength</c> of 1,024 parts it after its
    /// first digit. Its rows are those of objects 0, 5, 1 to 3, 20 and 21, of reserved types, and 7 (<c>/Index</c>). The text
    /// spells an end-of-line and <c>endstream</c> four digits into the group that holds the page's row's last three bytes and
    /// row 20's type, which is chosen so that the group's fifth digit is the <c>e</c> of <c>endstream</c>: one that a
    /// <c>u</c> in its place carries into the page's row's generation where <paramref name="carry"/>, and that it does not
    /// otherwise. The file is valid.
    /// </summary>
    public static byte[] Ascii85RowsPartedBySpelledEndStream(bool carry)
    {
        for (var pad = 0; ; pad++)
        {
            using var file = new Writer("1.5");
            file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            file.Text("%" + new string('-', pad) + "\n");
            file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
            var low = (int)(file.OffsetOf(3) & 0xFF);

            // The group [low 00 00 type] sums to low + type modulo 85, 2^24 being 1 there: its fifth digit is "e", 68, for one
            // type in each range. A "u" in its place adds 16 to the group, which carries into the generation past 239.
            var type = -1;

            for (var candidate = carry ? 240 : 200; candidate <= (carry ? 255 : 239) && type < 0; candidate++)
            {
                type = (low + candidate) % 85 == 68 ? candidate : -1;
            }

            if (type < 0)
            {
                continue;
            }

            // The digits "ndstr" and "eam!!" that follow the group are rows 20 and 21's bytes.
            string Text(long five, long stream) =>
                Ascii85(Encode([(0, 0, 65535), (1, five, 0), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0)], Rows.Raw)) +
                Ascii85([1, (byte)(file.OffsetOf(3) >> 24), (byte)(file.OffsetOf(3) >> 16), (byte)(file.OffsetOf(3) >> 8)]) +
                Ascii85([(byte)low, 0, 0, (byte)type])[..4] + "\nendstr" + "eam\n!!" + Ascii85([.. new byte[5], .. Encode([(1, stream, 0)], Rows.Raw)]) + "~>";

            file.Object(5, new string(' ', 1015) + Text(0, 0).Length.ToString(CultureInfo.InvariantCulture));
            var at = file.Position;
            file.Stream(
                7,
                "/Type /XRef /Size 22 /W [1 4 2] /Index [0 1 5 1 1 3 20 2 7 1] /Filter /ASCII85Decode /Root 1 0 R /Length 5 0 R",
                Encoding.ASCII.GetBytes(Text(file.OffsetOf(5), at)));
            file.StartXRef(at);
            return file.ToArray();
        }
    }

    /// <summary>
    /// A file of two revisions. The first holds the catalog, the page tree, the page, object 5, which holds the length of
    /// cross-reference stream 7 after 1,015 spaces — a <c>MaxObjectLength</c> of 1,024 parts it after its first digit —, and
    /// stream 7, Flate in a stored block with a PNG predictor of <paramref name="columns"/> columns, whose rows are the
    /// catalog's, two of reserved types that spell <c>endstream</c> after an end-of-line, then the page tree's, the page's,
    /// object 5's and its own (<c>/Index [1 1 20 2 2 2 5 1 7 1]</c>); with <paramref name="pageBefore"/>, the free row 0's,
    /// the catalog's, the page tree's and the page's come first, then the two that spell <c>endstream</c>, then object 5's
    /// and its own (<c>/Index [0 4 20 2 5 1 7 1]</c>). The second is a classic table that places object 5 and names stream 7
    /// through <c>/Prev</c>. The file is valid.
    /// </summary>
    public static byte[] PredictedRowsPartedBySpelledEndStream(int columns, bool pageBefore = false)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long five, long stream)
        {
            var rows = new List<byte>(pageBefore
                ? Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0)], Rows.Raw)
                : Encode([(1, file.OffsetOf(1), 0)], Rows.Raw));
            rows.AddRange("\nendstream\0\0\0\0"u8.ToArray());
            rows.AddRange(pageBefore
                ? Encode([(1, five, 0), (1, stream, 0)], Rows.Raw)
                : Encode([(1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, five, 0), (1, stream, 0)], Rows.Raw));

            while (rows.Count % columns != 0)
            {
                rows.Add(0);
            }

            var predicted = new List<byte>();

            for (var i = 0; i < rows.Count; i += columns)
            {
                predicted.Add(0);
                predicted.AddRange(rows.GetRange(i, columns));
            }

            return Compress([.. predicted]);
        }

        file.Object(5, new string(' ', 1015) + Data(0, 0).Length.ToString(CultureInfo.InvariantCulture));
        var at = file.Position;
        file.Stream(
            7,
            string.Create(
                CultureInfo.InvariantCulture,
                $"/Type /XRef /Size 22 /W [1 4 2] /Index {(pageBefore ? "[0 4 20 2 5 1 7 1]" : "[1 1 20 2 2 2 5 1 7 1]")} /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns {columns} >> /Root 1 0 R /Length 5 0 R"),
            Data(file.OffsetOf(5), at));
        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n5 1\n{file.OffsetOf(5):D10} 00000 n\r\ntrailer\n<< /Size 22 /Root 1 0 R /Prev {at} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of one revision: the catalog, the page tree, the page, object 5, which holds the length of cross-reference
    /// stream 7's data, and stream 7, Flate in a stored block with a PNG predictor of <paramref name="columns"/> columns,
    /// whose <c>/Length</c> names object 5, which only its own rows place: the free row 0's, the catalog's, the page tree's
    /// and the page's, then object 5's, two of reserved types that spell <c>endstream</c> after an end-of-line, and its own
    /// (<c>/Index [0 4 5 1 19 2 7 1]</c>). With 28 columns, the spelled <c>endstream</c> parts the second predicted row
    /// right after object 5's row; with 49 or 56, the first, which object 5's row lies in. With <paramref name="predictor"/> 2,
    /// the TIFF predictor differences each row in place of the PNG one. The file is valid.
    /// </summary>
    public static byte[] DeferredLengthRowPartedBySpelledEndStream(int columns, int predictor = 12)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long five, long stream)
        {
            var rows = new List<byte>(Encode(
                [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, five, 0)],
                Rows.Raw));
            rows.AddRange("\nendstream\0\0\0\0"u8.ToArray());
            rows.AddRange(Encode([(1, stream, 0)], Rows.Raw));

            while (rows.Count % columns != 0)
            {
                rows.Add(0);
            }

            var predicted = new List<byte>();

            if (predictor == 2)
            {
                // Each byte but a row's first is written as its difference from the one before it: the two rows of reserved
                // types hold the bytes whose differences spell the endstream, their types still past 2, read as references to
                // the null object.
                var spelled = "\nendstream\0\0\0\0"u8;

                for (var i = 35; i < 49; i++)
                {
                    rows[i] = (byte)((i % columns == 0 ? 0 : rows[i - 1]) + spelled[i - 35]);
                }

                for (var i = 0; i < rows.Count; i++)
                {
                    predicted.Add(i % columns == 0 ? rows[i] : (byte)(rows[i] - rows[i - 1]));
                }

                return Compress([.. predicted]);
            }

            for (var i = 0; i < rows.Count; i += columns)
            {
                predicted.Add(0);
                predicted.AddRange(rows.GetRange(i, columns));
            }

            return Compress([.. predicted]);
        }

        file.Object(5, Data(0, 0).Length.ToString(CultureInfo.InvariantCulture));
        var at = file.Position;
        file.Stream(
            7,
            string.Create(
                CultureInfo.InvariantCulture,
                $"/Type /XRef /Size 21 /W [1 4 2] /Index [0 4 5 1 19 2 7 1] /Filter /FlateDecode /DecodeParms << /Predictor {predictor} /Columns {columns} >> /Root 1 0 R /Length 5 0 R"),
            Data(file.OffsetOf(5), at));
        file.StartXRef(at);
        return file.ToArray();
    }

    /// <summary>
    /// A file of one revision: the catalog, the page tree, the page, object 5, which holds the length of cross-reference
    /// stream 7's data, and stream 7, raw, whose <c>/Length</c> names object 5, which only its own rows place. Its data
    /// starts with <paramref name="prefix"/> zero bytes, fewer than a row's seven, then spells <c>endstream</c> after an
    /// end-of-line, before its rows: the free row 0's, the catalog's, the page tree's, the page's, object 5's and its own
    /// (<c>/Index [19 2 0 4 5 1 7 1]</c>). The file is valid.
    /// </summary>
    public static byte[] DeferredLengthEndStreamSpelledBeforeRows(int prefix)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long five, long stream)
        {
            var rows = new List<byte>(new byte[prefix]);
            rows.AddRange("\nendstream\0"u8.ToArray());

            while (rows.Count % 7 != 0)
            {
                rows.Add(0);
            }

            rows.AddRange(Encode(
                [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, five, 0), (1, stream, 0)],
                Rows.Raw));
            return [.. rows];
        }

        file.Object(5, Data(0, 0).Length.ToString(CultureInfo.InvariantCulture));
        var at = file.Position;
        file.Stream(7, "/Type /XRef /Size 21 /W [1 4 2] /Index [19 2 0 4 5 1 7 1] /Root 1 0 R /Length 5 0 R", Data(file.OffsetOf(5), at));
        file.StartXRef(at);
        return file.ToArray();
    }

    /// <summary>
    /// A file of one revision: the catalog, the page tree, the page, object 5 and cross-reference stream 7, whose
    /// <c>/Length</c> names object 5 — or, with <paramref name="direct"/>, gives the length —, and whose data a RunLength
    /// step decodes after a Flate one, in a stored block with a PNG predictor of 45 columns. The RunLength data: a literal run
    /// of the rows of the free row 0, the catalog, the page tree and the page, 14 runs of 128 zeros — 256 free rows —, then
    /// object 5's row and two of reserved types that spell <c>endstream</c> after an end-of-line — with
    /// <paramref name="rowBefore"/>; past them otherwise —, the stream's own row, and the end byte. The spelled
    /// <c>endstream</c> parts the second predicted row, past the 1,052 bytes the data up to it decodes to, and object 5's row
    /// lies 1,820 bytes or more into the rows. The file is valid.
    /// </summary>
    public static byte[] DeferredLengthRowPastRunLengthRuns(bool rowBefore, bool direct = false)
    {
        const int Columns = 45;
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long five, long stream)
        {
            var runs = new List<byte> { 27 };
            runs.AddRange(Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0)], Rows.Raw));

            for (var i = 0; i < 14; i++)
            {
                runs.AddRange([0x81, 0x00]);
            }

            if (rowBefore)
            {
                runs.Add(6);
                runs.AddRange(Encode([(1, five, 0)], Rows.Raw));
            }

            runs.Add(13);
            runs.AddRange("\nendstream\0\0\0\0"u8.ToArray());
            runs.Add(rowBefore ? (byte)6 : (byte)13);
            runs.AddRange(Encode(rowBefore ? [(1, stream, 0)] : [(1, five, 0), (1, stream, 0)], Rows.Raw));
            return PredictedRunLength(runs, Columns);
        }

        var length = Data(0, 0).Length.ToString(CultureInfo.InvariantCulture);
        file.Object(5, direct ? "0" : length);
        var at = file.Position;
        file.Stream(
            7,
            string.Create(
                CultureInfo.InvariantCulture,
                $"/Type /XRef /Size 266 /W [1 4 2] /Index {(rowBefore ? "[0 4 8 256 5 1 264 2 7 1]" : "[0 4 8 256 264 2 5 1 7 1]")} /Filter [/FlateDecode /RunLengthDecode] /DecodeParms [<< /Predictor 12 /Columns {Columns} >> null] /Root 1 0 R /Length {(direct ? length : "5 0 R")}"),
            Data(file.OffsetOf(5), at));
        file.StartXRef(at);
        return file.ToArray();
    }

    /// <summary>
    /// As <see cref="DeferredLengthRowPastRunLengthRuns"/>, the rows past the endstream they spell, but stream 7 numbers no
    /// row for object 5, which no section places (<c>/Index [8 256 0 4 264 2 7 1]</c>): its <c>/Length</c> can be read once
    /// the chain is, and the rows past the endstream are the file's to lack. The RunLength data, the 256 free rows first, is
    /// one predicted row of 90 columns, which the spelled endstream parts: the data up to it, shorter than the row, is left
    /// as decoded, its tag a RunLength length that puts each run's length out of step, and decodes to a few dozen bytes;
    /// undone as far as it goes, it would decode to 1,820.
    /// </summary>
    public static byte[] DeferredLengthNoRowNumbersPastRunLengthRuns()
    {
        const int Columns = 90;
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long stream)
        {
            var runs = new List<byte>();

            for (var i = 0; i < 14; i++)
            {
                runs.AddRange([0x81, 0x00]);
            }

            runs.Add(27);
            runs.AddRange(Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0)], Rows.Raw));
            runs.Add(13);
            runs.AddRange("\nendstream\0\0\0\0"u8.ToArray());
            runs.Add(6);
            runs.AddRange(Encode([(1, stream, 0)], Rows.Raw));
            return PredictedRunLength(runs, Columns);
        }

        file.Object(5, Data(0).Length.ToString(CultureInfo.InvariantCulture));
        var at = file.Position;
        file.Stream(
            7,
            string.Create(
                CultureInfo.InvariantCulture,
                $"/Type /XRef /Size 266 /W [1 4 2] /Index [8 256 0 4 264 2 7 1] /Filter [/FlateDecode /RunLengthDecode] /DecodeParms [<< /Predictor 12 /Columns {Columns} >> null] /Root 1 0 R /Length 5 0 R"),
            Data(at));
        file.StartXRef(at);
        return file.ToArray();
    }

    /// <summary>
    /// A file of one revision: the catalog, the page tree, object 5, the page — object 155 — and cross-reference stream 7,
    /// whose <c>/Length</c> names object 5 — or, with <paramref name="direct"/>, gives the length —, and whose data a
    /// RunLength step decodes after a Flate one, in a stored block with a PNG predictor of 45 columns. The first predicted
    /// row decodes to the rows of objects 0 to 3 — 3 free — and 1,024 zeros; the second, which the endstream its rows spell
    /// parts, to 5 zeros, the page's row, the 152nd, 1,057 bytes in, 630 zeros, then object 5's row, two of reserved types
    /// that spell <c>endstream</c> after an end-of-line, and the stream's own row
    /// (<c>/Index [0 4 8 238 5 1 246 2 7 1]</c>). The file is valid.
    /// </summary>
    public static byte[] DeferredLengthPageRowInPartedRunLengthRow(bool direct = false)
    {
        const int Columns = 45;
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [155 0 R] /Count 1 >>");

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long five, long page, long stream)
        {
            var runs = new List<byte> { 27 };
            runs.AddRange(Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (0, 0, 0)], Rows.Raw));

            for (var i = 0; i < 8; i++)
            {
                runs.AddRange([0x81, 0x00]);
            }

            runs.AddRange([0xFC, 0x00, 6]);
            runs.AddRange(Encode([(1, page, 0)], Rows.Raw));

            for (var i = 0; i < 5; i++)
            {
                runs.AddRange([0x83, 0x00]);
            }

            runs.Add(6);
            runs.AddRange(Encode([(1, five, 0)], Rows.Raw));
            runs.Add(13);
            runs.AddRange("\nendstream\0\0\0\0"u8.ToArray());
            runs.Add(6);
            runs.AddRange(Encode([(1, stream, 0)], Rows.Raw));
            return PredictedRunLength(runs, Columns);
        }

        var length = Data(0, 0, 0).Length.ToString(CultureInfo.InvariantCulture);
        file.Object(5, direct ? "0" : length);
        file.Object(155, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var at = file.Position;
        file.Stream(
            7,
            string.Create(
                CultureInfo.InvariantCulture,
                $"/Type /XRef /Size 248 /W [1 4 2] /Index [0 4 8 238 5 1 246 2 7 1] /Filter [/FlateDecode /RunLengthDecode] /DecodeParms [<< /Predictor 12 /Columns {Columns} >> null] /Root 1 0 R /Length {(direct ? length : "5 0 R")}"),
            Data(file.OffsetOf(5), file.OffsetOf(155), at));
        file.StartXRef(at);
        return file.ToArray();
    }

    /// <summary>
    /// Pads RunLength data with no-op bytes to whole rows of <paramref name="columns"/> bytes, gives each row the PNG
    /// predictor's None tag, and stores the rows in a zlib stream.
    /// </summary>
    private static byte[] PredictedRunLength(List<byte> runs, int columns)
    {
        while (runs.Count % columns != 0)
        {
            runs.Add(128);
        }

        var predicted = new List<byte>();

        for (var i = 0; i < runs.Count; i += columns)
        {
            predicted.Add(0);
            predicted.AddRange(runs.GetRange(i, columns));
        }

        return Compress([.. predicted]);
    }

    /// <summary>
    /// A file of one cross-reference stream, object 7, whose <c>/Length</c> names object 5, which only the stream's own row
    /// places, before the rows of objects 1 and 2; two rows of reserved types spell <c>endstream</c> after an end-of-line
    /// after them, 28 and 42 bytes in, before the rows of objects 3 and 7 and fifty free ones, 420 bytes in all. Object 5
    /// holds the length after 1,014 spaces — a <c>MaxObjectLength</c> of 1,024 parts it after its 42 —, or, with
    /// <paramref name="throughReference"/>, <c>6 0 R</c> and 1,100 spaces after it — the same bound cuts it after the whole
    /// reference —, object 6 holding the length, which a newer classic table indexes and names the stream through
    /// <c>/Prev</c> from. The file is valid, unless <paramref name="lackingRow"/>: the stream's <c>/Index</c> declares one
    /// row more than its data holds.
    /// </summary>
    public static byte[] OwnRowPlacingAPaddedLength(bool throughReference, bool lackingRow = false)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        const int Free = 50;
        var spelled = "\nendstream\0\0\0\0"u8.ToArray();

        // The data's length does not depend on the offsets its rows hold.
        byte[] Data(long five, long stream)
        {
            var data = new List<byte>(Encode([(0, 0, 65535), (1, five, 0), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0)], Rows.Raw));
            data.AddRange(spelled);
            data.AddRange(spelled);
            data.AddRange(Encode([(1, file.OffsetOf(3), 0), (1, stream, 0), .. Enumerable.Repeat((0, 0L, 0), Free)], Rows.Raw));
            return [.. data];
        }

        var length = Data(0, 0).Length.ToString(CultureInfo.InvariantCulture);

        if (throughReference)
        {
            file.Object(6, length);
        }

        file.Object(5, throughReference ? "6 0 R" + new string(' ', 1100) : new string(' ', 1014) + length);
        var stream = file.Position;
        var size = 30 + Free + (lackingRow ? 1 : 0);
        file.Stream(
            7,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {size} /W [1 4 2] /Index [0 1 5 1 1 2 20 2 22 2 3 1 7 1 30 {size - 30}] /Root 1 0 R /Length 5 0 R"),
            Data(file.OffsetOf(5), stream));

        if (!throughReference)
        {
            file.StartXRef(stream);
            return file.ToArray();
        }

        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n6 1\n{file.OffsetOf(6):D10} 00000 n\r\ntrailer\n<< /Size {size} /Root 1 0 R /Prev {stream} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of three revisions. The first holds the catalog, the page tree and the page, object 5, which holds
    /// <c>6 0 R</c> and 1,100 spaces after it — a <c>MaxObjectLength</c> of 1,024 cuts it after the whole reference —,
    /// object 6, which holds 49, and cross-reference stream 7, whose <c>/Length</c> names object 5 and whose rows of objects
    /// 0 to 2 and 7 come before two rows of reserved types that spell <c>endstream</c> after an end-of-line, before the
    /// page's row: 49 bytes. The second is cross-reference stream 20, of 49 bytes too, which indexes objects 6 and 20 to 25,
    /// and names stream 7 through <c>/Prev</c>; its <c>/Length</c> is 49, or, with <paramref name="bothNameIt"/>,
    /// <c>5 0 R</c>, which the chain then reads before any section places object 6. The third is a classic table that
    /// indexes object 5 and names stream 20 through <c>/Prev</c>. The file is valid, unless <paramref name="lackingRow"/>:
    /// stream 7's <c>/Index</c> declares one row more than its data holds.
    /// </summary>
    public static byte[] UpdatesReachingALengthThroughACutReference(bool bothNameIt, bool lackingRow = false)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(5, "6 0 R" + new string(' ', 1100));
        file.Object(6, "49");
        var older = file.Position;
        var data = new List<byte>(Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, older, 0)], Rows.Raw));
        data.AddRange("\nendstream\0\0\0\0"u8.ToArray());
        data.AddRange(Encode([(1, file.OffsetOf(3), 0)], Rows.Raw));
        file.Stream(
            7,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size {(lackingRow ? 11 : 10)} /W [1 4 2] /Index [0 3 7 1 8 2 3 {(lackingRow ? 2 : 1)}] /Root 1 0 R /Length 5 0 R"),
            [.. data]);
        var newer = file.Position;
        var rows = Encode([(1, file.OffsetOf(6), 0), (1, newer, 0), .. Enumerable.Repeat((0, 0L, 0), 5)], Rows.Raw);
        file.Stream(
            20,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 26 /W [1 4 2] /Index [6 1 20 6] /Root 1 0 R /Prev {older} /Length {(bothNameIt ? "5 0 R" : "49")}"),
            rows);
        var xref = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n5 1\n{file.OffsetOf(5):D10} 00000 n\r\ntrailer\n<< /Size 26 /Root 1 0 R /Prev {newer} >>\nstartxref\n{xref}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file as <see cref="UpdatePlacingAPaddedLength"/> writes it, the rows that spell <c>endstream</c> numbering objects 8
    /// and 9, but for a length a chain of <paramref name="objects"/> objects gives: stream 7's <c>/Length</c> names object 5
    /// — or, with <paramref name="ownRow"/>, object 4, which only stream 7's own row places —, which holds <c>100 0 R</c>;
    /// object 100 names object 101, and so on to the last, which holds the data's length after 3,000 spaces. The newer table
    /// indexes object 5, unless <paramref name="ownRow"/>, and objects 100 to the last, where they are. The file is valid.
    /// </summary>
    public static byte[] UpdatePlacingAPaddedLengthChain(int objects, bool ownRow)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var lengthNumber = ownRow ? 4 : 5;
        var last = 100 + objects - 2;
        var spelled = "\nendstream\0\0\0\0"u8.ToArray();
        file.Object(lengthNumber, "100 0 R");

        for (var number = 100; number <= last; number++)
        {
            file.Object(
                number,
                number < last
                    ? string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R")
                    : new string(' ', 3000) + (6 * 7 + spelled.Length).ToString(CultureInfo.InvariantCulture));
        }

        var stream = file.Position;
        var data = new List<byte>(Encode(
            [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(lengthNumber), 0), (1, stream, 0)],
            Rows.Raw));
        data.AddRange(spelled);
        data.AddRange(Encode([(1, file.OffsetOf(3), 0)], Rows.Raw));
        file.Stream(
            7,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 10 /W [1 4 2] /Index [0 3 {lengthNumber} 1 7 1 8 2 3 1] /Root 1 0 R /Length {lengthNumber} 0 R"),
            [.. data]);
        var xref = file.Position;
        var rows = new StringBuilder("xref\n0 1\n0000000000 65535 f\r\n");

        if (!ownRow)
        {
            rows.Append(CultureInfo.InvariantCulture, $"5 1\n{file.OffsetOf(5):D10} 00000 n\r\n");
        }

        rows.Append(CultureInfo.InvariantCulture, $"100 {objects - 1}\n");

        for (var number = 100; number <= last; number++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"{file.OffsetOf(number):D10} 00000 n\r\n");
        }

        rows.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {last + 1} /Root 1 0 R /Prev {stream} >>\nstartxref\n{xref}\n%%EOF\n");
        file.Text(rows.ToString());
        return file.ToArray();
    }

    /// <summary>
    /// A hybrid update over a classic table that indexes the catalog, the page tree and the page. The update writes object
    /// 9, which holds <paramref name="nine"/> after <paramref name="padding"/> spaces, and object 10, which cross-reference
    /// stream 7 indexes; the stream's own <c>/Prev</c> is <paramref name="streamPrev"/>, which the reader does not follow.
    /// The update's table indexes object 9, and its trailer names the older table through <c>/Prev</c> and the stream
    /// through <c>/XRefStm</c>.
    /// </summary>
    public static byte[] HybridWithStreamPrev(string streamPrev, int padding = 3000, string nine = "123")
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var older = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{older}\n%%EOF\n"));
        file.Object(9, new string(' ', padding) + nine);
        file.Object(10, "(ten)");
        var stream = file.Position;
        var data = Encode([(1, file.OffsetOf(10), 0)], Rows.Raw);
        file.Stream(
            7,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 11 /W [1 4 2] /Index [10 1] /Prev {streamPrev} /Length {data.Length}"),
            data);
        var table = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n9 1\n{file.OffsetOf(9):D10} 00000 n\r\ntrailer\n<< /Size 11 /Root 1 0 R /Prev {older} /XRefStm {stream} >>\nstartxref\n{table}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file as <see cref="HybridWithStreamPrev"/> writes it, but for what the update's table names through
    /// <c>/XRefStm</c>: a classic table, where ISO 32000-1 names a cross-reference stream (Table 19), which indexes object
    /// 10 and whose trailer gives <paramref name="key"/> as <paramref name="value"/>.
    /// </summary>
    public static byte[] HybridNamingATable(string key, string value, int padding = 3000)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var older = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{older}\n%%EOF\n"));
        file.Object(9, new string(' ', padding) + "123");
        file.Object(10, "(ten)");
        var named = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n10 1\n{file.OffsetOf(10):D10} 00000 n\r\ntrailer\n<< /Size 11 /{key} {value} >>\n"));
        var table = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 1\n0000000000 65535 f\r\n9 1\n{file.OffsetOf(9):D10} 00000 n\r\ntrailer\n<< /Size 11 /Root 1 0 R /Prev {older} /XRefStm {named} >>\nstartxref\n{table}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A classic table updated by a cross-reference stream. The table indexes the catalog, the page tree, the page and
    /// object 12, the highest number; cross-reference stream 10, the update, indexes the first three with object 4, a page
    /// the tree does not list, and object 9, which holds the table's offset after <paramref name="padding"/> spaces —
    /// written as a real with no fractional part with <paramref name="real"/> —, and names the table through
    /// <c>/Prev 9 0 R</c>. The table and the stream both give <c>/Size 13</c>.
    /// </summary>
    public static byte[] StreamUpdateHidingItsHighestNumber(int padding, bool real = false)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(12, "(twelve)");
        var first = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\n12 1\n{file.OffsetOf(12):D10} 00000 n\r\ntrailer\n<< /Size 13 /Root 1 0 R >>\nstartxref\n{first}\n%%EOF\n"));
        file.Object(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(9, new string(' ', padding) + first.ToString(CultureInfo.InvariantCulture) + (real ? ".0" : string.Empty));
        var stream = file.Position;
        var data = Encode(
            [(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, file.OffsetOf(4), 0), (1, file.OffsetOf(9), 0), (1, stream, 0)],
            Rows.Raw);
        file.Stream(
            10,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 13 /W [1 4 2] /Index [0 5 9 2] /Root 1 0 R /Prev 9 0 R /Length {data.Length}"),
            data);
        file.StartXRef(stream);
        return file.ToArray();
    }

    /// <summary>
    /// A file of two revisions. The first indexes the catalog, the page tree and the page, in a classic table or, with
    /// <paramref name="olderStream"/>, in cross-reference stream 4. The second writes object 5, <c>9 0 R</c> followed by
    /// 1,100 spaces, and object 9, <c>10</c>, and indexes them in cross-reference stream 7, the newest section, whose
    /// <c>/Size</c> names object 5 beside an <c>/Index</c> the rows are numbered by. A reader that reads object 5 whole finds
    /// a valid file but for that indirect <c>/Size</c>.
    /// </summary>
    public static byte[] StreamSizedThroughAReferenceOverAnOlderSection(bool olderStream)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var first = file.Position;

        if (olderStream)
        {
            var rows = Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), (1, first, 0)], Rows.Raw);
            file.Stream(4, string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 5 /W [1 4 2] /Root 1 0 R /Length {rows.Length}"), rows);
        }
        else
        {
            file.Text(string.Create(
                CultureInfo.InvariantCulture,
                $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\ntrailer\n<< /Size 4 /Root 1 0 R >>\n"));
        }

        file.StartXRef(first);
        file.Object(5, "9 0 R" + new string(' ', 1100));
        file.Object(9, "10");
        var stream = file.Position;
        var data = Encode([(1, file.OffsetOf(5), 0), (1, stream, 0), (1, file.OffsetOf(9), 0)], Rows.Raw);
        file.Stream(
            7,
            string.Create(CultureInfo.InvariantCulture, $"/Type /XRef /Size 5 0 R /Index [5 1 7 1 9 1] /W [1 4 2] /Root 1 0 R /Prev {first} /Length {data.Length}"),
            data);
        file.StartXRef(stream);
        return file.ToArray();
    }

    /// <summary>
    /// A file of one revision, whose cross-reference stream 5 indexes objects 0 to 39, the page object 39 last, under
    /// <c>/Filter [/ASCIIHexDecode /FlateDecode]</c> and a <c>/Length</c> that names object 4, which only stream 5 indexes. Its
    /// Flate data is rows 0 to 38 deflated, then a stored block that holds the page's row, with no checksum; its hex text
    /// lacks its last digit, a 0 the page's row ends in, and its <c>&gt;</c>. The rows decode to 280 bytes. Read whole, the
    /// file is valid but for the hex text's end and the checksum.
    /// </summary>
    public static byte[] HexFlateRowsLackingTheirLastDigit()
    {
        using var output = new MemoryStream();
        var offsets = new Dictionary<int, long>();

        void Text(string text) => output.Write(Encoding.Latin1.GetBytes(text));

        void Object(int number, string body)
        {
            offsets[number] = output.Position;
            Text(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));
        }

        static byte[] Row(int type, long second, int third) =>
            [(byte)type, (byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third];

        Text("%PDF-1.5\n");
        Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Object(2, "<< /Type /Pages /Kids [39 0 R] /Count 1 >>");
        Object(39, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var four = output.Position;
        var five = four + "4 0 obj\n000000\nendobj\n".Length;
        var head = new List<byte>();

        for (var i = 0; i < 39; i++)
        {
            head.AddRange(i switch
            {
                0 => Row(0, 0, 65535),
                1 => Row(1, offsets[1], 0),
                2 => Row(1, offsets[2], 0),
                4 => Row(1, four, 0),
                5 => Row(1, five, 0),
                _ => Row(0, 0, 0),
            });
        }

        using var deflated = new MemoryStream();
        using var deflate = new DeflateStream(deflated, CompressionLevel.SmallestSize, leaveOpen: true);
        deflate.Write([.. head]);

        // Flushed, not closed: the deflate data ends synced, with no final block, and the stored block after it is the last.
        deflate.Flush();
        var zlib = new List<byte> { 0x78, 0xDA };
        zlib.AddRange(deflated.ToArray());
        var tail = Row(1, offsets[39], 0);
        zlib.AddRange([0x01, (byte)tail.Length, 0, (byte)~tail.Length, 0xFF]);
        zlib.AddRange(tail);
        var hex = Convert.ToHexString([.. zlib])[..^1];

        Object(4, hex.Length.ToString("D6", CultureInfo.InvariantCulture));
        Text(string.Create(
            CultureInfo.InvariantCulture,
            $"5 0 obj\n<< /Type /XRef /Size 40 /W [1 4 2] /Filter [/ASCIIHexDecode /FlateDecode] /Root 1 0 R /Length 4 0 R >>\nstream\n{hex}\nendstream\nendobj\nstartxref\n{five}\n%%EOF\n"));
        return output.ToArray();
    }

    /// <summary>
    /// A file of two classic tables. The first indexes the catalog, the page tree, the page and object 12, the highest
    /// number; the second, an update, writes the catalog, the page tree and the page again, indexes them with object 4, a
    /// page the tree does not list, and object 9, which holds the first table's offset after <paramref name="padding"/>
    /// spaces, and names that table through <c>/Prev 9 0 R</c>. Both trailers give <c>/Size 13</c>.
    /// </summary>
    public static byte[] UpdateHidingItsHighestNumber(int padding)
    {
        using var file = new Writer("1.4");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(12, "(twelve)");
        var first = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 4\n0000000000 65535 f\r\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\n12 1\n{file.OffsetOf(12):D10} 00000 n\r\ntrailer\n<< /Size 13 /Root 1 0 R >>\nstartxref\n{first}\n%%EOF\n"));
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Object(9, new string(' ', padding) + first.ToString(CultureInfo.InvariantCulture));
        var second = file.Position;
        file.Text(string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n1 4\n{file.OffsetOf(1):D10} 00000 n\r\n{file.OffsetOf(2):D10} 00000 n\r\n{file.OffsetOf(3):D10} 00000 n\r\n{file.OffsetOf(4):D10} 00000 n\r\n9 1\n{file.OffsetOf(9):D10} 00000 n\r\ntrailer\n<< /Size 13 /Root 1 0 R /Prev 9 0 R >>\nstartxref\n{second}\n%%EOF\n"));
        return file.ToArray();
    }

    /// <summary>
    /// A file of one revision whose cross-reference stream 5 numbers 40 rows, 39 the page's, and takes its <c>/Length</c>
    /// from object 4 when <paramref name="deferred"/>, which only it places. Its rows pass through three filters, the first
    /// lacking its end marker and ending inside a unit: with <paramref name="hex"/>,
    /// <c>/Filter [/ASCIIHexDecode /RunLengthDecode /FlateDecode]</c>, the hexadecimal digits short of their last;
    /// otherwise <c>/Filter [/ASCII85Decode /FlateDecode /RunLengthDecode]</c>, the last ASCII85 group partial. RunLength
    /// writes literal runs of 128 bytes.
    /// </summary>
    public static byte[] RowsThroughThreeFilters(bool deferred, bool hex) =>
        RowsThroughFilters(deferred, hex ? ["AHx", "RL", "Fl"] : ["A85", "Fl", "RL"]);

    /// <summary>
    /// A file as <see cref="RowsThroughThreeFilters"/> writes it, its rows passing through <paramref name="filters"/>, as
    /// <c>/Filter</c> names them: <c>A85</c>, <c>AHx</c>, <c>Fl</c> or <c>RL</c>. The first is ASCII85, its last group
    /// partial and no <c>~&gt;</c>, or ASCIIHex short of its last digit and its <c>&gt;</c>.
    /// </summary>
    public static byte[] RowsThroughFilters(bool deferred, string[] filters)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [39 0 R] /Count 1 >>");
        file.Object(39, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var four = file.Position;
        var at = four + "4 0 obj\n000000\nendobj\n".Length;
        var rows = new (int Type, long Second, int Third)[40];
        rows[0] = (0, 0, 65535);
        rows[1] = (1, file.OffsetOf(1), 0);
        rows[2] = (1, file.OffsetOf(2), 0);
        rows[4] = (1, four, 0);
        rows[5] = (1, at, 0);
        rows[39] = (1, file.OffsetOf(39), 0);
        var data = Encode(rows, Rows.Raw);

        for (var i = filters.Length - 1; i >= 0; i--)
        {
            data = filters[i] switch
            {
                "A85" => Encoding.ASCII.GetBytes(Ascii85(data)),
                "AHx" => Encoding.ASCII.GetBytes(Convert.ToHexString(data)[..^1]),
                "Fl" => Deflate(data),
                "RL" => RunLength(data),
                _ => throw new ArgumentOutOfRangeException(nameof(filters), filters[i], "No such filter."),
            };
        }

        var names = string.Join(' ', Array.ConvertAll(filters, filter => filter switch
        {
            "A85" => "/ASCII85Decode",
            "AHx" => "/ASCIIHexDecode",
            "Fl" => "/FlateDecode",
            _ => "/RunLengthDecode",
        }));
        var length = data.Length.ToString("D6", CultureInfo.InvariantCulture);
        file.Object(4, length);
        file.Stream(5, $"/Type /XRef /Size 40 /W [1 4 2] /Filter [{names}] /Root 1 0 R /Length {(deferred ? "4 0 R" : length)}", data);
        file.StartXRef(at);
        return file.ToArray();

        static byte[] Deflate(byte[] bytes)
        {
            using var output = new MemoryStream();

            using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            {
                zlib.Write(bytes);
            }

            return output.ToArray();
        }

        static byte[] RunLength(byte[] bytes)
        {
            var runs = new List<byte>();

            for (var i = 0; i < bytes.Length; i += 128)
            {
                var count = Math.Min(128, bytes.Length - i);
                runs.Add((byte)(count - 1));
                runs.AddRange(bytes.AsSpan(i, count));
            }

            runs.Add(128);
            return [.. runs];
        }
    }

    /// <summary>
    /// A file of <paramref name="count"/> revisions, each a cross-reference stream whose <c>/Length</c> names an object only
    /// its own rows place, its rows ending in <paramref name="endOfLine"/> before <c>endstream</c>, then
    /// <paramref name="run"/> spaces before <c>endobj</c>: valid, its searches reading on through each run.
    /// </summary>
    public static byte[] UpdatesWithDeferredLengthsBeforeWhiteSpace(int count, int run, string endOfLine)
    {
        using var file = new Writer("1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var previous = -1L;

        for (var i = 0; i < count; i++)
        {
            var length = 4 + (2 * i);
            var stream = length + 1;
            file.Object(length, Invariant($"{(i == 0 ? 6 : 2) * 7}"));
            var at = file.Position;
            (int Type, long Second, int Third)[] own = [(1, file.OffsetOf(length), 0), (1, at, 0)];
            var rows = i == 0
                ? Encode([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0), (1, file.OffsetOf(3), 0), .. own], Rows.Raw)
                : Encode(own, Rows.Raw);
            file.Text(Invariant(
                $"{stream} 0 obj\n<< /Type /XRef /Size {stream + 1} /W [1 4 2] /Index [{(i == 0 ? "0 6" : $"{length} 2")}] /Root 1 0 R{(previous < 0 ? string.Empty : $" /Prev {previous}")} /Length {length} 0 R >>\nstream\r\n"));
            file.Bytes(rows);
            file.Text(endOfLine + "endstream" + new string(' ', run) + "endobj\n");
            file.StartXRef(at);
            previous = at;
        }

        return file.ToArray();

        static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A file of <paramref name="spenders"/> revisions, newest first in the file, each a cross-reference stream whose
    /// <c>/Length</c> names an object only its own rows place, and each naming the next through <c>/Prev</c>, 1,024 spaces
    /// past the rows of the one before — more than a search for a misplaced section spans —: the data of each runs over
    /// the streams after it and <paramref name="padding"/> spaces to the one <c>endstream</c> they share, at the end of the
    /// file, as its length gives. Searched for it one after the other, past their first window, the streams read the file
    /// about once each. With <paramref name="cutTarget"/>, the oldest revision comes first in the file, before them: stream
    /// 5, whose <c>/Length</c>, object 4, which only its own rows place, holds the length after 1,100 spaces — a
    /// <c>MaxObjectLength</c> of 1,024 cuts it before its value —, whose rows of objects 4, 5 and 3 lose their last 3 bytes,
    /// the page's row lacking, and whose <c>endstream</c> 100 spaces part from its <c>endobj</c>, which object 20 follows —
    /// or, with <paramref name="glued"/>, 60 regular characters glued to it, which make it no keyword, then an end-of-line.
    /// The newest stream indexes the catalog and the page tree, and the page where no such revision does.
    /// </summary>
    public static byte[] UpdatesSpendingTheSearches(int spenders, int padding, bool cutTarget, bool glued = false)
    {
        // Every offset and length is written ten digits wide: where each stream and its data lie is read once, then written.
        var previous = new long[spenders];
        var lengths = new long[spenders];
        _ = Build(out var at, out var data, out var target, out var end);

        for (var i = 0; i < spenders; i++)
        {
            previous[i] = i + 1 < spenders ? at[i + 1] : target;
            lengths[i] = end - data[i];
        }

        return Build(out _, out _, out _, out _);

        byte[] Build(out long[] streams, out long[] starts, out long oldest, out long shared)
        {
            using var file = new Writer("1.5");
            file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
            oldest = -1;

            if (cutTarget)
            {
                file.Object(4, new string(' ', 1100) + "18");
                oldest = file.Position;
                file.Text("5 0 obj\n<< /Type /XRef /Size 6 /W [1 4 2] /Index [4 2 3 1] /Root 1 0 R /Length 4 0 R >>\nstream\n");
                file.Bytes(Encode([(1, file.OffsetOf(4), 0), (1, oldest, 0), (1, file.OffsetOf(3), 0)], Rows.Raw)[..^3]);
                file.Text("\nendstream" + (glued ? new string('x', 60) + "\n" : new string(' ', 100)) + "endobj\n");
            }

            for (var i = 0; i < spenders; i++)
            {
                file.Object(20 + (2 * i), lengths[i].ToString("D10", CultureInfo.InvariantCulture));
            }

            streams = new long[spenders];
            starts = new long[spenders];

            for (var i = 0; i < spenders; i++)
            {
                // The data of the stream before takes in 1,024 spaces, more than a search for a misplaced section spans.
                if (i > 0)
                {
                    file.Text(new string(' ', 1024));
                }

                var length = 20 + (2 * i);
                streams[i] = file.Position;
                var rows = new List<(int Type, long Second, int Third)>();

                if (i == 0)
                {
                    rows.AddRange([(0, 0, 65535), (1, file.OffsetOf(1), 0), (1, file.OffsetOf(2), 0)]);

                    if (!cutTarget)
                    {
                        rows.Add((1, file.OffsetOf(3), 0));
                    }
                }

                var index = string.Create(CultureInfo.InvariantCulture, $"{(i == 0 ? $"0 {rows.Count} " : string.Empty)}{length} 2");
                var prev = i + 1 < spenders || cutTarget
                    ? string.Create(CultureInfo.InvariantCulture, $" /Prev {previous[i]:D10}")
                    : string.Empty;
                rows.AddRange([(1, file.OffsetOf(length), 0), (1, streams[i], 0)]);
                file.Text(string.Create(
                    CultureInfo.InvariantCulture,
                    $"{length + 1} 0 obj\n<< /Type /XRef /Size 40 /W [1 4 2] /Index [{index}] /Root 1 0 R{prev} /Length {length} 0 R >>\nstream\n"));
                starts[i] = file.Position;
                file.Bytes(Encode([.. rows], Rows.Raw));
            }

            file.Text(new string(' ', padding));
            shared = file.Position;
            file.Text("\nendstream\nendobj\n");
            file.StartXRef(spenders > 0 ? streams[0] : oldest);
            return file.ToArray();
        }
    }

    private enum Rows
    {
        Raw,
        Flate,
        PngFlate,
    }

    /// <summary>Writes rows of [1 4 2] bytes, as they are, compressed, or predicted with PNG's None filter and compressed.</summary>
    private static byte[] Encode((int Type, long Second, int Third)[] rows, Rows encoding)
    {
        var data = new List<byte>();

        foreach (var (type, second, third) in rows)
        {
            if (encoding == Rows.PngFlate)
            {
                data.Add(0);
            }

            data.AddRange([(byte)type, (byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third]);
        }

        return encoding == Rows.Raw ? [.. data] : Compress([.. data]);
    }

    /// <summary>Writes <paramref name="bytes"/> in ASCII85, whole groups but the last, with no <c>z</c> and no <c>~&gt;</c>.</summary>
    private static string Ascii85(ReadOnlySpan<byte> bytes)
    {
        var text = new StringBuilder();
        Span<char> digits = stackalloc char[5];

        for (var i = 0; i < bytes.Length; i += 4)
        {
            var count = Math.Min(4, bytes.Length - i);
            uint value = 0;

            for (var j = 0; j < 4; j++)
            {
                value = (value << 8) | (j < count ? bytes[i + j] : 0u);
            }

            for (var j = 4; j >= 0; j--)
            {
                digits[j] = (char)('!' + (value % 85));
                value /= 85;
            }

            text.Append(digits[..(count + 1)]);
        }

        return text.ToString();
    }

    /// <summary>
    /// The header of object <paramref name="number"/>, generation 0, as a load reads it where a row places it, and as a
    /// rebuild's scan does not find it: written after a <c>%</c> on its line, which the scan reads as a comment, as a load
    /// lexing the line from its start would (#171), while a row that places the object
    /// <see cref="HiddenHeaderLead"/> bytes past where the text starts, at its number, is read from there. A test that needs
    /// an object its row reaches and no rebuild does writes its header with this — a comment between the tokens did once,
    /// until the scan came to read comments as a load does (#261), and then a sign before the generation, until it came to
    /// read signs (#327) —, so that only this changes if the scan's reading changes again.
    /// </summary>
    public static string HiddenHeader(int number) => string.Create(CultureInfo.InvariantCulture, $"%{number} 0 obj");

    /// <summary>How many bytes past the start of <see cref="HiddenHeader"/>'s text its header starts, where a row places it.</summary>
    public const int HiddenHeaderLead = 1;

    /// <summary>Compresses data in stored blocks, which show it as written.</summary>
    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Writes a file object by object, knowing where each starts.</summary>
    private sealed class Writer : IDisposable
    {
        private readonly MemoryStream _output = new();
        private readonly Dictionary<int, long> _offsets = [];

        public Writer(string version) => Text($"%PDF-{version}\n");

        public long Position => _output.Position;

        public long OffsetOf(int number) => _offsets[number];

        public void Text(string text) => _output.Write(Encoding.Latin1.GetBytes(text));

        public void Bytes(byte[] bytes) => _output.Write(bytes);

        public void Object(int number, string body)
        {
            _offsets[number] = Position;
            Text(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n"));
        }

        public void Stream(int number, string entries, byte[] data, string endOfLine = "\n")
        {
            _offsets[number] = Position;
            Text(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< {entries} >>\nstream\n"));
            _output.Write(data);
            Text(endOfLine + "endstream\nendobj\n");
        }

        public void StartXRef(long offset) => Text(string.Create(CultureInfo.InvariantCulture, $"startxref\n{offset}\n%%EOF\n"));

        public byte[] ToArray() => _output.ToArray();

        public void Dispose() => _output.Dispose();
    }
}
