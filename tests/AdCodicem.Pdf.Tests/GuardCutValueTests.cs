using System.Globalization;
using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using AdCodicem.Pdf.Validation.Rules;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A stream's <c>/Length</c>, <c>/Filter</c> or <c>/DecodeParms</c> that leads to an object one of the reader's guards cut,
/// or left out of the index: what the cut left of it — null, a token it parted, a whole value it may yet go on past — is
/// the guard's, which reported it, and not a value the file gave (#224, #263).
/// </summary>
public class GuardCutValueTests
{
    private const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 4 0 R /Resources << >> >>";

    private static readonly PdfReaderOptions ObjectGuard = new() { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };

    /// <summary>
    /// The spaces after an object's two-digit integer that make <see cref="ObjectGuard"/> end its window two bytes into the
    /// <c>endobj</c> after it, its header <c>N 0 obj</c> one digit long: the integer is whole, and starts no reference.
    /// </summary>
    private const int IntoEndObjAfterTwoDigits = 1024 - 8 - 2 - 1 - 2;

    [Theory]
    [InlineData("before the value", "0 0 m")]
    [InlineData("after the value", "0 0 m")]
    [InlineData("after a wrong value", "0 0 m")]
    [InlineData("inside the value", "0 0 m 10 10 l S")]
    public void A_length_a_guard_cut_is_not_judged_and_the_data_is_found_by_its_endstream(string cut, string data)
    {
        // Object 20, the /Length, runs past MaxObjectLength: before its value, which read as null; after it, or after a
        // wrong one; or inside "15", which read as 1. Each was reported as the file's fault but the one after the right
        // value — "holds null", "declared 4 bytes", "declared 1 bytes" (#224). The data is found by its endstream, and only
        // the guard is reported.
        var twenty = cut switch
        {
            "before the value" => new string(' ', 3000) + "5",
            "after the value" => "5" + new string(' ', 3000),
            "after a wrong value" => "4" + new string(' ', 3000),
            _ => new string(' ', 1024 - "20 0 obj\n".Length - 1) + "15" + new string(' ', 100),
        };
        var file = ContentLengthIn(twenty, data);
        using var document = new PdfReader(ObjectGuard).Open(file);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.GetRawBytes().ToArray().Should().Equal(Encoding.ASCII.GetBytes(data));
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.TryGetStreamLengthFault(4, out _).Should().BeFalse();
        document.Reader.IsCutAtLimit(20).Should().BeTrue();

        // Read whole, a wrong value is the file's.
        using var control = new PdfReader().Open(file);
        control.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal(Encoding.ASCII.GetBytes(data));
        control.Diagnostics.Select(entry => entry.Message).Should().Equal(
            cut == "after a wrong value" ? ["The stream declared 4 bytes but ended after 5."] : []);
    }

    [Theory]
    [InlineData("/Length 20 0 R", "4", true)]
    [InlineData("/Length 20 0 R", "-4", true)]
    [InlineData("/Length 20 0 R", "4.5", true)]
    [InlineData("/Length 20 0 R", "/Four", true)]
    [InlineData("/Length 20 0 R", "true", true)]
    [InlineData("/Length 20 0 R", "[4]", false)]
    [InlineData("/Length 20 0 R", "<< /A 4 >>", false)]
    [InlineData("/Length 5 /Filter /FlateDecode /DecodeParms << /Predictor 20 0 R >>", "99", true)]
    [InlineData("/Length 5 /Filter 20 0 R", "/FlateDecode", true)]
    [InlineData("/Length 5 /Filter [20 0 R]", "/FlateDecode", true)]
    [InlineData("/Length 5 /Filter 20 0 R", "[/FlateDecode]", false)]
    [InlineData("/Length 5 /Filter /FlateDecode /DecodeParms 20 0 R", "<< /Predictor 99 >>", false)]
    public void A_stream_s_value_a_cut_object_holds_whole_is_judged_as_the_file_s_and_a_container_stays_the_guard_s(
        string entries, string twenty, bool judged)
    {
        // Object 4's /Length, /Filter or /DecodeParms names object 20, which holds a value, then a string MaxObjectLength cuts:
        // the value before the cut is whole, the parser keeping no token a guard's edge parts, and a length, a filter's name
        // or a number is judged as read whole, its fault reported as there; an array or a dictionary the cut may have left
        // open stays the guard's, as null does, and nothing is said of it (#425).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< " + entries + " >>\nstream\n0 0 m\nendstream"),
            [20] = file.Object(20, twenty + " (" + new string('x', 3000) + ")"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        using var guarded = new PdfReader(ObjectGuard).Open(file.Bytes);
        using var whole = new PdfReader().Open(file.Bytes);

        _ = guarded.GetObject(new PdfObjectId(4)).AsStream().Required().Decode(guarded.Diagnostics);
        _ = whole.GetObject(new PdfObjectId(4)).AsStream().Required().Decode(whole.Diagnostics);

        var said = OfTheStream(whole);
        said.Should().NotBeEmpty("read whole, the value is the file's fault");
        OfTheStream(guarded).Should().Equal(judged ? said : []);
        guarded.Reader.IsCutAtLimit(20).Should().BeTrue();

        // What is said of the stream's data and filters; object 20's own syntax, read whole, is no part of it.
        static List<string> OfTheStream(PdfDocument document) => document.Diagnostics
            .Where(entry => entry.Code.Value.StartsWith("stream.", StringComparison.Ordinal) || entry.Code.Value.StartsWith("filter.", StringComparison.Ordinal))
            .Select(entry => entry.Code + ": " + entry.Message)
            .ToList();
    }

    [Fact]
    public void A_reference_under_a_regular_entry_s_generation_the_reader_cannot_produce_is_unreadable_not_missing()
    {
        // The newest section places object 5, under generation 1, outside the file, and MaxXRefSectionCount leaves the older
        // one unread: the index is rebuilt, keeping the row the chain gave, and 5 is one the reader cannot produce. Stream 4's
        // /Length names it under that generation: only an object stream's member says the generation it carries before it is
        // read (#456), so the length names an object that could not be read, not one the file lacks.
        var file = new HandWrittenFile();
        var older = new Dictionary<int, long> { [6] = file.Object(6, "(six)") };
        var first = file.Table(7, older, "/Size 7");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 5 1 R >>\nstream\n0 0 m\nendstream"),
            [5] = 4000,
        };
        file.Table(6, rows, string.Create(CultureInfo.InvariantCulture, $"/Size 7 /Root 1 0 R /Prev {first}"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 1 } }).Open(file.Bytes);
        document.GetObject(new PdfObjectId(5, 1));

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("0 0 m"u8.ToArray());

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid)
            .Which.Message.Should().Be("The stream's /Length names object 5 1, which could not be read; its data ends after 5 bytes.");
    }

    [Fact]
    public void A_length_a_guard_cut_leaves_a_missing_endstream_the_file_s_fault()
    {
        // The stream lost its endstream: its own endobj ends its data, which is the file's to answer for, whatever its
        // length — the guard cut that, and is not judged.
        var file = ContentLengthIn(new string(' ', 3000) + "5", "0 0 m", endStream: false);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("0 0 m"u8.ToArray());
        var report = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamTruncated).Which;
        report.Message.Should().StartWith(
            "The stream's /Length names object 20 0, which one of the reader's limits cut, and no endstream follows its data");
        report.Message.Should().EndWith("its object's endobj ends it, after 5 bytes.");
    }

    [Fact]
    public void A_length_an_object_stream_s_guard_left_unread_is_not_judged()
    {
        // Object 20, the /Length, is a member of object stream 11 past what MaxDecodedStreamLength lets it decode to: it
        // read as null, and was reported as one that could not be read (#263). It is the guard's.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [4] = (1, file.Object(4, "<< /Length 20 0 R >>\nstream\n0 0 m\nendstream"), 0),
            [11] = (1, FlateObjectStream(file, 11, [(21, "(" + new string('x', 300) + ")"), (20, "5")]), 0),
            [21] = (2, 11, 0),
            [20] = (2, 11, 1),
        };
        file.CrossReferenceStream(12, 22, rows, "/Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("0 0 m"u8.ToArray());
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
        document.Reader.TryGetStreamLengthFault(4, out _).Should().BeFalse();
    }

    [Fact]
    public void A_length_whose_reference_leads_to_an_object_a_guard_left_out_of_the_index_is_not_judged()
    {
        // Object 20, the /Length, holds a reference to object 21, which only an older section places, which
        // MaxXRefSectionCount leaves unread — the newer table numbers no row 21: 21 is unknown, and 20 led to null,
        // reported as no length.
        var file = new HandWrittenFile();
        var older = new Dictionary<int, long> { [21] = file.Object(21, "5") };
        var first = file.Table(22, older, "/Size 22");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 20 0 R >>\nstream\n0 0 m\nendstream"),
            [20] = file.Object(20, "21 0 R"),
        };
        file.Table(21, rows, string.Create(CultureInfo.InvariantCulture, $"/Size 22 /Root 1 0 R /Prev {first}"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("0 0 m"u8.ToArray());
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitXRefSectionCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_deferred_length_a_guard_cut_leaves_a_stream_with_no_endstream_the_guard_s(bool chained)
    {
        // Stream 7 lost its endstream, and its /Length, object 5 — or object 6, which object 5 refers to —, which the newer
        // table places, runs past MaxObjectLength: the section was called malformed because no section placed the length,
        // and the index rebuilt. Without the guard the length is read, and the section with it: the section is the guard's.
        var padded = new string(' ', 3000) + "56";
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R",
            chained ? "6 0 R" : padded,
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: chained ? new Dictionary<int, string> { [6] = padded } : null);
        var text = Encoding.Latin1.GetString(file);
        var at = text.IndexOf("endstream", StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("endstrXam").CopyTo(file, at);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].CutByLimit.Should().BeTrue();
        document.Reader.Structure.Sections[1].Fault.Should().EndWith(
            string.Create(CultureInfo.InvariantCulture, $"the reference {(chained ? 6 : 5)} 0 R, which one of the reader's limits cut"));
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().BeFalse();

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData("21 0 R")]
    [InlineData("20 0 R")]
    public void A_missing_endstream_is_the_file_s_fault_when_a_guard_left_the_length_out_of_the_index(string length)
    {
        // Object 4's /Length leads to object 21, which only an older section places, which MaxXRefSectionCount leaves unread:
        // the length is unknown, and not judged, but the endstream the stream lacks was not reported either (#224).
        var file = new HandWrittenFile();
        var older = new Dictionary<int, long> { [21] = file.Object(21, "5") };
        var first = file.Table(22, older, "/Size 22");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length " + length + " >>\nstream\n0 0 m"),
            [20] = file.Object(20, "21 0 R"),
        };
        file.Table(21, rows, string.Create(CultureInfo.InvariantCulture, $"/Size 22 /Root 1 0 R /Prev {first}"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("0 0 m"u8.ToArray());
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamTruncated).Which.Message.Should().StartWith(
            "The stream's /Length names object 21 0, which one of the reader's limits left out of the index, and no endstream follows its data");
        document.Reader.TryGetStreamLengthFault(4, out var fault).Should().BeTrue();
        fault.Form.Should().Be(StreamLengthForm.ObjectUnindexed);
        fault.Reference.Should().Be(new PdfObjectId(21));
    }

    [Theory]
    [InlineData("cut", "endstream")]
    [InlineData("left out", "endstream")]
    [InlineData("cut", "inner stream")]
    [InlineData("left out", "inner stream")]
    [InlineData("cut", "none")]
    [InlineData("left out", "none")]
    public void Data_a_header_stops_where_a_guard_hid_the_length_is_the_guard_s(string guard, string end)
    {
        // Object 4 embeds a PDF file, whose data spells "1 0 obj" — and holds a stream of its own, whose endstream comes
        // after —, and its /Length, object 10, is one MaxObjectLength cuts or MaxIndexEntries leaves out of the index. The
        // search for its endstream stops at the header the data spells: the file was said to lack the endstream it holds,
        // or the data was taken to the embedded stream's. What decides is the length the guard hid: the data up to the
        // header is the guard's, cut by it, the object's endobj unjudged, and nothing said of the file, whatever follows
        // (#224).
        var embedded = "%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\n" +
            (end == "inner stream" ? "2 0 obj\n<< /Length 5 >>\nstream\nhello\nendstream\nendobj\n" : string.Empty) +
            "trailer\n<< /Root 1 0 R >>\n%%EOF";
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(4, "<< /Type /EmbeddedFile /Length 10 0 R >>\nstream\n" + embedded + (end == "none" ? string.Empty : "\nendstream")),
            [6] = file.Object(6, "(six)"),
            [10] = file.Object(10, (guard == "cut" ? new string(' ', 2000) : string.Empty) + embedded.Length.ToString(CultureInfo.InvariantCulture)),
        };
        file.Table(11, rows, "/Size 11 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 8 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.GetRawBytes().ToArray().Should().Equal("%PDF-1.4\n"u8.ToArray());
        stream.Data.CutByGuard.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
        document.Reader.TryGetStreamLengthFault(4, out _).Should().BeFalse();
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.ObjectEndObjMissing).Should().BeFalse();
    }

    [Theory]
    [InlineData("cut", "next object")]
    [InlineData("left out", "next object")]
    [InlineData("cut", "end of file")]
    [InlineData("left out", "end of file")]
    public void A_missing_endstream_no_header_stops_the_search_at_is_the_file_s_where_a_guard_hid_the_length(string guard, string stop)
    {
        // Object 4, whose /Length a guard hid, lost its endstream and its endobj, and its data spells no header: the search
        // stops at the next object the index places, or at the end of the file. Nothing the guard hides would say where the
        // data ends otherwise: the missing endstream is the file's, as read whole (#224).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };

        if (stop == "end of file")
        {
            WriteOthers();
        }

        rows[4] = file.Position;
        file.Raw("4 0 obj\n<< /Length 10 0 R >>\nstream\nABC\n");

        if (stop == "next object")
        {
            WriteOthers();
        }

        file.Table(11, rows, "/Size 11 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 8 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().BeFalse();
        document.Reader.TryGetStreamLengthFault(4, out var fault).Should().BeTrue();
        fault.Form.Should().Be(guard == "cut" ? StreamLengthForm.ObjectCut : StreamLengthForm.ObjectUnindexed);
        var code = stop == "next object" ? PdfDiagnosticCode.StreamLengthInvalid : PdfDiagnosticCode.StreamTruncated;
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == code).Which.Message.Should().StartWith(
                $"The stream's /Length names object 10 0, which one of the reader's limits {(guard == "cut" ? "cut" : "left out of the index")}, " +
                $"and no endstream follows its data before the {(stop == "next object" ? "next object" : "end of the file")}");

        if (stop == "next object")
        {
            stream.GetRawBytes().ToArray().Should().Equal("ABC\n"u8.ToArray());
        }

        void WriteOthers()
        {
            rows[6] = file.Object(6, "(six)");
            rows[10] = file.Object(10, (guard == "cut" ? new string(' ', 2000) : string.Empty) + "3");
        }
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("left out")]
    public void A_stream_a_guard_hid_the_length_of_ends_at_its_own_endobj_before_a_header(string guard)
    {
        // Object 4, whose /Length a guard hid, lost its endstream; its own endobj, then an object no row places, a stream
        // with an endstream, follow: the endobj, which comes before that object's header, ends the data before any header
        // can, and the missing endstream is the file's (#224).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(4, "<< /Length 10 0 R >>\nstream\nABC"),
        };
        file.Object(30, "<< /Length 3 >>\nstream\nxyz\nendstream");
        rows[6] = file.Object(6, "(six)");
        rows[10] = file.Object(10, (guard == "cut" ? new string(' ', 2000) : string.Empty) + "3");
        file.Table(11, rows, "/Size 11 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 8 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.GetRawBytes().ToArray().Should().Equal("ABC"u8.ToArray());
        stream.Data.CutByGuard.Should().BeFalse();
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamTruncated);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_deferred_length_a_guard_cut_is_not_judged_once_the_chain_is_read(bool inside)
    {
        // The cross-reference stream's /Length, object 5, which the newer table places, runs past MaxObjectLength before its
        // value, or inside "56": read once the chain is, it was said to hold null, or to declare 5 bytes (#224).
        var five = inside ? new string(' ', 1024 - "5 0 obj\n".Length - 1) + "56" + new string(' ', 100) : new string(' ', 3000) + "56";
        var file = ChainFiles.UnderAnUpdate("/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R", five, compressed: false, predicted: false, placed: true);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections.Should().OnlyContain(section => section.State == IO.XRef.XRefSectionState.Read);
    }

    /// <summary>The entries of object stream 10 that lead to object 20, and what object 20 holds.</summary>
    private static readonly (string Entries, string Twenty)[] Values =
    [
        ("/Filter 20 0 R", "/FlateDecode"),
        ("/Filter [20 0 R]", "/FlateDecode"),
        ("/Filter /FlateDecode /DecodeParms 20 0 R", "<< /Predictor 1 >>"),
        ("/Filter /FlateDecode /DecodeParms [20 0 R]", "<< /Predictor 1 >>"),
        ("/Filter /FlateDecode /DecodeParms << /Predictor 20 0 R >>", "1"),
    ];

    public static TheoryData<string, string, string> Cuts
    {
        get
        {
            var data = new TheoryData<string, string, string>();

            foreach (var (entries, twenty) in Values)
            {
                foreach (var cut in new[] { "before the value", "inside the value", "member past the data", "left out of the index" })
                {
                    data.Add(entries, twenty, cut);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Cuts))]
    public void An_object_stream_whose_filter_values_a_guard_cut_is_hidden_and_its_members_taken_as_read(string entries, string twenty, string cut)
    {
        // The catalog is packed in object stream 10, whose /Filter, /DecodeParms or a value of its parameters leads to object
        // 20, which a guard cut — before its value, or inside it: "/Flate" of "/FlateDecode" —, left past the data of an
        // object stream it decoded, or out of the index. The stream decoded as no filter, or as "/Flate", unsupported, and
        // its header read as stray bytes: the catalog was looked for elsewhere, and a sound file judged broken (#263). The
        // filters end at the guard's value, the stream is left encoded and hidden, and its members are the guard's.
        var (file, options) = PackedCatalog(entries, twenty, cut);
        using var document = new PdfReader(options).Open(file);

        document.Reader.Structure.RootCutByGuard.Should().BeTrue();
        document.Diagnostics.Should().NotContain(entry =>
            entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable || entry.Code == PdfDiagnosticCode.FilterUnsupported ||
            entry.Code == PdfDiagnosticCode.TrailerRootRecovered);
        var report = new PdfValidator().Validate(document);
        report.Contains(PdfValidationRuleId.FileRootInvalid).Should().BeFalse();
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeFalse();
        report.Contains(PdfValidationRuleId.XRefCheckedInPart).Should().BeTrue();

        using var control = new PdfReader().Open(file);
        control.Catalog.Should().NotBeNull();
        control.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/Filter [/ASCIIHexDecode 20 0 R]", "/ASCIIHexDecode")]
    [InlineData("/Filter [/ASCIIHexDecode /Crypt /ASCIIHexDecode] /DecodeParms [null << /Name 20 0 R >> null]", "/Identity")]
    [InlineData("/Filter [/ASCIIHexDecode /Crypt /ASCIIHexDecode] /DecodeParms << /Name 20 0 R >>", "/Identity")]
    public void A_content_stream_whose_filter_a_guard_cut_comes_back_as_the_filters_before_it_decode_it(string entries, string twenty)
    {
        // The page's content stream decodes through /ASCIIHexDecode, then object 20, which MaxObjectLength cuts before
        // "/ASCIIHexDecode": its data comes back as the first filter decodes it, as past MaxFilterChainLength, and nothing is
        // said but the guard — once, it decoded as if the chain ended there, in silence (#263). So it does where object 20
        // is the /Name of the crypt filter a /Crypt step names before the second /ASCIIHexDecode (#162), in the step's
        // element of a /DecodeParms array or in the one dictionary every step shares.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, $"<< {entries} /Length 23 >>\nstream\n333032303330323036443E>\nendstream"),
            [20] = file.Object(20, new string(' ', 3000) + twenty),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        Encoding.ASCII.GetString(stream.Decode().Span).Should().Be("302030206D>");
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);

        using var control = new PdfReader().Open(file.Bytes);
        Encoding.ASCII.GetString(control.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().Span).Should().Be("0 0 m");
        control.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_guard_a_filter_value_reaches_as_it_loads_is_not_the_stream_s_own_cut()
    {
        // Object stream 10's /Filter is object 20, read whole from object stream 11, whose own decoding reaches
        // MaxDecodedStreamLength on a later member; 10's /First lies past its data. The guard 20's load reached was taken for
        // 10's: its fault went unreported, and its catalog was taken as cut, though the validator, reading 20 from the cache,
        // judged it broken (#263). The guard is 11's: 10's fault is the file's, reported by both.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"), 0),
            [11] = (1, FlateObjectStream(file, 11, [(20, "/FlateDecode"), (21, "(" + new string('x', 300) + ")")]), 0),
            [20] = (2, 11, 0),
            [21] = (2, 11, 1),
            [10] = (1, FlateObjectStream(file, 10, [(1, "<< /Type /Catalog /Pages 2 0 R >>")], "/First 999 ", filter: "20 0 R"), 0),
            [1] = (2, 10, 0),
        };
        file.CrossReferenceStream(12, 22, rows, "/Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.Reader.Structure.RootCutByGuard.Should().BeFalse();
        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.ObjectStreamUnreadable);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeTrue();
    }

    [Theory]
    [InlineData("Filter")]
    [InlineData("DecodeParms")]
    [InlineData("Columns")]
    [InlineData("W")]
    [InlineData("W element")]
    [InlineData("Index")]
    [InlineData("Index element")]
    [InlineData("Size")]
    public void A_cross_reference_stream_value_a_guard_cut_ends_the_chain_as_the_guard_s(string key)
    {
        // Stream 7's /Filter, /DecodeParms, /W or /Index is object 5, which the newer table places and MaxObjectLength cuts
        // after its value. The chain said no section placed it, rebuilt the index and judged the section malformed. The
        // section is the guard's: the chain ends there, nothing is rebuilt, and the guard is reached once the chain is read
        // — thrown at opening when the caller asks for it (#263).
        var file = ChainFiles.UnderAnUpdate(key, placed: true, padding: 3000);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].CutByLimit.Should().BeTrue();
        document.Reader.Structure.Sections[1].Fault.Should().EndWith("the reference 5 0 R, which one of the reader's limits cut");
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().BeFalse();

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData("W", "99999999", PdfDiagnosticCodes.XRefSectionMissing)]
    [InlineData("W", "{self}", PdfDiagnosticCodes.XRefChainCycle)]
    [InlineData("W", "(x)", PdfDiagnosticCodes.XRefSectionMissing)]
    [InlineData("W", "50 0 R", PdfDiagnosticCodes.XRefSectionMissing)]
    [InlineData("W element", "-5", PdfDiagnosticCodes.XRefSectionMissing)]
    [InlineData("Index", "99999999", PdfDiagnosticCodes.XRefSectionMissing)]
    [InlineData("Size", "{self}", PdfDiagnosticCodes.XRefChainCycle)]
    [InlineData("Filter", "99999999", PdfDiagnosticCodes.XRefSectionMissing)]
    public void The_prev_of_a_cross_reference_stream_a_value_s_cut_ends_the_chain_at_is_judged_as_a_whole_read_judges_it(
        string key, string prev, string code)
    {
        // #329: stream 7's /W, an element of it, its /Index, its /Size or its /Filter is object 5, which MaxObjectLength cuts,
        // and the chain ends at the stream for the guard. Its dictionary was read whole, and its /Prev — an offset outside the
        // file, the stream itself, a string, a reference to a number its /Size 8 declares no row for, a negative integer —
        // names no section whatever the guard hid: it is reported as read whole, beside the guard, the index left incomplete
        // as read whole, so that the catalog only the stream's rows place is found by a rebuild. A loop says the chain reached
        // the stream and could not read it, which the guard kept it from. The guard still throws where asked.
        var file = ChainFiles.UnderAnUpdate(key, placed: true, padding: 3000, prev: prev);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        var judged = whole.Diagnostics.Should().ContainSingle(entry => entry.Code.Value == code).Which;
        var guarded = document.Diagnostics.Should().ContainSingle(entry => entry.Code.Value == code).Which;
        guarded.Should().Be(judged with
        {
            Message = judged.Message.Replace("which the chain has already read", "where the chain has already reached a section it could not read", StringComparison.Ordinal),
        });
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].CutByValue.Should().BeTrue();
        document.Catalog.Should().NotBeNull();
        document.WasRepaired.Should().BeTrue();

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData("W", "0")]
    [InlineData("W", "6 0 R")]
    [InlineData("Index", "50 0 R")]
    [InlineData("Index element", "50 0 R")]
    [InlineData("Size", "50 0 R")]
    [InlineData("W", "5 0 R")]
    public void The_prev_of_a_cross_reference_stream_a_value_s_cut_ends_the_chain_at_stays_the_guard_s_where_it_may_be_sound(
        string key, string prev)
    {
        // #329: as above, stream 7's /Prev names offset 0, in the file and not reached; a reference to object 6, whose row the
        // stream declares and the guard left unread; a reference to object 50 where the guard cut the /Index or the /Size, so
        // that any number may be one of the rows left unread; or object 5, which the guard cut. Each may name a sound section
        // as far as the reader can tell without reading past the guard: the chain ends there for it, the only report, and
        // nothing is rebuilt.
        var file = ChainFiles.UnderAnUpdate(key, placed: true, padding: 3000, prev: prev);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.TrailersHiddenByGuard.Should().BeTrue();
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData("99999999", true)]
    [InlineData("0", false)]
    public void The_prev_of_a_cross_reference_stream_a_cut_length_ends_the_chain_at_is_judged_as_a_whole_read_judges_it(string prev, bool judged)
    {
        // #329: stream 7 lost its endstream, and its /Length, object 5, runs past MaxObjectLength, which ends the chain at the
        // stream for the guard. Its /Prev, read whole, names an offset outside the file, reported as read whole beside the
        // guard, or offset 0, in the file and not reached, the guard's.
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R /Prev " + prev, new string(' ', 3000) + "56", compressed: false, predicted: false, placed: true);
        var at = Encoding.Latin1.GetString(file).IndexOf("endstream", StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("endstrXam").CopyTo(file, at);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        var missing = whole.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.XRefSectionMissing).ToArray();
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.XRefSectionMissing).Should().Equal(judged ? missing : []);
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].CutByValue.Should().BeTrue();
    }

    [Theory]
    [InlineData(7, "where the chain has already reached a section it could not read")]
    [InlineData(8, "which the chain has already read")]
    public void The_prev_of_a_cross_reference_stream_a_value_s_cut_ends_the_chain_at_naming_offset_zero_where_it_starts_loops(
        int size, string what)
    {
        // #329: a file with no header starts with cross-reference stream 7, whose /W is object 5, which the newer table places
        // and MaxObjectLength cuts, and whose /Prev names offset 0, the stream itself: a loop, reported beside the guard. With
        // /Size 7, its 7 bytes of data may hold every row it declares, and the cut keeps the stream from being read, which the
        // loop says; with /Size 8, they hold at most 7 rows whatever the cut hid, and the stream is read, short of rows.
        // Offset 0 is an offset like any other.
        var head = string.Create(
            CultureInfo.InvariantCulture, $"7 0 obj\n<< /Type /XRef /Size {size} /W 5 0 R /Prev 0 /Length 7 >>\nstream\n\u0001\0\0\0\0\0\0\nendstream\nendobj\n");
        var one = head.Length;
        var objects = head + "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n";
        var five = objects.Length;
        objects += "5 0 obj\n[1 4 2]" + new string(' ', 3000) + "\nendobj\n";
        var xref = objects.Length;
        var file = Encoding.Latin1.GetBytes(objects + string.Create(
            CultureInfo.InvariantCulture,
            $"xref\n0 2\n0000000000 65535 f \n{one:D10} 00000 n \n5 1\n{five:D10} 00000 n \ntrailer\n<< /Size 8 /Root 1 0 R /Prev 0 >>\nstartxref\n{xref}\n%%EOF\n"));
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.XRefChainCycle).Which.Message.Should().Be(
            $"The cross-reference chain loops back on itself: the /Prev of the section at offset 0 names offset 0, {what}.");
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_prev_of_a_cross_reference_stream_a_value_s_cut_keeps_from_being_read_is_judged_once_and_only_where_the_chain_names_it_through_prev(
        bool throughPrev)
    {
        // #329: cross-reference stream 7's /W is object 5, which the newest table places and MaxObjectLength cuts, and its
        // /Prev is a string. The newest table names the stream through /XRefStm alone: a hybrid file's stream, whose /Prev a
        // whole read does not follow, and the guard's cut judges nothing of it. Or the table names it through /Prev, and
        // through /XRefStm 3 bytes into its header, where the search near that offset comes to the stream first and checks
        // whether the /Prev keeps its place there: the check judges nothing either, and the /Prev's reading reports the
        // string once.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "[1 4 2]" + new string(' ', 3000)),
        };
        var stream = file.Object(7, "<< /Type /XRef /Size 8 /W 5 0 R /Prev (x) /Length 7 >>\nstream\n\u0001\0\0\0\0\0\0\nendstream");
        file.Table(
            8,
            rows,
            string.Create(CultureInfo.InvariantCulture, $"/Size 8 /Root 1 0 R {(throughPrev ? $"/Prev {stream} /XRefStm {stream + 3}" : $"/XRefStm {stream}")}"));
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.XRefSectionMissing).Should().Be(throughPrev ? 1 : 0);
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections.Should().Contain(record => record.NamedBy == "/XRefStm" && record.CutByLimit == !throughPrev);
    }

    [Theory]
    [InlineData("10 0 R", true)]
    [InlineData("8 0 R", true)]
    [InlineData("7 0 R", false)]
    [InlineData("6 0 R", false)]
    public void A_reference_the_prev_of_a_stream_a_value_s_cut_ends_the_chain_at_gives_is_the_guard_s_only_within_the_rows_its_index_declares(
        string prev, bool judged)
    {
        // #329: stream 7's /W is object 5, which MaxObjectLength cuts, and its /Index, written whole, declares rows 0 to 7,
        // beside a /Size of 20. Its /Prev is a reference to an object no section read places: object 10 or 8, whose row the
        // /Index does not declare, names no section whatever the guard hid, and is reported as read whole; object 7 or 6,
        // whose row the stream declares and the guard left unread, may name a sound section, the guard's.
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 20 /W 5 0 R /Index [0 8] /Length {length} /Prev " + prev, "[1 4 2]" + new string(' ', 3000), compressed: false, predicted: false, placed: true);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            judged ? [PdfDiagnosticCode.XRefSectionMissing, PdfDiagnosticCode.LimitObject, PdfDiagnosticCode.XRefRebuilt] : [PdfDiagnosticCode.LimitObject]);
        document.WasRepaired.Should().Be(judged);
    }

    [Theory]
    [InlineData("99999999", PdfDiagnosticCodes.XRefSectionMissing)]
    [InlineData("{self}", PdfDiagnosticCodes.XRefChainCycle)]
    [InlineData("50 0 R", PdfDiagnosticCodes.XRefSectionMissing)]
    [InlineData("18 0 R", PdfDiagnosticCodes.XRefSectionMissing)]
    public void The_prev_of_a_cross_reference_stream_short_of_rows_beside_a_value_s_cut_is_judged_as_a_whole_read_judges_it(
        string prev, string code)
    {
        // #329: stream 7 declares 100 rows through /Size, and its /W gives the middle width as object 5, which MaxObjectLength
        // cuts: its 56 bytes of data hold at most 18 rows whatever width the cut hid, and the stream is read as the file's to
        // lack rows, the rows it may hold the guard's, which end the chain. Its /Prev — an offset outside the file, the stream
        // itself, or a reference to object 50 or 18, past the rows the data may hold — names no section whatever the guard hid:
        // it is reported as read whole, beside the guard.
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 100 /W [1 5 0 R 2] /Length {length} /Prev " + prev, "4" + new string(' ', 3000), compressed: false, predicted: false, placed: true);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        var judged = whole.Diagnostics.Should().ContainSingle(entry => entry.Code.Value == code).Which;
        document.Diagnostics.Should().ContainSingle(entry => entry.Code.Value == code).Which.Should().Be(judged);
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].RowsLeftToGuard.Should().BeTrue();

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("10 0 R")]
    [InlineData("17 0 R")]
    public void The_prev_of_a_cross_reference_stream_short_of_rows_beside_a_value_s_cut_stays_the_guard_s_where_it_may_be_sound(string prev)
    {
        // #329: as above, the /Prev names offset 0, in the file and not reached, or object 10 or 17, whose row the data may
        // hold among the 18 rows read with the cut value: either may name a sound section, the guard's.
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 100 /W [1 5 0 R 2] /Length {length} /Prev " + prev, "4" + new string(' ', 3000), compressed: false, predicted: false, placed: true);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Should().NotContain(entry =>
            entry.Code == PdfDiagnosticCode.XRefSectionMissing || entry.Code == PdfDiagnosticCode.XRefChainCycle);
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.TrailersHiddenByGuard.Should().BeTrue();
    }

    /// <summary>
    /// A page whose content stream, object 4, holds <c>BT ET</c>, its <c>/Length</c> object 20, which holds 5 after 2,000
    /// spaces where <paramref name="guard"/> is <c>cut</c>; its <c>endstream</c>, and its <c>endobj</c> where
    /// <paramref name="endObj"/>, followed by <paramref name="follower"/>: object 6, which the table places, or which no row
    /// places — at its header, or on the end-of-line before it —; the table; the <c>startxref</c> after the table, which
    /// comes before object 4; or the end of the file, past the one the table's <c>%%EOF</c> marks.
    /// </summary>
    private static byte[] StreamFollowedBy(string guard, string follower, bool endObj)
    {
        var four = "4 0 obj\n<< /Length 20 0 R >>\nstream\nBT ET\nendstream\n" + (endObj ? "endobj\n" : string.Empty);
        var late = follower is "startxref" or "end of file";

        if (!late)
        {
            return Encoding.Latin1.GetBytes(Text(0));
        }

        // The table's row for object 4 gives where it lies after the table: an offset as many digits long wherever it lies.
        var first = Text(0);
        var at = follower == "startxref" ? first.LastIndexOf("startxref", StringComparison.Ordinal) : first.Length;
        return Encoding.Latin1.GetBytes(Text(at).Insert(at, four));

        string Text(long at)
        {
            var file = new HandWrittenFile();
            var rows = new Dictionary<int, long>
            {
                [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
                [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
                [3] = file.Object(3, Page),
                [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + "5"),
            };

            if (late)
            {
                rows[4] = at;
            }
            else
            {
                rows[4] = file.Position;
                file.Raw(four);

                if (follower != "xref")
                {
                    var six = file.Object(6, "(six)");

                    // A row may name the white space before the header, where the reader reads the object all the same.
                    if (follower is "next object" or "next object past white space")
                    {
                        rows[6] = follower == "next object" ? six : six - 1;
                    }
                }
            }

            file.Table(21, rows, "/Size 21 /Root 1 0 R");
            return Encoding.Latin1.GetString(file.Bytes);
        }
    }

    /// <summary>
    /// A page whose content stream, object 4, holds <paramref name="data"/>, its <c>/Length</c> object 20, which holds
    /// <paramref name="twenty"/>; with no <c>endstream</c> unless <paramref name="endStream"/>.
    /// </summary>
    private static byte[] ContentLengthIn(string twenty, string data, bool endStream = true)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 20 0 R >>\nstream\n" + data + (endStream ? "\nendstream" : string.Empty)),
            [20] = file.Object(20, twenty),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// The catalog, packed in Flate object stream 10, whose dictionary holds <paramref name="entries"/>, which lead to object
    /// 20, holding <paramref name="twenty"/>; and the reader's options under which a guard cuts object 20 as
    /// <paramref name="cut"/> says.
    /// </summary>
    private static (byte[] File, PdfReaderOptions Options) PackedCatalog(string entries, string twenty, string cut)
    {
        var file = new HandWrittenFile(version: "1.5");
        var older = -1L;

        if (cut == "left out of the index")
        {
            older = file.Table(23, new Dictionary<int, long> { [20] = file.Object(20, twenty) }, "/Size 23");
        }

        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"), 0),
            [1] = (2, 10, 0),
        };
        var catalog = "<< /Type /Catalog /Pages 2 0 R >>";
        var data = HostileInputTests.Compress(Encoding.ASCII.GetBytes("1 0 " + catalog));
        rows[10] = (1, file.Object(
            10,
            string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 1 /First 4 {entries} /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream")),
            0);
        PdfReaderLimits limits;

        switch (cut)
        {
            case "before the value":
                rows[20] = (1, file.Object(20, new string(' ', 3000) + twenty), 0);
                limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 };
                break;

            case "inside the value":
                rows[20] = (1, file.Object(20, new string(' ', 1024 - "20 0 obj\n".Length - (twenty.Length / 2)) + twenty + new string(' ', 100)), 0);
                limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 };
                break;

            case "member past the data":
                rows[11] = (1, FlateObjectStream(file, 11, [(21, "(" + new string('x', 300) + ")"), (20, twenty)]), 0);
                rows[21] = (2, 11, 0);
                rows[20] = (2, 11, 1);
                limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 };
                break;

            default:
                limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 1 };
                break;
        }

        // Left out of the index, object 20 is numbered by no row of the newest section, which writes a row for every number
        // below its /Size.
        var size = older < 0 ? 23 : 13;
        file.CrossReferenceStream(12, size, rows, "/Root 1 0 R" + (older < 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /Prev {older}")));
        return (file.Bytes, new PdfReaderOptions { Limits = limits });
    }

    /// <summary>
    /// Writes object stream <paramref name="number"/>, holding <paramref name="members"/> compressed with Flate, or with the
    /// filter <paramref name="filter"/> names, its dictionary holding <paramref name="entries"/> before its own.
    /// </summary>
    private static long FlateObjectStream(
        HandWrittenFile file, int number, (int Number, string Body)[] members, string entries = "", string filter = "/FlateDecode")
    {
        var header = new StringBuilder();
        var contents = new StringBuilder();

        foreach (var (member, body) in members)
        {
            header.Append(CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
            contents.Append(body).Append(' ');
        }

        var data = HostileInputTests.Compress(Encoding.ASCII.GetBytes(header.ToString() + contents));
        var first = entries.Contains("/First", StringComparison.Ordinal) ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" /First {header.Length}");
        return file.Object(
            number,
            string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /ObjStm /N {members.Length}{first} {entries}/Filter {filter} /Length {data.Length} >>\nstream\n{Encoding.Latin1.GetString(data)}\nendstream"));
    }

    [Fact]
    public void A_missing_endstream_names_the_object_a_guard_cut_at_the_end_of_the_length_s_chain_and_keeps_no_length()
    {
        // Object 4's /Length, object 20, holds a reference to object 21, which MaxObjectLength cuts inside "15": the report
        // of its missing endstream named object 20, read whole, and the fault kept the parted 1 as the declared length.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 20 0 R >>\nstream\n0 0 m 10 10 l S"),
            [20] = file.Object(20, "21 0 R"),
            [21] = file.Object(21, new string(' ', 1024 - "21 0 obj\n".Length - 1) + "15" + new string(' ', 100)),
        };
        file.Table(22, rows, "/Size 22 /Root 1 0 R");
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("0 0 m 10 10 l S"u8.ToArray());
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamTruncated)
            .Which.Message.Should().StartWith("The stream's /Length names object 21 0, which one of the reader's limits cut");
        document.Reader.TryGetStreamLengthFault(4, out var fault).Should().BeTrue();
        fault.Form.Should().Be(StreamLengthForm.ObjectCut);
        fault.Reference.Should().Be(new PdfObjectId(21));
        fault.Declared.Should().BeNull();
    }

    [Theory]
    [InlineData(1107)]
    [InlineData(1108)]
    [InlineData(1109)]
    [InlineData(1110)]
    [InlineData(1111)]
    [InlineData(1112)]
    [InlineData(1113)]
    [InlineData(1114)]
    [InlineData(0)]
    public void A_length_whose_reference_a_guard_cuts_after_its_number_or_its_generation_gives_no_place_to_look_at(int bound)
    {
        // Object 4's /Length names object 5, which holds 1,100 spaces then 6 0 R; object 6 holds 5. MaxObjectLength cuts
        // object 5 before the reference, or after its 6, "6 ", "6 0" or "6 0 ": what the window holds may start the reference
        // the cut parts, and is dropped (#262), so the cut gives no place to look for the endstream at — a 6 taken for one,
        // which the end of line before endstream confirms, would keep a byte too many in the data —, and the search finds the
        // data, as read whole, and as where the cut leaves 6 0 R whole.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 5 0 R >>\nstream\nhello\nendstream"),
            [5] = file.Object(5, new string(' ', 1100) + "6 0 R"),
            [6] = file.Object(6, "5"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader(bound == 0 ? null : new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = bound } }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("hello"u8.ToArray());
        document.Reader.TryGetStreamLengthFault(4, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(bound == 0 ? [] : [PdfDiagnosticCode.LimitObject]);
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(1025)]
    [InlineData(0)]
    public void A_length_a_guard_cut_in_or_after_its_digits_leaves_data_an_endstream_in_a_string_ends_to_the_guard(int bound)
    {
        // Object 4's /Length names object 20, which holds 1,014 spaces then 25; its data, a string that spells endstream
        // and 6 spaces, is 25 bytes. MaxObjectLength cuts object 20 after its 2, or after its 25, which the edge follows: the
        // 2 is parted, the 25 may be a reference's number, and the cut drops either (#262, #279), so it gives no place to
        // look for the endstream at — a 2 taken for one, which the endstream the string spells confirms, would read the data
        // as "(x" and judge the object's endobj missing in a valid file —: the endstream the data spells ends data that is
        // the guard's, its endobj unjudged. Read whole, the data is the 25 bytes, and nothing is reported.
        const string Data = "(x\nendstream) Tj ET      ";
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, "<< /Length 20 0 R >>\nstream\n" + Data + "\nendstream"),
            [20] = file.Object(20, new string(' ', 1014) + Data.Length.ToString(CultureInfo.InvariantCulture) + new string(' ', 100)),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        using var document = new PdfReader(bound == 0 ? null : new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = bound } }).Open(
            file.Bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().Be(bound != 0);
        stream.GetRawBytes().ToArray().Should().Equal(Encoding.ASCII.GetBytes(bound == 0 ? Data : "(x"));
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.ObjectEndObjMissing).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(bound == 0 ? [] : [PdfDiagnosticCode.LimitObject]);
    }

    [Fact]
    public void A_deferred_length_whose_reference_leads_to_an_object_a_guard_cut_is_not_judged_once_the_chain_is_read()
    {
        // The cross-reference stream's /Length, object 5, holds a reference to object 6, which the newer table places and
        // MaxObjectLength cuts: the chain read object 5 alone, judged the length as holding null, and never reached the guard
        // (#224).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R",
            "6 0 R",
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: new Dictionary<int, string> { [6] = new string(' ', 3000) + "56" });
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections.Should().OnlyContain(section => section.State == IO.XRef.XRefSectionState.Read);

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Fact]
    public void The_integer_a_guard_cut_a_deferred_length_after_is_where_rows_that_spell_an_endstream_are_taken_again_to()
    {
        // The update's stream indexes its /Length, object 4, and object 8 after rows that spell an endstream, and
        // MaxObjectLength cuts object 4 after its 35: the section was said to lack the rows past the endstream, and object 8
        // read as the first revision wrote it. The 35 the cut left is where to look for the endstream, which confirms it
        // (#224). The rows that spell the endstream, of reserved types, are then read, and reported (#221). The cut falls
        // inside the endobj after the 35, which therefore starts no reference: one in the white space before it would drop
        // the 35, which may be a reference's number (#262).
        var file = ChainFiles.UpdateWithIndirectLength(spellingEndStream: true, four: "{length}" + new string(' ', IntoEndObjAfterTwoDigits));
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("new");
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved, PdfDiagnosticCode.LimitObject);
        document.WasRepaired.Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().BeFalse();
    }

    [Theory]
    [InlineData(1, "")]
    [InlineData(5, "junk\n")]
    public void A_carriage_return_a_deferred_length_s_data_ends_in_stays_the_data_s_where_a_guard_cut_the_length_after_its_value(
        int dropped, string after)
    {
        // Stream 5's rows are compressed in a stored block that lacks the last byte of its checksum, or all of it and the last
        // row's last byte, and a carriage return and a line feed come before its endstream. Its /Length names object 4,
        // which the stream's own row places, and which holds the data's length before 3,000 spaces. Read whole, the length
        // leaves the carriage return out, and the data decodes as its direct twin's (#288). Under MaxObjectLength, which
        // cuts object 4 in the spaces after its value, the cut drops the value, which may be a reference's number (#262),
        // and the length is the guard's, none the file gave: the
        // carriage return stays the data's — the checksum's last byte, which then disagrees, or the last row's, the checksum
        // then missing. The data holds every row the section declares: where it ends is no guard's, though text that is no
        // object follows the stream's, and nothing proves its endstream its own.
        var file = ChainFiles.AloneWithIndirectLength(compressed: true, dropped: dropped, endOfLine: "\r\n", lengthTail: 3000, after: after);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        whole.Diagnostics.Where(entry => entry.Code.Value.StartsWith("filter.", StringComparison.Ordinal)).Select(entry => entry.Message).Should().Equal(
            dropped == 1
                ? "A Flate stream ends inside its checksum; its data decoded whole, and what it keeps of the checksum agrees with it."
                : "A Flate stream ends before its data does; what decoded before the end was kept.");
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            dropped == 1 ? PdfDiagnosticCode.FilterChecksumMismatch : PdfDiagnosticCode.FilterFailed, PdfDiagnosticCode.LimitObject);
        document.Diagnostics[0].Message.Should().Be(dropped == 1
            ? "A Flate stream's checksum disagrees with the 42 bytes its data decoded to; all were kept, and some may be wrong."
            : "A Flate stream ends before its checksum does; its data decoded whole, unchecked.");
    }

    [Fact]
    public void A_carriage_return_a_deferred_length_s_data_ends_in_stays_the_data_s_where_a_guard_cut_a_length_a_newer_section_places()
    {
        // Stream 7's last row, the page's, gives generation 13, its last byte a carriage return; the data lacks that byte,
        // and a carriage return and a line feed come before its endstream. Its /Length names object 5, which the newer
        // table places, and which holds the data's length before 3,000 spaces. Read whole, the length leaves the carriage
        // return out, and the section lacks the page's row. Under MaxObjectLength, which cuts object 5 in the spaces after
        // its value, the cut drops the value, which may be a reference's number (#262), and the length is the guard's, none
        // the file gave: the carriage return stays the data's, the row's last byte (#288).
        var file = ChainFiles.UpdatePlacingAPaddedLength(chained: false, lengthFirst: true, spelling: false, generation: 13, dropped: 1, endOfLine: "\r\n");
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefSectionUnreadable);
        whole.Reader.Index.TryGet(3, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Index.TryGet(3, out var three).Should().BeTrue();
        three.Generation.Should().Be(13);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void The_integer_a_guard_cut_a_length_a_newer_section_places_after_is_where_spelled_rows_are_taken_again_to(
        bool chained, int lengthOff)
    {
        // Stream 7's /Length leads to an object the newer table places — object 5 itself, or object 9 through object 4,
        // which only stream 7's own row places — and MaxObjectLength cuts it after its value. The value the cut left is where
        // to look for the endstream, as for an object the section's own row places: confirmed, the data is taken again to it
        // and every row read; otherwise the rows past the endstream they spell are the guard's (#224).
        // The rows that spell the endstream, of reserved types, are reported where the data taken again holds them (#221).
        // The cut falls inside the endobj after the value, which therefore starts no reference (#262).
        var file = ChainFiles.UpdatePlacingAPaddedLength(chained, padding: IntoEndObjAfterTwoDigits, lengthOff: lengthOff, lengthFirst: true);
        using var document = new PdfReader(ObjectGuard).Open(file);
        string[] spelled = lengthOff == 0 ? [PdfDiagnosticCodes.XRefEntryReserved] : [];

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal([.. spelled, PdfDiagnosticCodes.LimitObject]);
        document.Reader.Structure.Sections[1].CutByLimit.Should().Be(lengthOff != 0);
        document.Reader.Structure.Sections[1].Incomplete.Should().BeFalse();
        (document.GetObject(new PdfObjectId(3)).AsDictionary() is not null).Should().Be(lengthOff == 0);
    }

    [Fact]
    public void Rows_past_the_endstream_they_spell_where_a_guard_parted_the_length_are_the_guard_s()
    {
        // MaxObjectLength parts stream 7's /Length, 210, after its 21, which the rows' second spelled endstream would confirm,
        // the data taken again to it holding 3 rows of the 30 the section declares. The cut drops the 21, no value the file
        // wrote (#279), and gives no place to look for the endstream at: the data ends at the first spelled endstream, and the
        // rows past it are the guard's (#224), the section cut, nothing rebuilt.
        var file = ChainFiles.UpdatePlacingAPartedLength();

        using (var whole = new PdfReader().Open(file))
        {
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
            whole.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].CutByLimit.Should().BeTrue();
        document.Reader.Structure.Sections[1].Incomplete.Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().BeFalse();
    }

    [Theory]
    [InlineData("cut before the value")]
    [InlineData("cut inside the value")]
    [InlineData("left out")]
    public void An_endstream_the_data_spells_where_a_guard_hid_the_length_ends_data_that_is_the_guard_s(string guard)
    {
        // The content stream's data spells endstream inside a string, which nothing that would prove it the stream's own
        // follows — an object the index places, the end of the file, xref or startxref —; its own endstream and endobj come
        // after the 40 bytes. Read whole, the length passes the spelled one. Where a guard cut the
        // /Length, or left it out of the index, the search stops there, and the object was said to lack its endobj: the
        // length that tells the two apart is the guard's, and so is the data up to it (#224).
        const string Data = "BT /F1 12 Tf 72 712 Td (endstream) Tj ET";
        var (twenty, options) = guard switch
        {
            "cut before the value" => (new string(' ', 2000) + "40", ObjectGuard),
            "cut inside the value" => (new string(' ', 1024 - "20 0 obj\n".Length - 1) + "40" + new string(' ', 100), ObjectGuard),
            _ => ("40", new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 20 } }),
        };
        var file = ContentLengthIn(twenty, Data);

        using (var whole = new PdfReader().Open(file))
        {
            whole.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal(Encoding.ASCII.GetBytes(Data));
            whole.Diagnostics.Should().BeEmpty();
        }

        using var document = new PdfReader(options).Open(file);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.GetRawBytes().ToArray().Should().Equal(Encoding.ASCII.GetBytes("BT /F1 12 Tf 72 712 Td ("));
        stream.Data.CutByGuard.Should().BeTrue();
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        document.Reader.TryGetStreamLengthFault(4, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "left out" ? PdfDiagnosticCode.LimitIndexEntries : PdfDiagnosticCode.LimitObject);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.ObjectEndObjMissing).Should().BeFalse();
    }

    [Theory]
    [InlineData("cut", false, true)]
    [InlineData("left out", false, true)]
    [InlineData("cut", true, true)]
    [InlineData("left out", true, true)]
    [InlineData("cut", true, false)]
    [InlineData("left out", true, false)]
    public void An_endstream_the_next_object_follows_where_a_guard_hid_the_length_lacks_its_endobj_as_the_file_s_fault(string guard, bool flate, bool endOfLine)
    {
        // Object 4's endstream lost its endobj, and object 5, which the table places, follows it directly. No endstream the
        // data spells can be followed by an object the index places, so the one found is the stream's own, whatever the
        // guard hid: what the object lacks is the file's, as read whole. So is the end of its Flate data, which lost its
        // last bytes, where the endstream follows it directly; past an end-of-line, which only the hidden length says is
        // the data's or not, its end is the guard's to hide, and the run-out says nothing of the file (#224).
        var data = "BT /F1 12 Tf 72 712 Td (Hello) Tj ET";

        if (flate)
        {
            using var output = new MemoryStream();

            using (var zlib = new ZLibStream(output, CompressionLevel.NoCompression, leaveOpen: true))
            {
                zlib.Write(Encoding.ASCII.GetBytes(data));
            }

            data = Encoding.Latin1.GetString(output.ToArray()[..(endOfLine ? ^6 : ^4)]);
        }

        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + data.Length.ToString(CultureInfo.InvariantCulture)),
            [4] = file.Position,
        };
        file.Raw($"4 0 obj\n<< /Length 20 0 R{(flate ? " /Filter /FlateDecode" : string.Empty)} >>\nstream\n{data}{(endOfLine ? "\n" : string.Empty)}endstream\n");
        rows[5] = file.Object(5, "(five)");
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();
        _ = stream.Decode();

        stream.GetRawBytes().ToArray().Should().Equal(Encoding.Latin1.GetBytes(data));
        stream.Data.CutByGuard.Should().BeFalse();
        document.Reader.IsEndObjMissing(4, out _).Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            flate && !endOfLine
                ? [guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries, PdfDiagnosticCode.FilterFailed]
                : [guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries]);
        stream.Data.EndHidden.Should().Be(endOfLine);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.ObjectEndObjMissing).Should().BeTrue();
    }

    [Theory]
    [InlineData("cut", "\n")]
    [InlineData("left out", "\n")]
    [InlineData("cut", "\r\n")]
    public void Flate_data_whose_last_byte_is_a_carriage_return_before_a_proven_endstream_is_no_fault_of_the_file(string guard, string endOfLine)
    {
        // Content stream 4's Flate data ends in 0x0D, its checksum's last byte, then an end-of-line and its endstream, which the
        // next object proves its own. The search leaves a carriage return out before a line feed, the length that would
        // say it is the data's hidden by the guard: the data lacked its last byte, and its Flate data, short of its checksum,
        // was reported as the file's fault, which read whole it is not (#224).
        byte[] zlib = [];

        for (var i = 0; zlib.Length == 0 || zlib[^1] != 0x0D; i++)
        {
            using var output = new MemoryStream();

            using (var stream = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                stream.Write(Encoding.ASCII.GetBytes(Invariant($"BT /F1 12 Tf ({i}) Tj ET")));
            }

            zlib = output.ToArray();
        }

        var data = Encoding.Latin1.GetString(zlib);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + data.Length.ToString(CultureInfo.InvariantCulture)),
            [4] = file.Object(4, $"<< /Length 20 0 R /Filter /FlateDecode >>\nstream\n{data}{endOfLine}endstream"),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            _ = whole.GetObject(new PdfObjectId(4)).AsStream().Required().Decode();
            whole.Diagnostics.Should().BeEmpty();
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);
        var content = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        content.Decode().ToArray().Should().Equal(ZLibDecompress(zlib));
        content.Data.CutByGuard.Should().BeFalse();
        content.Data.EndHidden.Should().BeTrue();
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
    }

    [Theory]
    [InlineData("cut", true)]
    [InlineData("left out", true)]
    [InlineData("cut", false)]
    public void Data_that_ends_in_white_space_right_before_a_proven_endstream_ends_where_the_guard_hides(string guard, bool space)
    {
        // Content stream 4's hexadecimal data lacks its > and ends in a space, the endstream right after it, which the next
        // object proves its own: whether the space is the data's only the hidden length says, and the missing > is no fault
        // the file shows where the data ends. With no space, the data ends where the file's does, and the > it lacks is the
        // file's fault (#224).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + (space ? "11" : "10")),
            [4] = file.Object(4, $"<< /Length 20 0 R /Filter /ASCIIHexDecode >>\nstream\n48656C6C6F{(space ? " " : string.Empty)}endstream"),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            _ = whole.GetObject(new PdfObjectId(4)).AsStream().Required().Decode();
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterFailed);
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);
        var content = document.GetObject(new PdfObjectId(4)).AsStream().Required();
        var reached = guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries;

        content.Decode().ToArray().Should().Equal("Hello"u8.ToArray());
        content.Data.CutByGuard.Should().BeFalse();
        content.Data.EndHidden.Should().Be(space);
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(space ? [reached] : [reached, PdfDiagnosticCode.FilterFailed]);
    }

    [Theory]
    [InlineData("cut", "(world)", "world")]
    [InlineData("left out", "(world)", "world")]
    [InlineData("cut", "(w)", "w")]
    [InlineData("left out", "(w)", "w")]
    public void An_ascii85_object_stream_that_lacks_its_end_marker_before_a_proven_endstream_decodes_as_read_whole(
        string guard, string last, string text)
    {
        // Object stream 10's ASCII85 data lacks its ~> and ends inside a group, then an end-of-line and its endstream, which
        // the next object proves its own, under a /Length a guard hid. White space parts no group: the data decodes as read
        // whole. Its last group was dropped, as one a cut parts, and the member it shortened charged to the file — (wor), or
        // (w) past the 16 bytes left, the object stream broken (#224).
        var encoded = Ascii85Text(Encoding.Latin1.GetBytes("6 0 7 8 (hello) " + last));
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [20] = (1, file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + encoded.Length.ToString(CultureInfo.InvariantCulture)), 0),
            [10] = (1, file.Object(10, $"<< /Type /ObjStm /N 2 /First 8 /Length 20 0 R /Filter /ASCII85Decode >>\nstream\n{encoded}\nendstream"), 0),
            [11] = (1, file.Object(11, "(eleven)"), 0),
            [6] = (2, 10, 0),
            [7] = (2, 10, 1),
        };
        file.CrossReferenceStream(21, 22, rows, "/Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be(text);
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>().Which.ToText().Should().Be(text);
        document.GetObject(new PdfObjectId(10)).AsStream().Required().Data.EndHidden.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeFalse();
    }

    /// <summary>Writes <paramref name="bytes"/> in ASCII85, whole groups but the last, with no <c>z</c> and no <c>~&gt;</c>.</summary>
    private static string Ascii85Text(ReadOnlySpan<byte> bytes)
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

    [Theory]
    [InlineData("cut", 12)]
    [InlineData("left out", 12)]
    [InlineData("cut", 2)]
    public void Predicted_rows_a_hidden_end_leaves_a_byte_short_are_undone_as_far_as_they_go(string guard, int predictor)
    {
        // Content stream 4's Flate data, raw deflate with no zlib header nor checksum, stores two predicted rows of 40 bytes
        // whose last byte is 0x0D, then an end-of-line and its endstream, which the next object proves its own. The search
        // leaves the carriage return out with the line feed, which only the hidden length says is the data's or not: the
        // stored block runs out a byte short, which says nothing of the file, and the row it parts is the guard's, undone as
        // far as it goes. It was dropped, or left predicted (#224).
        var content = new List<byte>();

        for (var row = 0; row < 2; row++)
        {
            var bytes = Encoding.ASCII.GetBytes(Invariant($"Row {row} of predicted data, padded to forty.")[..40]);
            bytes[^1] = 0x0D;

            if (predictor != 2)
            {
                content.Add((byte)(row == 0 ? 0 : 2));
            }

            content.AddRange(bytes);
        }

        var length = content.Count;
        byte[] raw = [0x01, (byte)length, (byte)(length >> 8), (byte)~length, (byte)(~length >> 8), .. content];
        var data = Encoding.Latin1.GetString(raw);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + raw.Length.ToString(CultureInfo.InvariantCulture)),
            [4] = file.Object(4, Invariant($"<< /Length 20 0 R /Filter /FlateDecode /DecodeParms << /Predictor {predictor} /Columns 40 >> >>\nstream\n{data}\nendstream")),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };
        byte[] whole;

        using (var document = new PdfReader().Open(file.Bytes))
        {
            whole = document.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray();
            whole.Should().HaveCount(80);
        }

        using var guarded = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);
        var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Decode().ToArray().Should().Equal(whole[..^1]);
        stream.Data.EndHidden.Should().BeTrue();
        guarded.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed).Select(entry => entry.Message)
            .Should().Equal("A Flate stream was not valid zlib data.");
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("left out")]
    public void Lzw_data_that_lacks_its_end_code_before_a_proven_endstream_past_an_end_of_line_is_no_fault_of_the_file(string guard)
    {
        // Content stream 4's LZW data, the codes 256 and 113, "q", lacks its end-of-data code, then an end-of-line and its
        // endstream, which the next object proves its own: whether the end-of-line is the data's only the hidden length says,
        // and that the codes run out there says nothing of the file (#224).
        var data = Encoding.Latin1.GetString([0x80, 0x1C, 0x40]);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + "3"),
            [4] = file.Object(4, $"<< /Length 20 0 R /Filter /LZWDecode >>\nstream\n{data}\nendstream"),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray().Should().Equal("q"u8.ToArray());
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterFailed);
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Decode().ToArray().Should().Equal("q"u8.ToArray());
        stream.Data.EndHidden.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
    }

    [Theory]
    [InlineData("cut", " ")]
    [InlineData("left out", " ")]
    [InlineData("cut", "\n\n")]
    [InlineData("cut", "\r\n%c\r\n")]
    [InlineData("left out", " %c\n")]
    public void A_checksum_short_of_a_byte_white_space_before_a_proven_endstream_completes_is_no_fault_of_the_file(
        string guard, string tail)
    {
        // Content stream 4's Flate data lacks its checksum's last byte, then white space before its endstream, which the next
        // object proves its own. The search took a byte of white space in as data, which only the hidden length says is the
        // data's or not, and which the inflater reads as the checksum's last byte: a checksum that disagrees was reported, a
        // warning, where read whole the checksum is only short (#224).
        byte[] zlib;

        using (var output = new MemoryStream())
        {
            using (var stream = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                stream.Write("BT (Hello) Tj ET"u8);
            }

            zlib = output.ToArray()[..^1];
        }

        var data = Encoding.Latin1.GetString(zlib);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + zlib.Length.ToString(CultureInfo.InvariantCulture)),
            [4] = file.Object(4, $"<< /Length 20 0 R /Filter /FlateDecode >>\nstream\n{data}{tail}endstream"),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);
        var content = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        content.Decode().ToArray().Should().Equal("BT (Hello) Tj ET"u8.ToArray());
        content.Data.EndHidden.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
    }

    [Theory]
    [InlineData("cut", "\n")]
    [InlineData("cut", "\n\n")]
    [InlineData("left out", " \n")]
    [InlineData("cut", "\r\n\r\n")]
    public void A_checksum_that_disagrees_before_the_white_space_a_hidden_length_leaves_is_the_file_s(string guard, string tail)
    {
        // Content stream 4's Flate data is whole, its checksum's first byte wrong, then white space before its endstream,
        // which the next object proves its own. Its last byte is no white space, nor completed by any: the checksum disagrees
        // whatever the hidden length holds, as read whole. It said nothing where the data taken ended in white space (#224).
        var zlib = Zlib("BT (Hello) Tj ET"u8);
        zlib[^4] ^= 0x55;
        var file = HiddenLengthFile(guard, "/Filter /FlateDecode", zlib, tail);

        using (var whole = new PdfReader().Open(file))
        {
            whole.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray().Should().Equal("BT (Hello) Tj ET"u8.ToArray());
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterChecksumMismatch);
        }

        using var document = new PdfReader(HiddenLengthOptions(guard)).Open(file);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Decode().ToArray().Should().Equal("BT (Hello) Tj ET"u8.ToArray());
        stream.Data.EndHidden.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(GuardCode(guard), PdfDiagnosticCode.FilterChecksumMismatch);
    }

    [Theory]
    [InlineData("cut", 12, 60)]
    [InlineData("left out", 12, 60)]
    [InlineData("cut", 2, 60)]
    [InlineData("cut", 12, 30)]
    public void A_filter_after_one_that_ends_where_its_format_says_decodes_as_read_whole_whatever_hides_the_end(
        string guard, int predictor, int kept)
    {
        // Content stream 4's ASCIIHex data, its > end marker in place before the end-of-line and the endstream the next object
        // proves its own, decodes to Flate data that stores two predicted rows of 41 bytes, cut short after so many. The
        // ASCIIHex data ends where its format says, before the white space: the Flate data it decodes to is whole, and lost
        // its tail as read whole, the file's. It was decoded as data the hidden end ran short, its parted row undone, or a
        // predictor's warning left unsaid (#224).
        var rows = new byte[82];

        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = i % 41 == 0 ? (byte)0 : (byte)('a' + (i % 26));
        }

        byte[] stored = [0x78, 0x01, 0x01, 82, 0, unchecked((byte)~82), 0xFF, .. rows];
        var hex = Convert.ToHexString(stored[..(7 + kept)]) + ">";
        var file = HiddenLengthFile(
            guard,
            Invariant($"/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor {predictor} /Columns 40 >>]"),
            Encoding.ASCII.GetBytes(hex),
            "\n");
        byte[] whole;
        string[] faults;

        using (var document = new PdfReader().Open(file))
        {
            whole = document.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray();
            faults = [.. document.Diagnostics.Select(entry => entry.Message)];
            faults.Should().NotBeEmpty();
        }

        using var guarded = new PdfReader(HiddenLengthOptions(guard)).Open(file);
        var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Decode().ToArray().Should().Equal(whole);
        stream.Data.EndHidden.Should().BeTrue();
        guarded.Diagnostics.Skip(1).Select(entry => entry.Message).Should().Equal(faults);
    }

    [Theory]
    [InlineData("cut", 2, 5)]
    [InlineData("left out", 2, 5)]
    [InlineData("cut", 12, 4)]
    [InlineData("left out", 12, 14)]
    public void Lzw_rows_a_hidden_end_leaves_a_byte_short_are_undone_as_far_as_they_go(string guard, int predictor, int columns)
    {
        // Content stream 4's LZW data, a clear code and fifteen literal codes, lacks its end-of-data code: its last byte,
        // 0x0D, ends the last code, then an end-of-line and the endstream the next object proves its own. The search leaves
        // the carriage return out with the line feed, which only the hidden length says is the data's or not: the codes run
        // out a byte short, which says nothing of the file, and the row it parts is the guard's, undone as far as it goes.
        // It was dropped, left predicted, or, the data shorter than a row of 14 columns, reported as rows longer than the
        // data (#224).
        int[] plain = predictor == 2
            ? [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 20, 30, 13]
            : [0, 1, 2, 3, 4, 2, 1, 1, 1, 1, 2, 3, 5, 7, 13];
        var raw = FilterDamageTests.NineBitCodes([256, .. plain]);
        raw[^1].Should().Be(0x0D);
        var file = HiddenLengthFile(
            guard, Invariant($"/Filter /LZWDecode /DecodeParms << /Predictor {predictor} /Columns {columns} >>"), raw, "\n");
        byte[] whole;

        using (var document = new PdfReader().Open(file))
        {
            whole = document.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray();
        }

        using var guarded = new PdfReader(HiddenLengthOptions(guard)).Open(file);
        var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Decode().ToArray().Should().Equal(whole[..^1]);
        stream.Data.EndHidden.Should().BeTrue();
        guarded.Diagnostics.Select(entry => entry.Code).Should().Equal(GuardCode(guard));
    }

    [Theory]
    [InlineData("cut", "/LZWDecode", "\n\n\n\n")]
    [InlineData("left out", "/LZWDecode", "\t\t\t\t\t\n")]
    [InlineData("cut", "/ASCIIHexDecode", "\n%c\n")]
    [InlineData("left out", "/ASCIIHexDecode", " %c\n")]
    public void White_space_and_comments_a_hidden_length_leaves_are_not_decoded_as_data_that_lacks_its_end_marker(
        string guard, string filter, string tail)
    {
        // Content stream 4's data, LZW or ASCIIHex, lacks its end marker, then white space, or a comment, before the
        // endstream the next object proves its own: what it decodes to, read whole, is "q", and a missing end marker. The
        // LZW data read the white space as more codes, one of them undefined, and the ASCIIHex data a comment's digit, its %
        // a byte passed over: faults the file's length leaves out, and bytes it does not decode to (#224).
        var data = filter == "/LZWDecode" ? [0x80, 0x1C, 0x40] : "71"u8.ToArray();
        var file = HiddenLengthFile(guard, "/Filter " + filter, data, tail);

        using (var whole = new PdfReader().Open(file))
        {
            whole.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray().Should().Equal("q"u8.ToArray());
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterFailed);
        }

        using var document = new PdfReader(HiddenLengthOptions(guard)).Open(file);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Decode().ToArray().Should().Equal("q"u8.ToArray());
        stream.Data.EndHidden.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(GuardCode(guard));
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("left out")]
    public void An_object_stream_whose_last_code_a_hidden_end_leaves_a_byte_short_ends_where_the_guard_hides(string guard)
    {
        // Object stream 6's LZW data lacks its end-of-data code, and its last byte, 0x0A, which ends the last code, the
        // catalog's closing " >>", stands right before the endstream the next object proves its own; its /Length, object 20,
        // is cut or left out of the index. The search took it for
        // the end-of-line before the keyword, which only the hidden length says is the data's or not: the codes run out a
        // byte short, which says nothing of the file. The catalog's dictionary, left unclosed, was reported as the file's
        // syntax fault (#224).
        var letters = "ggjlxbmorogsxwbojsdnaqehqoilkdhznwbupwnsouprkjamamuxnotnanksexotmnfxewtjihojygfiwdqvarkhjijdmbaavguqtbvkp";
        var first = $"<< /A ({letters}) /B << /C 1 >> /D << /E 2 >> >>";
        var plain = Invariant($"9 0 1 {first.Length + 1} {first} << /Type /Catalog /Pages 2 0 R >>");
        var lzw = FilterDamageTests.LzwEncode(Encoding.ASCII.GetBytes(plain), endCode: false);
        lzw[^1].Should().Be(0x0A);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (2, 6, 1),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [20] = (1, file.Object(20, (guard == "cut" ? new string(' ', 1100) : string.Empty) + Invariant($"{lzw.Length}")), 0),
            [6] = (1, file.Position, 0),
            [9] = (2, 6, 0),
        };
        file.Raw(Invariant($"6 0 obj\n<< /Type /ObjStm /N 2 /First {plain.IndexOf('<', StringComparison.Ordinal)} /Filter /LZWDecode /Length 20 0 R >>\nstream\n"));
        file.Raw(Encoding.Latin1.GetString(lzw) + "endstream\nendobj\n");
        file.CrossReferenceStream(7, 21, rows, "/Root 1 0 R");

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.GetObject(new PdfObjectId(1)).AsDictionary().Required().IsOfType(PdfName.Catalog).Should().BeTrue();
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterFailed);
        }

        using var document = new PdfReader(HiddenLengthOptions(guard)).Open(file.Bytes);

        document.GetObject(new PdfObjectId(1)).AsDictionary().Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(GuardCode(guard));
    }

    [Theory]
    [InlineData("cut", "/ASCII85Decode", "%74#:-qIocCi:aF<,*OE;u", "\n", false)]
    [InlineData("left out", "/ASCII85Decode", "%74#:\n%-qIocCi:aF<,*OE;u", "\n", false)]
    [InlineData("cut", "/ASCII85Decode", "6<#'\\7PQ#?1*BP.+?)\n%u2_d'1<+I+\"87cURD]g__+B3(u78s", "\n", false)]
    [InlineData("left out", "/ASCII85Decode", "<~6<#'\\7PQ#?1*BP.+?)\n%u2_d'1<+I+\"87cURD]g__+B3(u78s~>", "\n", false)]
    [InlineData("cut", "/RunLengthDecode", "%xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "\n", true)]
    [InlineData("cut", "/LZWDecode", "\u0080\u001C\u0040", "            \n", true)]
    [InlineData("left out", "/FlateDecode", "hello world \t", "\n", false)]
    [InlineData("cut", "[/ASCIIHexDecode /FlateDecode] /DecodeParms << /Predictor 12 /Columns 4 >>", "{predicted}>", "\n", false)]
    [InlineData("cut", "[/LZWDecode /ASCIIHexDecode]", "{lzw-hex}", "\n", true)]
    [InlineData("left out", "[/RunLengthDecode /ASCIIHexDecode]", "\u0006717171\n", "", true)]
    [InlineData("cut", "/ASCIIHexDecode", "  ", "\n", false)]
    public void Data_a_hidden_length_ends_decodes_as_read_whole_but_for_what_the_run_after_it_may_hold(
        string guard, string filter, string data, string tail, bool cut)
    {
        // Content stream 4's data, then white space before an endstream the next object proves its own, under a /Length a
        // guard cut or left out of the index (#224). Only the run of white space, and of comments past white space where no
        // data holds a %, is what the hidden length may leave out. A % the data starts with was taken for a comment and the
        // whole data dropped; a % at a line's start, a digit in ASCII85, the rest of the line; spaces after LZW codes read
        // as their end code; the chain's Flate predictor run on an ASCIIHex step; data that is only white space under
        // ASCIIHex taken for cut. What the first filter decodes is the whole read's, and only where it may lack what the run
        // holds — LZW or RunLength data without its end marker — is its end the guard's, for the filters after it too.
        var bytes = data switch
        {
            "{predicted}>" => Encoding.ASCII.GetBytes(Convert.ToHexString(Zlib([2, 1, 2, 3, 4, 2, 0, 0, 0, 0])) + ">"),
            "{lzw-hex}" => FilterDamageTests.NineBitCodes([256, '7', '1', '7', '1', '7', '1', '7', '1', '7', '1', '7', '1', '7', '1', 13]),
            _ => Encoding.Latin1.GetBytes(data),
        };
        var file = HiddenLengthFile(guard, "/Filter " + filter, bytes, tail);
        byte[] whole;

        using (var document = new PdfReader().Open(file))
        {
            whole = document.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray();
        }

        using var guarded = new PdfReader(HiddenLengthOptions(guard)).Open(file);
        var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();
        var decoded = PdfFilterPipeline.Decode(stream, null, out _, out var cutByGuard).ToArray();

        stream.Data.EndHidden.Should().BeTrue();
        decoded.Should().Equal(whole);
        cutByGuard.Should().Be(cut);
        guarded.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed && entry.Message.Contains("end", StringComparison.Ordinal))
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("cut", 12)]
    [InlineData("left out", 2)]
    public void Flate_data_a_hidden_length_ends_where_its_deflate_body_does_decodes_as_read_whole(string guard, int predictor)
    {
        // Content stream 4's Flate data, under a /Length a guard cut or left out of the index, its endstream proven its own:
        // raw deflate whose last byte is a NUL, zlib whose checksum is wrong past bytes that look like a comment after white
        // space, zlib whose predicted rows end it whole, or in a last row it holds in part. The deflate body ends in the data
        // as the search took it: what it decodes to is whole, the repair raw deflate asks for reported as read whole, and so
        // is the part of a row (#162). It was decoded again up to the NUL, or to the % the checksum's bytes hold, its last
        // bytes lost and its end taken for the guard's (#224).
        var raw = new MemoryStream();

        using (var deflate = new DeflateStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write("BT /F1 12 Tf 72 712 Td (Hello, world) Tj ET"u8);
        }

        byte[] stored = [0x78, 0x01, 0x01, 15, 0, unchecked((byte)~15), 0xFF, .. "BT (a %b) Tj ET"u8, 0, 0, 0, 0];
        byte[] rows = predictor == 2 ? [1, 2, 3, 4, 1, 1, 1, 1] : [2, 1, 2, 3, 4, 2, 0, 0, 0, 0];
        (string Entries, byte[] Data)[] cases =
        [
            ("/Filter /FlateDecode", raw.ToArray()),
            ("/Filter /FlateDecode", stored),
            (Invariant($"/Filter /FlateDecode /DecodeParms << /Predictor {predictor} /Columns 4 >>"), Zlib(rows)),
            (Invariant($"/Filter /FlateDecode /DecodeParms << /Predictor {predictor} /Columns 4 >>"), Zlib(rows.AsSpan(..^2))),
        ];

        raw.ToArray()[^1].Should().Be(0);

        foreach (var (entries, data) in cases)
        {
            var file = HiddenLengthFile(guard, entries, data, "\n");
            byte[] whole;
            string[] faults;

            using (var document = new PdfReader().Open(file))
            {
                whole = document.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().ToArray();
                faults = [.. document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed).Select(entry => entry.Message)];
            }

            using var guarded = new PdfReader(HiddenLengthOptions(guard)).Open(file);
            var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();

            PdfFilterPipeline.Decode(stream, null, out _, out var cutByGuard).ToArray().Should().Equal(whole);
            cutByGuard.Should().BeFalse();
            guarded.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.FilterFailed).Select(entry => entry.Message)
                .Should().Equal(faults);
        }
    }

    [Theory]
    [InlineData("cut", false)]
    [InlineData("left out", true)]
    public void A_decoding_guard_flate_data_a_hidden_length_ends_reaches_is_reached_as_read_whole(string guard, bool checksumWrong)
    {
        // Content stream 4's zlib data, its checksum right or wrong, under a /Length a guard cut or left out of the index, its
        // endstream proven its own, decodes to 4 MB, past a MaxDecodedStreamLength of 1 MB, which stops it read whole. Taken
        // for a deflate body that ends in the data, its output would be whole: the guard unreported, and what it cut the
        // file's.
        var zlib = Zlib(new byte[4 << 20]);
        zlib[^1] ^= checksumWrong ? (byte)0x55 : (byte)0;
        var file = HiddenLengthFile(guard, "/Filter /FlateDecode", zlib, "\n");
        var hidden = HiddenLengthOptions(guard);

        using (var whole = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1 << 20 } }).Open(file))
        {
            var read = whole.GetObject(new PdfObjectId(4)).AsStream().Required();
            PdfFilterPipeline.Decode(read, null, out _, out var cut).Length.Should().Be(1 << 20);
            cut.Should().BeTrue();
        }

        using var guarded = new PdfReader(hidden with { Limits = hidden.Limits with { MaxDecodedStreamLength = 1 << 20 } }).Open(file);
        var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();
        var decoded = PdfFilterPipeline.Decode(stream, null, out _, out var cutByGuard);

        stream.Data.EndHidden.Should().BeTrue();
        decoded.Length.Should().Be(1 << 20);
        cutByGuard.Should().BeTrue();
        guarded.Diagnostics.Select(entry => entry.Code).Should().Equal(GuardCode(guard), PdfDiagnosticCode.LimitDecodedStream);
    }

    [Theory]
    [InlineData("cut", "/LZWDecode", "\n\n")]
    [InlineData("left out", "/FlateDecode", " \t\n")]
    [InlineData("cut", "/RunLengthDecode", " % c\n\n")]
    public void Data_that_is_all_the_run_a_hidden_length_may_leave_out_is_the_guard_s_to_lack_under_a_filter_with_an_end(
        string guard, string filter, string tail)
    {
        // Content stream 4's data is nothing but white space, and a comment past it, before the endstream the next object
        // proves its own, under a /Length a guard cut or left out of the index: the hidden length may leave it all out, and
        // the LZW, Flate or RunLength data it gives, which a whole read ends where its format says, the guard's to lack. Under
        // ASCIIHex, data of white space alone is whole (above).
        var file = HiddenLengthFile(guard, "/Filter " + filter, [], tail);

        using var guarded = new PdfReader(HiddenLengthOptions(guard)).Open(file);
        var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();
        var decoded = PdfFilterPipeline.Decode(stream, null, out _, out var cutByGuard);

        stream.Data.EndHidden.Should().BeTrue();
        decoded.Length.Should().Be(0);
        cutByGuard.Should().BeTrue();
        guarded.Diagnostics.Select(entry => entry.Code).Should().Equal(GuardCode(guard));
    }

    [Theory]
    [InlineData("cut", "/ASCII85Decode", " \t\n")]
    [InlineData("left out", "/ASCII85Decode", "\r\n\f\n")]
    [InlineData("left out", "[/ASCII85Decode /FlateDecode]", " \n")]
    [InlineData("cut", "/ASCIIHexDecode", " %c\n")]
    public void Data_that_is_all_the_run_a_hidden_length_may_leave_out_decodes_whole_to_nothing_under_ascii85_or_asciihex(
        string guard, string filter, string tail)
    {
        // Content stream 4's /Length is 0, then nothing but white space, or under ASCIIHex a comment past it, before the
        // endstream the next object proves its own, under a /Length a guard cut or left out of the index: the search took
        // the run the hidden length may leave out for the data (#224). White space decodes to nothing in ASCII85 or ASCIIHex
        // data, and so does a comment in ASCIIHex, whatever the hidden length holds of them: what the stream decodes to,
        // nothing, is whole, as read whole, for a Flate filter after ASCII85 too, and no end marker the run lacks is
        // reported. Under a filter with an end, the run is the guard's to lack (above).
        var file = HiddenLengthFile(guard, "/Filter " + filter, [], tail);

        using (var document = new PdfReader().Open(file))
        {
            document.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().Length.Should().Be(0);
            document.Diagnostics.Should().BeEmpty();
        }

        using var guarded = new PdfReader(HiddenLengthOptions(guard)).Open(file);
        var stream = guarded.GetObject(new PdfObjectId(4)).AsStream().Required();
        var decoded = PdfFilterPipeline.Decode(stream, null, out var leftEncoded, out var cutByGuard);

        stream.Data.EndHidden.Should().BeTrue();
        stream.GetRawBytes().ToArray().Should().Equal(Encoding.Latin1.GetBytes(tail[..^1]));
        decoded.Length.Should().Be(0);
        leftEncoded.Should().BeFalse();
        cutByGuard.Should().BeFalse();
        guarded.Diagnostics.Select(entry => entry.Code).Should().Equal(GuardCode(guard));
    }

    /// <summary>
    /// A file whose content stream 4 holds <paramref name="data"/> and <paramref name="tail"/> before its endstream, which
    /// object 5 after it proves its own, its <c>/Length</c> object 20, which a <c>MaxObjectLength</c> of 1,024 cuts, or, left
    /// out, a <c>MaxIndexEntries</c> of 20 leaves out of the index.
    /// </summary>
    private static byte[] HiddenLengthFile(string guard, string entries, byte[] data, string tail)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + data.Length.ToString(CultureInfo.InvariantCulture)),
            [4] = file.Object(4, $"<< /Length 20 0 R {entries} >>\nstream\n{Encoding.Latin1.GetString(data)}{tail}endstream"),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        return file.Bytes;
    }

    private static PdfReaderOptions HiddenLengthOptions(string guard) => new()
    {
        Limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 },
    };

    private static PdfDiagnosticCode GuardCode(string guard) =>
        guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries;

    private static byte[] Zlib(ReadOnlySpan<byte> data)
    {
        using var output = new MemoryStream();

        using (var stream = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            stream.Write(data);
        }

        return output.ToArray();
    }

    private static byte[] ZLibDecompress(byte[] zlib)
    {
        using var input = new MemoryStream(zlib);
        using var stream = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    [Theory]
    [InlineData("next object", true)]
    [InlineData("next object", false)]
    [InlineData("next object past white space", true)]
    [InlineData("next object past white space", false)]
    [InlineData("xref", true)]
    [InlineData("xref", false)]
    [InlineData("startxref", true)]
    [InlineData("startxref", false)]
    [InlineData("end of file", true)]
    [InlineData("end of file", false)]
    [InlineData("object no row places", true)]
    [InlineData("object no row places", false)]
    public void An_endstream_where_a_guard_hid_the_length_ends_data_that_is_the_file_s_where_what_follows_proves_it_its_own(
        string follower, bool endObj)
    {
        // Object 4's /Length, object 20, is one MaxObjectLength cuts or MaxIndexEntries leaves out of the index, and its
        // endstream, which its endobj follows or not, is followed by the next object the index places, a cross-reference
        // section's keyword, or the end of the file: no endstream the data spells is, and the data is the file's, the
        // object's endobj judged. Followed by an object no row places, the endstream may be one the data spells, which only
        // the length tells from the stream's own: the data up to it is the guard's, the object's endobj unjudged (#224).
        var proven = follower != "object no row places";

        foreach (var guard in (string[])["cut", "left out"])
        {
            var limits = guard == "cut"
                ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
                : PdfReaderLimits.Default with { MaxIndexEntries = 20 };
            using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(StreamFollowedBy(guard, follower, endObj));

            var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

            stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
            stream.Data.CutByGuard.Should().Be(!proven, guard);
            document.Reader.IsEndObjMissing(4, out _).Should().Be(proven && !endObj, guard);
            document.Diagnostics.Select(entry => entry.Code).Should().Equal(
                guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
        }
    }

    [Theory]
    [InlineData("cut")]
    [InlineData("left out")]
    public void An_endstream_the_file_ends_with_ends_data_that_is_the_file_s_where_a_guard_hid_the_length(string guard)
    {
        // Object 4's /Length, object 20, is one MaxObjectLength cuts or MaxIndexEntries leaves out of the index, and the file
        // ends on its endstream, with no end-of-line after it: the keyword, which no byte goes on, is whole, and the end of
        // the file that follows proves it the stream's own. The data is the file's, and its object lacks its endobj, as where
        // an end-of-line ends the file (#224).
        var file = StreamFollowedBy(guard, "end of file", endObj: false)[..^1];
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        Encoding.Latin1.GetString(file).Should().EndWith("\nendstream");
        stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
        stream.Data.CutByGuard.Should().BeFalse();
        document.Reader.IsEndObjMissing(4, out _).Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_cross_reference_stream_s_length_a_guard_cut_leaves_rows_its_proven_endstream_ends_to_the_file(bool compressed)
    {
        // Stream 5's /Length, object 4, which only its own row places, is one MaxObjectLength cuts before its value; its data
        // lost its last bytes — its Flate data, its checksum and the end of its last row —, and its endstream, endobj and
        // the startxref follow. The chain took the rows the data lacks for the guard's, and the Flate data run out said
        // nothing, where a load of the stream, its endstream proven its own, reads the file's end. They are the file's, as
        // read whole: the section is incomplete, and the index rebuilt (#224).
        var file = ChainFiles.AloneWithIndirectLength(compressed: compressed, dropped: 6, lengthPadding: 1100);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        whole.Reader.Structure.Sections.Should().ContainSingle().Which.Incomplete.Should().BeTrue();
        document.Reader.Structure.Sections.Should().ContainSingle().Which.Incomplete.Should().BeTrue();
        document.Reader.Structure.Sections[0].CutByLimit.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Where(code => code != PdfDiagnosticCode.LimitObject)
            .Should().Equal(whole.Diagnostics.Select(entry => entry.Code));
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);

        if (compressed)
        {
            document.Diagnostics.Should().Contain(entry => entry.Message.StartsWith("A Flate stream ends before its data does", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("cut", false)]
    [InlineData("left out", false)]
    [InlineData("cut", true)]
    [InlineData("left out", true)]
    public void An_endstream_and_an_endobj_the_data_spells_where_a_guard_hid_the_length_end_data_that_is_the_guard_s(string guard, bool hex)
    {
        // Object 4's content spells "endstream" and "endobj" in a string, which more of the content follows: read whole, the
        // length passes them. Where a guard hid it, the search stopped there, the endobj taken for the object's own and the
        // data, cut short, for the file's — its ASCIIHex data said to lack its ">". Nothing after them proves the endstream
        // the stream's own: the data up to it is the guard's (#224).
        const string Spelled = "\nendstream\nendobj\n";
        var data = hex ? "4254202861" + Spelled + "29205466>" : "BT (a" + Spelled + ") Tf ET";
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, $"<< /Length 20 0 R{(hex ? " /Filter /ASCIIHexDecode" : string.Empty)} >>\nstream\n{data}\nendstream"),
            [6] = file.Object(6, "(six)"),
            [20] = file.Object(20, (guard == "cut" ? new string(' ', 2000) : string.Empty) + data.Length.ToString(CultureInfo.InvariantCulture)),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        var limits = guard == "cut"
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024 }
            : PdfReaderLimits.Default with { MaxIndexEntries = 20 };

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal(Encoding.Latin1.GetBytes(data));
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();
        _ = stream.Decode();

        stream.GetRawBytes().ToArray().Should().Equal(Encoding.Latin1.GetBytes(data[..data.IndexOf('\n', StringComparison.Ordinal)]));
        stream.Data.CutByGuard.Should().BeTrue();
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            guard == "cut" ? PdfDiagnosticCode.LimitObject : PdfDiagnosticCode.LimitIndexEntries);
    }

    [Theory]
    [InlineData(279, false)]
    [InlineData(279, true)]
    [InlineData(200, false)]
    public void A_decoding_guard_deferred_data_reached_stands_when_the_data_is_decoded_again_knowing_its_end_hidden(int bound, bool throwOnLimit)
    {
        // Stream 5's rows decode to 280 bytes, through ASCIIHex then Flate, under a /Length only it places. Under 279, Flate
        // stops at the bound, and the data, which lacks the page's row, is decoded again knowing its end hidden: ASCIIHex
        // drops the digit its end parts, and Flate, given less, stayed within the bound. The guard went unreported, and the
        // page's row was charged to the file — the section incomplete, the index rebuilt (#220, #224).
        var file = ChainFiles.HexFlateRowsLackingTheirLastDigit();

        using (var whole = new PdfReader().Open(file))
        {
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterFailed, PdfDiagnosticCode.FilterFailed);
            whole.GetObject(new PdfObjectId(39)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
        }

        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = bound }, ThrowOnLimit = throwOnLimit };

        if (throwOnLimit)
        {
            var opening = () => new PdfReader(options).Open(file);
            opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxDecodedStreamLength));
            return;
        }

        using var document = new PdfReader(options).Open(file);
        var section = document.Reader.Structure.Sections.Should().ContainSingle().Which;

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitDecodedStream);
        section.CutByLimit.Should().BeTrue();
        section.Incomplete.Should().BeFalse();
        document.GetObject(new PdfObjectId(39)).Should().BeOfType<PdfNull>();
        document.WasRepaired.Should().BeFalse();
        var findings = new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId);
        findings.Should().Contain(PdfValidationRuleId.XRefCheckedInPart).And.NotContain(PdfValidationRuleId.XRefSectionMalformed);
    }

    [Theory]
    [InlineData(1000, 1, 0)]
    [InlineData(1, 0, 1)]
    [InlineData(0, 0, 1)]
    public void A_decoding_guard_deferred_data_reached_is_reported_once_whatever_room_the_diagnostics_have(
        int capacity, int reports, int leftOut)
    {
        // As above, under 279: the guard the first decoding reached stands, its report held as the stream's decoding
        // reports are, so that decoding the stream again reports it no more; where the diagnostics had no room for it, it
        // is counted as left out, while the ASCIIHex end fault the first decoding met, dropped with that decoding, is not
        // (#144, #220, #224).
        var options = new PdfReaderOptions
        {
            Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 279 },
            DiagnosticCapacity = capacity,
        };
        using var document = new PdfReader(options).Open(ChainFiles.HexFlateRowsLackingTheirLastDigit());

        document.Diagnostics.Count.Should().Be(reports);
        document.Diagnostics.SuppressedCount.Should().Be(leftOut);

        var stream = document.GetObject(new PdfObjectId(5)).AsStream().Required();
        _ = stream.Decode();
        _ = stream.Decode();

        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.LimitDecodedStream).Should().Be(reports);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_cross_reference_stream_with_no_row_of_its_own_proves_the_endstream_before_it(bool ownRow)
    {
        // Content stream 4's /Length, object 5, is cut by MaxObjectLength, and the cross-reference stream follows it, with a
        // row of its own or none, as PDFBox writes it: the chain read it there, and it places it all the same. With no row,
        // nothing proved the endstream the stream's own, and its data, whole, was the guard's (#224).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [5] = (1, file.Object(5, new string(' ', 2000) + "5"), 0),
            [4] = (1, file.Object(4, "<< /Length 5 0 R >>\nstream\nBT ET\nendstream"), 0),
        };
        file.CrossReferenceStream(6, ownRow ? 7 : 6, rows, "/Root 1 0 R");
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().BeFalse();
        stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_older_definition_only_a_superseded_row_places_proves_the_endstream_before_it(bool endObj)
    {
        // Content stream 4's /Length, object 5, is cut by MaxObjectLength, and object 6 follows it, with its endobj or right
        // after its endstream; an update redefines object 6, so that only the older table's row, which the merged index
        // drops, places the definition after the stream. Nothing proved the endstream the stream's own: its data, whole, was
        // the guard's, and whether an endobj ends it was not judged (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >>"),
            [5] = file.Object(5, new string(' ', 2000) + "5"),
        };
        rows[4] = file.Position;
        file.Raw("4 0 obj\n<< /Length 5 0 R >>\nstream\nBT ET\nendstream\n" + (endObj ? "endobj\n" : string.Empty));
        rows[6] = file.Object(6, "(old six)");
        var first = file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var six = file.Object(6, "(new six)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{six:D10} 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {first} >>\nstartxref\n{table}\n%%EOF\n"));
        string[] wholeRules;

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.GetObject(new PdfObjectId(4)).AsStream().Required().Data.CutByGuard.Should().BeFalse();
            wholeRules = [.. new PdfValidator().Validate(whole).Findings.Select(finding => finding.RuleId.Value).Distinct().Order()];
        }

        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().BeFalse();
        stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        wholeRules.Contains(PdfValidationRuleIds.ObjectEndObjMissing).Should().Be(!endObj);
        new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId.Value).Distinct().Order().Should().Equal(wholeRules);
    }

    [Fact]
    public void A_superseded_row_of_a_table_found_near_where_its_prev_names_it_proves_the_endstream_before_it()
    {
        // As above, but the update's /Prev names the older table two bytes into its xref keyword: the table is found near
        // there, in a reading the search keeps, and the place its row of object 6 gives, which the merged index drops, proves
        // the endstream of stream 4 its own as where the table is named right (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >>"),
            [5] = file.Object(5, new string(' ', 2000) + "5"),
            [4] = file.Object(4, "<< /Length 5 0 R >>\nstream\nBT ET\nendstream"),
            [6] = file.Object(6, "(old six)"),
        };
        var first = file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var six = file.Object(6, "(new six)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{six:D10} 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {first + 2} >>\nstartxref\n{table}\n%%EOF\n"));
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        document.Reader.Structure.Sections.Should().HaveCount(2);
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.XRefOffsetAdjusted);
        stream.Data.CutByGuard.Should().BeFalse();
        stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
    }

    [Theory]
    [InlineData(8, true)]
    [InlineData(11, true)]
    [InlineData(12, false)]
    public void The_places_of_rows_the_chain_does_not_take_are_kept_up_to_the_index_bound(int maxIndexEntries, bool cut)
    {
        // As above, but three updates each redefine objects 1, 2, 3 and 6: the chain reads twelve rows it does not take, the
        // first table's four last, its row of object 6 the twelfth. MaxIndexEntries bounds how many are kept, apart from the
        // index, which takes six numbers: past the bound, those left are not kept, the guard reported once, and nothing
        // proves the endstream of stream 4, which the first table's row of object 6 alone did (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >>"),
            [5] = file.Object(5, new string(' ', 2000) + "5"),
            [4] = file.Object(4, "<< /Length 5 0 R >>\nstream\nBT ET\nendstream"),
            [6] = file.Object(6, "(old six)"),
        };
        var previous = file.Table(7, rows, "/Size 7 /Root 1 0 R");

        for (var update = 0; update < 3; update++)
        {
            var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            var two = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            var three = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >>");
            var six = file.Object(6, Invariant($"(six {update})"));
            var table = file.Position;
            file.Raw(Invariant(
                $"xref\n0 4\n0000000000 65535 f \n{one:D10} 00000 n \n{two:D10} 00000 n \n{three:D10} 00000 n \n6 1\n{six:D10} 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {previous} >>\nstartxref\n{table}\n%%EOF\n"));
            previous = table;
        }

        var options = new PdfReaderOptions
        {
            Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxIndexEntries = maxIndexEntries },
        };
        using var document = new PdfReader(options).Open(file.Bytes);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().Be(cut);
        var reports = document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries).Select(entry => entry.Message);

        if (cut)
        {
            reports.Should().ContainSingle().Which.Should().StartWith(Invariant(
                $"The cross-reference sections hold more than {maxIndexEntries} rows the index does not take; where those past them place objects is not kept, and an endstream they alone would prove the stream's own is not."));
        }
        else
        {
            reports.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_table_read_again_in_a_larger_window_counts_none_of_its_rows_as_rows_not_taken(bool straddle, bool everyObject)
    {
        // The first table indexes 3,275 objects, its trailer keyword parted by the edge of the 64 KB window it is first read
        // in, or not; two updates rewrite objects 1 and 2, or one rewrites them all. Read again in a larger window, each of
        // the table's rows was noted as a row not taken, the index having taken it from the same row, and the rows the last
        // window noted were noted again: with MaxIndexEntries at the 3,276 numbers the index holds, the bound on rows not
        // taken was reported, and thrown under ThrowOnLimit, on a valid file (#287).
        const int Size = 3276;
        var file = new HandWrittenFile();
        var offsets = new long[Size];
        offsets[1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        offsets[2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var number = 3; number < Size; number++)
        {
            offsets[number] = file.Object(number, "null");
        }

        var first = file.Position;
        var table = new StringBuilder(Invariant($"xref\n0 {Size}\n0000000000 65535 f \n"));

        for (var number = 1; number < Size; number++)
        {
            table.Append(Invariant($"{offsets[number]:D10} 00000 n \n"));
        }

        // The trailer keyword starts 65,532 bytes past the table's own: its first four bytes end the first window.
        var padding = 65532 - table.Length + (straddle ? 0 : 20);

        if (padding > 0)
        {
            table.Append(' ', padding - 1).Append('\n');
        }

        table.Append(Invariant($"trailer\n<< /Size {Size} /Root 1 0 R >>\nstartxref\n{first}\n%%EOF\n"));
        file.Raw(table.ToString());
        var previous = first;

        for (var revision = 0; revision < (everyObject ? 1 : 2); revision++)
        {
            var rewritten = everyObject ? Size - 1 : 2;
            var rows = new StringBuilder(Invariant($"xref\n0 {rewritten + 1}\n0000000000 65535 f \n"));

            for (var number = 1; number <= rewritten; number++)
            {
                var at = file.Object(number, number switch
                {
                    1 => "<< /Type /Catalog /Pages 2 0 R /Rev 2 >>",
                    2 => "<< /Type /Pages /Kids [] /Count 0 >>",
                    _ => "null",
                });
                rows.Append(Invariant($"{at:D10} 00000 n \n"));
            }

            var update = file.Position;
            file.Raw(rows + Invariant($"trailer\n<< /Size {Size} /Root 1 0 R /Prev {previous} >>\nstartxref\n{update}\n%%EOF\n"));
            previous = update;
        }

        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = Size }, ThrowOnLimit = true };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.Index.Count.Should().Be(Size);
        document.GetObject(new PdfObjectId(1)).Should().BeOfType<PdfDictionary>().Which.ContainsKey(PdfName.Get("Rev")).Should().BeTrue();
    }

    [Fact]
    public void A_table_read_again_in_a_larger_window_gives_back_the_one_row_not_taken_its_first_window_noted()
    {
        // The oldest table places objects 1 to 3,275 in one revision, all of them rewritten by the next, whose table indexes
        // 3,276 numbers, its trailer keyword parted by the edge of the 64 KB window it is first read in; the newest rewrites
        // object 1. The first window of the middle table notes one row not taken, object 1's, and is read again: given back,
        // that row is noted once, and with the oldest table's 3,275 the rows not taken reach MaxIndexEntries, at the index's
        // 3,276 numbers, without passing it (#437).
        const int Size = 3276;
        var file = new HandWrittenFile();
        var older = new Dictionary<int, long>();

        for (var number = 1; number < Size; number++)
        {
            older[number] = file.Object(number, number == 1 ? "<< /Type /Catalog /Pages 2 0 R >>" : number == 2 ? "<< /Type /Pages /Kids [] /Count 0 >>" : "null");
        }

        var oldest = file.Table(Size, older, Invariant($"/Size {Size} /Root 1 0 R"));
        var offsets = new long[Size];

        for (var number = 1; number < Size; number++)
        {
            offsets[number] = file.Object(number, number == 1 ? "<< /Type /Catalog /Pages 2 0 R >>" : number == 2 ? "<< /Type /Pages /Kids [] /Count 0 >>" : "null");
        }

        var middle = file.Position;
        var table = new StringBuilder(Invariant($"xref\n0 {Size}\n0000000000 65535 f \n"));

        for (var number = 1; number < Size; number++)
        {
            table.Append(Invariant($"{offsets[number]:D10} 00000 n \n"));
        }

        // The trailer keyword starts 65,532 bytes past the table's own, as the rows end: its first four bytes end the first
        // window.
        table.Length.Should().Be(65532);
        table.Append(Invariant($"trailer\n<< /Size {Size} /Root 1 0 R /Prev {oldest} >>\nstartxref\n{middle}\n%%EOF\n"));
        file.Raw(table.ToString());
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Rev 2 >>");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 2\n0000000000 65535 f \n{one:D10} 00000 n \ntrailer\n<< /Size {Size} /Root 1 0 R /Prev {middle} >>\nstartxref\n{newest}\n%%EOF\n"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = Size }, ThrowOnLimit = true };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().HaveCount(3);
    }

    [Fact]
    public void A_row_a_faulted_table_refuses_proves_the_endstream_before_the_object_it_places()
    {
        // The first table places stream 4, whose /Length object 9 MaxObjectLength cuts, and object 6 right after it. A newer
        // table a /Prev names places stream 4 again, then holds a stray token: read on to its trailer, it refuses every number
        // below its /Size, 7, that no newer row indexes to the first table's rows, object 6's among them. That refused row
        // alone places object 6, and proves the endstream before it the stream's own (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >>"),
            [9] = file.Object(9, new string(' ', 2000) + "5"),
            [4] = file.Object(4, "<< /Length 9 0 R >>\nstream\nBT ET\nendstream"),
            [6] = file.Object(6, "(six)"),
        };
        var first = file.Table(10, rows, "/Size 10 /Root 1 0 R");
        var faulted = file.Position;
        file.Raw(Invariant($"xref\n0 5\n0000000000 65535 f \n{rows[1]:D10} 00000 n \n{rows[2]:D10} 00000 n \n{rows[3]:D10} 00000 n \n{rows[4]:D10} 00000 n \nstray\ntrailer\n<< /Size 7 /Root 1 0 R /Prev {first} >>\nstartxref\n{faulted}\n%%EOF\n"));
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 2\n0000000000 65535 f \n{one:D10} 00000 n \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {faulted} >>\nstartxref\n{newest}\n%%EOF\n"));
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        document.Reader.Index.TryGet(6, out _).Should().BeFalse();
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().BeFalse();
        stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
    }

    [Fact]
    public void A_row_a_newer_table_refused_its_number_for_proves_the_endstream_before_the_object_it_places()
    {
        // As above, but the newer table holds a row for object 6 whose generation lies past 65,535: it refuses the number,
        // and the first table's row of object 6, which no newer row stands for, is refused in turn. That row alone places
        // object 6, and proves the endstream before it the stream's own (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >>"),
            [9] = file.Object(9, new string(' ', 2000) + "5"),
            [4] = file.Object(4, "<< /Length 9 0 R >>\nstream\nBT ET\nendstream"),
            [6] = file.Object(6, "(six)"),
        };
        var first = file.Table(10, rows, "/Size 10 /Root 1 0 R");
        var newer = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{rows[6]:D10} 70000 n \ntrailer\n<< /Size 10 /Root 1 0 R /Prev {first} >>\nstartxref\n{newer}\n%%EOF\n"));
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        document.Reader.Index.TryGet(6, out _).Should().BeFalse();
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().BeFalse();
        stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_row_not_taken_that_places_its_object_at_the_file_s_first_byte_proves_what_only_comments_precede(bool endObj)
    {
        // The objects up to stream 4, whose /Length object 5 MaxObjectLength cuts, lie on a comment line, and so does the
        // stream's data with its endstream; object 6 starts the next line. An older row places object 6 at the file's first
        // byte, which only comments follow up to object 6's header, and an update supersedes it: that place, offset 0, proves
        // the endstream the stream's own as any place a row gives does (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>();
        file.Raw("% ");
        rows[1] = file.Position;
        file.Raw("1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj ");
        rows[2] = file.Position;
        file.Raw("2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj ");
        rows[3] = file.Position;
        file.Raw("3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >> endobj ");
        rows[5] = file.Position;
        file.Raw("5 0 obj " + new string(' ', 2000) + "5 endobj ");
        rows[4] = file.Position;
        file.Raw("4 0 obj << /Length 5 0 R >> stream\n%BT ET endstream " + (endObj ? "endobj" : string.Empty) + "\n");
        file.Raw("6 0 obj\n(old six)\nendobj\n");
        rows[6] = 0;
        var first = file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var six = file.Object(6, "(new six)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{six:D10} 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {first} >>\nstartxref\n{table}\n%%EOF\n"));
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().Data.CutByGuard.Should().BeFalse();
    }

    [Fact]
    public void A_row_not_taken_that_places_its_object_outside_the_file_counts_toward_no_bound()
    {
        // An update's rows place objects 1 to 4 past the end of the file, and a newer update rewrites them: the first
        // update's rows place nothing, and are not counted toward MaxIndexEntries, which the index's six numbers and the
        // first table's four rows not taken stay within (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "(three)"),
            [4] = file.Object(4, "(four)"),
            [5] = file.Object(5, "(five)"),
        };
        var first = file.Table(6, rows, "/Size 6 /Root 1 0 R");
        var stale = file.Position;
        file.Raw(Invariant($"xref\n0 5\n0000000000 65535 f \n0099999999 00000 n \n0099999998 00000 n \n0099999997 00000 n \n0099999996 00000 n \ntrailer\n<< /Size 6 /Root 1 0 R /Prev {first} >>\nstartxref\n{stale}\n%%EOF\n"));
        var newer = new long[5];

        for (var number = 1; number <= 4; number++)
        {
            newer[number] = file.Object(number, number switch { 1 => "<< /Type /Catalog /Pages 2 0 R >>", 2 => "<< /Type /Pages /Kids [] /Count 0 >>", _ => "(new)" });
        }

        var table = file.Position;
        file.Raw(Invariant($"xref\n0 5\n0000000000 65535 f \n{newer[1]:D10} 00000 n \n{newer[2]:D10} 00000 n \n{newer[3]:D10} 00000 n \n{newer[4]:D10} 00000 n \ntrailer\n<< /Size 6 /Root 1 0 R /Prev {stale} >>\nstartxref\n{table}\n%%EOF\n"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 6 }, ThrowOnLimit = true };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries);
        document.GetObject(new PdfObjectId(3)).AsText().Should().Be("new");
    }

    [Fact]
    public void The_index_s_own_bound_is_reported_beside_the_bound_on_rows_not_taken_in_one_section()
    {
        // Two updates rewrite objects 1 to 3, and MaxIndexEntries is 4: in the first table, the rows not taken reach the
        // bound, and so does the index, at object 5. Both were reported where the table lies, and the index's report, the
        // second, was dropped as the first's repeat: nothing said object 5 was not indexed (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "(three)"),
            [4] = file.Object(4, "(four)"),
            [5] = file.Object(5, "(five)"),
        };
        var previous = file.Table(6, rows, "/Size 6 /Root 1 0 R");

        for (var update = 0; update < 2; update++)
        {
            var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
            var two = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
            var three = file.Object(3, Invariant($"(three {update})"));
            var table = file.Position;
            file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{one:D10} 00000 n \n{two:D10} 00000 n \n{three:D10} 00000 n \ntrailer\n<< /Size 6 /Root 1 0 R /Prev {previous} >>\nstartxref\n{table}\n%%EOF\n"));
            previous = table;
        }

        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 4 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries).Select(entry => entry.Message[..30])
            .Should().BeEquivalentTo("The cross-reference sections h", "The index reached 4 entries; t");
    }

    [Fact]
    public void The_index_s_own_bound_is_reported_where_the_first_row_not_taken_past_the_bound_is_a_stream_s_row_of_itself()
    {
        // Cross-reference stream 9 indexes objects 1 to 11 with its own row; a table rewrites objects 1 to 8 and frees 9; a
        // newer one rewrites 1 and 2; MaxIndexEntries is 10. The stream's row of itself is the first row not taken past the
        // bound, and places it at the stream's offset, where the index then fills, at object 10: the index's report was
        // dropped as the repeat of the bound on rows not taken, and nothing said objects 10 and 11 were not indexed (#437).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>();

        for (var number = 1; number <= 11; number++)
        {
            if (number != 9)
            {
                rows[number] = (1, file.Object(number, number == 1 ? "<< /Type /Catalog /Pages 2 0 R >>" : number == 2 ? "<< /Type /Pages /Kids [] /Count 0 >>" : "null"), 0);
            }
        }

        var stream = file.CrossReferenceStream(9, 12, rows, "/Root 1 0 R");
        var rewritten = new StringBuilder("xref\n0 10\n0000000000 65535 f \n");

        for (var number = 1; number <= 8; number++)
        {
            rewritten.Append(Invariant($"{file.Object(number, number == 1 ? "<< /Type /Catalog /Pages 2 0 R >>" : number == 2 ? "<< /Type /Pages /Kids [] /Count 0 >>" : "null"):D10} 00000 n \n"));
        }

        var table = file.Position;
        file.Raw(rewritten + Invariant($"0000000000 00001 f \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {stream} >>\nstartxref\n{table}\n%%EOF\n"));
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 3\n0000000000 65535 f \n{one:D10} 00000 n \n{two:D10} 00000 n \ntrailer\n<< /Size 12 /Root 1 0 R /Prev {table} >>\nstartxref\n{newest}\n%%EOF\n"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 10 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries).Select(entry => (entry.Message[..30], entry.Position))
            .Should().BeEquivalentTo([("The cross-reference sections h", stream), ("The index reached 10 entries; ", stream)]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_row_not_taken_held_before_a_place_the_search_tries_proves_that_place_s_endstream(int shift)
    {
        // The oldest revision ends in cross-reference stream 5, whose /Length object 4 MaxObjectLength cuts and whose data
        // holds rows for objects 0 to 5 of the 8 its /Size declares, and object 6 follows its endobj with no startxref
        // between. A newer table places object 6 there, and names stream 5 by /Prev, exactly or two bytes off; the newest
        // table places a newer object 6. The newer table's row of object 6, not taken, proves stream 5's endstream the
        // stream's own, and the stream is read in part, as its data holds: where the search near the offset tries stream 5,
        // the row, held before that place began, was not sorted in, and the stream's data was taken as the guard's (#437).
        var file = new HandWrittenFile();
        var offsets = new long[5];
        offsets[1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        offsets[2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        offsets[3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        offsets[4] = file.Object(4, new string(' ', 2000) + "35");
        var stream = file.Position;
        var data = new StringBuilder();

        for (var number = 0; number < 6; number++)
        {
            var (type, field2) = number switch { 0 => (0, 0L), 5 => (1, stream), _ => (1, offsets[number]) };
            data.Append((char)type).Append((char)((field2 >> 24) & 0xFF)).Append((char)((field2 >> 16) & 0xFF))
                .Append((char)((field2 >> 8) & 0xFF)).Append((char)(field2 & 0xFF)).Append((char)0).Append((char)(number == 0 ? 0xFF : 0));
        }

        data.Length.Should().Be(42);
        file.Raw("5 0 obj\n<< /Type /XRef /Size 8 /W [1 4 2] /Root 1 0 R /Length 4 0 R >>\nstream\n" + data + "\nendstream\nendobj\n");
        var oldSix = file.Object(6, "(old six)");
        var middle = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{oldSix:D10} 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {stream + shift} >>\nstartxref\n{middle}\n%%EOF\n"));
        var six = file.Object(6, "(new six)");
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{six:D10} 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {middle} >>\nstartxref\n{newest}\n%%EOF\n"));

        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);
        var section = document.Reader.Structure.Sections.Should().ContainSingle(each => each.Offset == stream).Which;
        section.CutByLimit.Should().BeFalse("the stream's data is proved whole");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.XRefSectionUnreadable && entry.Position == stream)
            .Which.Message.Should().Contain("was read only in part: it holds 6 rows where its /Index and /Size declare 8");
        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void A_section_read_again_through_a_hybrid_table_s_two_links_counts_its_rows_not_taken_once()
    {
        // The oldest table indexes objects 1 to 10; the newest rewrites them all, its /XRefStm names the oldest table and its
        // /Prev names it two bytes off. The oldest table is read in the stream's place, then again by the search near the
        // /Prev, and kept: its ten rows not taken were counted twice, and with MaxIndexEntries at the eleven numbers the index
        // holds, the bound was reported, and thrown under ThrowOnLimit (#437).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>();

        for (var number = 1; number <= 10; number++)
        {
            rows[number] = file.Object(number, Body(number, "old"));
        }

        var oldest = file.Table(11, rows, "/Size 11 /Root 1 0 R");
        var rewritten = new StringBuilder("xref\n0 11\n0000000000 65535 f \n");

        for (var number = 1; number <= 10; number++)
        {
            rewritten.Append(Invariant($"{file.Object(number, Body(number, "new")):D10} 00000 n \n"));
        }

        var newest = file.Position;
        file.Raw(rewritten + Invariant($"trailer\n<< /Size 11 /Root 1 0 R /XRefStm {oldest} /Prev {oldest + 2} >>\nstartxref\n{newest}\n%%EOF\n"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 11 }, ThrowOnLimit = true };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitIndexEntries);
        document.GetObject(new PdfObjectId(5)).AsText().Should().Be("new");

        static string Body(int number, string revision) => number switch
        {
            1 => "<< /Type /Catalog /Pages 2 0 R >>",
            2 => "<< /Type /Pages /Kids [] /Count 0 >>",
            _ => "(" + revision + ")",
        };
    }

    [Fact]
    public void Rows_a_stream_the_search_tries_and_drops_for_its_table_noted_are_given_back()
    {
        // The search near the newest table's /Prev comes to stream 10, an older revision's, reads it, and drops it for its
        // table, which names it through /XRefStm, where it is read again. Its 24 rows for objects 20 to 43, which the newest
        // revision rewrites, are rows not taken; noted by the dropped reading and not given back, they were counted twice,
        // past MaxIndexEntries at the index's numbers, and the bound on them reported (#437).
        var (file, entries) = StreamDroppedForItsTable(superseded: 24, proof: false);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = entries } };

        using var document = new PdfReader(options).Open(file);

        document.Diagnostics.Should().NotContain(entry => entry.Message.StartsWith("The cross-reference sections hold more than", StringComparison.Ordinal));
        document.Reader.Index.Count.Should().Be(entries);
        document.GetObject(new PdfObjectId(20)).AsText().Should().Be("new");
    }

    [Fact]
    public void A_row_of_a_stream_read_again_where_a_place_the_search_dropped_read_it_proves_an_endstream()
    {
        // As above, stream 10's superseded row of object 4 places it right past stream 8, whose /Length object 9
        // MaxObjectLength cuts. The dropped reading of stream 10 is no reading of the section: its reading again through the
        // table's /XRefStm notes that row, which proves stream 8's endstream the stream's own (#437).
        var (file, _) = StreamDroppedForItsTable(superseded: 0, proof: true);

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Reader.Structure.Sections.Should().Contain(section => section.NamedBy == "/XRefStm" && section.Kind == XRefSectionKind.Stream);
        var stream = document.GetObject(new PdfObjectId(8)).AsStream().Required();
        stream.Data.CutByGuard.Should().BeFalse();
        stream.GetRawBytes().ToArray().Should().Equal("BT ET"u8.ToArray());
    }

    /// <summary>
    /// A one-page document saved three times. The oldest table indexes the catalog, its page tree and page, and object 5.
    /// The middle revision writes, where <paramref name="proof"/> says so, object 9, a length past <see cref="ObjectGuard"/>,
    /// and stream 8, whose <c>/Length 9 0 R</c>; object 4 <c>(four)</c>, right past them; object 7; objects 20 on,
    /// <paramref name="superseded"/> of them, <c>(old)</c>; cross-reference stream 10, which indexes 4, itself and objects
    /// 20 on and names the oldest table through <c>/Prev</c>; and its table, which indexes object 7 and names the oldest
    /// table through <c>/Prev</c> and stream 10 through <c>/XRefStm</c>. The newest revision writes objects 4 and 5 and
    /// objects 20 on, <c>(new)</c>, and stream 11, which indexes them, objects 8 and 9 and itself, and a table that names
    /// stream 11 through <c>/XRefStm</c> and, through <c>/Prev</c>, the place 12 bytes into stream 10's object, so that a
    /// search near it reads stream 10 and drops it for its table. With the count of object numbers the index holds.
    /// </summary>
    private static (byte[] File, int Entries) StreamDroppedForItsTable(int superseded, bool proof)
    {
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        var oldFive = file.Object(5, "(old five)");
        var oldest = file.Position;
        file.Raw(Invariant($"xref\n0 4\n0000000000 65535 f \n{catalog:D10} 00000 n \n{pages:D10} 00000 n \n{page:D10} 00000 n \n5 1\n{oldFive:D10} 00000 n \ntrailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{oldest}\n%%EOF\n"));
        file.Raw("%" + new string('-', 1200) + "\n");
        var nine = proof ? file.Object(9, new string(' ', 2000) + "5") : 0;
        var eight = proof ? file.Object(8, "<< /Length 9 0 R >>\nstream\nBT ET\nendstream") : 0;
        var four = file.Object(4, "(four)");
        var seven = file.Object(7, "(seven)");
        var olderRows = new List<(int Type, long Field2, int Field3)> { (1, four, 0), (1, 0, 0) };

        for (var each = 0; each < superseded; each++)
        {
            olderRows.Add((1, file.Object(20 + each, "(old)"), 0));
        }

        var older = file.Position;
        olderRows[1] = (1, older, 0);
        var size = 20 + superseded;
        var olderData = Rows(olderRows);
        file.Object(10, Invariant($"<< /Type /XRef /Size {size} /W [1 4 2] /Index [4 1 10 1 20 {superseded}] /Prev {oldest} /Length {olderData.Length} >>\nstream\n{olderData}\nendstream"));
        var previous = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n7 1\n{seven:D10} 00000 n \ntrailer\n<< /Size {size} /Root 1 0 R /Prev {oldest} /XRefStm {older} >>\nstartxref\n{previous}\n%%EOF\n"));
        var newRows = new List<(int Type, long Field2, int Field3)>
        {
            (1, file.Object(4, "(new four)"), 0), (1, file.Object(5, "(new five)"), 0), (1, eight, 0), (1, nine, 0),
        };

        for (var each = 0; each < superseded; each++)
        {
            newRows.Add((1, file.Object(20 + each, "(new)"), 0));
        }

        var stream = file.Position;
        newRows.Insert(4, (1, stream, 0));
        var newData = Rows(newRows);
        file.Object(11, Invariant($"<< /Type /XRef /Size {size} /W [1 4 2] /Index [4 2 8 2 11 1 20 {superseded}] /Length {newData.Length} >>\nstream\n{newData}\nendstream"));
        var newest = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size {size} /Root 1 0 R /Prev {older + 12} /XRefStm {stream} >>\nstartxref\n{newest}\n%%EOF\n"));

        // Objects 0 to 5, 7 to 11, and 20 on.
        return (file.Bytes, 11 + superseded);

        static string Rows(List<(int Type, long Field2, int Field3)> rows)
        {
            var data = new StringBuilder();

            foreach (var (type, field2, field3) in rows)
            {
                data.Append((char)type).Append((char)((field2 >> 24) & 0xFF)).Append((char)((field2 >> 16) & 0xFF))
                    .Append((char)((field2 >> 8) & 0xFF)).Append((char)(field2 & 0xFF))
                    .Append((char)((field3 >> 8) & 0xFF)).Append((char)(field3 & 0xFF));
            }

            return data.ToString();
        }
    }

    [Fact]
    public void A_row_not_taken_that_names_no_header_proves_no_endstream()
    {
        // Stream 4's data spells endstream and endobj, and goes on; an older row of object 6, which an update supersedes,
        // names the byte past that endobj, where no header starts. The row proved the endstream the data spells the
        // stream's own, and its data was taken short and as the file's (#287).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << >> >>"),
            [5] = file.Object(5, new string(' ', 2000) + "49"),
        };
        rows[4] = file.Position;
        file.Raw("4 0 obj\n<< /Length 5 0 R >>\nstream\nBT ET\nendstream\nendobj\n");
        rows[6] = file.Position;
        file.Raw("q 1 0 0 1 0 0 cm Q 0 0 m S\nendstream\nendobj\n");
        var first = file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var six = file.Object(6, "(new six)");
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n6 1\n{six:D10} 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R /Prev {first} >>\nstartxref\n{table}\n%%EOF\n"));
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().Data.CutByGuard.Should().BeTrue();
    }

    [Fact]
    public void A_cross_reference_stream_the_chain_read_proves_the_endstream_of_the_older_one_before_it()
    {
        // Older cross-reference stream 6 takes its /Length from object 9, which MaxObjectLength cuts, and declares 11 rows
        // where its data holds 10; newer stream 7, which no row of its own places, follows its endobj, the only startxref
        // after it. The chain read stream 7 first, which proves the endstream before it the older stream's own: the row it
        // lacks is the file's to lack, as read whole, not the guard's (#224).
        var file = new HandWrittenFile(version: "1.5");
        var placed = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [9] = (1, file.Object(9, new string(' ', 2000) + "70"), 0),
        };
        var older = file.Position;
        placed[6] = (1, older, 0);
        file.Object(6, "<< /Type /XRef /Size 11 /W [1 4 2] /Root 1 0 R /Length 9 0 R >>\nstream\n" + Rows(10, placed) + "\nendstream");
        var newer = file.Position;
        var rows = Rows(10, placed);
        file.Object(7, Invariant($"<< /Type /XRef /Size 10 /W [1 4 2] /Root 1 0 R /Prev {older} /Length {rows.Length} >>\nstream\n{rows}\nendstream"));
        file.Raw(Invariant($"startxref\n{newer}\n%%EOF\n"));

        using var whole = new PdfReader().Open(file.Bytes);
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);
        var section = document.Reader.Structure.Sections[^1];

        section.Incomplete.Should().BeTrue();
        section.CutByLimit.Should().BeFalse();
        section.Fault.Should().Be(whole.Reader.Structure.Sections[^1].Fault).And.Be("it holds 10 rows where its /Index and /Size declare 11");

        static string Rows(int size, Dictionary<int, (int Type, long Field2, int Field3)> placed)
        {
            var data = new StringBuilder();

            for (var row = 0; row < size; row++)
            {
                var (type, field2, field3) = row == 0 ? (0, 0L, 65535) : placed.TryGetValue(row, out var given) ? given : (0, 0L, 0);
                data.Append((char)type)
                    .Append((char)((field2 >> 24) & 0xFF)).Append((char)((field2 >> 16) & 0xFF))
                    .Append((char)((field2 >> 8) & 0xFF)).Append((char)(field2 & 0xFF))
                    .Append((char)((field3 >> 8) & 0xFF)).Append((char)(field3 & 0xFF));
            }

            return data.ToString();
        }
    }

    [Theory]
    [InlineData(20)]
    [InlineData(40)]
    public void A_cross_reference_stream_named_before_white_space_proves_the_endstream_before_it_however_much(int padding)
    {
        // As above, with no row, startxref naming the white space before the cross-reference stream's header: the section
        // said where the header lies only within the first 32 bytes its probe read, and past them nothing proved the
        // endstream the stream's own. The validator said the offset lies 32 bytes before the header (#224).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [5] = (1, file.Object(5, new string(' ', 2000) + "5"), 0),
            [4] = (1, file.Object(4, "<< /Length 5 0 R >>\nstream\nBT ET\nendstream"), 0),
        };
        file.Raw(new string(' ', padding));
        var header = file.CrossReferenceStream(6, 6, rows, "/Root 1 0 R");
        var bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(file.Bytes)
            .Replace(Invariant($"startxref\n{header}\n"), Invariant($"startxref\n{header - padding}\n"), StringComparison.Ordinal));
        using var document = new PdfReader(ObjectGuard).Open(bytes);

        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.Data.CutByGuard.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        new PdfValidator().Validate(document).Findings.Should().ContainSingle(finding => finding.RuleId == PdfValidationRuleId.XRefOffsetImprecise)
            .Which.Message.Should().Contain(Invariant($"{padding} bytes before the header"));
    }

    [Fact]
    public void The_place_a_row_names_before_the_next_header_is_read_once_however_often_the_stream_is_parsed()
    {
        // Stream 10's /Length, object 9, is cut by MaxObjectLength, and object 11, which follows it, is placed by a row
        // naming the line feed before its header: the proof reads past that offset to the header. It was read again on
        // every parse of the stream, the cache having let it go, counted with the searches each time, until they could read
        // no more and the stream, proven its own at first, came back cut by the guard (#224).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [9] = (1, file.Object(9, new string(' ', 2000) + "1"), 0),
            [10] = (1, file.Object(10, "<< /Length 9 0 R >>\nstream\nq\nendstream"), 0),
        };
        rows[11] = (1, file.Object(11, "(eleven)") - 1, 0);

        for (var number = 12; number < 90; number++)
        {
            rows[number] = (1, file.Object(number, Invariant($"({number})")), 0);
        }

        file.CrossReferenceStream(90, 91, rows, "/Root 1 0 R");
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(10)).AsStream().Required().Data.CutByGuard.Should().BeFalse();
        var read = document.Reader.EndStreamSearchBytes;
        read.Should().Be(64, "four first reads of 16 bytes: past the data, the endstream, the endobj, and the row's offset");

        for (var round = 0; round < 20; round++)
        {
            for (var number = 12; number < 90; number++)
            {
                _ = document.GetObject(new PdfObjectId(number));
            }

            document.GetObject(new PdfObjectId(10)).AsStream().Required().Data.CutByGuard.Should().BeFalse();
        }

        document.Reader.EndStreamSearchBytes.Should().Be(read);
    }

    [Fact]
    public void The_proofs_of_small_streams_whose_length_a_guard_hid_read_less_than_the_file()
    {
        // 400 streams of a byte share a /Length, object 9, which MaxObjectLength cuts before its value: each one's endstream is
        // found among the bytes the parser holds, and proven its own by the next object the index places, a few bytes past
        // its endobj. The proofs read those few bytes, which count toward what the searches may read, four times the file: a
        // file of such streams has them read less than itself (#224).
        const int Streams = 400;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, Page), 0),
            [9] = (1, file.Object(9, new string(' ', 2000) + "1"), 0),
        };

        for (var number = 10; number < 10 + Streams; number++)
        {
            rows[number] = (1, file.Object(number, "<< /Length 9 0 R >>\nstream\nq\nendstream"), 0);
        }

        file.CrossReferenceStream(10 + Streams, 11 + Streams, rows, "/Root 1 0 R");
        var bytes = file.Bytes;

        using var document = new PdfReader(ObjectGuard).Open(bytes);

        for (var number = 10; number < 10 + Streams; number++)
        {
            var stream = document.GetObject(new PdfObjectId(number)).AsStream().Required();
            stream.Data.CutByGuard.Should().BeFalse(Invariant($"stream {number}'s endstream is proven its own"));
            stream.Data.Length.Should().Be(1);
        }

        document.Reader.EndStreamSearchBytes.Should().Be(Streams * 48, "each proof reads three times 16 bytes").And.BeLessThan(bytes.Length);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void The_proofs_of_streams_white_space_follows_read_less_than_three_times_the_file(
        bool beforeEndObj, bool beforeNextHeader)
    {
        // Thirty streams whose /Length, object 20, MaxObjectLength cuts end in 65,520 bytes of white space, before their endobj
        // or before the next object's header, which its row names the start of. The proof read again the white space before
        // the endobj the reader had read on through, and doubled through that before the next header before reading it once
        // more from the row: close to four times the file, the most the searches may read, where three were said (#224).
        const int Streams = 30;
        var run = new string(' ', 65_520);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, new string(' ', 1100) + "1"),
        };

        for (var number = 30; number < 30 + Streams; number++)
        {
            rows[number] = file.Position;
            file.Raw(Invariant(
                $"{(beforeNextHeader ? run : string.Empty)}{number} 0 obj\n<< /Length 20 0 R >>\nstream\nq\nendstream{(beforeEndObj ? run : string.Empty)}\nendobj\n"));
        }

        rows[30 + Streams] = file.Object(30 + Streams, "(end)");
        file.Table(31 + Streams, rows, Invariant($"/Size {31 + Streams} /Root 1 0 R"));
        var bytes = file.Bytes;

        using var document = new PdfReader(ObjectGuard).Open(bytes);

        for (var number = 30; number < 30 + Streams; number++)
        {
            document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.CutByGuard.Should().BeFalse();
        }

        document.Reader.EndStreamSearchBytes.Should().BeLessThan(3L * bytes.Length);
    }

    [Fact]
    public void The_proofs_of_endstreams_data_spells_before_white_space_read_less_than_three_times_the_file()
    {
        // Thirty streams whose /Length, object 20, MaxObjectLength cuts spell an endstream in their data, 65,520 bytes of white
        // space and a regular byte after it, which no endobj follows. The reader read on through the white space to tell
        // whether an endobj follows, and the proof read it again from the keyword to what follows: close to four times the
        // file, the most the searches may read, where three were said (#224).
        const int Streams = 30;
        var run = new string(' ', 65_520);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, Invariant($"{new string(' ', 1100)}{12 + run.Length}")),
        };

        for (var number = 30; number < 30 + Streams; number++)
        {
            rows[number] = file.Position;
            file.Raw(Invariant($"{number} 0 obj\n<< /Length 20 0 R >>\nstream\nq\nendstream{run}x\nendstream\nendobj\n"));
        }

        rows[30 + Streams] = file.Object(30 + Streams, "(end)");
        file.Table(31 + Streams, rows, Invariant($"/Size {31 + Streams} /Root 1 0 R"));
        var bytes = file.Bytes;

        using var document = new PdfReader(ObjectGuard).Open(bytes);

        for (var number = 30; number < 30 + Streams; number++)
        {
            document.GetObject(new PdfObjectId(number)).AsStream().Required().Data.CutByGuard.Should().BeTrue();
        }

        document.Reader.EndStreamSearchBytes.Should().BeLessThan(3L * bytes.Length);
    }

    [Theory]
    [InlineData("Rx", false)]
    [InlineData("RG", false)]
    [InlineData("R\n", true)]
    public void An_R_a_window_s_edge_reaches_makes_a_reference_only_where_the_file_ends_it_there(string tail, bool reference)
    {
        // Object 4, the stream's /Filter, holds "6 0 " and the tail after 100 spaces, and MaxObjectLength ends its window
        // right after the R; object 6 holds /ASCIIHexDecode. An R a regular byte goes on was taken whole: the cut object
        // held a reference the file never wrote, which the /Filter followed to object 6, past the guard's cut, and the data
        // was decoded. The edge cuts what may be a reference, as under a bound one byte smaller, and the data is left as it
        // is, the guard's (#224, #263).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(4, new string(' ', 100) + "6 0 " + tail),
            [6] = file.Object(6, "/ASCIIHexDecode"),
            [7] = file.Object(7, "<< /Length 7 /Filter 4 0 R >>\nstream\n414243>\nendstream"),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = "4 0 obj\n".Length + 105 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        var data = document.GetObject(new PdfObjectId(7)).AsStream().Required().Decode().ToArray();

        Encoding.ASCII.GetString(data).Should().Be(reference ? "ABC" : "414243>");
        document.Reader.IsCutAtLimit(4).Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
    }

    [Fact]
    public void The_proof_of_an_endstream_weighs_each_caller_s_next_object_against_what_follows_its_object()
    {
        // What follows object 4's end is read once, and each caller's next object weighed against it: the answer kept for a
        // first caller that knew of no next object was served to every later one, whose index places object 6 there (#224).
        var file = StreamFollowedBy("cut", "next object", endObj: true);
        var six = (long)Encoding.Latin1.GetString(file).IndexOf("6 0 obj", StringComparison.Ordinal);
        using var document = new PdfReader(ObjectGuard).Open(file);
        var data = document.GetObject(new PdfObjectId(4)).AsStream().Required().Data;
        var provider = (IPdfStreamDataProvider)document.Reader;

        provider.IsOwnEndStream(data.Position + data.Length, EndObjState.Present, null).Should().BeFalse();
        provider.IsOwnEndStream(data.Position + data.Length, EndObjState.Present, six).Should().BeTrue();
        provider.IsOwnEndStream(data.Position + data.Length, EndObjState.Present, six - 1).Should().BeTrue();
        provider.IsOwnEndStream(data.Position + data.Length, EndObjState.Present, six + 1).Should().BeFalse();
    }

    [Fact]
    public void The_proof_of_an_endstream_said_to_be_followed_by_an_endobj_proves_nothing_where_none_can_be_read()
    {
        // Object 4's endstream ends the file but for an end-of-line, or is followed by its endobj, which ends the file. Told
        // that an endobj follows the keyword, the proof reads on past it to that endobj: none follows where the file ends,
        // nor where its source, cut short after the document opened, gives no byte past that end-of-line, and nothing is
        // proven — where the file holds one, the end of the file after it proves the endstream the stream's own (#224).
        var bare = StreamFollowedBy("cut", "end of file", endObj: false);
        var ended = StreamFollowedBy("cut", "end of file", endObj: true);
        var dataEnd = (long)Encoding.Latin1.GetString(ended).LastIndexOf("\nendstream", StringComparison.Ordinal);
        using var withoutEndObj = new PdfReader(ObjectGuard).Open(bare);
        using var whole = new PdfReader(ObjectGuard).Open(ended);
        using var source = new CutShortSource(ended);
        using var cut = new PdfReader(ObjectGuard).Open(source, ownsSource: false);
        source.CutAt((int)dataEnd + "\nendstream\n".Length);

        ((IPdfStreamDataProvider)withoutEndObj.Reader).IsOwnEndStream(dataEnd, EndObjState.Present, null).Should().BeFalse();
        ((IPdfStreamDataProvider)withoutEndObj.Reader).IsOwnEndStream(dataEnd, EndObjState.Absent, null).Should().BeTrue();
        ((IPdfStreamDataProvider)cut.Reader).IsOwnEndStream(dataEnd, EndObjState.Present, null).Should().BeFalse();
        ((IPdfStreamDataProvider)whole.Reader).IsOwnEndStream(dataEnd, EndObjState.Present, null).Should().BeTrue();
    }

    [Fact]
    public void No_place_outside_the_file_is_said_to_end_data_beside_white_space()
    {
        // Content stream 4, whose /Length MaxObjectLength cut, ends its data in a space right before an endstream object 5
        // proves its own: only the hidden length says whether the space is the data's, so the end may lie beside it. No search
        // ends data before the file's first byte or past its last, and there no byte says white space lies beside it (#224).
        var file = HexDataEndingInASpaceBeforeAProvenEndStream();
        using var document = new PdfReader(ObjectGuard).Open(file);
        var data = document.GetObject(new PdfObjectId(4)).AsStream().Required().Data;
        var provider = (IPdfStreamDataProvider)document.Reader;

        data.EndHidden.Should().BeTrue();
        provider.EndsBesideWhiteSpace(data.Position + data.Length).Should().BeTrue();
        provider.EndsBesideWhiteSpace(-1).Should().BeFalse();
        provider.EndsBesideWhiteSpace(0).Should().BeFalse();
        provider.EndsBesideWhiteSpace(file.Length + 1L).Should().BeFalse();
    }

    [Fact]
    public void Data_whose_last_byte_the_file_lost_under_the_document_is_no_longer_said_to_end_where_the_guard_hides()
    {
        // Content stream 4, whose /Length MaxObjectLength cut, ends its data in a space right before an endstream object 5
        // proves its own: its end is the guard's to hide. The file then loses that space under the document, and the stream,
        // which the cache let go for 64 other objects, is parsed again: the search and its proof are not read again, but no
        // byte says white space ends the data any longer, and its end is not hidden; its data is what the file still holds
        // (#224).
        var file = HexDataEndingInASpaceBeforeAProvenEndStream(others: 64);
        var source = new CutShortSource(file);
        using var document = new PdfReader(ObjectGuard with { ObjectCacheCapacity = 64 }).Open(source, ownsSource: true);
        var first = document.GetObject(new PdfObjectId(4)).AsStream().Required().Data;
        first.EndHidden.Should().BeTrue();

        for (var number = 30; number < 30 + 64; number++)
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        source.CutAt((int)(first.Position + first.Length - 1));
        var again = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        again.Data.Position.Should().Be(first.Position);
        again.Data.EndHidden.Should().BeFalse();
        Encoding.ASCII.GetString(again.GetRawBytes().Span).Should().Be("48656C6C6F");
    }

    /// <summary>
    /// A page whose content stream, object 4, holds <c>48656C6C6F </c> under <c>/ASCIIHexDecode</c>, the space right before
    /// its <c>endstream</c>, which object 5, after it, proves its own; its <c>/Length</c>, object 20, holds 11 after 2,000
    /// spaces, which <see cref="ObjectGuard"/> cuts; then <paramref name="others"/> strings, objects 30 and up.
    /// </summary>
    private static byte[] HexDataEndingInASpaceBeforeAProvenEndStream(int others = 0)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Page),
            [20] = file.Object(20, new string(' ', 2000) + "11"),
            [4] = file.Object(4, "<< /Length 20 0 R /Filter /ASCIIHexDecode >>\nstream\n48656C6C6F endstream"),
            [5] = file.Object(5, "(five)"),
        };

        for (var number = 30; number < 30 + others; number++)
        {
            rows[number] = file.Object(number, Invariant($"({number})"));
        }

        var size = 30 + others;
        file.Table(size, rows, Invariant($"/Size {size} /Root 1 0 R"));
        return file.Bytes;
    }

    [Theory]
    [InlineData("xref")]
    [InlineData("startxref")]
    public void An_endstream_the_data_glues_to_a_section_keyword_where_a_guard_hid_the_length_ends_data_that_is_the_guard_s(string keyword)
    {
        // Object 4's content spells "endstreamxref" in a string, one token and no endstream keyword: the proof stepped over
        // nine bytes and found the section's keyword past them, and the data, cut short there, was taken for the file's, its
        // object said to lack its endobj. A token that is no endstream proves nothing: the data is the guard's (#224).
        var data = "BT (aendstream" + keyword + " ) Tj ET";
        var file = ContentLengthIn(new string(' ', 2000) + data.Length.ToString(CultureInfo.InvariantCulture), data);

        using var document = new PdfReader(ObjectGuard).Open(file);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.GetRawBytes().ToArray().Should().Equal("BT (a"u8.ToArray());
        stream.Data.CutByGuard.Should().BeTrue();
        document.Reader.IsEndObjMissing(4, out _).Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Rows_a_cross_reference_stream_whose_length_a_guard_cut_lacks_are_the_file_s_where_what_follows_its_endstream_proves_it(bool objectAfter)
    {
        // Stream 5's /Length, object 4, which only its own row places, is one MaxObjectLength cuts before its value, and its
        // data lacks the page's row. Its endobj is followed by object 8, which only its own rows place, or by the startxref:
        // either proves its endstream its own. The chain asked the sections read before it alone, and took the row the data
        // lacks for the guard's, the page unread; a load of the stream then kept the chain's answer. The row is the file's
        // to lack, as read whole: the index is rebuilt, the page read (#224).
        var file = ChainFiles.AloneWithACutLengthLackingItsLastRow(objectAfter);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        whole.Reader.Structure.Sections[0].Incomplete.Should().BeTrue();
        document.Reader.Structure.Sections[0].Incomplete.Should().BeTrue();
        document.Reader.Structure.Sections[0].CutByLimit.Should().BeFalse();
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(5)).AsStream().Required().Data.CutByGuard.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_nearest_object_a_cross_reference_stream_s_rows_place_past_its_data_proves_its_endstream_whatever_their_order(bool typeField)
    {
        // As above, but for objects 8, 9 and 10, which follow stream 5 in that order and which only its rows place, 9 first,
        // then 8, then 10 — with a type field, or without, every row then of type 1. The object that follows the stream's
        // endobj is the nearest of them, 8, which proves the endstream its own whichever of the rows places it: the row the
        // data lacks is the file's to lack, as read whole, the section reported read only in part (#210), the index rebuilt,
        // the page read (#224).
        var file = ChainFiles.AloneWithACutLengthBeforeObjectsItsRowsPlace(typeField);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        whole.Reader.Structure.Sections[0].Incomplete.Should().BeTrue();
        document.Reader.Structure.Sections[0].Incomplete.Should().BeTrue();
        document.Reader.Structure.Sections[0].CutByLimit.Should().BeFalse();
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("eight");
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.LimitObject, PdfDiagnosticCode.XRefRebuilt);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(5, false)]
    [InlineData(1, true)]
    [InlineData(5, true)]
    public void Rows_a_cross_reference_stream_whose_length_a_guard_cut_lacks_are_the_guard_s_where_nothing_read_proves_its_endstream(int updates, bool glued)
    {
        // Stream 5's /Length, object 4, which only its own row places, is one MaxObjectLength cuts before its value, and its
        // data lacks the page's row; 100 spaces part its endstream from its endobj, which the update's first object follows.
        // Read on to, that proves the endstream its own: the row is the file's to lack, as read whole, the section reported
        // read only in part (#210), the index rebuilt, the page read. Five updates whose data runs over 500,000 spaces to an endstream they share read the file about once
        // each, as much as the document's searches may (EndStreamSearchPasses): nothing is read past stream 5's endstream,
        // which nothing then proves its own, and where its data ends is the guard's — the page's row with it, which reads as
        // null until the guard is lifted. So it is where 60 characters glued to the endstream make it no keyword, which
        // proves nothing, whether the searches can still read past it or not (#224).
        var exhausted = updates == 5;
        var guards = exhausted || glued;
        var file = ChainFiles.UpdatesSpendingTheSearches(updates, padding: 500_000, cutTarget: true, glued);
        using var document = new PdfReader(ObjectGuard).Open(file);
        var section = document.Reader.Structure.Sections[^1];

        (document.Reader.EndStreamSearchBytes >= PdfFileReader.EndStreamSearchPasses * file.Length).Should().Be(exhausted);
        document.Reader.Structure.Sections.Should().HaveCount(updates + 1).And.OnlyContain(entry => entry.State == XRefSectionState.Read);
        section.CutByLimit.Should().Be(guards);
        section.Incomplete.Should().Be(!guards);

        if (guards)
        {
            document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfNull>();
            document.WasRepaired.Should().BeFalse();
            document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
            return;
        }

        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.LimitObject, PdfDiagnosticCode.XRefRebuilt);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_group_an_unproven_endstream_parts_where_a_guard_cut_the_length_leaves_its_rows_to_the_guard(bool carry)
    {
        // Stream 7's /Length, which only its own row places, is one MaxObjectLength parts after its first digit, and its
        // ASCII85 text spells an endstream four digits into the group that holds the page's row's last bytes: nothing after
        // it proves it the stream's own, and where the data ends is the guard's. Decoded as data whose end the file gives,
        // the group was completed with u's, which guessed its bytes — and carried into the page's row's generation, read
        // then as 1 —: the row the parted group holds is the guard's, the page read as null until the guard is lifted (#224).
        var file = ChainFiles.Ascii85RowsPartedBySpelledEndStream(carry);

        using (var whole = new PdfReader().Open(file))
        {
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
            whole.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfNull>();
        document.Reader.Structure.Sections.Should().ContainSingle().Which.CutByLimit.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId).Should().NotContain(PdfValidationRuleId.XRefGenerationMismatch);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(49)]
    public void A_predicted_row_an_unproven_endstream_parts_where_a_guard_cut_the_length_is_undone_as_far_as_it_goes(int columns)
    {
        // Stream 7's /Length, object 5, which the newer table places, is one MaxObjectLength parts after its first digit, and
        // its rows, Flate behind a PNG predictor, spell an endstream after the catalog's: the data up to it decodes to the
        // catalog's row behind its tag, shorter than one predicted row. Decoded as data whose end the file gives, it was left
        // as decoded, the tag read as the catalog's row's type, the catalog freed and the index rebuilt. Where the end is
        // the guard's, the row is undone as far as the data goes, and the catalog read (#224).
        var file = ChainFiles.PredictedRowsPartedBySpelledEndStream(columns);

        using (var whole = new PdfReader().Open(file))
        {
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.GetObject(new PdfObjectId(1)).AsDictionary().Required().IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Fact]
    public void Rows_a_predicted_row_undone_as_far_as_it_goes_completes_are_read_though_no_guard_stopped_the_decoding_before()
    {
        // As above, the rows of objects 0 to 3 before those that spell an endstream, 21 columns: the data up to it decodes to
        // a predicted row that holds three, and a second, parted, that holds the page's. Decoded as data whose end the file
        // gives, the parted row was dropped; decoded again knowing its end hidden, it is undone as far as it goes, and holds
        // the page's row whole. That the data decoded again holds no more rows than the decoding before is for a decoding a
        // guard stopped, whose bound a filter after a dropped group may be given more room under (#220).
        var file = ChainFiles.PredictedRowsPartedBySpelledEndStream(21, pageBefore: true);

        using (var whole = new PdfReader().Open(file))
        {
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
            whole.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Theory]
    [InlineData(29)]
    [InlineData(20)]
    public void A_filter_run_out_where_a_guard_s_cut_of_the_length_leaves_the_data_says_nothing_of_the_file(int free)
    {
        // As above, the rows compressed in a stored block. With 29 free rows the data is 284 bytes, which MaxObjectLength
        // parts after its 28, where the rows' second spelled endstream would confirm it; with 20, 221, parted after its 22,
        // which nothing confirms. The integer the cut parted is dropped, no place to look at (#279): the data stays at the
        // first spelled endstream. It ends where the guard hides the length, and the Flate run out there was reported as
        // the file's fault (#224).
        var file = ChainFiles.UpdatePlacingAPartedLength(free, compressed: true);

        using (var whole = new PdfReader().Open(file))
        {
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].CutByLimit.Should().BeTrue();
    }

    [Fact]
    public void Rows_past_the_endstream_they_spell_where_a_guard_parted_the_length_the_own_row_places_are_the_guard_s()
    {
        // As above, but the stream's own row places object 5, whose 420 MaxObjectLength parts after its 42, which the rows'
        // second spelled endstream would confirm. The cut drops the 42 (#279), and gives no place to look for the endstream
        // at: the data ends at the first spelled endstream, and the rows past it are the guard's (#224).
        var file = ChainFiles.OwnRowPlacingAPaddedLength(throughReference: false);

        using (var whole = new PdfReader().Open(file))
        {
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
            whole.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[0].CutByLimit.Should().BeTrue();
        document.Reader.Structure.Sections[0].Incomplete.Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_whole_reference_a_guard_cut_after_leads_the_own_row_s_length_on_as_a_whole_read_follows_it(bool lackingRow)
    {
        // The stream's own row places object 5, which MaxObjectLength cuts after "6 0 R", whole; object 6, which a newer
        // section places, holds the length. The data is taken again to it, as read whole: the guard hid nothing the length
        // needs, and the rows the data lacks — one, where the /Index declares one more — are the file's, as read whole, the
        // section reported read only in part either way (#210). They went to the guard (#224).
        var file = ChainFiles.OwnRowPlacingAPaddedLength(throughReference: true, lackingRow);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);
        // The rows that spell the endstream, of reserved types, are read and reported, after the report of the rows lacking.
        string[] reported = lackingRow
            ? [PdfDiagnosticCodes.XRefSectionUnreadable, PdfDiagnosticCodes.XRefEntryReserved]
            : [PdfDiagnosticCodes.XRefEntryReserved];

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal([.. reported, PdfDiagnosticCodes.LimitObject]);
        whole.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(reported);

        foreach (var read in (ReadOnlySpan<PdfDocument>)[whole, document])
        {
            var stream = read.Reader.Structure.Sections[1];
            stream.CutByLimit.Should().BeFalse();
            stream.Incomplete.Should().Be(lackingRow);
            read.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
            new PdfValidator().Validate(read).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().Be(lackingRow);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void A_whole_reference_a_guard_cut_after_leads_a_chain_on_whichever_section_reads_it_first(bool bothNameIt, bool lackingRow)
    {
        // Object 5 holds "6 0 R", which MaxObjectLength cuts after; object 6, which the newer stream places, holds the length
        // the older stream's /Length gives through 5. With the newer stream's /Length naming 5 too, the chain reads 5 before
        // any section places 6, and what the cut left of it was kept as that read judged it: the older stream's data could
        // not be taken again, its rows past the spelled endstream went to the guard and the file was said to give a length
        // no endstream confirms; with a row lacking, the section was cut where it is the file's to lack (#224). The guard hides
        // nothing either length needs: each reads as read whole, the section lacking a row reported read only in part (#210).
        var file = ChainFiles.UpdatesReachingALengthThroughACutReference(bothNameIt, lackingRow);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);
        // The rows that spell the endstream, of reserved types, are read and reported, after the report of the rows lacking.
        string[] reported = lackingRow
            ? [PdfDiagnosticCodes.XRefSectionUnreadable, PdfDiagnosticCodes.XRefEntryReserved]
            : [PdfDiagnosticCodes.XRefEntryReserved];

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal([.. reported, PdfDiagnosticCodes.LimitObject]);
        whole.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(reported);

        foreach (var read in (ReadOnlySpan<PdfDocument>)[whole, document])
        {
            var sections = read.Reader.Structure.Sections;
            sections.Should().HaveCount(3);
            sections.Should().AllSatisfy(section => section.CutByLimit.Should().BeFalse());
            sections[2].Incomplete.Should().Be(lackingRow);
            read.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
            new PdfValidator().Validate(read).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().Be(lackingRow);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_value_the_chain_reads_through_a_whole_reference_a_guard_cut_after_is_read_and_reaches_the_guard(bool throwOnLimit)
    {
        // Stream 7's /W names object 5, which MaxObjectLength cuts after "9 0 R", whole; object 9, which the newer table
        // places, holds [1 4 2]. The chain ended at object 5 for the guard, the section cut before its first row, though the
        // guard hid nothing the value needs. It reads through, as a load reads through it, and reaches the guard once the
        // chain is read: reported, or thrown at opening when the caller asks for it (#263).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W 5 0 R /Length {length}",
            "9 0 R" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: new Dictionary<int, string> { [9] = "[1 4 2]" });

        if (throwOnLimit)
        {
            var opening = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
            opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
            return;
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections.Should().HaveCount(2).And.OnlyContain(section => !section.CutByLimit);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_object_read_through_for_a_place_that_holds_no_section_reaches_the_guard_only_where_a_kept_value_reads_it(bool kept)
    {
        // The newer table's /Prev lands 2 bytes into object 8, a stream whose /Length names object 5, which MaxObjectLength
        // cuts after "6 0 R", whole: the chain reads object 8 as a section, refuses it, and finds stream 7 after it. What it
        // read for object 8 is no section's, and nothing of it was to be kept, but object 5, read through, was loaded at
        // opening, the guard reported, or thrown. Where stream 7's /Size names object 5 too, the chain keeps its value, and
        // the guard is reached as before (#224, #263).
        var file = ChainFiles.UnderAnUpdate(
            kept ? "/Type /XRef /Size 5 0 R /W [1 4 2] /Length {length}" : "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "6 0 R" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: new Dictionary<int, string> { [6] = "8", [8] = "<< /Length 5 0 R >>\nstream\nabc\nendstream" });
        var text = Encoding.Latin1.GetString(file);
        var stream = text.IndexOf("7 0 obj", StringComparison.Ordinal);
        var eight = text.IndexOf("8 0 obj", StringComparison.Ordinal);
        file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {eight + 2} "), StringComparison.Ordinal));

        using var document = new PdfReader(ObjectGuard).Open(file);
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            kept ? [PdfDiagnosticCode.XRefOffsetAdjusted, PdfDiagnosticCode.LimitObject] : [PdfDiagnosticCode.XRefOffsetAdjusted]);

        var opening = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file).Dispose();

        if (kept)
        {
            opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        }
        else
        {
            opening.Should().NotThrow();
        }
    }

    [Fact]
    public void What_the_offset_a_section_is_named_at_holds_keeps_what_it_read_through_as_a_load_would()
    {
        // As above, the /Prev naming object 8's header exactly: the place the chain names is read as a load reads it, and
        // keeps all of its reading though it holds no section — its stream's length reported, and object 5, read through,
        // loaded once the chain is read, the guard reported, or thrown. Only a place guessed near it leaves nothing (#263).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "6 0 R" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: new Dictionary<int, string> { [6] = "8", [8] = "<< /Length 5 0 R >>\nstream\nabc\nendstream" });
        var text = Encoding.Latin1.GetString(file);
        var stream = text.IndexOf("7 0 obj", StringComparison.Ordinal);
        var eight = text.IndexOf("8 0 obj", StringComparison.Ordinal);
        file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {eight} "), StringComparison.Ordinal));

        using var document = new PdfReader(ObjectGuard).Open(file);
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.StreamLengthInvalid, PdfDiagnosticCode.XRefOffsetAdjusted, PdfDiagnosticCode.LimitObject);

        var opening = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file).Dispose();
        opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Fact]
    public void A_size_beside_an_index_that_names_an_object_a_guard_cut_after_a_whole_reference_is_not_read()
    {
        // Stream 7's /Size names object 5, which MaxObjectLength cuts after "9 0 R", whole, beside an /Index the rows are
        // numbered by: the chain read it through, though it numbers nothing, and loaded object 5 at opening, reporting the
        // guard, or throwing it. It is left as written, as the rows are read without it (#263).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 5 0 R /Index [0 8] /W [1 4 2] /Length {length}",
            "9 0 R" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: new Dictionary<int, string> { [9] = "8" });

        using var document = new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().HaveCount(2).And.OnlyContain(section => section.State == IO.XRef.XRefSectionState.Read);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_size_beside_an_index_in_the_newest_section_is_not_read_to_make_room_for_an_older_section_s_rows(bool olderStream)
    {
        // As above, stream 7 the newest section, over an older table or stream: its dictionary, the index's trailer, gave the
        // /Size the index made room by for the older section's rows, read through to object 5 and loaded at opening. Room is
        // made by a /Size as written, which ISO 32000-1 makes direct (Table 15, 7.5.8.2): a reference gives none.
        var file = ChainFiles.StreamSizedThroughAReferenceOverAnOlderSection(olderStream);

        using var document = new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);

        document.Diagnostics.Should().BeEmpty();
        document.Reader.Structure.Sections.Should().HaveCount(2).And.OnlyContain(section => section.State == IO.XRef.XRefSectionState.Read);
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void Rows_past_an_endstream_they_spell_are_the_guard_s_when_it_cut_the_deferred_length_before_its_value()
    {
        // As above, object 4's value lying past the cut: how far the data runs is unknown, and the rows past the endstream are
        // the guard's. Object 8 read as the first revision wrote it, its section said to lack them (#224).
        var file = ChainFiles.UpdateWithIndirectLength(spellingEndStream: true, four: new string(' ', 3000) + "{length}");
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfNull>();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections[0].CutByLimit.Should().BeTrue();
        document.Reader.Structure.Sections[0].Incomplete.Should().BeFalse();
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefSectionMalformed).Should().BeFalse();
    }

    [Fact]
    public void Rows_past_a_spelled_endstream_are_the_file_s_when_the_length_s_chain_gives_a_wrong_length()
    {
        // As above, object 9 read whole, with no guard, and 1,000 more than the data's length: nothing confirms it, and the
        // rows past the endstream the rows spell are the file's to lack — the section incomplete, the index rebuilt (#220).
        var file = ChainFiles.UpdatePlacingAPaddedLength(chained: true, padding: 0, lengthOff: 1000);
        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(3));

        var section = document.Reader.Structure.Sections[1];
        section.Incomplete.Should().BeTrue();
        section.CutByLimit.Should().BeFalse();
        document.Diagnostics.Should().NotContain(entry => entry.Code.Value.StartsWith("limit.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    public void A_length_whose_chain_ends_at_its_last_object_a_guard_cut_is_the_guard_s(int objects)
    {
        // Content stream 4's /Length names object 100, which names the next, the last, after 3,000 spaces, holding 4: the
        // parse resolves a /Length through 32 objects, the one it names counted, and the last it reads, cut, is the guard's
        // — the 31st no longer taken for the target unread, nor the 32nd left past it (#224).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(4, "<< /Length 100 0 R >>\nstream\n0 0 m\nendstream"),
        };
        var last = 100 + objects - 1;

        for (var number = 100; number <= last; number++)
        {
            rows[number] = file.Object(number, number < last ? Invariant($"{number + 1} 0 R") : new string(' ', 3000) + "4");
        }

        file.Table(last + 1, rows, Invariant($"/Size {last + 1} /Root 1 0 R"));

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().Length.Should().Be(5);
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.StreamLengthInvalid);
        }

        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);
        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().Length.Should().Be(5);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.TryGetStreamLengthFault(4, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(31, "cut")]
    [InlineData(32, "cut")]
    [InlineData(31, "left out of the index")]
    [InlineData(32, "left out of the index")]
    public void A_missing_endstream_names_the_last_object_of_a_length_s_chain_a_guard_cut_or_left_out_of_the_index(int objects, string guard)
    {
        // As above, content stream 4 having lost its endstream, and the last object of its /Length's chain cut after 3,000
        // spaces — or placed only by an older table, which MaxXRefSectionCount leaves unread: the fault and the report of the
        // missing endstream name that object, the 32nd as the 31st, and not the one before it, which no guard cut and the
        // index holds (#224).
        var file = new HandWrittenFile();
        var last = 100 + objects - 1;
        var unindexed = guard == "left out of the index";
        var rows = new Dictionary<int, long>();
        var trailer = Invariant($"/Size {last + 1} /Root 1 0 R");

        if (unindexed)
        {
            var older = file.Table(last + 1, new Dictionary<int, long> { [last] = file.Object(last, "5") }, Invariant($"/Size {last + 1}"));
            trailer += Invariant($" /Prev {older}");
        }
        else
        {
            rows[last] = file.Object(last, new string(' ', 3000) + "5");
        }

        rows[1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        rows[2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        rows[4] = file.Object(4, "<< /Length 100 0 R >>\nstream\n0 0 m");

        for (var number = 100; number < last; number++)
        {
            rows[number] = file.Object(number, Invariant($"{number + 1} 0 R"));
        }

        // The newer table numbers no row for the last object when only the older one places it.
        file.Table(unindexed ? last : last + 1, rows, trailer);
        var options = unindexed ? new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionCount = 1 } } : ObjectGuard;
        using var document = new PdfReader(options).Open(file.Bytes);

        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().ToArray().Should().Equal("0 0 m"u8.ToArray());
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamTruncated).Which.Message.Should().StartWith(
            Invariant($"The stream's /Length names object {last} 0, which one of the reader's limits {guard}, and no endstream follows its data"));
        document.Reader.TryGetStreamLengthFault(4, out var fault).Should().BeTrue();
        fault.Form.Should().Be(unindexed ? StreamLengthForm.ObjectUnindexed : StreamLengthForm.ObjectCut);
        fault.Reference.Should().Be(new PdfObjectId(last));
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    public void A_cross_reference_stream_s_length_whose_chain_ends_at_its_last_object_a_guard_cut_waits_for_the_chain(int objects)
    {
        // Stream 7's /Length names object 5, which the newer table places, and which names object 100, the next, and so on;
        // the last, after 3,000 spaces, holds the length. The chain read follows as many objects as the parse resolves a
        // /Length through, so the cut last one makes it wait for the chain, which then leaves it to the guard (#220, #224).
        var placed = new Dictionary<int, string>();
        var last = 100 + objects - 2;

        for (var number = 100; number <= last; number++)
        {
            placed[number] = number < last ? Invariant($"{number + 1} 0 R") : new string(' ', 3000) + "56";
        }

        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R", "100 0 R", compressed: false, predicted: false, placed: true, placedToo: placed);

        using (var whole = new PdfReader().Open(file))
        {
            whole.Diagnostics.Should().BeEmpty();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    public void A_cross_reference_stream_with_no_endstream_whose_length_s_chain_ends_at_its_last_object_a_guard_cut_is_the_guard_s(int objects)
    {
        // As above, stream 7 having lost its endstream: the fault that says its data ends nowhere follows the /Length as far
        // as the parse resolves one, so the 32nd object, cut, leaves the section to the guard — not a chain of references
        // that reaches no value, which rebuilt the index (#220, #224).
        var placed = new Dictionary<int, string>();
        var last = 100 + objects - 2;

        for (var number = 100; number <= last; number++)
        {
            placed[number] = number < last ? Invariant($"{number + 1} 0 R") : new string(' ', 3000) + "56";
        }

        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length 5 0 R", "100 0 R", compressed: false, predicted: false, placed: true, placedToo: placed);
        var at = Encoding.Latin1.GetString(file).IndexOf("endstream", StringComparison.Ordinal);
        Encoding.ASCII.GetBytes("endstrXam").CopyTo(file, at);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[1].CutByLimit.Should().BeTrue();
        document.Reader.Structure.Sections[1].Fault.Should().EndWith(Invariant($"the reference {last} 0 R, which one of the reader's limits cut"));

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData(31, false)]
    [InlineData(32, false)]
    [InlineData(31, true)]
    [InlineData(32, true)]
    public void Rows_past_a_spelled_endstream_are_the_guard_s_when_the_length_s_chain_ends_at_its_last_object_a_guard_cut(int objects, bool ownRow)
    {
        // Stream 7's /Length names object 5, which the newer table places — or object 4, which only stream 7's own row
        // places —, which names object 100, the next, and so on; the last, after 3,000 spaces, holds the length, and the rows
        // spell an endstream. Whether the length leads to a cut follows it as far as the parse resolves one, from the object
        // the newer table places or from what the own row's object holds: the 32nd, cut, leaves the rows past the endstream
        // to the guard — the page, whose row is one, reads as null —, where a shorter walk gave them to the file, the section
        // incomplete and the index rebuilt (#220, #224).
        var file = ChainFiles.UpdatePlacingAPaddedLengthChain(objects, ownRow);

        using (var whole = new PdfReader().Open(file))
        {
            whole.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfNull>();
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        var section = document.Reader.Structure.Sections[1];
        section.CutByLimit.Should().BeTrue();
        section.Incomplete.Should().BeFalse();

        // Loaded, the stream ends at the endstream its rows spell, which nothing past its object's end proves its own — an
        // object the index places, the end of the file, xref or startxref —: the data is the guard's, and the object is not
        // said to lack its endobj, which is the guard's to hide.
        document.GetObject(new PdfObjectId(7)).AsStream().Required().Data.CutByGuard.Should().BeTrue();
        document.Reader.IsEndObjMissing(7, out _).Should().BeFalse();

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData(31)]
    [InlineData(32)]
    public void A_prev_whose_chain_ends_at_its_last_object_a_guard_cut_ends_the_chain_as_the_guard_s(int objects)
    {
        // The newer table's /Prev names object 21, which names the next, the last, after 3,000 spaces, holding the older
        // table's offset: a /Prev reads through 32 objects, as a whole read does, and the last, cut, ends the chain for the
        // guard, which the 32nd did not: it was no offset, and the index was rebuilt (#263).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, new Dictionary<int, long>(rows), "/Size 4 /Root 1 0 R");
        var newer = new Dictionary<int, long>();
        var last = 21 + objects - 1;

        for (var number = 21; number <= last; number++)
        {
            newer[number] = file.Object(
                number, number < last ? Invariant($"{number + 1} 0 R") : new string(' ', 3000) + older.ToString(CultureInfo.InvariantCulture));
        }

        var table = file.Position;
        var text = new StringBuilder(Invariant($"xref\n0 1\n0000000000 65535 f \n21 {objects}\n"));

        foreach (var number in newer.Keys)
        {
            text.Append(CultureInfo.InvariantCulture, $"{newer[number]:D10} 00000 n \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {last + 1} /Root 1 0 R /Prev 21 0 R >>\nstartxref\n{table}\n%%EOF\n");
        file.Raw(text.ToString());

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.WasRepaired.Should().BeFalse();
            whole.Reader.Structure.Sections.Should().HaveCount(2);
        }

        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections.Should().ContainSingle().Which.ChainHiddenByGuard.Should().NotBeNull();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Rows_past_a_spelled_endstream_are_the_guard_s_when_the_length_leads_to_an_object_a_newer_section_places_and_it_cut(
        bool chained, bool spelledFirst)
    {
        // Stream 7's /Length leads to an object the newer table places — object 5 itself, or object 9 through object 4,
        // which only stream 7's own row places — and MaxObjectLength cuts before its value: the rows past the endstream they
        // spell are the guard's, as when the cut object is the one the section's own row places (#224) — the data taken to it
        // holding no row whole too, the spelled rows first.
        var file = ChainFiles.UpdatePlacingAPaddedLength(chained, spelledFirst: spelledFirst);

        using (var whole = new PdfReader().Open(file))
        {
            whole.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
            // Read whole, the rows that spell the endstream, of reserved types, are read and reported (#221).
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefEntryReserved);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        var section = document.Reader.Structure.Sections[1];
        section.CutByLimit.Should().BeTrue();
        section.Incomplete.Should().BeFalse();
        new PdfValidator().Validate(document).Findings.Should().NotContain(finding => finding.Severity == PdfValidationSeverity.Error);

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData("Prev")]
    [InlineData("XRefStm")]
    public void A_section_offset_a_guard_cut_ends_the_chain_as_the_guard_s(string key)
    {
        // The newer section's /Prev, object 9, or its /XRefStm, object 6, is one that section places and MaxObjectLength cuts
        // before its value: the section it names was said to be missing, and the index rebuilt. The chain ends there for the
        // guard, which is reached once the chain is read — thrown at opening when the caller asks for it (#263). The
        // validation says what it names was not checked — the older sections, or the stream of the hybrid's revision —, and
        // judges nothing the chain they end would hold.
        var reference = key == "Prev" ? "9 0 R" : "6 0 R";
        var file = key == "Prev"
            ? ChainFiles.UpdateNamingItsPrevious(reference, padding: 3000)
            : ChainFiles.HybridNamingItsStream(reference, padding: 3000);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections.Should().ContainSingle();
        var report = new PdfValidator().Validate(document);
        report.Contains(PdfValidationRuleId.XRefSectionNotFound).Should().BeFalse();
        report.Contains(PdfValidationRuleId.FileSizeWrong).Should().BeFalse();
        var section = document.Reader.Structure.Sections[0].Offset;
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart).Select(finding => finding.Message).Should().Equal(
            key == "Prev"
                ? $"The cross-reference section at offset {section} names older sections, but its /Prev is the reference {reference}, which one of the reader's limits cut: they were not checked."
                : $"The cross-reference section at offset {section} names the cross-reference stream of its revision, but its /XRefStm is the reference {reference}, which one of the reader's limits cut: that stream, and any section older than it, were not checked.");

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Fact]
    public void A_hybrid_table_whose_stream_a_guard_hid_ends_the_chain_though_its_prev_names_an_older_section()
    {
        // The hybrid table's /XRefStm, object 6, is cut before its value, and its /Prev names an older table that writes object
        // 3, which only the hidden stream indexes in the newer revision: the stream's rows are newer than the older table's,
        // which would stand for them, so the chain ends at the table, object 3 reading as null until the guard is lifted.
        var file = ChainFiles.HybridNamingItsStream("6 0 R", padding: 3000, older: true);

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Reader.Structure.Sections.Should().ContainSingle();
        document.GetObject(new PdfObjectId(3)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void A_prev_naming_an_object_whose_header_a_guard_cut_ends_the_chain_as_the_guard_s()
    {
        // The newer table's /Prev is object 9, which holds the older table's offset; 3,000 blanks part its generation from its
        // obj, white space a header may hold, and MaxObjectLength cuts the header itself before its keyword: the chain reads
        // nothing of the object, its value no more than its header. The chain ends there for the guard, as where the guard cuts
        // the value, and the guard is reached once the chain is read, where loading object 9 reaches it — thrown at opening
        // when the caller asks for it (#263). The validation says the older sections, and the header of object 9, were not
        // checked. That load, the chain's own, stops at the guard and rebuilds nothing; a later read of object 9 follows the
        // load rule (#292).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var four = file.Object(4, "(an update)");
        var nine = file.Position;
        file.Raw(Invariant($"9 0{new string(' ', 3000)}obj\n{older}\nendobj\n"));
        var newer = file.Position;
        file.Raw(Invariant(
            $"xref\n4 1\n{four:D10} 00000 n \n9 1\n{nine:D10} 00000 n \ntrailer\n<< /Size 10 /Root 1 0 R /Prev 9 0 R >>\nstartxref\n{newer}\n%%EOF\n"));

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.WasRepaired.Should().BeFalse();
            whole.Reader.Structure.Sections.Should().HaveCount(2);
        }

        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        var section = document.Reader.Structure.Sections.Should().ContainSingle().Which;
        section.Offset.Should().Be(newer);
        section.ChainHiddenByGuard.Should().Be("its /Prev is the reference 9 0 R, which one of the reader's limits cut");
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitObject).Select(entry => entry.ToString()).Should().Equal(
            Invariant($"Warning limit.object at {nine}: The header of the object at this place runs past 1 KB; no object was read there. Raise PdfReaderLimits.MaxObjectLength to read past it."));
        var report = new PdfValidator().Validate(document);
        report.Contains(PdfValidationRuleId.XRefSectionNotFound).Should().BeFalse();
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart).Select(finding => finding.Message).Should().Equal(
            Invariant($"The cross-reference section at offset {newer} names older sections, but its /Prev is the reference 9 0 R, which one of the reader's limits cut: they were not checked."),
            Invariant($"Reading the header of object 9 where its entry places it, at offset {nine}, or near it, the reader reached PdfReaderLimits.MaxObjectLength: the entry was not checked. Raising the limit lets it be."));

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file.Bytes);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData("prev", true, "limit.object", nameof(PdfReaderLimits.MaxObjectLength))]
    [InlineData("prev", false, "limit.object", nameof(PdfReaderLimits.MaxObjectLength))]
    [InlineData("table rows", true, "limit.xref-section-length", nameof(PdfReaderLimits.MaxXRefSectionLength))]
    [InlineData("table rows", false, "limit.xref-section-length", nameof(PdfReaderLimits.MaxXRefSectionLength))]
    [InlineData("stream rows", true, "limit.decoded-stream", nameof(PdfReaderLimits.MaxDecodedStreamLength))]
    [InlineData("stream rows", false, "limit.decoded-stream", nameof(PdfReaderLimits.MaxDecodedStreamLength))]
    [InlineData("deferred length", true, "limit.object", nameof(PdfReaderLimits.MaxObjectLength))]
    [InlineData("deferred length", false, "limit.object", nameof(PdfReaderLimits.MaxObjectLength))]
    public void The_chain_s_own_load_of_a_value_a_guard_cut_stops_at_the_guard_and_a_later_read_follows_the_load_rule(
        string path, bool headerCut, string opened, string thrown)
    {
        // Object N holds an older table's offset, or a stream's length, past 3,000 blanks MaxObjectLength cuts: between its
        // generation and its obj, cutting its header, or after its obj, cutting its value. Named by a /Prev, or as a
        // cross-reference stream's /Length, it is loaded once the chain is read, and that load stops at the guard as the chain
        // did, a cut header as a cut value: it searches nothing near the entry, rebuilds nothing, keeps no null, and marks the
        // object cut. Named by the /Prev of a section whose rows a guard stopped, it is judged and not loaded, the rows' guard
        // reported alone. A later read of the object, or a validation, reads a cut header as any read reads one past the guard,
        // looking for it near the entry and rebuilding the index, and a cut value as cut (#292): the rebuild's scan meets the
        // object's header past the same guard and leaves it out, so that the cross-reference stream's /Length, which leads
        // to it, is left to the guard in the rebuilt reading too, not charged to the file (#431). Opened to throw on a guard,
        // Open throws the first guard the chain met.
        var (bytes, options, number) = ChainValueCut(path, headerCut);

        using (var document = new PdfReader(options).Open(bytes))
        {
            document.WasRepaired.Should().BeFalse();
            document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.Create(opened));
            document.Reader.IsCutAtLimit(number).Should().Be(opened == PdfDiagnosticCodes.LimitObject);

            var count = document.Diagnostics.Count;
            _ = document.GetObject(new PdfObjectId(number));

            document.WasRepaired.Should().Be(headerCut);
            document.Diagnostics.Skip(count).Select(entry => entry.Code).Contains(PdfDiagnosticCode.XRefRebuilt).Should().Be(headerCut);
            document.Diagnostics.Select(entry => entry.Code).Should().NotContain(PdfDiagnosticCode.StreamLengthInvalid);
        }

        using (var validated = new PdfReader(options).Open(bytes))
        {
            var report = new PdfValidator().Validate(validated);

            validated.WasRepaired.Should().Be(headerCut);
            validated.Diagnostics.Select(entry => entry.Code).Should().NotContain(PdfDiagnosticCode.StreamLengthInvalid);
            report.Contains(PdfValidationRuleId.StreamLengthWrong).Should().BeFalse();
        }

        var throwing = () => new PdfReader(options with { ThrowOnLimit = true }).Open(bytes);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(thrown);
    }

    [Theory]
    [InlineData(200, 256)]
    [InlineData(9000, 0)]
    public void A_value_the_chain_reads_past_white_space_its_row_names_is_bounded_apart_from_the_white_space(int blanks, int bound)
    {
        // The newer table's /Prev is object 9, whose row lies blanks before its header, which 80 blanks part between its
        // generation and its obj. Where the reader reads no object past 256 bytes, the first window cuts the header, whose first
        // token starts within it; at the default bound, the first window holds blanks alone. The blanks before the header count
        // toward no object's length: the chain reads object 9 whole, past them, and follows its /Prev to the older table, no
        // guard reached (#428).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var at = file.Position;
        file.Raw(Invariant($"{new string(' ', blanks)}9 0{new string(' ', 80)}obj\n{older}\nendobj\n"));
        var four = file.Object(4, "(an update)");
        var newer = file.Position;
        file.Raw(Invariant(
            $"xref\n4 1\n{four:D10} 00000 n \n9 1\n{at:D10} 00000 n \ntrailer\n<< /Size 10 /Root 1 0 R /Prev 9 0 R >>\nstartxref\n{newer}\n%%EOF\n"));
        var limits = bound == 0 ? PdfReaderLimits.Default : PdfReaderLimits.Default with { MaxObjectLength = bound };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes);

        document.Diagnostics.Should().BeEmpty();
        document.WasRepaired.Should().BeFalse();
        document.Reader.IsCutAtLimit(9).Should().BeFalse();
        document.GetObject(new PdfObjectId(3)).Should().BeOfType<PdfDictionary>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_later_load_of_an_object_the_chain_s_own_load_stopped_at_decides_whether_it_is_cut(bool contents)
    {
        // Object 9, the cross-reference stream's /Length, lies 300 blanks past where its row places it, and MaxObjectLength =
        // 256 cuts before its header: the chain's own load stops there, and marks the object cut. A later load looks for it
        // near the row, as any load does, and finds it whole: what that load reads decides the mark, not the stop (#292).
        // Where object 9 is also the /Length of the page's contents, stream 4, whose data holds 50 bytes, the later load is
        // the one reading the stream sets off, and the stream reports the length its data lacks, as a whole read does.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, Invariant($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >>{(contents ? " /Contents 4 0 R" : "")} >>")),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var nine = file.Position;
        file.Raw(new string(' ', 300));
        file.Object(9, "91");
        var streamRows = new Dictionary<int, (int, long, int)> { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [3] = (1, rows[3], 0), [9] = (1, nine, 0) };

        if (contents)
        {
            streamRows[4] = (1, file.Object(4, "<< /Length 9 0 R >>\nstream\n" + new string('q', 50) + "\nendstream"), 0);
        }

        file.CrossReferenceStream(10, 13, streamRows, Invariant($"/Root 1 0 R /Prev {older} /Length 9 0 R"), length: false);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 } };
        string[] later = contents
            ? [PdfDiagnosticCodes.XRefOffsetAdjusted, PdfDiagnosticCodes.StreamLengthInvalid]
            : [PdfDiagnosticCodes.XRefOffsetAdjusted];

        using (var document = new PdfReader(options).Open(file.Bytes))
        {
            document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
            document.Reader.IsCutAtLimit(9).Should().BeTrue();

            var count = document.Diagnostics.Count;

            if (contents)
            {
                document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfStream>().Which.Data.Length.Should().Be(50);
            }

            document.GetObject(new PdfObjectId(9)).AsInteger().Should().Be(91);

            document.Reader.IsCutAtLimit(9).Should().BeFalse();
            document.WasRepaired.Should().BeFalse();
            document.Diagnostics.Skip(count).Select(entry => entry.Code.Value).Should().Equal(later);
            document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid).Select(entry => entry.Message).Should().Equal(
                contents ? ["The stream declared 91 bytes but ended after 50."] : []);
        }

        using var validated = new PdfReader(options).Open(file.Bytes);
        var report = new PdfValidator().Validate(validated);

        validated.WasRepaired.Should().BeFalse();
        validated.Reader.IsCutAtLimit(9).Should().BeFalse();
        validated.Diagnostics.Select(entry => entry.Code.Value).Should().Equal([PdfDiagnosticCodes.LimitObject, .. later]);
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart).Select(finding => finding.Message).Should().Equal(
            Invariant($"Reading the header of object 9 where its entry places it, at offset {nine}, or near it, the reader reached PdfReaderLimits.MaxObjectLength: the entry was not checked. Raising the limit lets it be."));
    }

    [Theory]
    [InlineData(" 9 0")]
    [InlineData("19 0")]
    public void The_chain_s_own_load_stops_at_a_guard_a_row_inside_a_number_reaches_as_written(string header)
    {
        // The cross-reference stream's /Length is object 9, whose row names the 9 of the header written at it, 300 blanks
        // running between its generation and its obj; MaxObjectLength = 256 cuts that header. Where a digit precedes the 9,
        // the row cuts a number: nothing of object 9 lies near it, and the row read as written reaches the guard, which stops
        // the chain's own load as one at any offset does — nothing rebuilt, the object marked cut (#430).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var nine = file.Position + 1;
        file.Raw(header + new string(' ', 300) + "obj 91 endobj\n");
        var streamRows = new Dictionary<int, (int, long, int)> { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [3] = (1, rows[3], 0), [9] = (1, nine, 0) };
        file.CrossReferenceStream(10, 13, streamRows, Invariant($"/Root 1 0 R /Prev {older} /Length 9 0 R"), length: false);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 } }).Open(file.Bytes);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => (entry.Code, entry.Position)).Should().Equal((PdfDiagnosticCode.LimitObject, nine));
        document.Reader.IsCutAtLimit(9).Should().BeTrue();
    }

    [Theory]
    [InlineData(300, false)]
    [InlineData(3000, true)]
    public void A_read_where_the_chain_places_an_object_the_chain_s_own_load_stopped_at_decides_whether_it_is_cut(int blanks, bool cut)
    {
        // Object 9, the cross-reference stream's /Length, lies past blanks its row names, or holds them between its generation
        // and its obj, and MaxObjectLength = 256 cuts there: the chain's own load stops, and marks the object cut. A read where
        // the chain places it that makes no load decides the mark again from what it reads: object 9 found whole near the
        // row, no longer cut; the same guard met at the row and nothing near, still cut (#430).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var nine = file.Position;
        file.Raw(cut ? "9 0" + new string(' ', blanks) + "obj 91 endobj\n" : new string(' ', blanks) + "9 0 obj 91 endobj\n");
        var streamRows = new Dictionary<int, (int, long, int)> { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [3] = (1, rows[3], 0), [9] = (1, nine, 0) };
        file.CrossReferenceStream(10, 13, streamRows, Invariant($"/Root 1 0 R /Prev {older} /Length 9 0 R"), length: false);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 } }).Open(file.Bytes);
        document.Reader.IsCutAtLimit(9).Should().BeTrue();
        document.Reader.ChainIndex!.TryGet(9, out var entry).Should().BeTrue();

        var read = document.Reader.ReadWhereChainPlaces(9, entry);

        (read?.AsInteger()).Should().Be(cut ? null : 91);
        document.Reader.IsCutAtLimit(9).Should().Be(cut);
        document.Reader.IsLeftByGuard(9).Should().Be(cut);
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(300, false)]
    [InlineData(3000, true)]
    public void A_read_where_an_older_section_places_an_object_the_chain_s_own_load_stopped_at_keeps_it_cut(int blanks, bool cut)
    {
        // As above, object 9 is marked cut by the chain's own load where the latest section places it; the older section
        // places another definition of it, whole. A read where the older section places it is not of the definition the
        // reader serves: it reads 92 there, and leaves the mark alone (#430).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
            [9] = file.Object(9, "92"),
        };
        var older = file.Table(10, rows, "/Size 10 /Root 1 0 R");
        var nine = file.Position;
        file.Raw(cut ? "9 0" + new string(' ', blanks) + "obj 91 endobj\n" : new string(' ', blanks) + "9 0 obj 91 endobj\n");
        var streamRows = new Dictionary<int, (int, long, int)> { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [3] = (1, rows[3], 0), [9] = (1, nine, 0) };
        file.CrossReferenceStream(10, 13, streamRows, Invariant($"/Root 1 0 R /Prev {older} /Length 9 0 R"), length: false);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 256 } }).Open(file.Bytes);
        document.Reader.IsCutAtLimit(9).Should().BeTrue();

        var read = document.Reader.ReadWhereChainPlaces(9, XRefEntry.Regular(rows[9], 0));

        (read?.AsInteger()).Should().Be(92);
        document.Reader.IsCutAtLimit(9).Should().BeTrue();
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData("length header", 12, PdfValidationRuleIds.XRefCheckedInPart, "limit.object", "xref.rebuilt", "stream.length-invalid")]
    [InlineData("other header", 9, PdfValidationRuleIds.XRefEntryShifted, "limit.object", "xref.offset-adjusted", "stream.length-invalid")]
    [InlineData("finish", 1, PdfValidationRuleIds.XRefCheckedInPart, "xref.rebuilt", "limit.object", "limit.object", "stream.length-invalid", "stream.length-invalid", "trailer.root-recovered")]
    public void A_load_the_chain_s_own_load_sets_off_follows_the_load_rule(string shape, int number, string found, params string[] opened)
    {
        // The cross-reference stream's /Length is object 9, a stream whose own /Length is object 12. The chain's own load is
        // that of object 9; a load it sets off follows the load rule, and a guard that load reaches stops nothing, nor marks
        // object N cut (#292). Opened to throw on a guard, Open throws the guard that load reached.
        // - "length header": MaxObjectLength cuts object 12's header. Its load, a stream's length, reads it as any read reads
        //   a header past the guard: looked for near its entry, the index rebuilt, and the guard's report stands. The rebuild's
        //   scan leaves object 12 out, and the rebuilt index leaves object 9's /Length, which leads to it, to the guard
        //   (#431); the cross-reference stream's /Length names object 9, a stream, which is the file's fault.
        // - "other header": the row of object 9 places object 8, a stream that lies just before it, and the guard cuts object
        //   12's value, object 8's /Length: the guard is reached under a header that names another object. The load of
        //   object 9 looks for it near its row and finds it, 999 where the data the chain took holds 105 bytes, which the
        //   opening reports, as a whole read does.
        // - "finish": object 12's row places object 2, and no header of object 12 lies near it: the index is rebuilt while
        //   object 9 loads. The chain ended at a guard that cut the value of its /Prev, object 14, so the rebuilt index keeps
        //   the chain's entry of the catalog, object 1, whose header the guard cuts. The rebuild's finish reads it as any
        //   load does, finds no catalog there, and takes object 20 for it.
        var bytes = LengthSettingOffALoad(shape);

        using (var document = new PdfReader(ObjectGuard).Open(bytes))
        {
            document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(opened);
            document.WasRepaired.Should().Be(shape != "other header");
            document.Reader.IsCutAtLimit(number).Should().BeFalse();
            document.Catalog.Should().NotBeNull();

            var count = document.Diagnostics.Count;
            _ = document.GetObject(new PdfObjectId(number));

            document.Diagnostics.Count.Should().Be(count);
            document.Reader.IsCutAtLimit(number).Should().BeFalse();

            if (shape == "other header")
            {
                document.Diagnostics[2].Message.Should().Be("The stream declared 999 bytes but ended after 105.");
                document.GetObject(new PdfObjectId(9)).AsInteger().Should().Be(999);
            }
        }

        using (var validated = new PdfReader(ObjectGuard).Open(bytes))
        {
            var count = validated.Diagnostics.Count;
            var report = new PdfValidator().Validate(validated);

            validated.Diagnostics.Count.Should().Be(count);
            validated.Reader.IsCutAtLimit(number).Should().BeFalse();
            report.Contains(PdfValidationRuleId.Create(found)).Should().BeTrue();
            report.Contains(PdfValidationRuleId.FileRootInvalid).Should().BeFalse();
        }

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(bytes);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData(5, "The stream declared 99 bytes but ended after 5.")]
    [InlineData(7, "The stream's /Length names object 8 0, which could not be read; its data ends after 5 bytes.")]
    public void A_length_that_leads_to_an_object_the_guard_did_not_leave_out_stays_the_file_s_after_a_rebuild_whose_scan_left_a_header_out(
        int stream, string message)
    {
        // MaxObjectLength cuts object 12's header, which the rebuild's scan leaves out of its index; a /Length that leads to an
        // object the chain's rows place stays the guard's only for an object the rebuilt index lacks that a row places at an
        // offset (#431). Stream 5's /Length is object 6, which the rebuilt index holds, a length its data lacks; stream 7's is
        // object 8, which the chain places in object stream 30, which the file lacks: both are the file's.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var streamRows = new Dictionary<int, (int, long, int)> { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [3] = (1, rows[3], 0) };
        var twelve = file.Position;
        file.Raw(Invariant($"12 0{new string(' ', 3000)}obj\n5\nendobj\n"));
        streamRows[12] = (1, twelve, 0);
        streamRows[9] = (1, file.Object(9, "<< /Length 12 0 R >>\nstream\nabcde\nendstream"), 0);
        streamRows[5] = (1, file.Object(5, "<< /Length 6 0 R >>\nstream\nabcde\nendstream"), 0);
        streamRows[6] = (1, file.Object(6, "99"), 0);
        streamRows[7] = (1, file.Object(7, "<< /Length 8 0 R >>\nstream\nabcde\nendstream"), 0);
        streamRows[8] = (2, 30, 0);
        file.CrossReferenceStream(10, 15, streamRows, Invariant($"/Root 1 0 R /Prev {older} /Length 9 0 R"), length: false);
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        _ = document.GetObject(new PdfObjectId(stream));

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid).Select(entry => entry.Message)
            .Should().Contain(message);
    }

    [Fact]
    public void A_length_that_leads_to_a_missing_object_stays_the_file_s_where_no_chain_was_read_and_the_scan_left_a_header_out()
    {
        // The file has no cross-reference section, so no chain places object 8: the scan leaving object 12's header out under
        // MaxObjectLength does not make a /Length that leads to 8 the guard's (#431).
        var file = new HandWrittenFile(version: "1.5");
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>");
        file.Raw(Invariant($"12 0{new string(' ', 3000)}obj\n5\nendobj\n"));
        file.Object(5, "<< /Length 8 0 R >>\nstream\nabcde\nendstream");
        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);

        _ = document.GetObject(new PdfObjectId(5));

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.StreamLengthInvalid).Select(entry => entry.Message)
            .Should().Contain("The stream's /Length names object 8 0, which could not be read; its data ends after 5 bytes.");
    }

    [Fact]
    public void A_length_that_leads_to_an_object_whose_header_a_rebuild_s_scan_left_out_at_the_file_s_first_byte_is_the_guard_s()
    {
        // A file with no PDF header counts its offsets from its first byte, where object 12's header runs past MaxObjectLength:
        // the load of stream 9's /Length rebuilds the index, whose scan leaves that header out at offset 0, and the /Length,
        // which leads to it, is the guard's, not one the file wrote wrong (#431).
        var text = new StringBuilder();
        text.Append("12 0").Append(' ', 3000).Append("obj\n5\nendobj\n");
        var offsets = new Dictionary<int, long> { [12] = 0 };
        Write(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Write(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Write(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>");
        Write(9, "<< /Length 12 0 R >>\nstream\nabcde\nendstream");
        var table = text.Length;
        text.Append("xref\n0 13\n");

        for (var number = 0; number < 13; number++)
        {
            text.Append(offsets.TryGetValue(number, out var at) ? Invariant($"{at:D10} 00000 n \n") : Invariant($"0000000000 {(number == 0 ? 65535 : 0):D5} f \n"));
        }

        text.Append(Invariant($"trailer\n<< /Size 13 /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n"));
        using var document = new PdfReader(ObjectGuard).Open(Encoding.Latin1.GetBytes(text.ToString()));

        _ = document.GetObject(new PdfObjectId(9));

        document.Diagnostics.Select(entry => (entry.Code, entry.Position)).Should().Equal(
            (PdfDiagnosticCode.HeaderMissing, 0L), (PdfDiagnosticCode.LimitObject, 0L), (PdfDiagnosticCode.XRefRebuilt, -1L));

        void Write(int number, string body)
        {
            offsets[number] = text.Length;
            text.Append(Invariant($"{number} 0 obj\n{body}\nendobj\n"));
        }
    }

    [Fact]
    public void A_length_that_leads_to_an_object_a_kept_row_places_at_a_header_a_guard_cuts_is_the_guard_s_after_a_rebuild()
    {
        // A trailer padded past MaxTrailerLength keeps the chain's rows through the rebuild. Objects 3 and 4 are placed at 200
        // comment lines MaxObjectLength cuts, before the header of object 3: the load of object 3 rebuilds the index, whose
        // scan finds that header past the lines, and keeps the row of object 4. Stream 5, which a comment hides from the scan,
        // is read through its kept row: its /Length, object 4, is found nowhere, the guard having cut the header where its
        // row places it, and is the guard's, not one the file wrote wrong (#431).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
        };
        var at = file.Position;
        file.Raw(string.Concat(Enumerable.Repeat("\n%" + new string('y', 250), 200)) + "\n3 0 obj (three)\nendobj\n");
        rows[3] = at;
        rows[4] = at;
        file.Raw("% ");
        rows[5] = file.Object(5, "<< /Length 4 0 R >>\nstream\nabcde\nendstream");
        file.Table(6, rows, Invariant($"/Size 6 /Root 1 0 R /Pad ({new string('p', 70_000)})"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 32 * 1024 } }).Open(file.Bytes);
        document.GetObject(new PdfObjectId(3)).AsText().Should().Be("three");

        document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfStream>();

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Select(entry => entry.Code).Should().NotContain(PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Fact]
    public void A_deferred_length_the_chain_reads_again_after_a_rebuild_it_set_off_stays_the_guard_s()
    {
        // The cross-reference stream's /Length is object 9, which holds 12 0 R, and MaxObjectLength cuts object 12's
        // header, which the rebuild leaves out of its index and reports there (#432). Object 9's row lies inside a comment,
        // so the chain's load of it rebuilds the index, and the rebuilt index keeps a later definition of object 10, so the
        // rebuild's finish never reads the stream. 160 objects and a cache of 64 let object 12 go before the chain reads
        // the /Length again: that read is still the chain's own, and stops at object 12's header, so the /Length is the
        // guard's, not one the file wrote wrong (#292). Where the finish reads the stream itself, or nothing is cached, the
        // rebuilt reading leaves the length to the guard too (#431).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var fourteen = file.Position;
        file.Raw(Invariant($"14 0 obj{new string(' ', 3000)}{older}\nendobj\n"));
        var twelve = file.Position;
        file.Raw(Invariant($"12 0{new string(' ', 3000)}obj\n5\nendobj\n"));

        for (var number = 20; number < 100; number++)
        {
            file.Object(number, "(n)");
        }

        var comment = file.Position;
        file.Raw("%" + string.Concat(Enumerable.Repeat("ab ", 1000)) + "\n");
        file.Object(9, "12 0 R");
        var streamRows = new Dictionary<int, (int, long, int)>
        {
            [1] = (1, rows[1], 0),
            [2] = (1, rows[2], 0),
            [3] = (1, rows[3], 0),
            [9] = (1, comment + 1500, 0),
            [12] = (1, twelve, 0),
            [14] = (1, fourteen, 0),
        };
        file.CrossReferenceStream(10, 100, streamRows, "/Root 1 0 R /Prev 14 0 R /Length 9 0 R", length: false);
        file.Object(10, "(x)");

        for (var number = 100; number < 180; number++)
        {
            file.Object(number, "(n)");
        }

        using var document = new PdfReader(ObjectGuard with { ObjectCacheCapacity = 64 }).Open(file.Bytes);

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Select(entry => (entry.Code, entry.Position)).Should().Equal(
            (PdfDiagnosticCode.XRefRebuilt, -1L),
            (PdfDiagnosticCode.LimitObject, twelve),
            (PdfDiagnosticCode.LimitObject, fourteen),
            (PdfDiagnosticCode.ObjectRedefined, -1L));
    }

    [Fact]
    public void A_length_whose_object_a_load_past_the_rebuild_finds_cut_at_its_header_stays_the_guard_s()
    {
        // The newer table's /Prev is object 14, whose value MaxObjectLength cuts: the chain ends at the guard. Object 12, the
        // /Length of stream 9, lies past 3,000 blanks between its generation and its obj, and object 7's row lies inside a
        // comment, so reading it rebuilds the index, whose scan leaves object 12 out and which keeps the chain's entry of it.
        // A cache of 16 lets stream 9 go; a load of object 12 then finds its header cut where that entry places it, and the
        // stream read again leaves its /Length to the guard, not one the file wrote wrong (#431).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var fourteen = file.Position;
        file.Raw(Invariant($"14 0 obj{new string(' ', 3000)}{older}\nendobj\n"));
        var twelve = file.Position;
        file.Raw(Invariant($"12 0{new string(' ', 3000)}obj\n5\nendobj\n"));
        var nine = file.Object(9, "<< /Length 12 0 R >>\nstream\nabcde\nendstream");
        var padding = new StringBuilder();

        for (var number = 20; number < 120; number++)
        {
            padding.Append(Invariant($"{file.Object(number, "(n)"):D10} 00000 n \n"));
        }

        var comment = file.Position;
        file.Raw("%" + string.Concat(Enumerable.Repeat("ab ", 1000)) + "\n");
        var newer = file.Position;
        file.Raw(Invariant(
            $"xref\n7 3\n{comment + 1500:D10} 00000 n \n0000000000 00000 f \n{nine:D10} 00000 n \n12 1\n{twelve:D10} 00000 n \n14 1\n{fourteen:D10} 00000 n \n20 100\n{padding}trailer\n<< /Size 120 /Root 1 0 R /Prev 14 0 R >>\nstartxref\n{newer}\n%%EOF\n"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 }, ObjectCacheCapacity = 16 }).Open(
            file.Bytes);

        document.GetObject(new PdfObjectId(7)).Should().BeSameAs(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(12, out var kept).Should().BeTrue();
        kept.Offset.Should().Be(twelve);

        for (var number = 20; number < 120; number++)
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        document.GetObject(new PdfObjectId(12)).Should().BeSameAs(PdfNull.Instance);

        document.GetObject(new PdfObjectId(9)).Should().BeOfType<PdfStream>();
        document.Diagnostics.Select(entry => entry.Code).Should().NotContain(PdfDiagnosticCode.StreamLengthInvalid);
    }

    [Fact]
    public void An_object_the_chain_s_own_load_stopped_at_that_a_rebuild_finds_in_an_object_stream_is_read_and_judged_from_it()
    {
        // The older cross-reference stream's /Filter is object 6, whose row places 3,000 blanks MaxObjectLength cuts between
        // its generation and what follows, with no obj: the chain's own load stops there and marks object 6 cut. Object 7's
        // row lies inside a comment, so reading it, or validating, rebuilds the index, which finds object 6 in object stream
        // 20 alone, the cut place holding no header the scan takes. Object 6 is then read whole from the stream, not as the
        // guard's, and the validator judges the catalog's /Metadata, a dictionary where a stream is wanted (#292).
        var file = new HandWrittenFile(version: "1.5");
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 6 0 R >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var three = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>");
        var six = file.Position;
        file.Raw("6 0" + new string(' ', 3000) + "(junk)\n");
        var older = file.CrossReferenceStream(10, 11, new Dictionary<int, (int, long, int)> { [1] = (1, one, 0) }, "/Filter 6 0 R");
        var comment = file.Position;
        file.Raw("%" + string.Concat(Enumerable.Repeat("ab ", 1000)) + "\n");
        file.Object(7, "(seven)");
        file.ObjectStream(20, [(6, "<< /Type /Foo /Bar 1 >>")]);
        var newest = file.Position;
        file.Raw(Invariant(
            $"xref\n0 4\n0000000000 65535 f \n{one:D10} 00000 n \n{two:D10} 00000 n \n{three:D10} 00000 n \n6 2\n{six:D10} 00000 n \n{comment + 1500:D10} 00000 n \ntrailer\n<< /Size 21 /Root 1 0 R /Prev {older} >>\nstartxref\n{newest}\n%%EOF\n"));
        const string metadata = "Object 1 0, a Catalog in the Arlington model, has /Metadata as a dictionary, where the model wants a stream.";

        using (var document = new PdfReader(ObjectGuard).Open(file.Bytes))
        {
            document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
            document.Reader.IsCutAtLimit(6).Should().BeTrue();

            document.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfString>();

            document.WasRepaired.Should().BeTrue();
            document.Reader.IsCutAtLimit(6).Should().BeFalse();
            document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfDictionary>();
            new PdfValidator().Validate(document).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong)
                .Select(finding => finding.Message).Should().Equal(metadata);
        }

        using var validated = new PdfReader(ObjectGuard).Open(file.Bytes);
        var report = new PdfValidator().Validate(validated);

        validated.WasRepaired.Should().BeTrue();
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong).Select(finding => finding.Message)
            .Should().Equal(metadata);
    }

    /// <summary>
    /// Gives a file whose cross-reference stream's <c>/Length</c> is object 9, which the chain reads once it is read, a
    /// stream whose own <c>/Length</c> is object 12, laid out as <paramref name="shape"/> says.
    /// </summary>
    /// <param name="shape">
    /// "length header": object 12's header runs past 3,000 blanks; "other header": object 9's row places object 8, the
    /// stream, whose /Length, object 12, holds its value past 3,000 blanks, and object 9 holds 999 just after it; "finish":
    /// object 12's row places object 2, the stream's /Prev is object 14, whose value lies past 3,000 blanks, and the
    /// catalog's header runs past 3,000 blanks, object 20 another catalog.
    /// </param>
    private static byte[] LengthSettingOffALoad(string shape)
    {
        var file = new HandWrittenFile(version: "1.5");
        var one = file.Position;
        file.Raw(Invariant($"1 0{(shape == "finish" ? new string(' ', 3000) : " ")}obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"));
        var rows = new Dictionary<int, long>
        {
            [1] = one,
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(4, rows, "/Size 4 /Root 1 0 R");
        var prev = older.ToString(CultureInfo.InvariantCulture);
        var streamRows = new Dictionary<int, (int, long, int)> { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [3] = (1, rows[3], 0) };
        var twelve = file.Position;

        switch (shape)
        {
            case "length header":
                file.Raw(Invariant($"12 0{new string(' ', 3000)}obj\n5\nendobj\n"));
                streamRows[9] = (1, file.Object(9, "<< /Length 12 0 R >>\nstream\nabcde\nendstream"), 0);
                streamRows[12] = (1, twelve, 0);
                break;
            case "other header":
                file.Raw(Invariant($"12 0 obj{new string(' ', 3000)}5\nendobj\n"));
                var eight = file.Object(8, "<< /Length 12 0 R >>\nstream\nabcde\nendstream");
                file.Object(9, "999");
                streamRows[8] = (1, eight, 0);
                streamRows[9] = (1, eight, 0);
                streamRows[12] = (1, twelve, 0);
                break;
            default:
                file.Object(20, "<< /Type /Catalog /Pages 2 0 R >>");
                var fourteen = file.Position;
                file.Raw(Invariant($"14 0 obj{new string(' ', 3000)}{older}\nendobj\n"));
                streamRows[9] = (1, file.Object(9, "<< /Length 12 0 R >>\nstream\nabcde\nendstream"), 0);
                streamRows[12] = (1, rows[2], 0);
                streamRows[14] = (1, fourteen, 0);
                prev = "14 0 R";
                break;
        }

        file.CrossReferenceStream(10, 15, streamRows, Invariant($"/Root 1 0 R /Prev {prev} /Length 9 0 R"), length: false);
        return file.Bytes;
    }

    /// <summary>
    /// Gives a file whose chain reads a value that leads to object N, which holds an older table's offset or a stream's
    /// length past 3,000 blanks — between its generation and its <c>obj</c> where <paramref name="headerCut"/>, after its
    /// <c>obj</c> otherwise —, the options whose <c>MaxObjectLength</c> cuts it, and N.
    /// </summary>
    /// <param name="path">
    /// What leads to it: "prev", a table's <c>/Prev</c>; "table rows" or "stream rows", the <c>/Prev</c> of a table whose rows
    /// <c>MaxXRefSectionLength</c> cuts or of a stream whose rows <c>MaxDecodedStreamLength</c> cuts; "deferred length", a
    /// cross-reference stream's <c>/Length</c>, which its own rows place.
    /// </param>
    /// <param name="headerCut">Whether the guard cuts the object's header rather than its value.</param>
    private static (byte[] Bytes, PdfReaderOptions Options, int Number) ChainValueCut(string path, bool headerCut)
    {
        var file = new HandWrittenFile(version: path is "stream rows" or "deferred length" ? "1.5" : "1.7");
        var pages = path is "table rows" or "stream rows" ? 4 : 3;
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, Invariant($"<< /Type /Pages /Kids [{pages} 0 R] /Count 1 >>")),
            [pages] = file.Object(pages, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1 1] /Resources << >> >>"),
        };
        var older = file.Table(pages + 1, rows, Invariant($"/Size {pages + 1} /Root 1 0 R"));
        var number = path is "table rows" or "stream rows" ? 3 : 9;
        var value = path == "deferred length" ? "77" : older.ToString(CultureInfo.InvariantCulture);
        var at = file.Position;
        file.Raw(headerCut
            ? Invariant($"{number} 0{new string(' ', 3000)}obj\n{value}\nendobj\n")
            : Invariant($"{number} 0 obj{new string(' ', 3000)}{value}\nendobj\n"));
        var newer = file.Position;
        var limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 };

        switch (path)
        {
            case "prev":
                var four = file.Object(4, "(an update)");
                newer = file.Position;
                file.Raw(Invariant(
                    $"xref\n4 1\n{four:D10} 00000 n \n9 1\n{at:D10} 00000 n \ntrailer\n<< /Size 10 /Root 1 0 R /Prev 9 0 R >>\nstartxref\n{newer}\n%%EOF\n"));
                break;
            case "table rows":
                // Ten free rows past the row of object 3, which MaxXRefSectionLength = 128 cuts.
                var free = string.Concat(Enumerable.Repeat("0000000000 00000 f \n", 10));
                file.Raw(Invariant(
                    $"xref\n0 1\n0000000000 65535 f \n3 1\n{at:D10} 00000 n \n5 10\n{free}trailer\n<< /Size 15 /Root 1 0 R /Prev 3 0 R >>\nstartxref\n{newer}\n%%EOF\n"));
                limits = limits with { MaxXRefSectionLength = 128 };
                break;
            case "stream rows":
                // ASCIIHex rows of 7 bytes, MaxDecodedStreamLength = 35 cutting them after the fifth, past the row of object 3.
                static string Row(int type, long offset, int generation) => Invariant($"{type:X2}{offset:X8}{generation:X4}");
                var data = Row(0, 0, 65535) + Row(1, at, 0) + string.Concat(Enumerable.Repeat(Row(0, 0, 0), 10)) + Row(1, newer, 0) + ">";
                file.Raw(Invariant(
                    $"15 0 obj\n<< /Type /XRef /Size 16 /Index [0 1 3 1 5 10 15 1] /W [1 4 2] /Filter /ASCIIHexDecode /Root 1 0 R /Prev 3 0 R /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\nstartxref\n{newer}\n%%EOF\n"));
                limits = limits with { MaxDecodedStreamLength = 35 };
                break;
            default:
                // The stream's rows place object 9, its /Length, which the chain reads once it is read.
                file.CrossReferenceStream(
                    10,
                    11,
                    new Dictionary<int, (int, long, int)> { [1] = (1, rows[1], 0), [2] = (1, rows[2], 0), [3] = (1, rows[3], 0), [9] = (1, at, 0) },
                    Invariant($"/Root 1 0 R /Prev {older} /Length 9 0 R"),
                    length: false);
                break;
        }

        return (file.Bytes, new PdfReaderOptions { Limits = limits }, number);
    }

    [Fact]
    public void A_cross_reference_stream_s_prev_a_guard_cut_ends_the_chain_as_the_guard_s()
    {
        // Cross-reference stream 10's /Prev, object 9, is one its own rows place, and MaxObjectLength cuts before its value:
        // the chain ends there for the guard, as at a table's /Prev, thrown at opening when the caller asks for it (#263).
        // Read whole, the stream's /Size 13 is one more than object 12, which only the older table indexes, and object 4 is
        // a page the tree does not list: the validation says the table was not checked, and judges neither on the stream.
        var file = ChainFiles.StreamUpdateHidingItsHighestNumber(padding: 3000);

        using (var whole = new PdfReader().Open(file))
        {
            whole.Reader.Structure.Sections.Should().HaveCount(2);
            var report = new PdfValidator().Validate(whole);
            report.Contains(PdfValidationRuleId.FileSizeWrong).Should().BeFalse();
            report.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeTrue();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        var section = document.Reader.Structure.Sections.Should().ContainSingle().Which;
        section.Kind.Should().Be(XRefSectionKind.Stream);
        section.ChainHiddenByGuard.Should().NotBeNull();
        var guarded = new PdfValidator().Validate(document);
        guarded.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart).Select(finding => finding.Message).Should().Equal(
            $"The cross-reference section at offset {section.Offset} names older sections, but its /Prev is the reference 9 0 R, which one of the reader's limits cut: they were not checked.");
        guarded.Contains(PdfValidationRuleId.FileSizeWrong).Should().BeFalse();
        guarded.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeFalse();

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData("9 0 R", true)]
    [InlineData("9 0 R", false)]
    [InlineData("12 0 R", false)]
    [InlineData("4.0", false)]
    public void A_hybrid_stream_s_own_prev_is_not_followed_the_chain_going_on_through_the_table_s(string prev, bool guarded)
    {
        // A hybrid file's stream gives a /Prev of its own, which the chain does not follow: it goes on through the table's,
        // as ISO 32000-1 (7.5.8.4) describes. Read anyway, one that leads to an object MaxObjectLength cuts ended the chain
        // for the guard, the older table lost, and one no section places was said to name a missing section (#263). The
        // rule on trailer values judges it as the file wrote it, a reference or a real where Table 17 asks for a direct
        // integer, without following it: following it reached the guard the reading never met.
        var file = ChainFiles.HybridWithStreamPrev(prev);
        using var document = new PdfReader(guarded ? ObjectGuard : null).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections.Should().HaveCount(3);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
        document.Diagnostics.Should().BeEmpty();
        var report = new PdfValidator().Validate(document);
        report.Contains(PdfValidationRuleId.XRefSectionNotFound).Should().BeFalse();
        report.Contains(PdfValidationRuleId.XRefCheckedInPart).Should().BeFalse();

        using var judged = new PdfReader(guarded ? ObjectGuard : null).Open(file);
        var trailers = ValidationProfileRules.Create("trailers", 1, [new TrailerValueWrongRule()]);
        new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(judged).Findings.Select(finding => finding.Message)
            .Should().ContainSingle().Which.Should().Contain(prev == "4.0" ? "gives its /Prev as a real number" : $"writes its /Prev as the reference {prev}");
        judged.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("stream", "writes its /Prev as the reference 9 0 R, to a real number: ISO 32000-1 makes it direct (7.5.8.2), and Table 17 of ISO 32000-1 an integer.")]
    [InlineData("table", "writes its /Prev as the reference 9 0 R, to a real number: ISO 32000-1 makes it direct (Table 15), and Table 15 of ISO 32000-1 an integer.")]
    [InlineData("hybrid stream", "writes its /Prev as the reference 9 0 R, where ISO 32000-1 makes it direct (7.5.8.2).")]
    public void A_prev_written_as_a_reference_to_a_real_is_judged_through_it_only_where_the_reader_follows_it(string section, string expected)
    {
        // Object 9, which a /Prev names, holds a real with no fractional part. The reader follows a cross-reference stream's
        // /Prev and a table's: the rule says both faults of each. A hybrid file's stream's own /Prev it does not follow, and
        // the rule judges it as written, a reference (#263).
        var file = section switch
        {
            "stream" => ChainFiles.StreamUpdateHidingItsHighestNumber(padding: 0, real: true),
            "table" => ChainFiles.UpdateNamingItsPrevious("9 0 R", real: true),
            _ => ChainFiles.HybridWithStreamPrev("9 0 R", padding: 0, nine: "4.0"),
        };
        using var document = new PdfReader().Open(file);
        var trailers = ValidationProfileRules.Create("trailers", 1, [new TrailerValueWrongRule()]);

        new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(document).Findings.Select(finding => finding.Message)
            .Should().ContainSingle().Which.Should().EndWith(expected);
    }

    [Theory]
    [InlineData("/Filter /FlateDecode /DecodeParms << /Columns 5 0 R >>", true, false)]
    [InlineData("/Filter /FlateDecode /DecodeParms << /EarlyChange 5 0 R >>", true, false)]
    [InlineData("/DecodeParms 5 0 R", false, false)]
    [InlineData("/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 5 0 R >>", true, true)]
    public void The_rule_on_trailer_values_follows_a_parameter_only_where_decoding_reads_it(string entries, bool compressed, bool read)
    {
        // Stream 7's /DecodeParms, or a parameter in it, is a reference to object 5, which holds 7.0. Decoding reads /Columns
        // only past a predictor, /EarlyChange only for LZW, and /DecodeParms only for a Flate or LZW step: the rule followed
        // each all the same, judged a real decoding never read, and reached the guard the reading never met where
        // MaxObjectLength cuts object 5 (#263). Where decoding reads it, it is followed as before.
        var trailers = ValidationProfileRules.Create("trailers", 1, [new TrailerValueWrongRule()]);
        var file = ChainFiles.UnderAnUpdate($"/Type /XRef /Size 8 /W [1 4 2] {entries} /Length {{length}}", "7.0", compressed, predicted: read, placed: true);
        using var document = new PdfReader().Open(file);

        new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(document).Findings
            .Any(finding => finding.Message.Contains("as a real number", StringComparison.Ordinal)).Should().Be(read);

        if (read)
        {
            return;
        }

        var padded = ChainFiles.UnderAnUpdate(
            $"/Type /XRef /Size 8 /W [1 4 2] {entries} /Length {{length}}", new string(' ', 3000) + "7.0", compressed, predicted: false, placed: true);
        using var guarded = new PdfReader(ObjectGuard).Open(padded);

        guarded.Diagnostics.Should().BeEmpty();
        new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(guarded);
        guarded.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void The_rule_on_trailer_values_follows_no_parameter_past_the_step_MaxFilterChainLength_ends_decoding_at()
    {
        // Stream 7's second Flate step reads /Columns past its predictor, in object 6, which holds 7.0; MaxFilterChainLength
        // lets the first step alone run. Decoding never read the parameter, and the rule, held to the bound the reader read
        // under, judges nothing it leads to (#263).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Filter [/FlateDecode /FlateDecode] /DecodeParms [null 5 0 R] /Length {length}",
            "<< /Predictor 12 /Columns 6 0 R >>",
            compressed: true,
            predicted: false,
            placed: true,
            placedToo: new Dictionary<int, string> { [6] = "7.0" });
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 1 } }).Open(file);
        var trailers = ValidationProfileRules.Create("trailers", 1, [new TrailerValueWrongRule()]);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitFilterChain);
        new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(document).Findings.Should().BeEmpty();
    }

    [Fact]
    public void The_rule_on_trailer_values_judges_a_parameter_decoding_read_whatever_the_cache_let_go_before_validating()
    {
        // Stream 7's /DecodeParms, object 5, gives /Columns past its predictor as a reference to object 100, which holds 7.0.
        // Read before validating, with 63 objects after it, object 5 left a cache of 64: the rule read it again, a reference
        // to /Columns decoding had not followed, and lost the finding decoding's own read gives (#263).
        var placed = new Dictionary<int, string> { [100] = "7.0" };

        for (var number = 200; number < 270; number++)
        {
            placed[number] = "(x)";
        }

        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Filter /FlateDecode /DecodeParms 5 0 R /Length {length}",
            "<< /Predictor 12 /Columns 100 0 R >>",
            compressed: true,
            predicted: true,
            placed: true,
            placedToo: placed);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file);
        _ = document.GetObject(new PdfObjectId(5));

        for (var number = 200; number < 263; number++)
        {
            _ = document.GetObject(new PdfObjectId(number));
        }

        var trailers = ValidationProfileRules.Create("trailers", 1, [new TrailerValueWrongRule()]);

        new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(document).Findings.Select(finding => finding.Message)
            .Should().ContainSingle(message => message.EndsWith(
                "gives /Columns of its /DecodeParms as a real number, where Table 8 of ISO 32000-1 asks for an integer.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("7.0")]
    [InlineData("padded")]
    public void The_rule_on_trailer_values_judges_a_w_element_past_the_third_as_written(string five)
    {
        // Stream 7's /W gives a fourth element, a reference to object 5, which holds 7.0, or 7 past 3,000 spaces, which
        // MaxObjectLength cuts. The reader reads three: the rule followed the fourth all the same, judged a real the reading
        // never read, and reached the guard the reading never met. It is judged as written, a reference (#263).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2 5 0 R] /Length {length}",
            five == "7.0" ? five : new string(' ', 3000) + "7",
            compressed: false,
            predicted: false,
            placed: true);
        using var document = new PdfReader(ObjectGuard).Open(file);
        var trailers = ValidationProfileRules.Create("trailers", 1, [new TrailerValueWrongRule()]);

        new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(document).Findings.Select(finding => finding.Message)
            .Should().ContainSingle().Which.Should().EndWith("writes element 3 of its /W as the reference 5 0 R, where ISO 32000-1 makes it direct (7.5.8.2).");
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Prev", "9 0 R", true)]
    [InlineData("XRefStm", "9 0 R", true)]
    [InlineData("Prev", "12 0 R", false)]
    [InlineData("XRefStm", "12 0 R", false)]
    public void A_table_an_xrefstm_names_in_a_stream_s_place_has_its_own_links_left_unread(string key, string value, bool guarded)
    {
        // The update's /XRefStm names a classic table, where ISO 32000-1 names a cross-reference stream (Table 19): its rows
        // are read, and the chain goes on through the update's /Prev, as past a stream. The table's own /Prev or /XRefStm,
        // which a stream's is not since #263, was read all the same: one that leads to an object MaxObjectLength cuts ended
        // the chain for the guard, the original table and the catalog lost, and one no section places was said to name a
        // missing section. The rule on trailer values judges it as the file wrote it. That the /XRefStm names a table is the
        // file's to be reported, whatever its links (#156).
        var file = ChainFiles.HybridNamingATable(key, value);
        using var document = new PdfReader(guarded ? ObjectGuard : null).Open(file);

        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections.Should().HaveCount(3);
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.XRefHybridStreamLost);
        document.GetObject(new PdfObjectId(3)).AsDictionary().Should().NotBeNull();
        var report = new PdfValidator().Validate(document);
        report.Contains(PdfValidationRuleId.XRefSectionNotFound).Should().BeFalse();
        report.Contains(PdfValidationRuleId.XRefCheckedInPart).Should().BeFalse();

        using var judged = new PdfReader(guarded ? ObjectGuard : null).Open(file);
        var trailers = ValidationProfileRules.Create("trailers", 1, [new TrailerValueWrongRule()]);
        var findings = new PdfValidator(new PdfValidatorOptions { Profile = trailers }).Validate(judged).Findings.Select(finding => finding.Message);

        // A table's /XRefStm may be a reference (Table 19); its /Prev is direct (Table 15).
        findings.Should().HaveCount(key == "Prev" ? 1 : 0).And.OnlyContain(message => message.Contains($"writes its /Prev as the reference {value}", StringComparison.Ordinal));

        // The validation rebuilds first the index the /XRefStm left incomplete, which reads object 9 whole: under the guard,
        // the limit's to report. The table's links are read by neither.
        judged.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(
            guarded
                ? [PdfDiagnosticCode.XRefHybridStreamLost, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.LimitObject]
                : [PdfDiagnosticCode.XRefHybridStreamLost, PdfDiagnosticCode.XRefRebuilt]);
    }

    [Theory]
    [InlineData("Prev")]
    [InlineData("XRefStm")]
    public void A_section_whose_prev_a_guard_cut_keeps_the_chain_it_hides_when_it_is_found_where_it_was_moved(string key)
    {
        // A third table's /Prev names the table whose /Prev, object 9, or whose /XRefStm, object 6, MaxObjectLength cuts, 3
        // bytes before it: the section is found where it lies, and what that value hides is said of it there, as where it is
        // named (#263).
        var two = key == "Prev"
            ? ChainFiles.UpdateNamingItsPrevious("9 0 R", padding: 3000)
            : ChainFiles.HybridNamingItsStream("6 0 R", padding: 3000);
        var text = Encoding.Latin1.GetString(two);
        var named = long.Parse(text[(text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length)..].Split('\n')[0], CultureInfo.InvariantCulture);
        var five = two.Length;
        var appended = Invariant($"5 0 obj\n(five)\nendobj\n");
        var third = five + appended.Length;
        appended += Invariant(
            $"xref\n0 1\n0000000000 65535 f\r\n5 1\n{five:D10} 00000 n\r\ntrailer\n<< /Size 10 /Root 1 0 R /Prev {named - 3} >>\nstartxref\n{third}\n%%EOF\n");
        var file = two.Concat(Encoding.Latin1.GetBytes(appended)).ToArray();

        using var document = new PdfReader(ObjectGuard).Open(file);

        var moved = document.Reader.Structure.Sections.Should().ContainSingle(section => section.State == XRefSectionState.Relocated).Which;
        moved.ChainHiddenByGuard.Should().NotBeNull();
        new PdfValidator().Validate(document).Findings
            .Where(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart)
            .Should().ContainSingle(finding => finding.Message.Contains(
                key == "Prev" ? "names older sections" : "names the cross-reference stream of its revision", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/W 5 0 R", "[1 4 2]")]
    [InlineData("/W [1 4 2] /Index 5 0 R", "[0 8]")]
    public void A_cross_reference_stream_a_guard_cut_a_value_of_is_found_where_it_was_moved(string entries, string value)
    {
        // The newer table's /Prev lands 3 bytes into stream 7, whose /W or /Index names object 5, which MaxObjectLength cuts
        // before its value. The stream, found 3 bytes away, was dropped as no section, since the guard kept it from being
        // read: the section was said to be missing, and the index rebuilt, for the guard's cut. It is the section moved,
        // which the guard ends the chain at, as where the /Prev names it exactly (#263).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 " + entries + " /Length {length}", new string(' ', 1524) + value, compressed: false, predicted: false, placed: true);
        var text = Encoding.Latin1.GetString(file);
        var stream = text.IndexOf("7 0 obj", StringComparison.Ordinal);
        file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {stream + 3} "), StringComparison.Ordinal));

        using (var whole = new PdfReader().Open(file))
        {
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted, PdfDiagnosticCode.LimitObject);
        document.WasRepaired.Should().BeFalse();
        var moved = document.Reader.Structure.Sections[^1];
        moved.Offset.Should().Be(stream);
        moved.CutByLimit.Should().BeTrue();
        var findings = new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId);
        findings.Should().Contain(PdfValidationRuleId.XRefCheckedInPart).And.NotContain(PdfValidationRuleId.XRefSectionNotFound);

        // The /Prev names the wrong offset whatever the guard did: the section moved is reported, as read whole.
        findings.Should().Contain(PdfValidationRuleId.XRefSectionShifted);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_cross_reference_stream_whose_deferred_length_a_guard_cut_is_found_where_it_was_moved(bool typed)
    {
        // The newer table's /Prev lands 3 bytes into stream 7, whose /Length names object 5, which MaxObjectLength cuts before
        // its value, and whose endstream is misspelled: no endstream ends its data, and where it would end is the guard's.
        // Found 3 bytes away, it is the section moved, which the guard ends the chain at, as where the /Prev names it, whether
        // or not it gives its /Type (#263).
        var built = ChainFiles.UnderAnUpdate(
            (typed ? "/Type /XRef " : string.Empty) + "/Size 8 /W [1 4 2] /Length 5 0 R", new string(' ', 1100) + "56", compressed: false, predicted: false, placed: true);
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("7 0 obj", StringComparison.Ordinal);
        var endStream = text.IndexOf("endstream", stream, StringComparison.Ordinal);
        text = text[..endStream] + "endstreaX" + text[(endStream + "endstream".Length)..];
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {stream + 3} "), StringComparison.Ordinal));

        using (var whole = new PdfReader().Open(file))
        {
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.StreamLengthInvalid, PdfDiagnosticCode.XRefOffsetAdjusted);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted, PdfDiagnosticCode.LimitObject);
        document.WasRepaired.Should().BeFalse();
        var moved = document.Reader.Structure.Sections[^1];
        moved.Offset.Should().Be(stream);
        moved.CutByLimit.Should().BeTrue();
        var findings = new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId);
        findings.Should().Contain([PdfValidationRuleId.XRefCheckedInPart, PdfValidationRuleId.XRefSectionShifted])
            .And.NotContain(PdfValidationRuleId.XRefSectionNotFound);

        var opening = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file).Dispose();
        opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void A_cross_reference_stream_a_guard_cut_the_dictionary_of_after_its_type_is_the_section_where_it_was_moved(int shift)
    {
        // Stream 7 writes /Type /XRef, then a string MaxTrailerLength cuts: the guard keeps it from being read. Named 3 bytes
        // off, it was dropped as a place that says nothing of what it is — the section said missing, the index rebuilt, an
        // error found —, though it declared itself a section before the cut, as named exactly, where it is the guard's (#263).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Pad (" + new string('x', 300) + ") /Length {length}", "0", compressed: false, predicted: false, placed: true);
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("7 0 obj", StringComparison.Ordinal);
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {stream + shift} "), StringComparison.Ordinal));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 128 } };

        using var document = new PdfReader(options).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            shift == 0 ? [PdfDiagnosticCode.LimitTrailer] : [PdfDiagnosticCode.LimitTrailer, PdfDiagnosticCode.XRefOffsetAdjusted]);
        document.WasRepaired.Should().BeFalse();
        document.Reader.Structure.Sections[^1].CutByLimit.Should().BeTrue();
        var findings = new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId);
        findings.Should().Contain(PdfValidationRuleId.XRefCheckedInPart).And.NotContain(PdfValidationRuleId.XRefSectionNotFound);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_classic_table_a_guard_cut_the_rows_of_is_the_section_where_it_was_moved(int shift)
    {
        // The older table's first row lies past MaxXRefSectionLength, beyond a long comment: the guard keeps it from being
        // read. Named 2 bytes off, it was dropped — the section said missing, an error found — though its xref keyword
        // declares a section, as named exactly, where it is the guard's (#263).
        var file = new HandWrittenFile();
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var three = file.Object(3, Page);
        var older = file.Position;
        file.Raw(Invariant(
            $"xref\n%{new string('x', 2000)}\n0 4\n0000000000 65535 f\r\n{one:D10} 00000 n\r\n{two:D10} 00000 n\r\n{three:D10} 00000 n\r\ntrailer\n<< /Size 4 /Root 1 0 R >>\n"));
        var newer = file.Position;
        file.Raw(Invariant($"xref\n0 0\ntrailer\n<< /Size 4 /Root 1 0 R /Prev {older + shift} >>\nstartxref\n{newer}\n%%EOF\n"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxXRefSectionLength = 1024 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitXRefSectionLength)
            .And.NotContain(PdfDiagnosticCode.XRefSectionMissing);
        var findings = new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId);
        findings.Should().Contain(PdfValidationRuleId.XRefCheckedInPart).And.NotContain(PdfValidationRuleId.XRefSectionNotFound);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_stream_with_no_numbering_whose_width_a_guard_cut_is_no_section_the_guard_cut(bool named)
    {
        // Object 6, a stream 61 bytes before stream 7, writes its /W as 5 0 R, which MaxObjectLength cuts, and neither /Size
        // nor /Index: no section, whatever the guard hid, as read whole. Where the /Prev names it, or a place inside it, it
        // was taken for the section the guard cut, and stream 7, the section, was lost (#263).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "[1 4 2]" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< /W 5 0 R /Length 3 >>\nstream\nabc\nendstream");
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var six = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var prev = named ? six : six + 21;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {prev} "), StringComparison.Ordinal));

        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);

        document.Diagnostics.Select(entry => entry.Message).Should().Equal(whole.Diagnostics.Select(entry => entry.Message));
        document.Reader.Structure.Sections[^1].Offset.Should().Be(stream);
        document.GetObject(new PdfObjectId(3)).AsDictionary().IsOfType(PdfName.Page).Should().BeTrue();
    }

    [Fact]
    public void A_font_whose_widths_a_guard_cut_where_the_chain_names_a_section_is_no_section_the_guard_cut()
    {
        // The /Prev names object 6 exactly, a CIDFont whose /W precedes what MaxTrailerLength cuts: the guard reached, which
        // the place the chain names keeps, cut no section, the font saying what it is. It was taken for the section the
        // guard cut, the chain ended there, and the catalog was lost; read whole, the section is found farther on (#263).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "0",
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< /Type /Font /Subtype /CIDFontType2 /W [0 [500]] /BaseFont /" + new string('F', 200) + " >>");
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var six = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {six} "), StringComparison.Ordinal));

        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 128 } }).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitTrailer, PdfDiagnosticCode.XRefOffsetAdjusted);
        document.Diagnostics[0].Message.Should().StartWith("The dictionary of the object read where a cross-reference section may lie runs past 128 bytes");
        document.Reader.Structure.Sections[^1].Offset.Should().Be(stream);
        document.GetObject(new PdfObjectId(1)).AsDictionary().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData("/Type /XRef /Size 8 /W [1 4] /Filter 5 0 R", "Filter", null)]
    [InlineData("/Type /XRef /Size 8 /W [1 -4 2] /Filter 5 0 R", "Filter", null)]
    [InlineData("/Type /XRef /Size 8 /W [0 0 0] /Filter 5 0 R", "Filter", null)]
    [InlineData("/Type /XRef /Size 8 /W [1 /x 2] /Filter 5 0 R", "Filter", null)]
    [InlineData("/Type /XRef /W [1 4] /Filter 5 0 R", "Filter", null)]
    [InlineData("/Type /XRef /Size 9 0 R /W [1 4 2] /Filter 5 0 R", "Filter", "-1")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [0 9 0 R] /Filter 5 0 R", "Filter", "-1")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index 9 0 R /Filter 5 0 R", "Filter", "[0 8 3]")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [0 5 0 R 3]", "Index element", null)]
    [InlineData("/Type /XRef /Size 8 /W 5 0 R /Filter 9 0 R", "W", null)]
    [InlineData("/Type /XRef /Size 8 /W 5 0 R /Index 9 0 R", "W", null)]
    [InlineData("/Type /XRef /Size 8 /W [1 4] /Length 5 0 R", "Length", null)]
    [InlineData("/Type /XRef /W [1 4 2] /Index [0] /Length 5 0 R", "Length", null)]
    [InlineData("/Type /XRef /Size 8 /W 9 0 R /Length 5 0 R", "Length", null)]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [5 0 R -1]", "Index element", null)]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [5 0 R /x]", "Index element", null)]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [/x 5 0 R]", "Index element", null)]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [5 0 R 3000000000]", "Index element", null, false, "its /Index gives a subsection of 3000000000 rows, more than object numbers 0 to 2147483647 hold")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [5 0 R 2147483649]", "Index element", null, false, "its /Index gives a subsection of 2147483649 rows, more than object numbers 0 to 2147483647 hold")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [-1 5 0 R]", "Index element", null, false, "its /Index gives a subsection from object -1, outside object numbers 0 to 2147483647")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [2147483648 5 0 R]", "Index element", null, false, "its /Index gives a subsection from object 2147483648, outside object numbers 0 to 2147483647")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [9 0 R -1] /Length 5 0 R", "Length", "cut:0")]
    public void What_makes_a_cross_reference_stream_unreadable_whatever_a_value_a_guard_cut_holds_is_the_file_s(
        string entries, string cut, string? nine, bool asReadWhole = true, string? message = null)
    {
        // Stream 7's /Filter, an /Index element, its /W or its /Length names object 5, which MaxObjectLength cuts — the length
        // where no endstream ends the data. Its /W gives no three widths, or none past 0; its /Index holds no pairs, or a
        // count of rows below 0, and its /Size no count, written direct or through object 9; or a value past the cut names
        // object 9, which nothing places: no value the guard hid makes the section readable, and read whole it is the
        // file's fault. Only a numbering written direct was judged: the section was the guard's, the chain ended, the index
        // was not rebuilt and the catalog was lost (#263). Nor was a subsection one of whose elements the guard cut, though
        // the other is wrong whatever the cut one holds: no integer, a count below 0 or past what object numbers hold, a
        // first number outside them — said as read whole where the cut element is in no part of what is said.
        var (five, compressed) = cut switch
        {
            "Filter" => ("/FlateDecode" + new string(' ', 1100), true),
            "Index element" => ("8" + new string(' ', 1100), false),
            "W" => ("[1 4 2]" + new string(' ', 1100), false),
            _ => (new string(' ', 1100) + "56", false),
        };
        var built = ChainFiles.UnderAnUpdate(
            cut == "Length" ? entries : entries + " /Length {length}",
            five,
            compressed,
            predicted: false,
            placed: true,
            placedToo: nine is null
                ? null
                : new Dictionary<int, string> { [9] = nine.StartsWith("cut:", StringComparison.Ordinal) ? nine[4..] + new string(' ', 1100) : nine });
        var text = Encoding.Latin1.GetString(built);

        if (cut == "Length")
        {
            var endStream = text.IndexOf("endstream", text.IndexOf("7 0 obj", StringComparison.Ordinal), StringComparison.Ordinal);
            text = text[..endStream] + "endstreaX" + text[(endStream + "endstream".Length)..];
        }

        var file = Encoding.Latin1.GetBytes(text);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        var unreadable = whole.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.XRefSectionUnreadable).Which;
        var guarded = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.XRefSectionUnreadable).Which;

        if (asReadWhole)
        {
            guarded.Message.Should().Be(unreadable.Message);
        }
        else
        {
            guarded.Message.Should().Contain(message);
        }

        document.WasRepaired.Should().BeTrue();
        document.Reader.Structure.Sections.Should().NotContain(section => section.CutByLimit);
        document.GetObject(new PdfObjectId(1)).AsDictionary().IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Theory]
    [InlineData("/Type /XRef /Size 9 0 R /W [1 4 2] /Index 5 0 R", "[0 8]", "/Index is the reference 5 0 R")]
    [InlineData("/Type /XRef /W [1 4 2] /Index 5 0 R", "[0 8]", "/Index is the reference 5 0 R")]
    [InlineData("/Type /XRef /Size 8 /W [0 0 5 0 R]", "7", "/W holds the reference 5 0 R")]
    [InlineData("/Type /XRef /Size 8 /W [1 5 0 R 2] /Index [0 9 0 R]", "4", "/W holds the reference 5 0 R")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [5 0 R 8]", "0", "/Index holds the reference 5 0 R")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [5 0 R 0]", "0", "/Index holds the reference 5 0 R")]
    [InlineData("/Type /XRef /Size 8 /W [1 4 2] /Index [2147483647 5 0 R]", "1", "/Index holds the reference 5 0 R")]
    public void A_section_a_value_s_cut_keeps_from_being_read_is_the_guard_s_where_nothing_read_says_it_is_wrong(
        string entries, string five, string named)
    {
        // Stream 7's /W, a /W element, its /Index or an /Index element names object 5, which MaxObjectLength cuts, and what
        // the rest says is right for some value of it: a /Size no section places beside an /Index, which the rows are read
        // without; no /Size beside an /Index; widths of 0 beside the one cut; a count that numbers objects; a second value
        // cut, object 9, after the first. The section is the guard's, named by the first value it cut (#263).
        var file = ChainFiles.UnderAnUpdate(
            entries + " /Length {length}",
            five + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: entries.Contains("[0 9 0 R]", StringComparison.Ordinal)
                ? new Dictionary<int, string> { [9] = "8" + new string(' ', 1100) }
                : null);

        using var document = new PdfReader(ObjectGuard).Open(file);
        var section = document.Reader.Structure.Sections[^1];

        section.CutByLimit.Should().BeTrue();
        section.Fault.Should().Contain(named);
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData("/W [1 4] /Size 8 /Filter 5 0 R")]
    [InlineData("/W 5 0 R /Size 8 /Filter 9 0 R")]
    public void A_place_a_section_may_have_moved_to_that_a_value_past_a_guard_s_cut_makes_unreadable_is_dropped(string entries)
    {
        // The /Prev lands 21 bytes into object 6, a stream whose /Filter, or /W, names object 5, which MaxObjectLength cuts,
        // beside a /W that gives no three widths, or a /Filter that names object 9, which nothing places: no section,
        // whatever the guard hid, as read whole. It was taken for the section the guard cut, and stream 7, the section, was
        // lost (#263).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            (entries.StartsWith("/W 5", StringComparison.Ordinal) ? "[1 4 2]" : "/FlateDecode") + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< " + entries + " /Length 3 >>\nstream\nabc\nendstream");
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var six = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {six + 21} "), StringComparison.Ordinal));

        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Message).Should().Equal(whole.Diagnostics.Select(entry => entry.Message));
        document.Reader.Structure.Sections[^1].Offset.Should().Be(stream);
        document.GetObject(new PdfObjectId(1)).AsDictionary().IsOfType(PdfName.Catalog).Should().BeTrue();
    }

    [Theory]
    [InlineData("<< /Type /Font /W 5 0 R /Size 8 /Length 56 >>\nstream\n{data}\nendstream", "[1 4 2]")]
    [InlineData("<< /Type /Font /W [1 4 2] /Size 8 /Length 5 0 R >>\nstream\nabc\nendstreaX", "3")]
    [InlineData("<< /Type /Xref /W [1 5 0 R 2] /Size 8 /Length 56 >>\nstream\n{data}\nendstream", "4")]
    public void A_stream_whose_value_a_guard_cut_where_the_chain_names_a_section_is_the_section_the_guard_cut_whatever_its_type(
        string six, string five)
    {
        // The /Prev names object 6 exactly, a stream that declares /Type /Font, or misspells XRef, whose /W, a /W element, or
        // whose /Length where no endstream ends its data before object 8, names object 5, which MaxObjectLength cuts. Where
        // the chain names it, a stream with a /W is read as the section whole, whatever its type: the value hides whether its
        // rows are, and the section is the guard's. It was taken for no section, the section looked for nearby, and a stream
        // found there — an older revision's — read in its place (#263).
        six = six.Replace("{data}", new string('0', 56), StringComparison.Ordinal);
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            five == "3" ? new string(' ', 1100) + five : five + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: six,
            placedToo: new Dictionary<int, string> { [8] = "(eight)" });
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {sixAt} "), StringComparison.Ordinal));

        using var document = new PdfReader(ObjectGuard).Open(file);

        var section = document.Reader.Structure.Sections[^1];
        section.Offset.Should().Be(sixAt);
        section.CutByLimit.Should().BeTrue();
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData("<< /Type /Font /W 5 0 R /Size 8 /Length 3 >>\nstream\nabc\nendstream", "[1 4 2]", "/Prev", "holds at most 3 of the 8 rows", true)]
    [InlineData("<< /Type /XRef /W 5 0 R /Size 8 /Length 3 /Info 8 0 R /ID [<01> <02>] >>\nstream\nabc\nendstream", "[1 4 2]", "/Prev", "holds at most 3 of the 8 rows", true)]
    [InlineData("<< /Type /XRef /W 5 0 R /Size 8 /Length 3 >>\nstream\nabc\nendstream", "[1 4 2]", "/Prev+2", "holds at most 3 of the 8 rows", true)]
    [InlineData("<< /Type /XRef /W 5 0 R /Size 8 /Length 3 >>\nstream\nabc\nendstream", "[1 4 2]", "/XRefStm", "holds at most 3 of the 8 rows", true)]
    [InlineData("<< /Type /Xref /W [1 5 0 R 2] /Size 8 /Length 3 >>\nstream\nabc\nendstream", "4", "/Prev", "holds at most 1 of the 8 rows", true)]
    [InlineData("<< /Type /XRef /W [1 4 2] /Index [5 0 R 8] /Length 3 >>\nstream\nabc\nendstream", "0", "/Prev", "its data, 3 bytes decoded, holds at most 0 of the 8 rows", false)]
    [InlineData("<< /Type /XRef /W [1 4 2] /Index [5 0 R 1] /Length 1 >>\nstream\na\nendstream", "0", "/Prev", "its data, 1 byte decoded, holds at most 0 of the 1 row its", false)]
    [InlineData("<< /Type /XRef /W [1 4 2] /Index [5 0 R 1 9 5 0 R] /Length 3 >>\nstream\nabc\nendstream", "0", "/Prev", "holds at most 0 of the 1 or more rows", false)]
    [InlineData("<< /Type /XRef /W [1 4 2] /Index [5 0 R 2147483648] /Length 56 >>\nstream\n{56}\nendstream", "0", "/Prev", "holds at most 8 of the 2147483648 rows", true)]
    [InlineData("<< /Type /XRef /W [1 9223372036854775807 5 0 R] /Size 8 /Length 56 >>\nstream\n{56}\nendstream", "0", "/Prev", "holds at most 0 of the 8 rows", false)]
    [InlineData("<< /Type /XRef /W [4611686018427387904 4611686018427387904 5 0 R] /Size 8 /Length 56 >>\nstream\n{56}\nendstream", "0", "/Prev", "holds at most 0 of the 8 rows", false)]
    [InlineData("<< /Type /XRef /W 5 0 R /Size 8 /Filter /FlateDecode /Length {length} >>\nstream\n{flate}\nendstream", "[1 4 2]", "/Prev", "its data, 5 bytes decoded, holds at most 5 of the 8 rows", true)]
    [InlineData("<< /Type /XRef /W 5 0 R /Size 8 /Filter [/FlateDecode] /DecodeParms [<< /Predictor 1 >>] /Length {length} >>\nstream\n{flate}\nendstream", "[1 4 2]", "/Prev", "its data, 5 bytes decoded, holds at most 5 of the 8 rows", true)]
    [InlineData("<< /Type /XRef /W 5 0 R /Size 8 /Filter /FlateDecode /DecodeParms << /Predictor 1 >> /Length {length} >>\nstream\n{flate}\nendstream", "[1 4 2]", "/Prev", "its data, 5 bytes decoded, holds at most 5 of the 8 rows", true)]
    public void A_section_whose_data_holds_fewer_rows_than_it_declares_whatever_a_value_a_guard_cut_holds_is_the_file_s_to_lack(
        string six, string five, string naming, string fault, bool hidesRows)
    {
        // As above, object 6's data, whose length it gives, holds fewer rows than its /Size or the /Index counts read declare,
        // however few bytes the widths read and the one cut give a row — a width past what data holds counted as such —:
        // read whole, it lacks rows, the file's, its trailer merged, the chain going on, and the index rebuilt. It was taken
        // for the guard's: the chain ended, nothing was rebuilt and the catalog was lost (#263); then for a section that
        // cannot be read, whose trailer was lost, and which, where the chain names a place a few bytes off, was passed over
        // for an older revision's stream nearby. Named by /XRefStm it is read as named. Filters written direct are a name or
        // an array of names, beside parameters written as a dictionary, or an array of them, that holds no reference. The
        // 56 bytes of data are eight rows each refused — placing its object in object stream 0, which is no object number —,
        // which leave their objects to a rebuild to find, as the reader once left the rows of a reserved type written there,
        // which it now reads as the null object (#221).
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(new byte[5]);
        }

        var flate = output.ToArray();
        six = six
            .Replace("{flate}", Encoding.Latin1.GetString(flate), StringComparison.Ordinal)
            .Replace("{length}", Invariant($"{flate.Length}"), StringComparison.Ordinal)
            .Replace("{56}", string.Concat(Enumerable.Repeat("\u0002\0\0\0\0\0\0", 8)), StringComparison.Ordinal);
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            five + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: six,
            placedToo: new Dictionary<int, string> { [8] = "(eight)" });
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var named = naming switch
        {
            "/Prev+2" => Invariant($"/Prev {sixAt + 2} "),
            "/XRefStm" => Invariant($"/XRefStm {sixAt} "),
            _ => Invariant($"/Prev {sixAt} "),
        };
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), named, StringComparison.Ordinal));
        string[] wholeCodes;
        string[] wholeRules;
        string[] wholeKeys;

        using (var whole = new PdfReader().Open(file))
        {
            whole.WasRepaired.Should().BeTrue();
            whole.Reader.Structure.Sections[^1].Incomplete.Should().BeTrue();
            wholeCodes = [.. whole.Diagnostics.Select(entry => entry.Code.Value)];
            wholeRules = [.. new PdfValidator().Validate(whole).Findings.Select(finding => finding.RuleId.Value).Distinct().Order()];
            wholeKeys = [.. whole.Trailer.Keys.Select(key => key.Value).Order()];
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        var section = document.Reader.Structure.Sections[^1];
        section.Offset.Should().Be(sixAt);
        section.State.Should().Be(naming == "/Prev+2" ? XRefSectionState.Relocated : XRefSectionState.Read);
        section.CutByLimit.Should().Be(hidesRows);
        section.Incomplete.Should().BeTrue();
        section.Fault.Should().Contain(fault);

        // Rows the data may hold, read with the cut value, were not read, and none was kept, which the report says, where it
        // said the rows the stream holds were kept; data that holds none keeps none, which it does not say it kept (#210). An
        // /Index that holds a reference, which ISO 32000-1 makes direct, leaves the numbers the stream lost unknown: every
        // number is refused to the older sections' rows, and the report, made once they are, says every object no section read
        // before it indexes is looked for by rebuilding the index, where it said only those it lacks, or numbers, were (#210).
        const string Every = "every object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows.";
        var every = six.Contains("/Index [5 0 R", StringComparison.Ordinal);
        document.Diagnostics.Single(entry => entry.Code == PdfDiagnosticCode.XRefSectionUnreadable).Message.Should().EndWith(hidesRows
            ? "; the rows its data may hold were not read, a value they are read with having been cut by one of the reader's limits, and " +
                (every ? Every : "the objects it numbers are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows.")
            : "; " + (every ? Every : "the objects whose rows it lacks are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows."));
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(1)).AsDictionary().Required().IsOfType(PdfName.Catalog).Should().BeTrue();
        document.Trailer.Keys.Select(key => key.Value).Order().Should().Equal(wholeKeys);

        // The guard is reached once the chain is read. Rows the data may hold, which the guard hid, are said unchecked, and
        // the highest number the chain uses, which they may raise, is not judged.
        document.Diagnostics.Select(entry => entry.Code).Should().Contain(PdfDiagnosticCode.LimitObject);
        document.Diagnostics.Select(entry => entry.Code.Value).Where(code => code != PdfDiagnosticCodes.LimitObject).Should().Equal(wholeCodes);
        new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId.Value).Distinct().Order().Should().Equal(
            hidesRows
                ? [.. wholeRules.Where(rule => rule != PdfValidationRuleIds.FileSizeWrong).Append(PdfValidationRuleIds.XRefCheckedInPart).Order()]
                : wholeRules);
    }

    [Theory]
    [InlineData("/W 5 0 R /Size 8", "[1 4 2]", "/FlateDecode")]
    [InlineData("/W 5 0 R /Size 8", "[1 4 2]", "/Foo")]
    [InlineData("/W 5 0 R /Size 0", "[1 4 2]", "/FlateDecode")]
    [InlineData("/W [1 4 2] /Index [5 0 R 8]", "0", "/FlateDecode")]
    [InlineData("/W [1 4 2] /Size 5 0 R", "8", "/Foo")]
    [InlineData("/W [1 4 2] /Size 5 0 R", "8", "/FlateDecode")]
    [InlineData("/W [1 4 2] /Index 5 0 R", "[0 8]", "/Foo")]
    public void A_section_whose_filters_decode_nothing_of_its_data_whatever_a_value_a_guard_cut_holds_cannot_be_read_as_read_whole(
        string values, string five, string filter)
    {
        // As above, object 6's /W, its /Size, its /Index, or the first number of its /Index, names object 5, which
        // MaxObjectLength cuts, and its data, xxxxxxx, is what its filter decodes nothing of. The data holds no row whatever
        // the cut value holds, as a whole read finds: the stream cannot be read, the file's fault, under the guard as read
        // whole. The encoded bytes were taken for the data decoded, which held at most one row of the eight the stream
        // declares, and the section was the guard's, its rows said left unread — or, declaring none, it was the guard's,
        // whatever its data —; and where the guard cut its /Size or its whole /Index, the section was the guard's before its
        // data was looked at, the file's fault blamed on the guard (#221, #263).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            five + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< /Type /XRef " + values + " /Filter " + filter + " /Length 7 >>\nstream\nxxxxxxx\nendstream",
            placedToo: new Dictionary<int, string> { [8] = "(eight)" });
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {sixAt} "), StringComparison.Ordinal));
        string[] wholeCodes;

        using (var whole = new PdfReader().Open(file))
        {
            var read = whole.Reader.Structure.Sections[^1];
            read.State.Should().Be(XRefSectionState.Malformed);
            read.Fault.Should().Be("its data could not be decoded");
            wholeCodes = [.. whole.Diagnostics.Select(entry => entry.Code.Value)];
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        var section = document.Reader.Structure.Sections[^1];
        section.Offset.Should().Be(sixAt);
        section.State.Should().Be(XRefSectionState.Malformed);
        section.CutByLimit.Should().BeFalse();
        section.Fault.Should().Be("its data could not be decoded");
        section.UndecodedReports.Should().BeNull(
            "what decoding its data reported stands beside a section the chain names, and no mark is kept to drop it");

        // The guard is reached once, where the rebuild the file's fault asks for loads object 5, past what a whole read
        // reports: the section's reading reports no limit of its own.
        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal([.. wholeCodes, PdfDiagnosticCodes.LimitObject]);
        document.GetObject(new PdfObjectId(8)).Should().BeOfType<PdfString>().Which.ToText().Should().Be("eight");
    }

    [Fact]
    public void A_section_whose_value_a_guard_cut_counts_the_rows_its_data_holds_as_read_whole_a_lone_last_hex_digit_completed()
    {
        // As above, object 6's /Index gives its first number as the reference 5 0 R, which MaxObjectLength cuts, and declares
        // eight rows of seven bytes, in ASCIIHex data of 111 digits that no > ends. A whole read completes the last digit
        // with a 0, as one before the marker is: the data decodes to 56 bytes, which hold the eight rows, and the section is
        // read. Judged whatever the cut value holds, the data is decoded as the whole read decodes it, its end the file's: it
        // holds the rows the section declares, and the section is the guard's, the cut value hiding whether its rows are, the
        // guard reached once the chain is read (#221, #263). Decoded as data whose end a guard hides, the lone digit dropped,
        // it would hold 55 bytes, seven rows, and the section would be taken for one that lacks a row.
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "0" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< /Type /XRef /W [1 4 2] /Index [5 0 R 8] /Filter /ASCIIHexDecode /Length 111 >>\nstream\n" + new string('0', 111) + "\nendstream",
            placedToo: new Dictionary<int, string> { [8] = "(eight)" });
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {sixAt} "), StringComparison.Ordinal));

        using (var whole = new PdfReader().Open(file))
        {
            whole.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(read =>
                read.Offset == sixAt && read.State == XRefSectionState.Read && !read.Incomplete && read.Fault == null);
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.FilterFailed, PdfDiagnosticCode.XRefRebuilt);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(section =>
            section.Offset == sixAt && section.State == XRefSectionState.Malformed && section.CutByLimit &&
            section.Fault == "its /Index holds the reference 5 0 R, which one of the reader's limits cut");
        document.Diagnostics.Select(entry => (entry.Code, entry.Position)).Should().Equal(
            (PdfDiagnosticCode.FilterFailed, text.IndexOf("stream\n", sixAt, StringComparison.Ordinal) + 7),
            (PdfDiagnosticCode.LimitObject, text.IndexOf("\n5 0 obj", StringComparison.Ordinal) + 1));
        document.Diagnostics[0].Message.Should().Be(
            "An ASCIIHex stream ends without its > end marker, after a digit without its pair; it was completed with a 0 as a last one is, and data may have been lost.");
    }

    [Theory]
    [InlineData("/W [1 4 2] /Size 5 0 R", "8", "its /Size is the reference 5 0 R, which one of the reader's limits cut")]
    [InlineData("/W [1 4 2] /Index 5 0 R", "[0 8]", "its /Index is the reference 5 0 R, which one of the reader's limits cut")]
    public void A_section_whose_length_waits_for_the_chain_is_the_guard_s_where_the_guard_cut_its_size_or_index_whatever_its_filters_decode(
        string values, string five, string fault)
    {
        // As in the theory before the test above, but object 6's /Length is the reference 2 0 R, which only stream 7 places,
        // the /Prev naming object 6 in its stead: the length waits for the chain, and the data, taken up to its endstream,
        // is not data whose extent the file gives. Read whole, the stream cannot be read, its filter decoding nothing of its
        // data, the file's fault. Under the guard, which cut its /Size or its whole /Index, whether its filters decode
        // anything of data whose extent is not the file's is not judged: the section is the guard's, the cut value hiding
        // whether its rows are, and the guard is reached once the chain is read (#221, #263).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            five + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< /Type /XRef " + values + " /Filter /Foo /Length 2 0 R >>\nstream\nxxxxxxx\nendstream");
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {sixAt} "), StringComparison.Ordinal));

        using (var whole = new PdfReader().Open(file))
        {
            whole.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(read =>
                read.Offset == sixAt && read.State == XRefSectionState.Malformed && !read.CutByLimit && read.Fault == "its data could not be decoded");
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(
                PdfDiagnosticCode.FilterUnsupported, PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.StreamLengthInvalid);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(section =>
            section.Offset == sixAt && section.State == XRefSectionState.Malformed && section.CutByLimit && section.Fault == fault);
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData("/W 5 0 R /Size 8", "[1 4 2]", "/Foo")]
    [InlineData("/W 5 0 R /Size 8", "[1 4 2]", "/FlateDecode")]
    [InlineData("/W [1 5 0 R 2] /Size 8", "4", "/Foo")]
    [InlineData("/W [1 5 0 R 2] /Size 8", "4", "/FlateDecode")]
    [InlineData("/W [1 4 2] /Size 5 0 R", "8", "/Foo")]
    [InlineData("/W [1 4 2] /Size 5 0 R", "8", "/FlateDecode")]
    [InlineData("/W [1 4 2] /Index 5 0 R", "[0 8]", "/Foo")]
    [InlineData("/W [1 4 2] /Index 5 0 R", "[0 8]", "/FlateDecode")]
    [InlineData("/W [1 4 2] /Size 8", "8", "/Foo")]
    public void A_stream_of_no_type_the_search_near_an_offset_drops_leaves_nothing_its_decoding_reported_whatever_value_of_it_a_guard_cut(
        string values, string five, string filter)
    {
        // As above, but object 6 gives no /Type, and the newer table's /Prev names a place 2 bytes into its header: the search
        // near that place tries object 6, which gives only a /W and cannot be read, its filter decoding nothing of its data,
        // drops it, a place that declares no section, and takes stream 7, found moved. Object 6's /W, an element of its /W,
        // its /Size or its whole /Index names object 5, which MaxObjectLength cuts — or none does. What decoding object 6's
        // data reported goes with the place, under the guard as read whole. Where the guard cut a value, the data is decoded
        // beside it, to tell whether its filters decode anything of it, and what that decoding reported stood, though the
        // place was dropped and a whole read reports nothing of it (#221, #263).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            five + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< " + values + " /Filter " + filter + " /Length 7 >>\nstream\nxxxxxxx\nendstream");
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {sixAt + 2} "), StringComparison.Ordinal));

        using (var whole = new PdfReader().Open(file))
        {
            whole.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(read =>
                read.NamedBy == "/Prev" && read.State == XRefSectionState.Relocated && read.Offset == stream);
            whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(section =>
            section.NamedBy == "/Prev" && section.State == XRefSectionState.Relocated && section.Offset == stream);
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted);
    }

    [Theory]
    [InlineData("/Type /XRef ", "/Size", true)]
    [InlineData("/Type /XRef ", "/W", false)]
    [InlineData("/Type /XRef ", "/Index", true)]
    [InlineData("", "/Size", false)]
    [InlineData("", "/W", false)]
    [InlineData("", "/Index", false)]
    public void What_decoding_a_stream_beside_a_value_a_guard_cut_meets_is_reported_where_the_whole_read_reports_it_whatever_the_look_at_the_prev_s_place_decoded(
        string type, string cut, bool rebuilt)
    {
        // The newest table names object 4 through /Prev, and through /XRefStm a place beside it, whose search comes to object
        // 4 and asks whether the /Prev keeps its place there. Object 4, a stream of /Type /XRef or of no type whose filter
        // decodes nothing of its data, writes its /Size, its /W or its /Index as the reference 9 0 R, which MaxObjectLength
        // cuts. The look decodes nothing of a stream of /Type /XRef, which keeps the /Prev's place whatever its data holds,
        // and drops what decoding any other met; so does the search, which tries such a stream next and drops it. What the
        // decoding met is reported where the whole read reports it: by the /Prev's own reading of object 4. The look, and
        // the search, reported it before the /XRefStm's own report, under the guard alone (#156, #221). A stream of /Type
        // /XRef that cannot be read, numbering its rows with a /Size, or an /Index the reference 9 0 R holds, refuses every
        // number to the oldest table's rows, the catalog's among them: the index is rebuilt at opening, and the rebuild,
        // loading every object it finds, reaches the guard at object 9 before it reports object 7 defined twice.
        var (file, _, _, _) = HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, filter: "/Foo", cut: cut);
        string[] codes = type.Length > 0
            ? [PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.FilterUnsupported, PdfDiagnosticCodes.XRefSectionUnreadable]
            : [PdfDiagnosticCodes.XRefOffsetAdjusted, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.FilterUnsupported, PdfDiagnosticCodes.XRefOffsetAdjusted];

        using (var whole = new PdfReader().Open(file))
        {
            whole.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(
                rebuilt ? [.. codes, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined] : codes);
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(
            rebuilt ? [.. codes, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.LimitObject, PdfDiagnosticCodes.ObjectRedefined] : codes);
    }

    [Theory]
    [InlineData("", "/Foo", "/W", 50, new[] { PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.XRefOffsetAdjusted, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.FilterUnsupported, PdfDiagnosticCodes.XRefOffsetAdjusted })]
    [InlineData("/Type /XRef ", "/Foo", "/W", 50, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.FilterUnsupported, PdfDiagnosticCodes.XRefSectionUnreadable })]
    [InlineData("", "/Foo", null, 50, new[] { PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.XRefOffsetAdjusted, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.FilterUnsupported, PdfDiagnosticCodes.XRefOffsetAdjusted })]
    [InlineData("/Type /XRef ", "/Foo", null, 50, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.FilterUnsupported, PdfDiagnosticCodes.XRefSectionUnreadable })]
    [InlineData("", "", null, 50, new[] { PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.XRefHybridStreamLost })]
    [InlineData("/Type /XRef ", "", null, 50, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitStreamLength })]
    [InlineData("", "", null, 5, new[] { PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    [InlineData("/Type /XRef ", "", null, 5, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    public void A_guard_reached_decoding_a_stream_a_prev_names_is_reported_once_whatever_the_look_at_the_prev_s_place_drops(
        string type, string filter, string? cut, int maxStreamLength, string[] codes)
    {
        // As above, object 4, a stream of /Type /XRef or of no type, its /W written direct or as the reference 9 0 R, which
        // MaxObjectLength cuts, and its data, 107 bytes its filter decodes nothing of or that no filter encodes, past what
        // MaxStreamLength at 50 or 5 bytes reads. The cut of the data is reported once for the stream, where the data is first
        // read: by the look at the /Prev's place, which decodes a stream of no type, beside a cut value or not, and drops the
        // rest of what that decoding met, the guard standing, or by the /Prev's own reading of a stream of /Type /XRef, which
        // the look does not decode. Dropped with the rest, the guard's report was made by no later reading, the cut known.
        // Under MaxStreamLength at 5 bytes, the cut leaves no whole row, the chain ends at the stream, and the catalog, which
        // only the oldest table indexes, is found by rebuilding the index as the document opens: the guard unreported, the
        // rebuild was laid on the file. Read again once the document is open, the data is cut where it was, and the guard is
        // not reported twice (#221, #263).
        var (file, _, _, _) = HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 100, filter: filter, cut: cut);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxStreamLength = maxStreamLength } }).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(codes);
        document.GetObject(new PdfObjectId(4)).AsStream().Required().GetRawBytes().Length.Should().Be(maxStreamLength);
        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.LimitStreamLength).Should().Be(1);
    }

    [Theory]
    [InlineData("", PdfDiagnosticCodes.LimitDecodedStream, new[] { PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.XRefHybridStreamLost })]
    [InlineData("/Type /Foo ", PdfDiagnosticCodes.LimitDecodedStream, new[] { PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.XRefHybridStreamLost })]
    [InlineData("/Type /XRef ", PdfDiagnosticCodes.LimitDecodedStream, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitDecodedStream })]
    [InlineData("", PdfDiagnosticCodes.LimitFilterChain, new[] { PdfDiagnosticCodes.LimitFilterChain, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    [InlineData("/Type /Foo ", PdfDiagnosticCodes.LimitFilterChain, new[] { PdfDiagnosticCodes.LimitFilterChain, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    [InlineData("/Type /XRef ", PdfDiagnosticCodes.LimitFilterChain, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitFilterChain, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    public void A_guard_reached_decoding_the_data_of_a_stream_a_prev_names_is_reported_once_where_the_data_is_first_decoded(
        string type, string guard, string[] codes)
    {
        // As above, object 4, a stream of /Type /XRef, of no type or of another type, every value of it read, and its data
        // its row and 4,000 dashes Flate-encoded, which decode past what MaxDecodedStreamLength at 1,000 bytes decodes, or
        // its row and 100 dashes ASCIIHex-encoded twice, under two /ASCIIHexDecode filters, one more than
        // MaxFilterChainLength at 1 lets run. A stream of another type that gives a /W reads as the section at the place
        // the /Prev names, as one of no type does. The guard decoding the data reaches is reported once for the stream,
        // where the data is first decoded: by the look at the /Prev's place, which decodes a stream of no type or of another
        // type and drops the rest of what that decoding met, the guard standing, ahead of the /XRefStm's own report; or by
        // the /Prev's own reading of a stream of /Type /XRef, which the look does not decode. Dropped with the rest, the
        // guard was reported by the /Prev's reading, after the /XRefStm's report. Where the second filter is not run, the
        // stream's rows are taken as a guard's cut, the chain ends at the stream, and the catalog, which only the oldest
        // table indexes, is found by rebuilding the index as the document opens. Decoded again once the document is open,
        // the data stops where it did, and the guard is not reported twice (#221, #263).
        var flate = guard == PdfDiagnosticCodes.LimitDecodedStream;
        var (file, _, _, _) = flate
            ? HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 4000, filter: "/FlateDecode", deflated: true)
            : HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 100, filter: "[/ASCIIHexDecode /ASCIIHexDecode]", hexed: 2);
        var limits = flate
            ? PdfReaderLimits.Default with { MaxDecodedStreamLength = 1000 }
            : PdfReaderLimits.Default with { MaxFilterChainLength = 1 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(codes);
        document.GetObject(new PdfObjectId(4)).AsStream().Required().Decode().Length.Should().Be(flate ? 1000 : 215);
        document.Diagnostics.Count(entry => entry.Code.Value == guard).Should().Be(1);
    }

    [Theory]
    [InlineData("", PdfDiagnosticCodes.LimitDecodedStream, new[] { PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.XRefHybridStreamLost })]
    [InlineData("/Type /XRef ", PdfDiagnosticCodes.LimitDecodedStream, new[] { PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitDecodedStream })]
    [InlineData("", PdfDiagnosticCodes.LimitStreamLength, new[] { PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.LimitStreamLength, PdfDiagnosticCodes.XRefHybridStreamLost })]
    [InlineData("", PdfDiagnosticCodes.LimitFilterChain, new[] { PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.LimitFilterChain, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    public void A_guard_the_look_at_a_prev_s_place_reaches_is_reported_after_what_reading_a_nearer_place_the_search_dropped_reported(
        string type, string guard, string[] codes)
    {
        // As above, object 4, a stream of /Type /XRef or of no type, every value of it read, its data past what
        // MaxDecodedStreamLength at 1,000 bytes decodes, past what MaxStreamLength at 50 bytes reads, or under one filter
        // more than MaxFilterChainLength at 1 lets run. Object 8 is now a stream that gives no /Type, a /W, the key /A twice
        // and a filter the library does not know: the nearest place to what the /XRefStm names, which the search tries
        // first and drops, an object that only gives a /W and cannot be read, what reading its dictionary reported standing.
        // The search then comes to object 4, and the guard the look at the /Prev's place reaches decoding a stream of no type
        // is reported there, after the repeated key, which stands, and ahead of the /XRefStm's own report; a stream of
        // /Type /XRef the look does not decode, and its guard is reported by the /Prev's own reading, after that report
        // (#156, #221).
        var (file, _, _, _) = guard switch
        {
            PdfDiagnosticCodes.LimitDecodedStream => HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 4000, filter: "/FlateDecode", deflated: true, eightAStream: true),
            PdfDiagnosticCodes.LimitStreamLength => HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 100, eightAStream: true),
            _ => HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 100, filter: "[/ASCIIHexDecode /ASCIIHexDecode]", hexed: 2, eightAStream: true),
        };
        var limits = guard switch
        {
            PdfDiagnosticCodes.LimitDecodedStream => PdfReaderLimits.Default with { MaxDecodedStreamLength = 1000 },
            PdfDiagnosticCodes.LimitStreamLength => PdfReaderLimits.Default with { MaxStreamLength = 50 },
            _ => PdfReaderLimits.Default with { MaxFilterChainLength = 1 },
        };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(codes);
        document.Diagnostics.Count(entry => entry.Code.Value == guard).Should().Be(1);
    }

    [Theory]
    [InlineData("", PdfDiagnosticCodes.LimitDecodedStream, "/W", 3, new[] { PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.LimitObject })]
    [InlineData("/Type /XRef ", PdfDiagnosticCodes.LimitDecodedStream, "/W", 2, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.LimitObject, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    [InlineData("", PdfDiagnosticCodes.LimitFilterChain, "/Size", 3, new[] { PdfDiagnosticCodes.LimitFilterChain, PdfDiagnosticCodes.LimitObject })]
    [InlineData("/Type /XRef ", PdfDiagnosticCodes.LimitFilterChain, "/Size", 2, new[] { PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitFilterChain, PdfDiagnosticCodes.LimitObject, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined })]
    public void A_guard_reached_decoding_the_data_of_a_stream_a_prev_names_beside_a_value_a_guard_cut_is_reported_where_the_data_is_first_decoded_and_counted_at_each_decoding(
        string type, string guard, string cut, int reached, string[] codes)
    {
        // As above, but object 4's /W or /Size is written as the reference 9 0 R, which MaxObjectLength cuts. Beside the
        // cut value, the data is decoded to tell whether its filters decode anything of it, and the guard that decoding
        // reaches is reported where the data is first decoded: by the look at the /Prev's place for a stream of no type,
        // the rest of what the look met dropped and the guard standing, met again by the /Prev's own reading — the place is
        // the guard's, and the naming with it —; or by the /Prev's own reading of a stream of /Type /XRef, which the look
        // does not decode, after the /XRefStm's report. Each decoding that meets the guard counts it reached, beside the
        // cut of object 9: three guards reached for a stream of no type, two for one of /Type /XRef. Dropped with the rest,
        // the guard was reported by the /Prev's reading in the same place, nothing reported between, but the look's meeting
        // of it went uncounted (#221, #263).
        var flate = guard == PdfDiagnosticCodes.LimitDecodedStream;
        var (file, _, _, _) = flate
            ? HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 4000, filter: "/FlateDecode", cut: cut, deflated: true)
            : HybridFiles.PrevNamingAStreamBesideTheOldestTable(type, padding: 100, filter: "[/ASCIIHexDecode /ASCIIHexDecode]", cut: cut, hexed: 2);
        var limits = flate
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxDecodedStreamLength = 1000 }
            : PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxFilterChainLength = 1 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(codes);
        document.Diagnostics.LimitsReached.Should().Be(reached);
    }

    [Theory]
    [InlineData(PdfDiagnosticCodes.LimitDecodedStream, "/W")]
    [InlineData(PdfDiagnosticCodes.LimitFilterChain, "/Size")]
    public void A_guard_the_look_at_a_prev_s_place_reaches_beside_a_value_a_guard_cut_stands_ahead_of_what_the_prev_s_own_reading_reports_before_it_decodes(
        string guard, string cut)
    {
        // As above, object 4, a stream of no type, its /W or its /Size written as the reference 9 0 R, which MaxObjectLength
        // cuts, and its data past what MaxDecodedStreamLength at 1,000 bytes decodes, or under one filter more than
        // MaxFilterChainLength at 1 lets run; its dictionary gives the key /Q twice. The look at the /Prev's place drops what
        // reading the dictionary reported, and keeps the guard its decoding beside the cut reached. The /Prev's own reading
        // reports the repeated key before it decodes beside the cut, meeting the guard again: the look's guard stands ahead
        // of it, reported where the data is first decoded, and each decoding counts it reached, three guards in all with the
        // cut of object 9. Dropped with the rest, the guard came after the repeated key, reported by the /Prev's reading, and
        // the look's meeting of it went uncounted (#221, #263).
        var flate = guard == PdfDiagnosticCodes.LimitDecodedStream;
        var (file, _, _, _) = flate
            ? HybridFiles.PrevNamingAStreamBesideTheOldestTable("/Q 1 /Q 2 ", padding: 4000, filter: "/FlateDecode", cut: cut, deflated: true)
            : HybridFiles.PrevNamingAStreamBesideTheOldestTable("/Q 1 /Q 2 ", padding: 100, filter: "[/ASCIIHexDecode /ASCIIHexDecode]", cut: cut, hexed: 2);
        var limits = flate
            ? PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxDecodedStreamLength = 1000 }
            : PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxFilterChainLength = 1 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.Create(guard), PdfDiagnosticCode.SyntaxKeyRepeated, PdfDiagnosticCode.LimitObject);
        document.Diagnostics.LimitsReached.Should().Be(3);
    }

    [Theory]
    [InlineData("/Size")]
    [InlineData(null)]
    public void A_guard_reached_again_decoding_a_stream_a_prev_names_counts_no_entry_left_out_where_the_diagnostics_have_room(string? cut)
    {
        // As above, object 4, a stream of no type, its /Size written direct or as the reference 9 0 R, which MaxObjectLength
        // cuts, and its data Flate-encoded: it decodes to its row and 4,000 dashes, past what MaxDecodedStreamLength at 1,000
        // bytes decodes, and its second filter, /Foo, is one the library does not know, so that its filters decode nothing of
        // it. The look at the /Prev's place decodes the data and keeps the guard it reached; the search near the /XRefStm's
        // offset tries object 4 next and decodes the data again, meeting the guard again, whose report the document holds,
        // and drops the place, an object that only gives a /W and cannot be read. The guard met again is counted reached, and
        // nothing was left out. Taken for a report the capacity dropped, it was counted as an entry left out, with room to
        // spare, once the place was dropped (#144, #221).
        var (file, _, _, _) = HybridFiles.PrevNamingAStreamBesideTheOldestTable(string.Empty, padding: 4000, filter: "[/FlateDecode /Foo]", cut: cut, deflated: true);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxDecodedStreamLength = 1000 } }).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.LimitDecodedStream,
            PdfDiagnosticCode.XRefOffsetAdjusted,
            PdfDiagnosticCode.XRefHybridStreamLost,
            PdfDiagnosticCode.FilterUnsupported,
            PdfDiagnosticCode.XRefOffsetAdjusted);
        document.Diagnostics.SuppressedCount.Should().Be(0);
    }

    [Theory]
    [InlineData(8, 0, 0, 0, new[] { PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.XRefOffsetAdjusted, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.FilterFailed, PdfDiagnosticCodes.FilterFailed, PdfDiagnosticCodes.FilterUnsupported, PdfDiagnosticCodes.XRefOffsetAdjusted })]
    [InlineData(2, 0, 6, 4, new[] { PdfDiagnosticCodes.LimitDecodedStream, PdfDiagnosticCodes.XRefOffsetAdjusted })]
    [InlineData(1, 0, 8, 4, new[] { PdfDiagnosticCodes.XRefOffsetAdjusted })]
    [InlineData(4, 3, 8, 4, new[] { PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.SyntaxKeyRepeated, PdfDiagnosticCodes.XRefOffsetAdjusted })]
    public void A_guard_a_decoding_meets_again_is_counted_left_out_where_its_document_never_held_its_report_or_that_decoding_made_as_many_reports_as_the_capacity_before_it(
        int capacity, int sizeGivenAgain, int leftOut, int leftOutByEachDecoding, string[] codes)
    {
        // Object 4, a stream of no type whose data decodes past what MaxDecodedStreamLength at 1,000 bytes decodes, and
        // whose last filter, /Foo, is one the library does not know, is decoded three times as the document opens: by the
        // look at the /Prev's place and by the search near the /XRefStm's offset, its /Length unknown and its data ending
        // at the first endstream, where the hex digits lack their end marker; and by the /Prev's own reading, once the
        // oldest table, read in the stream's place, has placed object 5: its data then runs on through that endstream and
        // the letters past it, nine of which are no hex digits. A decoding holds no more reports than the capacity, and the
        // guard follows one fault of the hex data, or two: the first decoding moved the guard's report in where the
        // capacity is 2 or more, and each decoding that made as many reports as the capacity before the guard dropped it,
        // counted among the reports left out as any report is, though the document holds it; and where the document never
        // held the guard's report, a decoding that meets the guard again counts it left out whatever it made before it. Each
        // decoding of object 4 once the document is open reaches the guard again, counted reached: under a capacity of 8,
        // which holds every report, nothing is left out; under 2, the two faults find the document full and the guard and
        // /Foo find that decoding's own reports filling it; under 1, the first decoding's one report is the fault before the
        // guard, so that the guard's report was never held, and each decoding counts it left out for that, as for its own
        // fault before the guard, which fills its capacity too. Under 4, the newest trailer gives its /Size three times more:
        // the three repeated keys leave the document room for one report, which the first decoding's fault before the guard
        // takes, so that the guard's report was never held; that fault dropped with the rest of what the look met, the
        // section found moved then fills the document. Each
        // decoding once the document is open, whose two faults before the guard are fewer than the capacity, holds its four
        // reports, the guard's among them, finds the document full and counts all four left out (#144).
        var (file, _) = HybridFiles.PrevNamingAStreamWhoseLengthOnlyTheOldestTablePlaces(sizeGivenAgain);
        using var document = new PdfReader(new PdfReaderOptions
        {
            Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1000 },
            DiagnosticCapacity = capacity,
        }).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(codes);
        document.Diagnostics.SuppressedCount.Should().Be(leftOut);
        document.Diagnostics.LimitsReached.Should().Be(3);
        var four = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        for (var decoding = 1; decoding <= 2; decoding++)
        {
            four.Decode().Length.Should().Be(1000);
            document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(codes);
            document.Diagnostics.SuppressedCount.Should().Be(leftOut + (decoding * leftOutByEachDecoding));
            document.Diagnostics.LimitsReached.Should().Be(3 + decoding);
        }
    }

    [Theory]
    [InlineData(
        "/Size 8",
        "(eight)",
        "the objects whose rows it lacks are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows",
        "the objects it numbers are looked for by rebuilding the index where no section read before it indexes them, rather than taken from an older section's rows")]
    [InlineData(
        "/Index [0 8 0 R] /Size 8",
        "8",
        "every other object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows",
        "every object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows")]
    public void Rows_a_section_beside_a_value_a_guard_cut_holds_are_kept_read_whole_and_said_unread_under_the_guard(
        string numbering, string eight, string lacking, string unread)
    {
        // As above, object 6's /W names object 5, [1 1 1], which MaxObjectLength cuts, and its 6 bytes of data hold the rows of
        // objects 0 and 1, of the 8 its /Size declares. Read whole, the stream keeps both rows, which its report says; under
        // the guard, the rows are read with the cut value, the guard's, and none is kept: its report says they were not read,
        // where it said the rows it holds were kept, as read whole (#210, #263). Where its /Index holds the reference 8 0 R,
        // which the newer table places and ISO 32000-1 makes direct, the numbers it lost are not kept apart, and every number
        // is refused to the older sections' rows: both reports say every object no section read before it indexes is looked
        // for by rebuilding the index — every other one, beside the rows kept —, where they said only those it lacks, or
        // those it numbers, were (#210).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "[1 1 1]" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< /Type /XRef /W 5 0 R " + numbering + " /Length 6 >>\nstream\n{rows}\nendstream",
            placedToo: new Dictionary<int, string> { [8] = eight });
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var catalog = text.IndexOf("1 0 obj", StringComparison.Ordinal);
        catalog.Should().BeLessThan(256, "a field of one byte places it");
        var file = Encoding.Latin1.GetBytes(text
            .Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {sixAt} "), StringComparison.Ordinal)
            .Replace("{rows}", "\0\0\0\u0001" + (char)catalog + "\0", StringComparison.Ordinal));
        using (var whole = new PdfReader().Open(file))
        {
            whole.Reader.ChainIndex!.TryGet(1, out var entry).Should().BeTrue();
            entry.Offset.Should().Be(catalog);
            whole.Diagnostics.Single(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefSectionUnreadable).Message.Should().Be(Invariant(
                $"The cross-reference stream /Prev names at offset {sixAt} was read only in part: it holds 2 rows where its /Index and /Size declare 8; the rows it holds were kept, and {lacking}."));
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Reader.ChainIndex!.TryGet(1, out _).Should().BeFalse("the rows the data holds are not read under the guard");
        var section = document.Reader.Structure.Sections[^1];
        section.CutByLimit.Should().BeTrue();
        section.RowsLeftToGuard.Should().BeTrue();
        document.Diagnostics.Single(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefSectionUnreadable).Message.Should().Be(Invariant(
            $"The cross-reference stream /Prev names at offset {sixAt} was read only in part: its data, 6 bytes decoded, holds at most 6 of the 8 rows its /Index and /Size declare; the rows its data may hold were not read, a value they are read with having been cut by one of the reader's limits, and {unread}."));
    }

    [Fact]
    public void Rows_a_guard_left_unread_past_a_stream_that_refused_every_number_are_said_to_leave_every_object_to_a_rebuild()
    {
        // As above, but the newer table names through /Prev cross-reference stream 10, whose rows cannot be read and whose
        // /Index is no array: every number is refused to the older sections' rows, and its /Prev, handed on, names object 6
        // (#208). Read whole, none of object 6's rows stands, which its report says. Under the guard, its rows left unread,
        // its report said only the objects it numbers were looked for by rebuilding the index, though a newer section had
        // refused every number: it says every object no section read before it indexes is, as where the stream refused every
        // number itself (#210).
        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "[1 1 1]" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: "<< /Type /XRef /W 5 0 R /Size 8 /Length 6 >>\nstream\n{rows}\nendstream",
            placedToo: new Dictionary<int, string>
            {
                [10] = "<< /Type /XRef /Size 12 /Index /X /W [1 -4 2] /Prev {six} /Length 0 >>\nstream\n\nendstream",
            });
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        var sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        var lost = text.IndexOf("\n10 0 obj", StringComparison.Ordinal) + 1;
        var catalog = text.IndexOf("1 0 obj", StringComparison.Ordinal);
        catalog.Should().BeLessThan(256, "a field of one byte places it");
        var file = Encoding.Latin1.GetBytes(text
            .Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {lost} "), StringComparison.Ordinal)
            .Replace("/Prev {six} ", Invariant($"/Prev {sixAt:D5} "), StringComparison.Ordinal)
            .Replace("{rows}", "\0\0\0\u0001" + (char)catalog + "\0", StringComparison.Ordinal));

        using (var whole = new PdfReader().Open(file))
        {
            whole.Reader.ChainIndex!.TryGet(1, out _).Should().BeFalse("the lost stream refused every number");
            whole.Diagnostics.Single(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefSectionUnreadable && diagnostic.Position == sixAt).Message.Should().Be(Invariant(
                $"The cross-reference stream /Prev names at offset {sixAt} was read only in part: it holds 2 rows where its /Index and /Size declare 8; none of the rows it holds stands, a newer section having refused every number to the older sections' rows, and every object no section read before it indexes is looked for by rebuilding the index."));
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        var section = document.Reader.Structure.Sections[^1];
        section.Offset.Should().Be(sixAt);
        section.RowsLeftToGuard.Should().BeTrue();
        section.EveryNumberRefusedBefore.Should().BeTrue();
        document.Diagnostics.Single(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefSectionUnreadable && diagnostic.Position == sixAt).Message.Should().Be(Invariant(
            $"The cross-reference stream /Prev names at offset {sixAt} was read only in part: its data, 6 bytes decoded, holds at most 6 of the 8 rows its /Index and /Size declare; the rows its data may hold were not read, a value they are read with having been cut by one of the reader's limits, and every object no section read before it indexes is looked for by rebuilding the index, rather than taken from an older section's rows."));
    }

    [Theory]
    [InlineData("/Filter [8 0 R]", "/FlateDecode")]
    [InlineData("/Filter [/FlateDecode] /DecodeParms [<< /Predictor 8 0 R >>]", "1")]
    public void Data_whose_filters_a_reference_gives_says_nothing_of_the_rows_a_section_beside_a_value_a_guard_cut_lacks(
        string filters, string eight)
    {
        // As above, object 6's /W names object 5, which MaxObjectLength cuts, and its data, whose length it gives, decodes to
        // 5 bytes: fewer than the 8 rows its /Size declares, at a byte a row. Read whole, it lacks rows. But an element of its
        // /Filter array, or a value of the parameters its /DecodeParms array gives its one step, is a reference to object 8,
        // which the newer table places — as a PDF 1.x file may write it, only ISO 32000-2 making it direct (7.5.8.2,
        // pdf-issues #246) —, and only data whose filters are written direct, no reference in them, is decoded to judge the
        // rows beside a cut (ADR 34). The section is the guard's, the chain ending there and nothing rebuilt.
        var file = NamedBesideCut(
            "<< /Type /XRef /W 5 0 R /Size 8 " + filters + " /Length {length} >>\nstream\n{data}\nendstream", eight, flates: 1, out var sixAt);

        using (var whole = new PdfReader().Open(file))
        {
            whole.WasRepaired.Should().BeTrue();
            whole.Reader.Structure.Sections[^1].Incomplete.Should().BeTrue();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        var section = document.Reader.Structure.Sections[^1];
        section.Offset.Should().Be(sixAt);
        section.State.Should().Be(XRefSectionState.Malformed);
        section.CutByLimit.Should().BeTrue();
        section.Incomplete.Should().BeFalse();
        section.Fault.Should().Be("its /W is the reference 5 0 R, which one of the reader's limits cut");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData(nameof(PdfReaderLimits.MaxFilterChainLength), PdfDiagnosticCodes.LimitFilterChain)]
    [InlineData(nameof(PdfReaderLimits.MaxDecodedStreamLength), PdfDiagnosticCodes.LimitDecodedStream)]
    public void Data_a_guard_on_decoding_stops_says_nothing_of_the_rows_a_section_beside_a_value_a_guard_cut_lacks(
        string limit, string code)
    {
        // As above, but object 6's /Size declares 40 rows, and its filters, written direct, are two Flate steps, the second of
        // which a MaxFilterChainLength of 1 leaves undone, or one, whose 5 bytes a MaxDecodedStreamLength of 4 cuts: what the
        // guard on decoding leaves is fewer bytes than the 40 rows, at the one byte a row the cut /W leaves at the fewest. Read
        // whole, the section lacks rows; under the guard on decoding alone, the rows past what it decoded are the guard's.
        // Beside the value MaxObjectLength cuts too, how many rows the data holds is the guard's to hide: the section is the
        // guard's, the chain ending there, nothing rebuilt, and each guard reported.
        var twoSteps = limit == nameof(PdfReaderLimits.MaxFilterChainLength);
        var file = NamedBesideCut(
            "<< /Type /XRef /W 5 0 R /Size 40 /Filter " + (twoSteps ? "[/FlateDecode /FlateDecode]" : "/FlateDecode") +
            " /Length {length} >>\nstream\n{data}\nendstream",
            "(eight)",
            twoSteps ? 2 : 1,
            out var sixAt);
        var decoding = twoSteps ? PdfReaderLimits.Default with { MaxFilterChainLength = 1 } : PdfReaderLimits.Default with { MaxDecodedStreamLength = 4 };

        using (var whole = new PdfReader().Open(file))
        {
            whole.WasRepaired.Should().BeTrue();
            whole.Reader.Structure.Sections[^1].Incomplete.Should().BeTrue();
        }

        using (var decoded = new PdfReader(new PdfReaderOptions { Limits = decoding }).Open(file))
        {
            decoded.WasRepaired.Should().BeFalse();
            decoded.Reader.Structure.Sections[^1].CutByLimit.Should().BeTrue();
            decoded.Reader.Structure.Sections[^1].Incomplete.Should().BeFalse();
        }

        using var document = new PdfReader(new PdfReaderOptions { Limits = decoding with { MaxObjectLength = 1024 } }).Open(file);

        var section = document.Reader.Structure.Sections[^1];
        section.Offset.Should().Be(sixAt);
        section.State.Should().Be(XRefSectionState.Malformed);
        section.CutByLimit.Should().BeTrue();
        section.Incomplete.Should().BeFalse();
        section.Fault.Should().Be("its /W is the reference 5 0 R, which one of the reader's limits cut");
        document.WasRepaired.Should().BeFalse();
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.Create(code), PdfDiagnosticCode.LimitObject);
    }

    /// <summary>
    /// Builds the file of the tests above: object 6, a stream whose dictionary and data <paramref name="six"/> gives —
    /// <c>{length}</c> standing for the data's length, and <c>{data}</c> for 5 bytes of 0 under <paramref name="flates"/>
    /// steps of Flate kept uncompressed —, which stream 7 indexes; object 5, <c>[1 4 2]</c> past MaxObjectLength; and a newer
    /// table that places objects 5 and 8, which holds <paramref name="eight"/>, and names object 6 through its <c>/Prev</c>.
    /// </summary>
    private static byte[] NamedBesideCut(string six, string eight, int flates, out long sixAt)
    {
        var data = new byte[5];

        for (var i = 0; i < flates; i++)
        {
            using var output = new MemoryStream();

            using (var zlib = new ZLibStream(output, CompressionLevel.NoCompression, leaveOpen: true))
            {
                zlib.Write(data);
            }

            data = output.ToArray();
        }

        var built = ChainFiles.UnderAnUpdate(
            "/Type /XRef /Size 8 /W [1 4 2] /Length {length}",
            "[1 4 2]" + new string(' ', 1100),
            compressed: false,
            predicted: false,
            placed: true,
            six: six
                .Replace("{data}", Encoding.Latin1.GetString(data), StringComparison.Ordinal)
                .Replace("{length}", Invariant($"{data.Length}"), StringComparison.Ordinal),
            placedToo: new Dictionary<int, string> { [8] = eight });
        var text = Encoding.Latin1.GetString(built);
        var stream = text.IndexOf("\n7 0 obj", StringComparison.Ordinal) + 1;
        sixAt = text.IndexOf("\n6 0 obj", StringComparison.Ordinal) + 1;
        return Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {sixAt} "), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/Prev")]
    [InlineData("/XRefStm")]
    public void Rows_a_section_lacking_rows_holds_beside_a_value_a_guard_cut_are_the_guard_s_and_no_older_section_stands_for_them(
        string naming)
    {
        // Stream 6, of the second revision, places the catalog's newer definition in the seven rows its data holds of the
        // eight its /Index declares, whose first number names object 5, which MaxObjectLength cuts; the first revision's
        // table places the older one. Read whole, its rows win. The rows the data holds are read with the value the guard
        // cut: the guard's, as rows a guard cut are, the chain ending there, where an older section's rows would stand for
        // them — the older catalog was served, and the guard neither reported nor thrown under ThrowOnLimit. The section is
        // the file's to lack the eighth row: reported read only in part (#210).
        var file = LackingBesideCut(naming, "/Index [5 0 R 8] /Size 8", rows => string.Concat(rows[..7]), out var sixAt);

        using (var whole = new PdfReader().Open(file))
        {
            whole.WasRepaired.Should().BeFalse();
            whole.Reader.Structure.Sections.Single(section => section.Offset == sixAt).Incomplete.Should().BeTrue();
            Revision(whole).Should().Be("two");
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionUnreadable, PdfDiagnosticCode.LimitObject, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.ObjectRedefined);
        document.Reader.Structure.Sections.Should().HaveCount(2);
        var section = document.Reader.Structure.Sections[^1];
        section.Offset.Should().Be(sixAt);
        section.State.Should().Be(XRefSectionState.Read);
        section.CutByLimit.Should().BeTrue();
        section.Incomplete.Should().BeTrue();
        section.Fault.Should().Contain("holds at most 7 of the 8 rows");
        Revision(document).Should().Be("two");

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData("/Prev", "0")]
    [InlineData("/XRefStm", "0")]
    [InlineData("/Prev", "(x)")]
    [InlineData("/XRefStm", "(x)")]
    public void A_section_lacking_rows_beside_a_value_a_guard_cut_reaches_the_guard_once_the_chain_is_read(string naming, string five)
    {
        // As above, but stream 6's data, three bytes, holds no row of seven bytes: the section lacks rows whatever the value
        // holds, its trailer merged and the chain going on, the first revision's table read. The value the guard cut was
        // never loaded: the guard was neither reported nor thrown. It is reached once the chain is read, before the index is
        // rebuilt at opening: the stream's /Index holds a reference, so the numbers it declares are unknown and no older row
        // stands for any (#210) — the catalog's among them, whose newer definition the rebuild finds. A value of the wrong
        // type makes the whole read unreadable rather than incomplete: the section is the file's either way, and no row is
        // read either way, so the guard's read keeps the verdict the data gives (ADR 34, #290).
        var file = LackingBesideCut(naming, "/Index [5 0 R 8] /Size 8", _ => "abc", out var sixAt, five: five);
        string[] wholeCodes;

        using (var whole = new PdfReader().Open(file))
        {
            var wholeSection = whole.Reader.Structure.Sections.Single(section => section.Offset == sixAt);
            wholeSection.State.Should().Be(five == "0" ? XRefSectionState.Read : XRefSectionState.Malformed);
            wholeSection.Incomplete.Should().Be(five == "0");
            wholeCodes = [.. whole.Diagnostics.Select(entry => entry.Code.Value)];
            Revision(whole).Should().Be("two");
        }

        wholeCodes.Should().Equal(PdfDiagnosticCodes.XRefSectionUnreadable, PdfDiagnosticCodes.XRefRebuilt, PdfDiagnosticCodes.ObjectRedefined);

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal([wholeCodes[0], PdfDiagnosticCodes.LimitObject, .. wholeCodes[1..]]);
        document.Reader.Structure.Sections.Should().HaveCount(3);
        var section = document.Reader.Structure.Sections.Single(section => section.Offset == sixAt);
        section.CutByLimit.Should().BeFalse();
        section.Incomplete.Should().BeTrue();
        Revision(document).Should().Be("two");

        var throwing = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file);
        throwing.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Fact]
    public void The_validator_charges_the_file_with_no_size_rows_a_section_lacking_rows_holds_beside_a_value_a_guard_cut_hide()
    {
        // Stream 6 places object 9 in the three rows its data holds of the five its /Index declares, whose first number a guard
        // cut: read whole, the highest number the chain uses is 9, and the /Size 10 the trailers give is right. The rows the
        // guard hid were not counted: the file was charged with a /Size two too large, and nothing said they went unchecked.
        var file = LackingBesideCut(
            "/Prev", "/Index [5 0 R 2 9 3] /Size 10", rows => rows[0] + rows[1] + rows[9], out _, tableSize: 10);
        string[] wholeRules;

        using (var whole = new PdfReader().Open(file))
        {
            wholeRules = [.. new PdfValidator().Validate(whole).Findings.Select(finding => finding.RuleId.Value).Distinct().Order()];
        }

        wholeRules.Should().NotContain(PdfValidationRuleIds.FileSizeWrong);

        using var document = new PdfReader(ObjectGuard).Open(file);

        new PdfValidator().Validate(document).Findings.Select(finding => finding.RuleId.Value).Distinct().Order().Should().Equal(
            [.. wholeRules.Append(PdfValidationRuleIds.XRefCheckedInPart).Order()]);
    }

    /// <summary>Gives the <c>/Rev</c> of the catalog <paramref name="document"/> reads, which says which revision it is.</summary>
    private static string? Revision(PdfDocument document) =>
        (document.GetObject(new PdfObjectId(1)).AsDictionary().Required().GetRaw(PdfName.Get("Rev")) as PdfString)?.ToText();

    /// <summary>
    /// Builds three revisions: the first's catalog, <c>/Rev (one)</c>, pages and table; the second's catalog,
    /// <c>/Rev (two)</c>, object 5 — 0, past MaxObjectLength —, object 9 and cross-reference stream 6, whose dictionary holds
    /// <paramref name="numbering"/> and whose data <paramref name="data"/> gives from the rows that would place objects 0 to
    /// 9; the third's table, placing object 5, which names stream 6 by <paramref name="naming"/>.
    /// </summary>
    private static byte[] LackingBesideCut(
        string naming, string numbering, Func<string[], string> data, out long sixAt, int tableSize = 8, string five = "0")
    {
        static string Row(int type, long offset, int generation) => string.Concat(
            (char)type, (char)((offset >> 24) & 0xFF), (char)((offset >> 16) & 0xFF), (char)((offset >> 8) & 0xFF),
            (char)(offset & 0xFF), (char)(generation >> 8), (char)(generation & 0xFF));

        var file = new HandWrittenFile("", "1.5");
        var older = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Rev (one) >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var three = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        var first = file.Table(4, new Dictionary<int, long> { [1] = older, [2] = two, [3] = three }, "/Size 4 /Root 1 0 R");
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Rev (two) >>");
        var fiveAt = file.Object(5, five + new string(' ', 1100));
        var nine = file.Object(9, "(nine)");
        sixAt = file.Position;
        var rows = data(
        [
            Row(0, 0, 65535), Row(1, one, 0), Row(1, two, 0), Row(1, three, 0), Row(0, 0, 0), Row(1, fiveAt, 0), Row(1, sixAt, 0),
            Row(0, 0, 0), Row(0, 0, 0), Row(1, nine, 0),
        ]);
        var prev = naming == "/Prev" ? Invariant($" /Prev {first}") : string.Empty;
        file.Raw(Invariant($"6 0 obj\n<< /Type /XRef /W [1 4 2] {numbering} /Root 1 0 R{prev} /Length {rows.Length} >>\nstream\n{rows}\nendstream\nendobj\n"));
        var table = file.Position;
        var link = naming == "/Prev" ? Invariant($"/Prev {sixAt}") : Invariant($"/Prev {first} /XRefStm {sixAt}");
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{fiveAt:D10} 00000 n \ntrailer\n<< /Size {tableSize} /Root 1 0 R {link} >>\nstartxref\n{table}\n%%EOF\n"));
        return file.Bytes;
    }

    [Fact]
    public void Data_a_length_the_chain_cannot_read_yet_leaves_to_a_spelled_endstream_says_nothing_of_the_rows_it_holds()
    {
        // Stream 7's /W names object 5, which a newer table places and MaxObjectLength cuts, and its /Length object 8, which
        // only its own rows place: its data runs to the first endstream, which its rows spell after six of eight. That data
        // says nothing of how many rows the section holds, which the length, once read, may take further — read whole, it
        // is taken again to its 56 bytes and every row is read —: the section is the guard's, not the file's to lack rows
        // the data taken so far cannot hold at six bytes a row (#220, #263).
        var file = new HandWrittenFile("", "1.5");
        var one = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var two = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        var three = file.Object(3, Page);
        var five = file.Object(5, "1" + new string(' ', 1100));
        var eight = file.Object(8, "56");
        var at = file.Position;

        static string Row(int type, long offset, int generation) => string.Concat(
            (char)type, (char)((offset >> 24) & 0xFF), (char)((offset >> 16) & 0xFF), (char)((offset >> 8) & 0xFF),
            (char)(offset & 0xFF), (char)(generation >> 8), (char)(generation & 0xFF));

        var rows = Row(0, 0, 65535) + Row(1, one, 0) + Row(1, two, 0) + Row(1, three, 0) + Row(1, eight, 0) + Row(1, at, 0) +
            "\nendstream\0\0\0\0";
        file.Raw(Invariant($"7 0 obj\n<< /Type /XRef /W [5 0 R 4 2] /Index [0 4 8 1 7 1 20 2] /Root 1 0 R /Length 8 0 R >>\nstream\n{rows}\nendstream\nendobj\n"));
        var table = file.Position;
        file.Raw(Invariant($"xref\n0 1\n0000000000 65535 f \n5 1\n{five:D10} 00000 n \ntrailer\n<< /Size 22 /Root 1 0 R /Prev {at} >>\nstartxref\n{table}\n%%EOF\n"));

        using (var whole = new PdfReader().Open(file.Bytes))
        {
            whole.WasRepaired.Should().BeFalse();
            whole.Reader.Structure.Sections[^1].Incomplete.Should().BeFalse();
            whole.GetObject(new PdfObjectId(3)).AsDictionary().Required().IsOfType(PdfName.Page).Should().BeTrue();
        }

        using var document = new PdfReader(ObjectGuard).Open(file.Bytes);
        var section = document.Reader.Structure.Sections[^1];

        section.CutByLimit.Should().BeTrue();
        section.Incomplete.Should().BeFalse();
        document.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void A_cross_reference_stream_that_misspells_its_type_and_whose_value_a_guard_cut_is_the_section_the_guard_cut()
    {
        // Stream 7 writes /Type /Xref, which read whole is no fault of the reader's to report, and a /W element that names
        // object 5, which MaxObjectLength cuts. It was refused for the type it gives, the file charged with a section it could
        // not read, and the index rebuilt (#263).
        var file = ChainFiles.UnderAnUpdate(
            "/Type /Xref /Size 8 /W [1 5 0 R 2] /Length {length}", "4" + new string(' ', 1100), compressed: false, predicted: false, placed: true);

        using (var whole = new PdfReader().Open(file))
        {
            whole.Diagnostics.Should().BeEmpty();
        }

        using var document = new PdfReader(ObjectGuard).Open(file);

        document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.LimitObject);
        document.Reader.Structure.Sections[^1].CutByLimit.Should().BeTrue();
        document.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void A_place_a_section_may_have_moved_to_that_cannot_be_read_leaves_what_it_read_through_to_the_rebuild()
    {
        // The newer table's /Prev lands 3 bytes into stream 7, which gives no /Type, whose /W names object 5, which
        // MaxObjectLength cuts after "6 0 R", whole, and whose /Index names object 9, which nothing places: the stream, read
        // through object 5, cannot be read, the file's fault, and, saying nothing of what it is, is no section. Object 5 was
        // loaded once the chain was read all the same: nothing of a place dropped is kept. The index is rebuilt, as read
        // whole, and the rebuild, which reads object 5, reaches the guard (#263). A stream of /Type /XRef would be the section
        // found moved, which cannot be read (#281).
        var file = ChainFiles.UnderAnUpdate(
            "/Size 8 /W 5 0 R /Index 9 0 R /Length {length}",
            "6 0 R" + new string(' ', 1524),
            compressed: false,
            predicted: false,
            placed: true,
            placedToo: new Dictionary<int, string> { [6] = "[1 4 2]" });
        var text = Encoding.Latin1.GetString(file);
        var stream = text.IndexOf("7 0 obj", StringComparison.Ordinal);
        file = Encoding.Latin1.GetBytes(text.Replace(Invariant($"/Prev {stream} "), Invariant($"/Prev {stream + 3} "), StringComparison.Ordinal));

        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        whole.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefSectionMissing, PdfDiagnosticCode.XRefRebuilt);
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefSectionMissing, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.LimitObject);
    }

    [Theory]
    [InlineData("<< /Size 8 /W 5 0 R /Index 10 0 R /Length 0 >>", "6 0 R", false)]
    [InlineData("<< /W [1 5 0 R 2] /Size 3 /Length 0 >>", "4", true)]
    public void What_the_look_at_a_prev_s_place_read_through_a_guard_s_cut_is_not_loaded_where_the_chain_ends_before_that_prev(
        string four, string five, bool keepsItsPlace)
    {
        // The newest table, the one section MaxXRefSectionCount lets the chain read, names through /Prev stream 4, which
        // gives no /Type, and through /XRefStm a place 18 bytes before it, whose search comes to it before the table's own
        // stream. Object 5, which MaxObjectLength cuts, holds "6 0 R", whole, which stream 4's /W names, its /Index naming
        // object 10, which nothing places; or the integer 4, cut where it ends, which an element of its /W names, its data
        // holding none of the 3 rows its /Size declares. Whether the /Prev keeps its place there was told by reading stream
        // 4 through object 5: the first cannot be read, the file's fault, and keeps none, the search going on to the stream;
        // the second reads, its rows lacking whatever the cut value holds, and keeps it, the search stopping there. The
        // guard ends the chain before the /Prev is read: object 5, which only that look read through, is not loaded once the
        // chain is read, nor its guard reached, and nothing that look read is merged or marked lacking (#156, #263).
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var three = file.Object(3, "(three)");
        var fiveAt = file.Object(5, five + new string(' ', 1524));
        var six = file.Object(6, "[1 4 2]");
        file.Raw("%" + new string('-', 1200) + "\n");
        var row = "\u0001" + (char)((three >> 24) & 0xFF) + (char)((three >> 16) & 0xFF) + (char)((three >> 8) & 0xFF) + (char)(three & 0xFF) + "\0\0";
        var stream = file.Object(9, "<< /Type /XRef /Size 11 /W [1 4 2] /Index [3 1] /Length 7 >>\nstream\n" + row + "\nendstream");
        var eight = file.Object(8, "(" + new string('x', 20) + ")");
        var fourAt = file.Object(4, four + "\nstream\n\nendstream");
        file.Raw("%" + new string('-', 1200) + "\n");
        var newest = file.Position;
        file.Raw(Invariant(
            $"xref\n0 3\n0000000000 65535 f \n{catalog:D10} 00000 n \n{pages:D10} 00000 n \n5 2\n{fiveAt:D10} 00000 n \n{six:D10} 00000 n \ntrailer\n<< /Size 11 /Root 1 0 R /Prev {fourAt} /XRefStm {eight + 20} >>\nstartxref\n{newest}\n%%EOF\n"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024, MaxXRefSectionCount = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        var naming = document.Reader.Structure.Sections[1];
        (naming.State, naming.Offset).Should().Be(keepsItsPlace ? (XRefSectionState.NamedAgain, eight + 20) : (XRefSectionState.Relocated, stream));
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            keepsItsPlace ? PdfDiagnosticCode.XRefHybridStreamLost : PdfDiagnosticCode.XRefOffsetAdjusted,
            PdfDiagnosticCode.LimitXRefSectionCount);
        document.Trailer.ContainsKey(PdfName.W).Should().Be(!keepsItsPlace, "only the dictionary of the stream the chain read is merged into the trailer");
        document.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void What_the_chain_read_through_a_guard_s_cut_before_the_look_at_a_prev_s_place_is_loaded_once_the_chain_is_read_whatever_that_look_forgets()
    {
        // A hybrid file's table names through /Prev object 4, a font, and through /XRefStm a place inside the string of
        // object 8, 30 bytes before it, whose search comes to the font and asks whether the /Prev keeps its place there. A
        // newer revision, a hybrid file's too, reads first: its stream's /W names object 11, which MaxObjectLength cuts after
        // "12 0 R", whole, read through to object 12, [1 4 2]. The look at the /Prev's place forgets what it read through a
        // guard's cut, and only that: object 11, which the chain read through before it, is loaded once the chain is read,
        // the guard reported at object 11, or thrown at opening under ThrowOnLimit. The font keeps no place, the search goes
        // on to the older stream, and the /Prev finds the oldest table nearby (#156, #263).
        var (older, oldest, _, olderStream, olderTable) = HybridFiles.NamingAnObjectBesideTheStream("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");
        var (file, eleven, stream, newest) = HybridFiles.UnderAStreamWhoseWidthsACutObjectLeadsTo(older, olderTable);

        using (var document = new PdfReader(ObjectGuard).Open(file))
        {
            document.Reader.Structure.Sections.Select(section => (section.NamedBy, section.State, section.Offset)).Should().Equal(
                ("startxref", XRefSectionState.Read, newest),
                ("/XRefStm", XRefSectionState.Read, stream),
                ("/Prev", XRefSectionState.Read, olderTable),
                ("/XRefStm", XRefSectionState.Relocated, olderStream),
                ("/Prev", XRefSectionState.Relocated, oldest));
            document.Diagnostics.Select(entry => (entry.Code, entry.Position)).Should().Equal(
                (PdfDiagnosticCode.XRefOffsetAdjusted, olderStream),
                (PdfDiagnosticCode.XRefOffsetAdjusted, oldest),
                (PdfDiagnosticCode.LimitObject, eleven));
            document.WasRepaired.Should().BeFalse();
        }

        var opening = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file).Dispose();
        opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
    }

    [Theory]
    [InlineData(true, "the table's /Prev", false)]
    [InlineData(false, "the table's /Prev", true)]
    [InlineData(true, "the oldest table", true)]
    public void What_the_prev_of_the_stream_an_xrefstm_read_leads_to_through_a_guard_s_cut_is_loaded_at_opening_only_where_the_search_takes_that_stream(
        bool oldestWithinReach, string streamPrev, bool taken)
    {
        // The newest table's /XRefStm reads stream 6, and its /Prev falls 7 bytes short of it. Stream 6 gives /Prev 20 0 R:
        // object 20, which MaxObjectLength cuts after "21 0 R", whole, is read through to object 21, which holds the place the
        // table's /Prev names, or the oldest table's offset, to tell whether the stream may be the table's own. Where it may
        // be, the search puts it back, and takes the oldest table, within reach: the chain never follows the stream's /Prev,
        // and object 20, read through only to tell, is not loaded once the chain is read, nor its guard reached, as for any
        // place the search does not take. Where the oldest table lies out of reach, the search comes back to the stream and
        // takes it, the chain following its /Prev back to the place the table's names, a loop; where that /Prev names the
        // oldest table, the stream is taken where it comes nearest, and the chain follows it there: object 20 is loaded once
        // the chain is read, the guard reported, or thrown (#156, #263).
        var (file, oldest, stream, _) = HybridFiles.PrevFallingShortOfAStreamWhosePrevLeadsThroughALongObject(oldestWithinReach, streamPrev);
        string[] codes = (oldestWithinReach, taken) switch
        {
            (true, false) => [PdfDiagnosticCodes.XRefOffsetAdjusted],
            (false, _) =>
            [
                PdfDiagnosticCodes.XRefOffsetAdjusted, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.XRefChainCycle,
                PdfDiagnosticCodes.LimitObject, PdfDiagnosticCodes.XRefRebuilt,
            ],
            _ => [PdfDiagnosticCodes.XRefOffsetAdjusted, PdfDiagnosticCodes.XRefHybridStreamLost, PdfDiagnosticCodes.LimitObject],
        };

        using (var document = new PdfReader(ObjectGuard).Open(file))
        {
            document.Reader.Structure.Sections[2].Should().Match<XRefSectionRecord>(
                section => section.NamedBy == "/Prev" && section.State == XRefSectionState.Relocated && section.Offset == (taken ? stream : oldest));
            document.Diagnostics.Select(entry => entry.Code.Value).Should().Equal(codes);
        }

        var opening = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file).Dispose();

        if (taken)
        {
            opening.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        }
        else
        {
            opening.Should().NotThrow();
        }
    }

    [Fact]
    public void What_the_prev_of_a_stream_a_search_passes_over_as_a_newer_revision_s_leads_to_through_a_guard_s_cut_is_not_loaded_at_opening()
    {
        // The newest table's /XRefStm reads stream 6, its /Prev unread; the second revision's table's /Prev falls 7 bytes
        // short of it. Stream 6 gives /Prev 20 0 R: object 20, which MaxObjectLength cuts after "21 0 R", whole, is read
        // through to object 21, which holds the offset of that table, which the chain has reached, to tell that the stream is
        // a newer revision's. The search passes it over and takes the oldest table, within reach: the chain never follows
        // the stream's /Prev, and object 20, read through only to tell, is not loaded once the chain is read, nor its guard
        // reached (#263, #330).
        var (file, oldest, _, _, _) = HybridFiles.PrevFallingShortOfANewerTablesStreamWhosePrevLeadsThroughALongObject();

        using (var document = new PdfReader(ObjectGuard).Open(file))
        {
            document.Reader.Structure.Sections[^1].Should().Match<XRefSectionRecord>(
                section => section.NamedBy == "/Prev" && section.State == XRefSectionState.Relocated && section.Offset == oldest);
            document.Diagnostics.Select(entry => entry.Code).Should().Equal(PdfDiagnosticCode.XRefOffsetAdjusted);
        }

        var opening = () => new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file).Dispose();
        opening.Should().NotThrow();
    }

    [Fact]
    public void What_the_prev_of_the_stream_an_xrefstm_read_leads_to_through_a_guard_s_cut_is_left_to_the_rebuild_where_the_bound_stops_that_stream()
    {
        // As above, stream 6's /Prev leading through object 20 to the oldest table: the stream is no stream that may be the
        // table's own, and the nearest place. A newer table's search spent the 32 places the reader allows a document: the
        // bound stops the search at the stream, which it does not take, and the section the /Prev names is reported missing.
        // Object 20, read through only to tell, is not loaded once the chain is read: the index is rebuilt, as read whole,
        // and the rebuild, which reads object 20, reaches the guard (#263).
        var (built, _, _, newest) = HybridFiles.PrevFallingShortOfAStreamWhosePrevLeadsThroughALongObject(oldestWithinReach: true, "the oldest table");
        var (file, _) = HybridFiles.UnderPlacesSpent(built, newest, 32);
        using var whole = new PdfReader().Open(file);
        using var document = new PdfReader(ObjectGuard).Open(file);

        whole.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefOffsetAdjusted, PdfDiagnosticCode.XRefSectionMissing, PdfDiagnosticCode.XRefRebuilt);
        document.Diagnostics.Select(entry => entry.Code).Should().Equal(
            PdfDiagnosticCode.XRefOffsetAdjusted, PdfDiagnosticCode.XRefSectionMissing, PdfDiagnosticCode.XRefRebuilt, PdfDiagnosticCode.LimitObject);
    }

    [Fact]
    public void A_chain_a_guard_ends_at_a_hidden_prev_leaves_unjudged_what_needs_the_whole_chain()
    {
        // Read whole, the update's /Size 13 is one more than object 12, which only the older table indexes, and object 4 is
        // a page the tree does not list. With the older table hidden by the guard, object 12 is unknown: /Size is not judged
        // against the 9 the update alone gives, nor is a page judged left out of the tree (#263).
        var file = ChainFiles.UpdateHidingItsHighestNumber(padding: 3000);

        using (var whole = new PdfReader().Open(file))
        {
            var report = new PdfValidator().Validate(whole);
            report.Contains(PdfValidationRuleId.FileSizeWrong).Should().BeFalse();
            report.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeTrue();
        }

        using var guarded = new PdfReader(ObjectGuard).Open(file);
        var findings = new PdfValidator().Validate(guarded).Findings.Select(finding => finding.RuleId).ToArray();

        findings.Should().Contain(PdfValidationRuleId.XRefCheckedInPart);
        findings.Should().NotContain(PdfValidationRuleId.FileSizeWrong);
        findings.Should().NotContain(PdfValidationRuleId.PageTreePageOrphaned);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_parameter_a_guard_cut_before_an_image_filter_leaves_no_encoded_image(bool guarded)
    {
        // Object 4's Flate step, before its DCT, reads its parameters in object 20, which MaxObjectLength cuts: decoding ends
        // there and gives the Flate data back, which HasImageFilter took for the JPEG (#263).
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0xFF, 0xD9 };
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.Write(jpeg);
        }

        var flate = output.ToArray();
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [4] = file.Object(
                4,
                string.Create(CultureInfo.InvariantCulture, $"<< /Filter [/FlateDecode /DCTDecode] /DecodeParms [20 0 R null] /Length {flate.Length} >>\nstream\n") +
                    Encoding.Latin1.GetString(flate) + "\nendstream"),
            [20] = file.Object(20, new string(' ', 3000) + "<< /Predictor 1 >>"),
        };
        file.Table(21, rows, "/Size 21 /Root 1 0 R");
        using var document = new PdfReader(guarded ? ObjectGuard : null).Open(file.Bytes);
        var stream = document.GetObject(new PdfObjectId(4)).AsStream().Required();

        stream.HasImageFilter().Should().Be(!guarded);
        stream.Decode().ToArray().Should().Equal(guarded ? flate : jpeg);

        // Loading the parameter reaches the guard, as decoding would: a caller who asked for it is told so.
        if (guarded)
        {
            using var throwing = new PdfReader(ObjectGuard with { ThrowOnLimit = true }).Open(file.Bytes);
            var image = throwing.GetObject(new PdfObjectId(4)).AsStream().Required();
            image.Invoking(value => value.HasImageFilter()).Should().Throw<PdfLimitExceededException>()
                .Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxObjectLength));
        }
    }

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
