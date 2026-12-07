using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A number the file names counts toward what new objects are numbered above only within the document's
/// <see cref="PdfReaderLimits.MaxIndexEntries"/> above the highest number its index defines: a huge one — a damaged or hostile
/// file's <c>/Size</c>, or a stray reference — is left out and reported once, so that numbers are left to give (#662).
/// </summary>
public sealed class NamedNumberBoundTests
{
    private static readonly PdfName Note = PdfName.Get("Note");

    private static PdfSaveOptions Incremental { get; } = new() { Mode = PdfSaveMode.Incremental };

    /// <summary>The ways a file names a huge number, each in a file defining objects 1 to 5.</summary>
    public static TheoryData<string> HugeNames { get; } = new()
    {
        "size 2147483647",
        "size 2147483649",
        "size 9223372036854775807",
        "object",
        "trailer",
    };

    [Theory]
    [MemberData(nameof(HugeNames))]
    public void A_huge_number_the_file_names_leaves_numbers_to_give_and_is_reported_once(string shape)
    {
        using var document = PdfDocument.Open(Huge(shape));

        var added = document.AddObject(PdfString.FromText("note"));
        var second = document.AddObject(PdfNull.Instance);

        added.Id.Should().Be(new PdfObjectId(6), "the huge number is left out, and 5 is the highest defined");
        second.Id.Should().Be(new PdfObjectId(7));
        Reports(document.Diagnostics).Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(HugeNames))]
    public void An_update_past_a_huge_number_reopens_with_the_new_object(string shape)
    {
        using var document = PdfDocument.Open(Huge(shape));
        NoteInCatalog(document);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        Reports(document.Diagnostics).Should().Be(1);
        using var updated = PdfDocument.Open(output.ToArray());
        updated.GetObject(6).Should().BeOfType<PdfString>().Which.ToText().Should().Be("note");
        updated.Catalog!.Get(Note).Should().BeOfType<PdfString>();
    }

    [Theory]
    [MemberData(nameof(HugeNames))]
    public void A_full_rewrite_past_a_huge_number_reopens_with_the_new_object(string shape)
    {
        using var document = PdfDocument.Open(Huge(shape));
        NoteInCatalog(document);

        var output = new MemoryStream();
        document.Save(output);

        Reports(document.Diagnostics).Should().Be(1);
        using var rewritten = PdfDocument.Open(output.ToArray());
        rewritten.WasRepaired.Should().BeFalse();
        rewritten.Catalog!.Get(Note).Should().BeOfType<PdfString>().Which.ToText().Should().Be("note");
    }

    [Fact]
    public void An_update_that_numbers_its_own_objects_past_a_huge_size_is_not_refused()
    {
        using var document = PdfDocument.Open(Huge("size 2147483649"));
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Extra"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = PdfDocument.Open(output.ToArray());
        ((PdfReference)updated.Catalog![PdfName.Get("Extra")]!).Id.Should().Be(new PdfObjectId(6));
        Reports(document.Diagnostics).Should().Be(1);
    }

    [Theory]
    [InlineData("/Size 26", 26, 0)]
    [InlineData("/Size 27", 6, 1)]
    [InlineData("/Info 25 0 R", 26, 0)]
    [InlineData("/Info 26 0 R", 6, 1)]
    public void A_trailers_number_counts_up_to_the_limit_above_the_highest_defined(string trailer, int expected, int reports)
    {
        // The highest number defined is 5: with 20 index entries, 25 is the highest that counts.
        var text = trailer.StartsWith("/Info", StringComparison.Ordinal)
            ? Text(Small(trailer))
            : Text(Small()).Replace("/Size 6", trailer, StringComparison.Ordinal);
        using var document = PdfDocument.Open(Encoding.Latin1.GetBytes(text), Limited(20));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(expected);
        Reports(document.Diagnostics).Should().Be(reports);
    }

    [Theory]
    [InlineData("[25 0 R]", 26, 0)]
    [InlineData("[26 0 R]", 6, 1)]
    [InlineData("[26 0 R 27 0 R 15 0 R]", 16, 1)]
    [InlineData("[25 0 R 26 0 R]", 27, 1)]
    [InlineData("[25 0 R 26 0 R 30 0 R 1 0 R]", 31, 1)]
    public void A_reference_inside_an_object_counts_up_to_the_limit_above_the_highest_defined(string body, int expected, int reports)
    {
        // A number counted at the window's top and one left out just past it: the first number given skips the one left out.
        using var document = PdfDocument.Open(Small(extra: body), Limited(20));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(expected);
        Reports(document.Diagnostics).Should().Be(reports);
    }

    [Theory]
    [InlineData(24, 25, 0)]
    [InlineData(25, 5, 1)]
    public void The_object_stream_a_compressed_entry_names_counts_up_to_the_limit_above_the_highest_defined(int stream, int expected, int reports)
    {
        // Objects 0 to 3 and object 4 placed in object stream `stream`: the highest number defined is 4.
        using var document = PdfDocument.Open(CompressedIn(stream), Limited(20));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(expected);
        Reports(document.Diagnostics).Should().Be(reports);
    }

    [Fact]
    public void New_numbers_skip_every_number_left_out_when_they_reach_the_least()
    {
        using var document = PdfDocument.Open(Small(extra: "[26 0 R 40 0 R]"), Limited(20));
        var given = new List<int>();

        for (var i = 0; i < 21; i++)
        {
            given.Add(document.AddObject(PdfNull.Instance).Id.Number);
        }

        given.Should().Equal([.. Enumerable.Range(6, 20), 41]);
        document.GetObject(26).Should().BeOfType<PdfNull>();
        document.GetObject(40).Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void An_update_numbers_its_own_objects_past_a_number_left_out_next_to_the_window()
    {
        using var document = PdfDocument.Open(Small(extra: "[25 0 R 26 0 R]"), Limited(20));
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Extra"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = PdfDocument.Open(output.ToArray(), Limited(20));
        ((PdfReference)updated.Catalog![PdfName.Get("Extra")]!).Id.Should().Be(new PdfObjectId(27));
        updated.GetObject(25).Should().BeOfType<PdfNull>();
        updated.GetObject(26).Should().BeOfType<PdfNull>();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_number_counts_up_to_a_third_of_the_files_length(int past, bool counts)
    {
        // qpdf ignores an object number of a third of the file's length or more: a new number stays below it.
        var length = Small(trailer: "/Info 100 0 R").Length;
        var number = (length / 3) + past;
        number.ToString(CultureInfo.InvariantCulture).Length.Should().Be(3, "the file's length does not change with the number");
        using var document = PdfDocument.Open(Small(trailer: $"/Info {number} 0 R"));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(counts ? number + 1 : 6);
        Reports(document.Diagnostics).Should().Be(counts ? 0 : 1);
    }

    [Theory]
    [InlineData("size", "named by a trailer's /Size,")]
    [InlineData("trailer", "named by a reference in a trailer,")]
    [InlineData("object", "named by a reference inside object 5,")]
    public void The_report_names_the_least_number_left_out_and_where_the_file_names_it(string shape, string where)
    {
        using var document = PdfDocument.Open(Huge(shape == "size" ? "size 2147483647" : shape));

        document.AddObject(PdfNull.Instance);

        var message = Report(document.Diagnostics).Message;
        message.Should().Contain(shape == "size" ? "Object number 2147483646," : "Object number 2147483647,");
        message.Should().Contain(where);
        message.Should().Contain("PdfReaderLimits.MaxIndexEntries, 8388607,").And.Contain("the index defines, 5, or past a third of the file's length,");
        message.Should().NotContain("highest left out");
    }

    [Fact]
    public void The_report_names_the_least_and_the_highest_number_left_out()
    {
        using var document = PdfDocument.Open(Small(trailer: "/Info 902 0 R", extra: "[901 0 R << /A 900 0 R >>]"), Limited(100));

        document.AddObject(PdfNull.Instance);

        Report(document.Diagnostics).Message.Should().Contain("Object number 900, named by a reference inside object 5 (the highest left out is 902),");
    }

    [Fact]
    public void The_report_names_a_compressed_entrys_object_stream()
    {
        using var document = PdfDocument.Open(CompressedIn(200), Limited(20));

        document.AddObject(PdfNull.Instance);

        Report(document.Diagnostics).Message.Should().Contain("Object number 200, named as the object stream of compressed object 4,");
    }

    [Fact]
    public void A_scan_a_guard_stops_reports_nothing()
    {
        var input = Small(trailer: "/Info 2147483647 0 R", extra: "[[[[[[1 0 R]]]]]]");
        var limits = PdfReaderLimits.Default with { MaxNestingDepth = 4 };
        using var document = PdfDocument.Open(input, new PdfReaderOptions { ThrowOnLimit = true, Limits = limits });

        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<PdfLimitExceededException>();

        Reports(document.Diagnostics).Should().Be(0);
    }

    [Fact]
    public void A_number_the_index_defines_past_the_window_is_named_without_report()
    {
        // Object 500, defined in a file of a few hundred bytes, lies past a third of its length; the catalog names it.
        using var document = PdfDocument.Open(DefinedPastAThird());

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(501);
        Reports(document.Diagnostics).Should().Be(0);
    }

    [Fact]
    public void The_report_names_where_the_least_number_left_out_is_first_named()
    {
        using var document = PdfDocument.Open(Small(trailer: "/Info 900 0 R", extra: "[900 0 R]"), Limited(20));

        document.AddObject(PdfNull.Instance);

        Report(document.Diagnostics).Message.Should().Contain("Object number 900, named by a reference in a trailer,");
    }

    [Fact]
    public void A_number_above_the_range_left_out_is_not_brought_back_into_it()
    {
        using var document = PdfDocument.Open(Small(extra: "[26 0 R]"), Limited(20));
        document.SetObject(new PdfObjectId(50), PdfNull.Instance);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(51);
    }

    [Theory]
    [InlineData(5, 100, 600, 105)]
    [InlineData(5, 100, 300, 100)]
    [InlineData(500, 100, 300, 100)]
    public void The_window_is_the_tighter_of_the_limit_above_the_highest_defined_and_a_third_of_the_length(long defined, int limit, long length, long ceiling) =>
        ReferencedNumbers.Ceiling(defined, limit, length).Should().Be(ceiling);

    private static void NoteInCatalog(PdfDocument document)
    {
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(Note, document.AddObject(PdfString.FromText("note")));
        document.SetObject(new PdfObjectId(1), catalog);
    }

    private static int Reports(PdfDiagnostics diagnostics)
    {
        var count = 0;

        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCodes.ObjectNumberPastIndex)
            {
                diagnostic.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
                count++;
            }
        }

        return count;
    }

    private static PdfDiagnostic Report(PdfDiagnostics diagnostics)
    {
        foreach (var diagnostic in diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCodes.ObjectNumberPastIndex)
            {
                return diagnostic;
            }
        }

        throw new InvalidOperationException("No report.");
    }

    private static PdfReaderOptions Limited(int entries) => new() { Limits = PdfReaderLimits.Default with { MaxIndexEntries = entries } };

    /// <summary>A file defining objects 1 to 5 that names a huge number in the way <paramref name="shape"/> says.</summary>
    private static byte[] Huge(string shape) => shape switch
    {
        "object" => Small(extra: "[2147483647 0 R]"),
        "trailer" => Small(trailer: "/Info 2147483647 0 R"),
        _ => Encoding.Latin1.GetBytes(Text(Small()).Replace("/Size 6", "/Size " + shape["size ".Length..], StringComparison.Ordinal)),
    };

    private static byte[] Small(string? trailer = null, string? extra = null) =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /Title (Original) >>")
            .WithObject(5, extra ?? "<< /N 5 >>")
            .BuildClassic(1, trailerEntries: trailer);

    /// <summary>Objects 1 to 3 and a cross-reference stream placing object 4 in object stream <paramref name="stream"/>, which nothing defines.</summary>
    private static byte[] CompressedIn(int stream)
    {
        var file = new MemoryStream();
        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));
        var offsets = new long[4];
        Write("%PDF-1.5\n");
        offsets[1] = file.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = file.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        offsets[3] = file.Position;
        var rows = new MemoryStream();

        void Row(byte type, long second, int third)
        {
            rows.WriteByte(type);
            rows.Write([(byte)(second >> 24), (byte)(second >> 16), (byte)(second >> 8), (byte)second, (byte)(third >> 8), (byte)third]);
        }

        Row(0, 0, 65_535);
        Row(1, offsets[1], 0);
        Row(1, offsets[2], 0);
        Row(1, offsets[3], 0);
        Row(2, stream, 0);
        Write($"3 0 obj\n<< /Type /XRef /Size 5 /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n");
        file.Write(rows.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{offsets[3]}\n%%EOF\n");
        return file.ToArray();
    }

    /// <summary>Objects 1, 2 and 500, the catalog naming 500, indexed by a cross-reference stream whose /Index skips to 500.</summary>
    private static byte[] DefinedPastAThird()
    {
        var file = new MemoryStream();
        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));
        Write("%PDF-1.5\n");
        var one = file.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R /Extra 500 0 R >>\nendobj\n");
        var two = file.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var five = file.Position;
        Write("500 0 obj\n<< /N 500 >>\nendobj\n");
        var three = file.Position;
        var rows = new MemoryStream();

        void Row(byte type, long second, int third)
        {
            rows.WriteByte(type);
            rows.Write([(byte)(second >> 8), (byte)second, (byte)third]);
        }

        Row(0, 0, 255);
        Row(1, one, 0);
        Row(1, two, 0);
        Row(1, three, 0);
        Row(1, five, 0);
        Write($"3 0 obj\n<< /Type /XRef /Size 501 /Index [0 4 500 1] /W [1 2 1] /Root 1 0 R /Length {rows.Length} >>\nstream\n");
        file.Write(rows.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{three}\n%%EOF\n");
        file.Length.Should().BeLessThan(1500, "object 500 lies past a third of the file's length");
        return file.ToArray();
    }

    private static string Text(byte[] bytes) => Encoding.Latin1.GetString(bytes);
}
