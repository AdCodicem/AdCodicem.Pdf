using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The <c>stream</c> family of M02's fourth slice: the length rules, which read no data, the rules on a stream's filters
/// and an image's entries, and the content rules, which decode the data (ADR 57) — each on a file that breaks it, a sound
/// file, and a file that is unusual and legal.
/// </summary>
public class StreamRuleTests
{
    /// <summary>A content stream that draws nothing, five bytes long.</summary>
    private const string Content = "BT ET";

    [Fact]
    public void A_sound_stream_earns_no_stream_finding()
    {
        var report = Validate(WithContent("<< /Length 5 >>\nstream\n" + Content + "\nendstream"));

        report.Findings.Should().BeEmpty();
        report.SkippedRuleIds.Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /Length 3 >>", "The stream in object 4 0 declares a /Length of 3, but the endstream after it ends 5 bytes of data; the reader took those.")]
    [InlineData("<< >>", "The stream in object 4 0 has no /Length, but the endstream after it ends 5 bytes of data; the reader took those.")]
    [InlineData("<< /Length 5.5 >>", "The stream in object 4 0 has a /Length that is a real number, but the endstream after it ends 5 bytes of data; the reader took those.")]
    [InlineData("<< /Length -2 >>", "The stream in object 4 0 has a /Length of -2, which no stream can have, but the endstream after it ends 5 bytes of data; the reader took those.")]
    [InlineData("<< /Length 9 0 R >>", "The stream in object 4 0 has a /Length naming object 9 0, which the file lacks, but the endstream after it ends 5 bytes of data; the reader took those.")]
    public void A_length_its_endstream_corrects_is_a_warning_at_the_stream(string dictionary, string message)
    {
        var report = Validate(WithContent(dictionary + "\nstream\n" + Content + "\nendstream"));

        var finding = Single(report, PdfValidationRuleIds.StreamLengthWrong);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning, "the endstream says where the data ends, as every reader reads it (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        finding.Location.Position.Should().NotBeNull();
        finding.Message.Should().Be(message);
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_length_written_in_another_object_that_gives_the_data_is_sound()
    {
        // An indirect /Length, which a writer that streams its output sets after the data; and data that spells
        // "endstream" within its length, which only the length tells from the stream's own.
        var data = "(endstream) Tj";
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents 4 0 R");
        rows[4] = file.Object(4, "<< /Length 5 0 R >>\nstream\n" + data + "\nendstream");
        rows[5] = file.Object(5, data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
        file.Table(6, rows, "/Size 6 /Root 1 0 R");

        Validate(file.Bytes).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_declared_length_its_endobj_confirms_without_endstream_is_a_warning()
    {
        var report = Validate(WithContent("<< /Length 5 >>\nstream\n" + Content));

        var finding = Single(report, PdfValidationRuleIds.StreamEndStreamMissing);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().Be(
            "The stream in object 4 0 declares a /Length of 5, which its object's endobj follows, but no endstream; the reader took the declared length.");
        report.Contains(PdfValidationRuleIds.StreamEndUnconfirmed).Should().BeFalse();
    }

    [Fact]
    public void Data_whose_end_nothing_confirms_is_an_error()
    {
        // The stream is the file's last object, written after its %%EOF, its data cut with the file: no endstream, no endobj,
        // and a /Length past the end of the file.
        var bytes = PdfTemplate.Build(PdfTemplate.SoundEndingWith("4 0 obj\n<< /Length 400 >>\nstream\n" + Content + " 0 0 m 10 10 l S"));

        var finding = Single(Validate(bytes), PdfValidationRuleIds.StreamEndUnconfirmed);
        finding.Severity.Should().Be(PdfValidationSeverity.Error, "the reader cannot vouch for where the data ends (ADR 45)");
        finding.Message.Should().StartWith("The stream in object 4 0 declares a /Length of 400, and no endstream follows its data before the end of the file;");
    }

    [Theory]
    [InlineData(" \n")]
    [InlineData("\t \r\n")]
    [InlineData("  \r")]
    public void White_space_after_the_stream_keyword_that_the_length_proves_no_data_is_a_repair_and_a_warning(string afterKeyword)
    {
        using var document = new PdfReader().Open(WithContent("<< /Length 5 >>\nstream" + afterKeyword + Content + "\nendstream"));
        var report = new PdfValidator().Validate(document);

        var finding = Single(report, PdfValidationRuleIds.StreamKeywordEolWrong);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning, "the length says where the data starts, and the stream reads as meant (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        finding.Message.Should().Be(
            "The stream keyword of object 4 0 is followed by white space before its end of line; the reader took the data from past the end of line, where its /Length ends before endstream.");
        report.Findings.Should().ContainSingle(Describe(report));

        var repair = document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.StreamKeywordWhiteSpace).Subject;
        repair.Severity.Should().Be(PdfDiagnosticSeverity.Repair);
        var stream = (PdfStream)document.Reader.GetObject(new PdfObjectId(4));
        Encoding.Latin1.GetString(stream.Data.GetBytes().Span).Should().Be(Content);
        finding.Location.Position.Should().Be(stream.Data.Position);
    }

    [Theory]
    [InlineData("<< /Length 3 >>\nstream \n", PdfValidationRuleIds.StreamLengthWrong)]
    [InlineData("<< /Length 7 >>\nstream \n", null)]
    [InlineData("<< /Length 5 >>\nstream x\n", PdfValidationRuleIds.StreamLengthWrong)]
    public void White_space_after_the_stream_keyword_that_the_length_does_not_prove_no_data_is_the_datas_start(string start, string? ruleId)
    {
        // A length that fits from past the end of line no better, or that counts the white space in, leaves the data where
        // the keyword ends, as one a regular byte follows does.
        using var document = new PdfReader().Open(WithContent(start + Content + "\nendstream"));
        var report = new PdfValidator().Validate(document);

        report.Contains(PdfValidationRuleIds.StreamKeywordEolWrong).Should().BeFalse(Describe(report));
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.StreamKeywordWhiteSpace);

        if (ruleId is null)
        {
            report.Findings.Should().BeEmpty();
        }
        else
        {
            Single(report, ruleId);
        }
    }

    [Theory]
    [InlineData("stream   ")]
    [InlineData("stream \r")]
    [InlineData("stream\t")]
    public void White_space_after_the_stream_keyword_that_runs_to_the_end_of_the_file_is_read_as_the_data(string tail)
    {
        // The file ends inside the run, or on the carriage return after it: no end of line follows to start data past.
        var bytes = PdfTemplate.Build(PdfTemplate.SoundEndingWith("4 0 obj\n<< /Length 5 >>\n" + tail));
        using var document = new PdfReader().Open(bytes);

        var report = new PdfValidator().Validate(document);

        report.Contains(PdfValidationRuleIds.StreamKeywordEolWrong).Should().BeFalse(Describe(report));
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.StreamKeywordWhiteSpace);
    }

    [Fact]
    public void Data_that_never_came_from_a_document_starts_past_no_white_space()
    {
        PdfStreamData.FromMemory(new byte[] { 0x20 }).AfterKeywordWhiteSpace.Should().BeFalse();
    }

    [Theory]
    [InlineData("/X << /Length 1 >> stream  \nA\nendstream")]
    [InlineData("/X [<< /Length 1 >> stream  \nA\nendstream]")]
    public void White_space_after_a_nested_streams_keyword_is_not_the_outer_streams(string nested)
    {
        // A stream written inside the dictionary, which no reader takes for one, is parsed with it: its keyword's white space
        // says nothing of the stream the object is.
        var report = Validate(WithContent("<< /Length 5 " + nested + " >>\nstream\n" + Content + "\nendstream"));

        report.Contains(PdfValidationRuleIds.StreamKeywordEolWrong).Should().BeFalse(Describe(report));
    }

    [Fact]
    public void White_space_after_the_stream_keyword_is_reported_once_however_often_the_stream_is_read()
    {
        // Seventy objects read between two readings of the stream push it out of the smallest cache, 64 objects.
        const int Others = 70;
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents 4 0 R");
        rows[4] = file.Object(4, "<< /Length 5 >>\nstream \n" + Content + "\nendstream");

        for (var other = 5; other < 5 + Others; other++)
        {
            rows[other] = file.Object(other, "(x)");
        }

        file.Table(5 + Others, rows, "/Size " + (5 + Others).ToString(System.Globalization.CultureInfo.InvariantCulture) + " /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(file.Bytes);

        for (var read = 0; read < 3; read++)
        {
            document.Reader.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfStream>();

            for (var other = 5; other < 5 + Others; other++)
            {
                document.Reader.GetObject(new PdfObjectId(other));
            }
        }

        new PdfValidator().Validate(document).Contains(PdfValidationRuleIds.StreamKeywordEolWrong).Should().BeTrue();
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCodes.StreamKeywordWhiteSpace).Should().ContainSingle();
    }

    [Fact]
    public void A_length_a_cut_object_holds_whole_moves_where_the_data_starts_as_a_length_read_whole_does()
    {
        // Object 5 holds 5, then a string MaxObjectLength cuts: the 5 is whole, the parser keeping no token a guard's edge
        // parts, and is the declared length (#425), which says where the data starts past the white space after the keyword
        // as one read whole does (#517).
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents 4 0 R");
        rows[4] = file.Object(4, "<< /Length 5 0 R >>\nstream \n" + Content + "\nendstream");
        rows[5] = file.Object(5, "5 (" + new string('x', 1100) + ")");
        file.Table(6, rows, "/Size 6 /Root 1 0 R");

        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(file.Bytes);
        using var whole = new PdfReader().Open(file.Bytes);
        var report = new PdfValidator().Validate(document);
        var wholeReport = new PdfValidator().Validate(whole);

        wholeReport.Contains(PdfValidationRuleIds.StreamKeywordEolWrong).Should().BeTrue(Describe(wholeReport));
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.StreamKeywordWhiteSpace);
        report.Contains(PdfValidationRuleIds.StreamKeywordEolWrong).Should().BeTrue(Describe(report));
    }

    [Fact]
    public void A_cross_reference_stream_the_trailer_reaches_is_judged_once()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Extra 4 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
        };
        var regular = new Dictionary<int, (int Type, long Field2, int Field3)>();

        foreach (var (number, at) in rows)
        {
            regular[number] = (1, at, 0);
        }

        file.CrossReferenceStream(4, 5, regular, "/Root 1 0 R /Length 30", length: false);

        Single(Validate(file.Bytes), PdfValidationRuleIds.StreamLengthWrong).Location.Object.Should().Be(new PdfObjectId(4));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void A_stream_the_file_ends_inside_is_judged_once_the_index_is_rebuilt(bool objectStream, bool readFirst)
    {
        // The file ends inside the object stream that holds the catalog, or inside the cross-reference stream: no chain, the
        // index rebuilt by scanning the file, which serves the stream the chain would have read.
        byte[] whole;
        int stream;

        if (objectStream)
        {
            whole = InObjectStream(0, "");
            stream = 5;
        }
        else
        {
            var file = new HandWrittenFile();
            var rows = Skeleton(file, "");
            var regular = new Dictionary<int, (int Type, long Field2, int Field3)>();

            foreach (var (number, at) in rows)
            {
                regular[number] = (1, at, 0);
            }

            file.CrossReferenceStream(4, 5, regular, "/Root 1 0 R");
            whole = file.Bytes;
            stream = 4;
        }

        var dataStart = Encoding.Latin1.GetString(whole).IndexOf(stream + " 0 obj", StringComparison.Ordinal);
        dataStart = Encoding.Latin1.GetString(whole).IndexOf("stream\n", dataStart, StringComparison.Ordinal) + "stream\n".Length;
        using var document = new PdfReader().Open(whole.AsSpan(0, dataStart + 20).ToArray());

        if (readFirst)
        {
            // What the caller read before validating changes nothing (ADR 50).
            foreach (var number in document.ObjectNumbers)
            {
                document.Reader.GetObject(new PdfObjectId(number));
            }
        }

        var report = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        var finding = Single(report, PdfValidationRuleIds.StreamEndUnconfirmed);
        finding.Location.Object.Should().Be(new PdfObjectId(stream));
        finding.Location.Position.Should().Be(dataStart);
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "")]
    [InlineData(false, " ")]
    public void A_rebuilt_index_judges_the_cross_reference_streams_its_scan_met_and_no_other_stream(bool reached, string afterKeyword)
    {
        // The last startxref names no section: the index is rebuilt. Object 5, which nothing reaches, has a wrong /Length,
        // which no rule judges; the cross-reference stream's white space after its keyword, or its length, is, once, though
        // the catalog reaches it.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, reached ? "<< /Type /Catalog /Pages 2 0 R /Extra 4 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [5] = file.Object(5, "<< /Length 2 >>\nstream\nhello\nendstream"),
        };
        var regular = new Dictionary<int, (int Type, long Field2, int Field3)>();

        foreach (var (number, at) in rows)
        {
            regular[number] = (1, at, 0);
        }

        if (afterKeyword.Length > 0)
        {
            file.CrossReferenceStream(4, 6, regular, "/Root 1 0 R", afterKeyword: afterKeyword);
        }
        else
        {
            file.CrossReferenceStream(4, 6, regular, "/Root 1 0 R /Length 50", length: false);
        }

        file.Raw("startxref\n5\n%%EOF\n");
        using var document = new PdfReader().Open(file.Bytes);
        var report = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        var finding = Single(report, afterKeyword.Length > 0 ? PdfValidationRuleIds.StreamKeywordEolWrong : PdfValidationRuleIds.StreamLengthWrong);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        report.Findings.Where(each => each.RuleId.StartsWith("stream.", StringComparison.Ordinal)).Should().ContainSingle(Describe(report));
    }

    [Fact]
    public void Listing_a_rebuilt_files_cross_reference_streams_reads_no_object_stream_member()
    {
        // No header, and the cross-reference stream at the file's first byte, where every compressed entry's place reads too:
        // object stream 5 holds the catalog and, unreferenced, member 7, written as a stream, which reads as null and is
        // reported once read. Listing the cross-reference streams reads none of the members.
        const string Members = "1 0 7 34 << /Type /Catalog /Pages 2 0 R >> << /Length 3 >>\nstream\nabc\nendstream ";
        var text = "9 0 obj\n<< /Type /XRef /Size 10 /W [1 2 1] /Root 1 0 R /Length 12 >>\nstream\n\u0001\0\0\0\u0001\0\0\0\u0001\0\0\0\nendstream\nendobj\n"
            + "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"
            + "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>\nendobj\n"
            + "5 0 obj\n<< /Type /ObjStm /N 2 /First 9 /Length " + Members.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " >>\nstream\n" + Members + "\nendstream\nendobj\n";
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        // The orphan rule reads every object the rebuilt index holds, the member among them.
        WithoutOrphanRule.Validator.Validate(document);

        document.WasRepaired.Should().BeTrue();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.ObjectStreamMemberStream);
    }

    [Fact]
    public void An_object_stream_the_trailer_reaches_is_judged_once()
    {
        Single(Validate(InObjectStream(5, "", reached: true)), PdfValidationRuleIds.StreamLengthWrong).Location.Object.Should().Be(new PdfObjectId(5));
    }

    [Theory]
    [InlineData(-7, "")]
    [InlineData(5, "")]
    [InlineData(0, " ")]
    public void An_object_streams_length_and_keyword_are_judged_as_any_streams(int lengthOff, string afterKeyword)
    {
        // An object stream no reference from the trailer reaches: the index places the catalog, the page tree and the page in it.
        var report = Validate(InObjectStream(lengthOff, afterKeyword));

        var finding = Single(report, lengthOff == 0 ? PdfValidationRuleIds.StreamKeywordEolWrong : PdfValidationRuleIds.StreamLengthWrong);
        finding.Location.Object.Should().Be(new PdfObjectId(5));
        report.Findings.Should().ContainSingle(Describe(report));
    }

    [Theory]
    [InlineData(-5, "", PdfValidationRuleIds.StreamLengthWrong)]
    [InlineData(5, "", PdfValidationRuleIds.StreamLengthWrong)]
    [InlineData(null, " ", PdfValidationRuleIds.StreamKeywordEolWrong)]
    public void A_cross_reference_streams_length_and_keyword_are_judged_as_any_streams(int? lengthOff, string afterKeyword, string ruleId)
    {
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "");
        var regular = new Dictionary<int, (int Type, long Field2, int Field3)>();

        foreach (var (number, at) in rows)
        {
            regular[number] = (1, at, 0);
        }

        // Each row is seven bytes, the stream's own and object 0's among the five.
        var entries = lengthOff is { } off ? "/Root 1 0 R /Length " + (35 + off).ToString(System.Globalization.CultureInfo.InvariantCulture) : "/Root 1 0 R";
        file.CrossReferenceStream(4, 5, regular, entries, length: lengthOff is null, afterKeyword: afterKeyword);

        var report = Validate(file.Bytes);

        var finding = Single(report, ruleId);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        report.Findings.Should().ContainSingle(Describe(report));
    }

    [Theory]
    [InlineData(-3, false)]
    [InlineData(2, false)]
    [InlineData(-3, true)]
    [InlineData(2, true)]
    public void A_cross_reference_stream_found_where_it_was_moved_is_judged_as_where_it_is_named(int shift, bool whiteSpace)
    {
        // A table's /Prev names the stream a few bytes off: the chain finds it near, and keeps what its reading found.
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "");
        var regular = new Dictionary<int, (int Type, long Field2, int Field3)>();

        foreach (var (number, at) in rows)
        {
            regular[number] = (1, at, 0);
        }

        var stream = whiteSpace
            ? file.CrossReferenceStream(4, 5, regular, "/Root 1 0 R", afterKeyword: " ")
            : file.CrossReferenceStream(4, 5, regular, "/Root 1 0 R /Length 30", length: false);
        file.Table(5, rows, "/Size 5 /Root 1 0 R /Prev " + (stream + shift).ToString(System.Globalization.CultureInfo.InvariantCulture));

        using var document = new PdfReader().Open(file.Bytes);
        var report = new PdfValidator().Validate(document);

        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.XRefOffsetAdjusted);
        var finding = Single(report, whiteSpace ? PdfValidationRuleIds.StreamKeywordEolWrong : PdfValidationRuleIds.StreamLengthWrong);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
    }

    [Theory]
    [InlineData("/Filter /ASCIIHexDecode /DecodeParms [<< >> << >>]", "its /DecodeParms holds 2 entries, for 1 filter.")]
    [InlineData("/DecodeParms << /Predictor 12 >>", "its /DecodeParms is given without a filter to apply it to.")]
    [InlineData("/Filter [] /DecodeParms << >>", "its /DecodeParms is given without a filter to apply it to.")]
    [InlineData("/Filter [/ASCIIHexDecode /ASCIIHexDecode] /DecodeParms << >>", "its /DecodeParms is one dictionary for the 2 filters /Filter names, where an array of one entry a filter is asked for.")]
    [InlineData("/Filter [/ASCIIHexDecode] /DecodeParms [/Oops]", "element 0 of its /DecodeParms is a name, neither a dictionary nor null.")]
    [InlineData("/Filter /ASCIIHexDecode /DecodeParms 12", "its /DecodeParms is a number, neither a dictionary nor an array.")]
    public void Decode_parameters_that_do_not_match_the_filters_are_a_warning(string entries, string fault)
    {
        var report = Validate(WithContent("<< " + entries + " /Length 4 >>\nstream\n2020\nendstream"));

        var finding = Single(report, PdfValidationRuleIds.StreamDecodeParmsMismatch);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().Be("The stream in object 4 0: " + fault);
    }

    [Fact]
    public void A_parameter_value_decoding_replaced_is_a_decode_parameters_mismatch()
    {
        var report = Validate(WithContent("<< /Filter /FlateDecode /DecodeParms << /Predictor 3 >> " + Flate(Content)));

        Single(report, PdfValidationRuleIds.StreamDecodeParmsMismatch).Message.Should()
            .StartWith("The stream in object 4 0: its filters' parameters do not read as the file wrote them: ");
    }

    [Theory]
    [InlineData("/Filter [/ASCIIHexDecode /ASCIIHexDecode] /DecodeParms [null << >>]")]
    [InlineData("/Filter /ASCIIHexDecode /DecodeParms [<< >>]")]
    [InlineData("/Filter /ASCIIHexDecode /DecodeParms null")]
    [InlineData("/Filter (ASCIIHexDecode) /DecodeParms << >>")]
    public void Decode_parameters_written_as_the_specification_allows_are_sound(string entries)
    {
        var data = entries.Contains("[/ASCIIHexDecode /ASCIIHexDecode]", StringComparison.Ordinal) ? "3230>" : "20>";
        var report = Validate(WithContent("<< " + entries + " /Length " + data.Length + " >>\nstream\n" + data + "\nendstream"));

        report.Contains(PdfValidationRuleIds.StreamDecodeParmsMismatch).Should().BeFalse(Describe(report));
    }

    [Theory]
    [InlineData("/ColorSpace /DeviceGray", "has no /BitsPerComponent, which an image that is no mask and not JPX-encoded requires.")]
    [InlineData("/BitsPerComponent 8", "has no /ColorSpace, which an image that is no mask and not JPX-encoded requires.")]
    [InlineData("/BitsPerComponent 3 /ColorSpace /DeviceGray", "has /BitsPerComponent 3, where a component has 1, 2, 4, 8 or 16 bits.")]
    [InlineData("/ImageMask true /BitsPerComponent 8", "is a mask with /BitsPerComponent 8, where a mask has 1.")]
    [InlineData("/ImageMask true /ColorSpace /DeviceGray", "is a mask with a /ColorSpace, which a mask has none of.")]
    [InlineData("/BitsPerComponent 4 /ColorSpace /DeviceGray /Filter /DCTDecode", "is encoded with /DCTDecode and has /BitsPerComponent 4, where that filter encodes 8.")]
    [InlineData("/BitsPerComponent 8 /ColorSpace /DeviceGray /Filter [/ASCIIHexDecode /CCF]", "is encoded with /CCITTFaxDecode and has /BitsPerComponent 8, where that filter encodes 1.")]
    [InlineData("/BitsPerComponent 2 /ColorSpace /DeviceGray /Filter /JBIG2Decode", "is encoded with /JBIG2Decode and has /BitsPerComponent 2, where that filter encodes 1.")]
    public void An_image_without_the_entries_its_filter_requires_is_a_warning(string entries, string fault)
    {
        var report = Validate(WithImage(entries));

        var finding = Single(report, PdfValidationRuleIds.StreamImageEntryWrong);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(5));
        finding.Message.Should().Be("The image in object 5 0 " + fault);
    }

    [Theory]
    [InlineData("/BitsPerComponent 8 /ColorSpace /DeviceGray")]
    [InlineData("/BitsPerComponent 16 /ColorSpace /DeviceGray")]
    [InlineData("/ImageMask true")]
    [InlineData("/ImageMask true /BitsPerComponent 1")]
    [InlineData("/Filter /JPXDecode")]
    [InlineData("/BitsPerComponent /Eight /ColorSpace /DeviceGray")]
    public void An_image_whose_entries_its_filter_allows_is_sound_for_the_rule(string entries)
    {
        // A mask needs no color space nor depth, JPX data supplies both, and a depth of the wrong kind is the object-shape
        // rules' to judge.
        Validate(WithImage(entries)).Contains(PdfValidationRuleIds.StreamImageEntryWrong).Should().BeFalse();
    }

    [Fact]
    public void Flate_data_that_turns_corrupt_is_data_lost_an_error()
    {
        var text = new StringBuilder();

        for (var index = 0; index < 4000; index++)
        {
            text.Append((char)('a' + ((index * 7919) % 26)));
        }

        var data = Encoding.Latin1.GetBytes(FlateData(text.ToString()));
        data[data.Length / 2] ^= 0xFF;
        data[(data.Length / 2) + 1] ^= 0xFF;
        var report = Validate(WithContent("<< /Filter /FlateDecode /Length " + data.Length + " >>\nstream\n" + Encoding.Latin1.GetString(data) + "\nendstream"));

        var finding = Single(report, PdfValidationRuleIds.StreamDataLost);
        finding.Severity.Should().Be(PdfValidationSeverity.Error);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        finding.Message.Should().StartWith("The data of the stream in object 4 0: A Flate stream ");
    }

    [Theory]
    [InlineData("/Filter /ASCIIHexDecode", "2020", "The data of the stream in object 4 0: An ASCIIHex stream ends without its > end marker; it decoded to the end of its data.")]
    [InlineData("/Filter /Unknown", "2020", "The data of the stream in object 4 0: The filter /Unknown is not supported; decoding stopped there.")]
    public void Data_that_decodes_whole_but_not_as_its_filters_write_it_is_malformed_a_warning(string filter, string data, string message)
    {
        var report = Validate(WithContent("<< " + filter + " /Length " + data.Length + " >>\nstream\n" + data + "\nendstream"));

        var finding = Single(report, PdfValidationRuleIds.StreamDataMalformed);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().Be(message);
        report.Contains(PdfValidationRuleIds.StreamDataLost).Should().BeFalse();
    }

    [Fact]
    public void A_flate_checksum_that_disagrees_with_whole_data_is_malformed()
    {
        var data = Encoding.Latin1.GetBytes(FlateData(Content));
        data[^1] ^= 0xFF;
        var report = Validate(WithContent("<< /Filter /FlateDecode /Length " + data.Length + " >>\nstream\n" + Encoding.Latin1.GetString(data) + "\nendstream"));

        Single(report, PdfValidationRuleIds.StreamDataMalformed).Message.Should()
            .Be("The data of the stream in object 4 0: A Flate stream's checksum disagrees with the 5 bytes its data decoded to; all were kept, and some may be wrong.");
    }

    [Fact]
    public void A_stream_a_limit_stopped_decoding_is_checked_in_part_as_information_and_no_fault()
    {
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } };
        var report = Validate(WithContent("<< /Filter /FlateDecode " + Flate(new string('q', 4000))), options);

        var finding = Single(report, PdfValidationRuleIds.StreamCheckedInPart);
        finding.Severity.Should().Be(PdfValidationSeverity.Information);
        finding.Message.Should().StartWith("The data of the stream in object 4 0 was not decoded whole: ");
        finding.Message.Should().Contain("PdfReaderLimits.MaxDecodedStreamLength");
    }

    [Fact]
    public void The_streams_past_the_content_check_bound_are_left_left_and_said_so()
    {
        // Four content streams of 4,000 decoded bytes each, under a bound of 5,000: the first two are decoded, the bound
        // spent past the second, and the last two left.
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents [4 0 R 5 0 R 6 0 R 7 0 R]");

        for (var number = 4; number <= 7; number++)
        {
            rows[number] = file.Object(number, "<< /Filter /FlateDecode " + Flate(new string('q', 4000)));
        }

        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 5000 } };

        using var document = new PdfReader(options).Open(file.Bytes);
        var report = new PdfValidator().Validate(document);

        Single(report, PdfValidationRuleIds.StreamCheckedInPart).Message.Should().MatchRegex(
            @"^The content rules read and decoded \d+ bytes of the document's streams, as much as PdfReaderLimits\.MaxContentCheckLength lets them: the data of the 2 streams from object 6 0 on was not checked\.$");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.LimitContentCheck)
            .Which.Message.Should().EndWith("Raise PdfReaderLimits.MaxContentCheckLength to read past it.");

        var throwing = options with { ThrowOnLimit = true };
        using var strict = new PdfReader(throwing).Open(file.Bytes);
        var thrown = FluentActions.Invoking(() => new PdfValidator().Validate(strict)).Should().Throw<PdfLimitExceededException>().Which;
        thrown.Code.Should().Be(PdfDiagnosticCodes.LimitContentCheck);
        thrown.LimitName.Should().Be(nameof(PdfReaderLimits.MaxContentCheckLength));
    }

    [Fact]
    public void What_a_filter_before_the_last_decodes_counts_toward_the_content_check_bound()
    {
        // Flate data that decodes to 100,000 spaces, which ASCIIHex decodes to nothing: the last filter's output is empty,
        // and what the Flate step passed along is what the check weighs.
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents [4 0 R 5 0 R]");
        var data = FlateData(new string(' ', 100_000));

        for (var number = 4; number <= 5; number++)
        {
            rows[number] = file.Object(number, "<< /Filter [/FlateDecode /ASCIIHexDecode] /Length " + data.Length + " >>\nstream\n" + data + "\nendstream");
        }

        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 50_000 } };

        using var document = new PdfReader(options).Open(file.Bytes);
        var report = new PdfValidator().Validate(document);

        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleIds.StreamCheckedInPart && finding.Message.Contains("from object 5 0 on", StringComparison.Ordinal), Describe(report));
        document.Diagnostics.Contains(PdfDiagnosticCodes.LimitContentCheck).Should().BeTrue();
    }

    [Theory]
    [InlineData(20_000, 10_000, 1_000_000, 1)]
    [InlineData(4_000, 10_000, 1_000_000, 2)]
    [InlineData(4_000, 3_000, 1_000_000, 1)]
    [InlineData(20_000, 10_000, 1_000, 0)]
    public void The_encoded_data_read_counts_toward_the_content_check_bound_within_max_stream_length(
        int bound, int spaces, int maxStreamLength, int left)
    {
        // ASCIIHex data of spaces decodes to nothing: what the check weighs is the data it reads, which MaxStreamLength cuts.
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents [4 0 R 5 0 R 6 0 R]");

        for (var number = 4; number <= 6; number++)
        {
            rows[number] = file.Object(number, "<< /Filter /ASCIIHexDecode /Length " + spaces + " >>\nstream\n" + new string(' ', spaces) + "\nendstream");
        }

        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = bound, MaxStreamLength = maxStreamLength } };

        using var document = new PdfReader(options).Open(file.Bytes);
        var report = new PdfValidator().Validate(document);

        var notChecked = report.Findings.Where(finding => finding.RuleId == PdfValidationRuleIds.StreamCheckedInPart && finding.Message.StartsWith("The content rules", StringComparison.Ordinal)).ToList();
        notChecked.Should().HaveCount(left == 0 ? 0 : 1, Describe(report));

        if (left > 0)
        {
            notChecked[0].Message.Should().Contain(left == 1 ? "the 1 stream from object 6 0 on" : "the 2 streams from object 5 0 on");
        }
    }

    [Fact]
    public void A_bound_spent_exactly_leaves_the_next_stream_unchecked()
    {
        // The first stream weighs its 1,000 bytes of data and nothing decoded: a bound of 1,000 is spent once it is checked.
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents [4 0 R 5 0 R]");

        for (var number = 4; number <= 5; number++)
        {
            rows[number] = file.Object(number, "<< /Filter /ASCIIHexDecode /Length 1000 >>\nstream\n" + new string(' ', 1000) + "\nendstream");
        }

        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1000 } };

        using var document = new PdfReader(options).Open(file.Bytes);

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.StreamCheckedInPart).Message.Should().Contain("the 1 stream from object 5 0 on");
    }

    [Fact]
    public void A_predictors_rows_are_judged_though_the_check_keeps_no_output()
    {
        // Two PNG rows of 4 bytes, the second naming filter type 9, which PNG does not define: the predictor reads the Flate
        // step's output, which the check keeps for it.
        var rows = new byte[] { 0, 1, 2, 3, 4, 9, 5, 6, 7, 8 };
        var data = FlateData(Encoding.Latin1.GetString(rows));
        var report = Validate(WithContent("<< /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 4 >> /Length " + data.Length + " >>\nstream\n" + data + "\nendstream"));

        Single(report, PdfValidationRuleIds.StreamDataLost).Message.Should().Contain("PNG does not define");
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void A_hidden_ends_decodings_count_toward_the_content_check(bool checksumWrong, int decodings)
    {
        // Flate data followed by white space that only a hidden length says is the data's: the check decodes it once to tell
        // whether its body ends there, and, where its checksum disagrees, once more without the white space; the step takes
        // the first decoding's outcome rather than decoding the same data a third time (#828): each decoding is weighed.
        var data = Encoding.Latin1.GetBytes(FlateData(new string('q', 10_000)));

        if (checksumWrong)
        {
            data[^1] ^= 0xFF;
        }

        var stream = new PdfStream(Dictionaries.Of((PdfName.Filter, PdfName.FlateDecode)), new HiddenEndData([.. data, .. "  \n"u8.ToArray()]));

        PdfFilterPipeline.Check(stream, new PdfDiagnostics(), out _, out _).Should().Be(decodings * 10_000L);
    }

    [Fact]
    public void A_hidden_end_whose_deflate_body_runs_on_weighs_both_decodings()
    {
        // Flate data that lost its tail, followed by white space only a hidden length says is the data's: the check decodes
        // it once to tell whether its body ends there, which it does not — the white space read as deflate data —, then the
        // step decodes it without the white space: each decoding is weighed.
        var whole = Encoding.Latin1.GetBytes(FlateData(string.Join(' ', Enumerable.Range(0, 5_000))));
        var cut = whole[..(whole.Length / 2)];
        FlateFilter.TryDecode(cut, out var decoded, out _, out var ending, out _, out _, int.MaxValue).Should().BeTrue();
        ending.Should().Be(FlateEnding.TailLost);
        decoded.Should().NotBeEmpty();
        byte[] hiddenEnd = [.. cut, .. "  \n"u8.ToArray()];
        FlateFilter.TryDecode(hiddenEnd, out var first, out _, out _, out _, out _, int.MaxValue).Should().BeTrue();
        var stream = new PdfStream(Dictionaries.Of((PdfName.Filter, PdfName.FlateDecode)), new HiddenEndData(hiddenEnd));

        PdfFilterPipeline.Check(stream, new PdfDiagnostics(), out _, out _).Should().Be((long)first.Length + decoded.Length);
    }

    [Fact]
    public void A_hidden_ends_line_ending_search_runs_once_for_the_step_and_once_without_the_white_space()
    {
        // Incompressible data, whose deflate body holds many line feeds and carriage returns, its checksum flipped: each
        // decoding of it searches every end-of-line edit, the costliest part of it. The check decodes it once to tell whether
        // its body ends before the white space, and once without the white space; the step takes the first's outcome rather
        // than searching the same data a third time (#828).
        var random = new Random(828);
        var content = new byte[20_000];
        random.NextBytes(content);
        var compressed = new MemoryStream();

        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(content);
        }

        byte[] data = [.. compressed.ToArray()];
        data[^1] ^= 0xFF;
        byte[] hiddenEnd = [.. data, .. "  \n"u8.ToArray()];
        var stream = new PdfStream(Dictionaries.Of((PdfName.Filter, PdfName.FlateDecode)), new HiddenEndData(hiddenEnd));
        PdfFilterPipeline.Check(stream, new PdfDiagnostics(), out _, out _);
        FlateFilter.TryDecode(data, out _, out _, out var ending, out _, out _, int.MaxValue).Should().BeTrue();
        ending.Should().Be(FlateEnding.ChecksumMismatch, "no edit makes the checksum agree, so every candidate is searched");

        var one = Allocations.Least(() => FlateFilter.TryDecode(hiddenEnd, out _, out _, out _, out _, out _, int.MaxValue), out _);
        var checking = Allocations.Least(() => PdfFilterPipeline.Check(stream, new PdfDiagnostics(), out _, out _), out var produced);

        produced.Should().Be(2L * content.Length);
        checking.Should().BeLessThan(one * 9 / 4, "two decodings search, not three: a third, keeping nothing, would add some two fifths");
    }

    /// <summary>Stream data whose end a guard hides, as a search took it up to an <c>endstream</c> nothing confirmed.</summary>
    private sealed class HiddenEndData(byte[] bytes) : PdfStreamData
    {
        public override int Length => bytes.Length;

        internal override bool EndHidden => true;

        public override ReadOnlyMemory<byte> GetBytes() => bytes;
    }

    [Fact]
    public void The_content_rules_left_out_read_no_stream_data_and_the_report_names_them()
    {
        var data = Encoding.Latin1.GetBytes(FlateData(Content));
        data[^1] ^= 0xFF;
        var file = WithContent("<< /Filter /FlateDecode /Length " + data.Length + " >>\nstream\n" + Encoding.Latin1.GetString(data) + "\nendstream");

        using var document = new PdfReader().Open(file);
        var report = new PdfValidator(new PdfValidatorOptions { IncludeContentRules = false }).Validate(document);

        report.Findings.Should().BeEmpty();
        report.SkippedRuleIds.Should().Equal(
            PdfValidationRuleIds.StreamDataLost,
            PdfValidationRuleIds.StreamDataMalformed,
            PdfValidationRuleIds.StreamCheckedInPart,
            PdfValidationRuleIds.SignatureForbiddenChange,
            PdfValidationRuleIds.SignatureUnexplainedChange,
            PdfValidationRuleIds.SignatureCheckedInPart);
        document.Diagnostics.Contains(PdfDiagnosticCodes.FilterChecksumMismatch).Should().BeFalse("no stream was decoded");
        ValidationProfile.Structural.ContentRuleIds.Should().Equal(report.SkippedRuleIds);
        PdfValidatorOptions.Default.IncludeContentRules.Should().BeTrue();
    }

    [Fact]
    public void An_encrypted_documents_streams_are_not_judged_by_the_content_rules_and_the_report_says_so()
    {
        // The data waits for decryption (M16): what it decodes to says nothing of the file, and one finding says it was left.
        var data = Encoding.Latin1.GetBytes(FlateData(Content));
        data[^1] ^= 0xFF;
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents 4 0 R");
        rows[4] = file.Object(4, "<< /Filter /FlateDecode /Length " + data.Length + " >>\nstream\n" + Encoding.Latin1.GetString(data) + "\nendstream");
        rows[5] = file.Object(5, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>");
        file.Table(6, rows, "/Size 6 /Root 1 0 R /Encrypt 5 0 R /ID [<01> <01>]");

        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(file.Bytes);
        var report = new PdfValidator().Validate(document);

        report.Contains(PdfValidationRuleIds.StreamDataMalformed).Should().BeFalse(Describe(report));
        report.Contains(PdfValidationRuleIds.StreamDataLost).Should().BeFalse(Describe(report));
        var left = report.Findings.Should().ContainSingle(finding => finding.RuleId == PdfValidationRuleIds.StreamCheckedInPart).Subject;
        left.Message.Should().Be("The document is encrypted, and the content rules do not decrypt: the data of 1 stream, the first in object 4 0, was not checked.");
        left.Location.Object.Should().Be(new PdfObjectId(4, 0));
        left.Location.Position.Should().BePositive();
    }

    [Fact]
    public void Checking_a_streams_data_keeps_none_of_what_it_decodes_to()
    {
        // 4 MB of decoded data, counted rather than held: the check allocates its inflater and buffers' bookkeeping, a few
        // kilobytes, not the output.
        var stream = new PdfStream(Dictionaries.Of((PdfName.Filter, PdfName.FlateDecode)), PdfStreamData.FromMemory(Encoding.Latin1.GetBytes(FlateData(new string('q', 4 * 1024 * 1024)))));
        PdfFilterPipeline.Check(stream, new PdfDiagnostics(), out _, out _);

        var allocated = Allocations.Least(() => PdfFilterPipeline.Check(stream, new PdfDiagnostics(), out _, out _), out var decoded);

        decoded.Should().Be(4 * 1024 * 1024);
        allocated.Should().BeLessThan(64 * 1024);
    }

    /// <summary>A one-page document whose page's content is object 4, <paramref name="body"/>.</summary>
    private static byte[] WithContent(string body)
    {
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents 4 0 R");
        rows[4] = file.Object(4, body);
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// A one-page document whose catalog, page tree and page lie in object stream 5, its <c>/Length</c> off by
    /// <paramref name="lengthOff"/> and its <c>stream</c> keyword followed by <paramref name="afterKeyword"/> before the end
    /// of line, indexed by cross-reference stream 6; the catalog names the object stream when <paramref name="reached"/>.
    /// </summary>
    private static byte[] InObjectStream(int lengthOff, string afterKeyword, bool reached = false)
    {
        var members = new[]
        {
            (1, reached ? "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
        };
        var header = new StringBuilder();
        var contents = new StringBuilder();

        foreach (var (member, body) in members)
        {
            header.Append(System.Globalization.CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
            contents.Append(body).Append(' ');
        }

        var data = header.ToString() + contents;
        var file = new HandWrittenFile();
        var at = file.Object(
            5,
            System.FormattableString.Invariant(
                $"<< /Type /ObjStm /N 3 /First {header.Length} /Length {data.Length + lengthOff} >>\nstream{afterKeyword}\n{data}\nendstream"));
        file.CrossReferenceStream(6, 7, new() { [1] = (2, 5, 0), [2] = (2, 5, 1), [3] = (2, 5, 2), [5] = (1, at, 0) }, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>A one-page document whose page draws image 5, an image of one pixel with <paramref name="entries"/>.</summary>
    private static byte[] WithImage(string entries)
    {
        var file = new HandWrittenFile();
        var rows = Skeleton(file, "/Contents 4 0 R", "/XObject << /Im0 5 0 R >>");
        rows[4] = file.Object(4, "<< /Length 26 >>\nstream\nq 1 0 0 1 0 0 cm /Im0 Do Q\nendstream");
        var data = entries.Contains("ASCIIHex", StringComparison.Ordinal) ? "00>" : "\0";
        rows[5] = file.Object(5, "<< /Type /XObject /Subtype /Image /Width 1 /Height 1 " + entries + " /Length " + data.Length + " >>\nstream\n" + data + "\nendstream");
        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>Writes the catalog, the page tree and its one page, which holds <paramref name="page"/>, and gives their rows.</summary>
    private static Dictionary<int, long> Skeleton(HandWrittenFile file, string page, string resources = "") => new()
    {
        [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
        [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
        [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << " + resources + " >> " + page + " >>"),
    };

    /// <summary>Gives the zlib encoding of <paramref name="text"/>, as Latin-1 text.</summary>
    private static string FlateData(string text)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal))
        {
            zlib.Write(Encoding.Latin1.GetBytes(text));
        }

        return Encoding.Latin1.GetString(output.ToArray());
    }

    /// <summary>Gives the rest of a Flate stream's dictionary, its <c>/Length</c> and closing, and its data.</summary>
    private static string Flate(string text)
    {
        var data = FlateData(text);
        return "/Length " + data.Length + " >>\nstream\n" + data + "\nendstream";
    }

    private static PdfValidationFinding Single(PdfValidationReport report, string ruleId)
    {
        report.Findings.Where(finding => finding.RuleId == ruleId).Should().ContainSingle(Describe(report));
        return report.Findings.Single(finding => finding.RuleId == ruleId);
    }

    private static string Describe(PdfValidationReport report) => string.Join("; ", report.Findings);

    private static PdfValidationReport Validate(byte[] file, PdfReaderOptions? options = null)
    {
        using var document = new PdfReader(options).Open(file);
        return new PdfValidator().Validate(document);
    }
}
