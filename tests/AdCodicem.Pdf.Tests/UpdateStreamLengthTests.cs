using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The streams an incremental update writes again after an index the reader rebuilt (#1363): those whose <c>/Length</c> the
/// reader corrected, under their own number and generation, the length their data has and the bytes the file encodes them in;
/// and those it leaves where they are.
/// </summary>
public sealed class UpdateStreamLengthTests
{
    private const string Data = "BT /F1 12 Tf (Some text) Tj ET";

    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName Length = PdfName.Get("Length");

    private static PdfSaveOptions Incremental { get; } = new() { Mode = PdfSaveMode.Incremental };

    [Theory]
    [InlineData("/Length 3")]
    [InlineData("/Length 32")]
    [InlineData("/Length 90000")]
    [InlineData("/Length -4")]
    [InlineData("/Length (thirty)")]
    [InlineData("/Length 8 0 R")]
    [InlineData("/Length 99 0 R")]
    [InlineData("")]
    public void A_stream_whose_length_the_reader_corrected_is_written_again_under_its_own_number(string length)
    {
        var input = Rebuilt(StreamBody(length));

        var (result, output) = Edit(input);

        result.ObjectsWritten.Should().Be(2, "the object added and the stream");
        Tail(output, input).Should().Contain($"4 0 obj\n<</Length {Data.Length}>>\nstream\n{Data}\nendstream");
        using var updated = new PdfReader().Open(output);
        ShouldReadSound(updated, 4, Data);
    }

    [Fact]
    public void A_file_whose_index_was_read_keeps_its_wrong_length()
    {
        var input = Objects(StreamBody("/Length 3")).BuildClassic(1);

        var (result, output) = Edit(input);

        result.ObjectsWritten.Should().Be(1);
        Tail(output, input).Should().NotContain("stream");
    }

    [Fact]
    public void An_empty_change_set_writes_a_rebuilt_file_as_it_is()
    {
        var input = Rebuilt(StreamBody("/Length 3"));
        using var document = new PdfReader().Open(input);
        _ = document.GetObject(4);
        document.WasRepaired.Should().BeTrue();
        var output = new MemoryStream();

        document.Save(output, Incremental).ObjectsWritten.Should().Be(0);

        output.ToArray().Should().Equal(input);
    }

    [Fact]
    public void A_version_raised_with_no_edit_writes_the_streams_again_too()
    {
        using var document = new PdfReader().Open(Rebuilt(StreamBody("/Length 3")));
        var output = new MemoryStream();

        _ = document.Save(output, Incremental with { Version = PdfOutputVersion.Pdf20 });

        using var updated = new PdfReader().Open(output.ToArray());
        ShouldReadSound(updated, 4, Data);
    }

    [Fact]
    public void A_length_several_streams_name_is_left_as_it_is_and_only_the_stream_it_is_wrong_for_written_again()
    {
        // Object 8 is right for stream 5, three bytes long, and wrong for stream 4.
        var input = Objects(StreamBody("/Length 8 0 R")).WithObject(5, StreamBody("/Length 8 0 R", "q Q")).BuildClassic(1, includeXRef: false);

        var (result, output) = Edit(input);

        result.ObjectsWritten.Should().Be(2);
        Tail(output, input).Should().NotContain("\n8 0 obj").And.NotContain("\n5 0 obj");
        using var updated = new PdfReader().Open(output);
        ShouldReadSound(updated, 4, Data);
        ShouldReadSound(updated, 5, "q Q");
        updated.GetObject(8).Should().Be(PdfInteger.Create(3));
    }

    [Fact]
    public void An_object_stream_is_written_again_and_a_cross_reference_stream_is_not()
    {
        // Both streams' lengths are wrong and nothing says where the index is: the members of object stream 9 are read from it,
        // and the rows of cross-reference stream 10 stand for nothing any more.
        var text = Encoding.Latin1.GetString(Objects(StreamBody("/Length 30")).BuildWithXRefStream(1, compressedObjects: [2, 3]));
        text = text[..text.LastIndexOf("startxref", StringComparison.Ordinal)];
        var container = text.IndexOf("/Type /ObjStm", StringComparison.Ordinal);
        var table = text.IndexOf("/Type /XRef", StringComparison.Ordinal);
        text = WithLength(WithLength(text, table), container);
        var input = Encoding.Latin1.GetBytes(text);

        var (result, output) = Edit(input);

        result.CrossReference.Stream.Should().BeTrue();
        Tail(output, input).Should().Contain("9 0 obj\n<</Type /ObjStm").And.NotContain("\n10 0 obj");
        using var updated = new PdfReader().Open(output);
        updated.WasRepaired.Should().BeFalse();
        ((PdfDictionary)updated.GetObject(3)).IsOfType(PdfName.Get("Page")).Should().BeTrue();
        updated.Reader.TryGetStreamLengthFault(9, out _).Should().BeFalse();
        updated.Reader.Index.TryGet(3, out var member).Should().BeTrue();
        member.Kind.Should().Be(XRefEntryKind.Compressed, "the members stay where they were, in the stream written again");

        static string WithLength(string text, int from)
        {
            var at = text.IndexOf("/Length ", from, StringComparison.Ordinal) + "/Length ".Length;
            var end = text.IndexOf(' ', at);
            return text[..at] + "7" + text[end..];
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stream_the_change_set_writes_or_removes_is_not_written_from_the_file(bool removed)
    {
        var input = Rebuilt(StreamBody("/Length 3"));
        using var document = new PdfReader().Open(input);

        if (removed)
        {
            document.RemoveObject(new PdfObjectId(4));
        }
        else
        {
            document.SetObject(new PdfObjectId(4), PdfInteger.Create(12));
        }

        var output = new MemoryStream();
        var result = document.Save(output, Incremental);

        document.WasRepaired.Should().BeTrue();
        result.ObjectsWritten.Should().Be(removed ? 0 : 1);
        Tail(output.ToArray(), input).Should().NotContain("stream");
    }

    [Fact]
    public void A_stream_keeps_the_generation_its_header_gives()
    {
        var text = Encoding.Latin1.GetString(Rebuilt(StreamBody("/Length 3")))
            .Replace("4 0 obj", "4 2 obj", StringComparison.Ordinal).Replace("4 0 R", "4 2 R", StringComparison.Ordinal);
        var input = Encoding.Latin1.GetBytes(text);

        var (_, output) = Edit(input);

        Tail(output, input).Should().Contain("4 2 obj\n");
        using var updated = new PdfReader().Open(output);
        updated.WasRepaired.Should().BeFalse();
        updated.GetObject(new PdfObjectId(4, 2)).Should().BeOfType<PdfStream>().Which.RawLength.Should().Be(Data.Length);
    }

    [Theory]
    [InlineData("/Length 3", true)]
    [InlineData("/Length 30", false)]
    public void A_stream_with_no_endstream_is_written_again_where_its_endobj_ends_other_data_than_declared(string length, bool again)
    {
        var input = Rebuilt($"<< {length} >>\nstream\n{Data}");

        var (result, output) = Edit(input);

        result.ObjectsWritten.Should().Be(again ? 2 : 1);
        using var updated = new PdfReader().Open(output);
        updated.WasRepaired.Should().BeFalse();
        updated.GetObject(4).Should().BeOfType<PdfStream>().Which.GetRawBytes().ToArray().Should().StartWith(Encoding.ASCII.GetBytes(Data));
    }

    [Fact]
    public void A_stream_whose_length_a_guard_left_out_of_the_index_is_left_where_it_is()
    {
        // The guard keeps object 8, the length, out of the rebuilt index: the endstream the data holds ends it, or its own does,
        // and which is the guard's to hide. Raised, the length is read, and is right.
        var data = $"q\nendstream\n{Data}";
        var builder = Objects(StreamBody("/Length 8 0 R", data), lengthObject: data.Length);
        var input = builder.BuildClassic(1, includeXRef: false);
        var limits = PdfReaderLimits.Default with { MaxIndexEntries = 5 };

        var (result, output) = Edit(input, new PdfReaderOptions { Limits = limits });

        result.ObjectsWritten.Should().Be(1);
        Tail(output, input).Should().NotContain("stream");
    }

    [Theory]
    [InlineData(EndStreamState.Found, StreamLengthForm.Integer, true)]
    [InlineData(EndStreamState.MissingBeforeEndObj, StreamLengthForm.Integer, true)]
    [InlineData(EndStreamState.MissingBeforeNextObject, StreamLengthForm.Absent, true)]
    [InlineData(EndStreamState.MissingBeforeEndOfFile, StreamLengthForm.ObjectMissing, true)]
    [InlineData(EndStreamState.NotSearched, StreamLengthForm.Integer, false)]
    [InlineData(EndStreamState.PastPlacedObject, StreamLengthForm.Integer, false)]
    [InlineData(EndStreamState.ReadEmpty, StreamLengthForm.Integer, false)]
    [InlineData(EndStreamState.Found, StreamLengthForm.ObjectUnindexed, false)]
    [InlineData(EndStreamState.MissingBeforeEndObj, StreamLengthForm.ObjectCut, false)]
    public void A_length_is_corrected_where_the_file_ends_the_data_not_a_guard_or_a_bound(object endStream, object form, bool corrected)
    {
        var fault = new StreamLengthFault { Form = (StreamLengthForm)form, Declared = 3, Taken = 30, EndStream = (EndStreamState)endStream, DataStart = 100 };

        StreamLengthJudge.IsCorrected(fault).Should().Be(corrected);
        StreamLengthJudge.IsCorrected(fault with { Declared = 30 }).Should().BeFalse("the declared length is the one taken");
        StreamLengthJudge.IsCorrected(fault with { Declared = 31 }).Should().Be(corrected && fault.EndStream != EndStreamState.MissingBeforeNextObject, "the next object may be the data's own");
        StreamLengthJudge.IsCorrected(fault with { Taken = int.MaxValue }).Should().BeFalse("the data may go on past what the reader counts");
        StreamLengthJudge.IsCorrected(fault with { Taken = int.MaxValue - 1 }).Should().Be(corrected, "the reader counted the data whole");
    }

    [Fact]
    public void A_file_attached_as_it_is_is_not_cut_at_its_first_object()
    {
        // The attached file's object 40 is where the search for the data's end stops, well before the /Length.
        const string Attached = "%PDF-1.4\n40 0 obj\n<< /Type /Catalog >>\nendobj\n";
        var input = Rebuilt(StreamBody($"/Length {Attached.Length - 3}", Attached));

        var (result, output) = Edit(input);

        result.ObjectsWritten.Should().Be(1);
        Tail(output, input).Should().NotContain("4 0 obj");
    }

    [Fact]
    public void A_repair_that_writes_the_index_again_corrects_the_lengths_its_plan_says_alone()
    {
        var input = Rebuilt(StreamBody("/Length 3"));
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Conservative });
        var token = TestContext.Current.CancellationToken;
        var plan = repairer.Analyze(document, cancellationToken: token);
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex);
        var length = plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RecomputeStreamLength).Subject;
        var whole = new MemoryStream();
        var narrowed = new MemoryStream();

        _ = repairer.Apply(plan, whole, cancellationToken: token);
        _ = repairer.Apply(plan.Without(length), narrowed, cancellationToken: token);

        Tail(whole.ToArray(), input).Should().Contain("4 0 obj");
        Tail(narrowed.ToArray(), input).Should().NotContain("4 0 obj");
    }

    [Fact]
    public void A_repair_that_leaves_the_index_alone_corrects_no_length_it_reports_left_alone()
    {
        // The page refers to object 90, which the file lacks: the one remedy kept.
        var input = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Rebuilt(StreamBody("/Length 3"))).Replace("/Contents 4 0 R", "/Contents 4 0 R /Metadata 90 0 R", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Conservative });
        var token = TestContext.Current.CancellationToken;
        var plan = repairer.Analyze(document, cancellationToken: token);
        var output = new MemoryStream();

        foreach (var remedy in plan.Remedies.Where(remedy => remedy.Kind is PdfRepairRemedyKind.RebuildIndex or PdfRepairRemedyKind.RecomputeStreamLength).ToList())
        {
            plan = plan.Without(remedy);
        }

        var report = repairer.Apply(plan, output, cancellationToken: token);

        report.LeftAlone.Should().Contain(left => left.Remedy != null && left.Remedy.Kind == PdfRepairRemedyKind.RecomputeStreamLength);
        Tail(output.ToArray(), input).Should().Contain("3 0 obj").And.NotContain("4 0 obj");
    }

    [Fact]
    public void An_update_a_certification_allows_is_not_refused_for_the_streams_it_writes_again()
    {
        // Font 8's row points one object early, so that reading it rebuilds the index once the history was read: the
        // certification, which allows no change, is judged. Content stream 7 declares 10 bytes; an object nothing refers to is added.
        var bytes = SignedHistory.Signed(docMdp: "1");
        var text = Encoding.Latin1.GetString(bytes);
        var row = (text.IndexOf("\n8 0 obj", StringComparison.Ordinal) + 1).ToString("D10", CultureInfo.InvariantCulture) + " 00000 n";
        Encoding.ASCII.GetBytes("0000000009").CopyTo(bytes, text.IndexOf(row, text.LastIndexOf("\nxref", StringComparison.Ordinal), StringComparison.Ordinal));
        var length = text.IndexOf("/Length ", text.IndexOf("\n7 0 obj", StringComparison.Ordinal), StringComparison.Ordinal) + "/Length ".Length;
        Encoding.ASCII.GetBytes("10").CopyTo(bytes, length);
        using var document = new PdfReader().Open(bytes);
        var signature = document.GetSignatures()[0];
        signature.Revision.Should().Be(0);
        _ = document.AddObject(new PdfDictionary());
        _ = document.GetObject(8);
        document.WasRepaired.Should().BeTrue();
        var output = new MemoryStream();

        var result = document.Save(output, Incremental);

        Tail(output.ToArray(), bytes).Should().Contain("7 0 obj\n");
        result.Diagnostics.Contains(PdfDiagnosticCode.WriteSignatureInvalidated).Should().BeFalse();
        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ChangedAfterSignature);
        output.ToArray().AsSpan(0, bytes.Length).SequenceEqual(bytes).Should().BeTrue("the bytes signed stay where they are");
    }

    [Fact]
    public void Each_stream_written_again_is_a_unit_of_the_writing()
    {
        using var document = new PdfReader().Open(Objects(StreamBody("/Length 3")).WithObject(5, StreamBody("/Length 1")).BuildClassic(1, includeXRef: false));
        _ = document.AddObject(new PdfDictionary());
        var reports = new List<PdfProgress>();

        var result = document.Save(new MemoryStream(), Incremental, new Recorder(reports), TestContext.Current.CancellationToken);

        result.ObjectsWritten.Should().Be(3);
        reports.Last(report => report.Stage == PdfProgressStage.Writing).Should().Be(new PdfProgress(PdfProgressStage.Writing, 3, 3));
    }

    [Fact]
    public void What_was_read_before_and_a_second_save_change_no_byte()
    {
        var input = Objects(StreamBody("/Length 3")).WithObject(5, StreamBody("/Length 1")).BuildClassic(1, includeXRef: false);
        var (_, first) = Edit(input);
        using var document = new PdfReader().Open(input);
        _ = document.GetObject(5).Should().BeOfType<PdfStream>().Which.GetRawBytes();
        _ = document.AddObject(new PdfDictionary());
        var second = new MemoryStream();
        var third = new MemoryStream();

        _ = document.Save(second, Incremental);
        _ = document.Save(third, Incremental);

        second.ToArray().Should().Equal(first);
        third.ToArray().Should().Equal(first);
    }

    [Fact]
    public void A_save_canceled_as_it_corrects_the_lengths_reads_no_further_stream()
    {
        // Three hundred streams, more than the cache keeps, each past the window of the one before: canceled as the fourth
        // is read again, the save stops before it reads the fifth.
        var data = new string('q', 9_000);
        var builder = Objects(StreamBody("/Length 3", data));

        for (var number = 10; number < 310; number++)
        {
            _ = builder.WithObject(number, StreamBody("/Length 3", data));
        }

        var input = builder.BuildClassic(1, includeXRef: false);
        using var cancellation = new CancellationTokenSource();
        using var source = new CancelingSource(input, cancellation, 0);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        _ = document.AddObject(new PdfDictionary());
        source.CancelAtByte = Encoding.Latin1.GetString(input).IndexOf("\n12 0 obj", StringComparison.Ordinal) + 1;

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Incremental, cancellationToken: cancellation.Token))
            .Should().Throw<OperationCanceledException>();

        cancellation.IsCancellationRequested.Should().BeTrue();
        source.BytesSinceCancel.Should().BeLessThan(5 * data.Length, "the token is checked before each stream read again");
    }

    [Fact]
    public void A_length_noted_of_a_definition_the_index_no_longer_serves_has_no_stream_written_again()
    {
        // The update's section, stream 5, names its /Length through object 8, whose row falls in white space longer than the
        // guard on an object: opening stops there, and reading the section for the history rebuilds the index, which serves the
        // sound stream 5 written after it, before the section's own wrong length is noted under the same number.
        var first = Encoding.Latin1.GetString(Objects(StreamBody($"/Length {Data.Length}")).BuildClassic(1));
        var previous = first.LastIndexOf("\nxref", StringComparison.Ordinal) + 1;
        var added = $"{new string(' ', 4_000)}\n8 0 obj\n3\nendobj\n";
        var section = first.Length + added.Length;
        var rows = $"01{section:X8}0000 01{first.Length + 1_000:X8}0000";
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1_024 } };
        var input = Encoding.Latin1.GetBytes(
            first + added +
            $"5 0 obj\n<< /Type /XRef /Size 9 /Root 1 0 R /Prev {previous} /W [1 4 2] /Index [5 1 8 1] /Filter /ASCIIHexDecode /Length 8 0 R >>\nstream\n{rows}>\nendstream\nendobj\n" +
            $"5 0 obj\n{StreamBody("/Length 3", "q Q")}\nendobj\nstartxref\n{section}\n%%EOF\n");
        using var document = new PdfReader(options).Open(input);
        document.WasRepaired.Should().BeFalse();
        document.GetRevisions().Revisions.Should().HaveCount(2);
        document.WasRepaired.Should().BeTrue("the history read the section's /Length");
        _ = document.AddObject(new PdfDictionary());
        var output = new MemoryStream();

        var result = document.Save(output, Incremental);

        result.ObjectsWritten.Should().Be(2, "the object added and the section");
        Tail(output.ToArray(), input).Should().NotContain("5 0 obj");
    }

    [Fact]
    public void The_streams_whose_length_is_right_are_not_read_again()
    {
        // Three hundred sound streams, more than the cache keeps, and one whose length is wrong: once the numbers are scanned, the
        // save reads that one, and the file once, to copy it.
        var data = new string('q', 9_000);
        var builder = Objects(StreamBody("/Length 3"));

        for (var number = 10; number < 310; number++)
        {
            _ = builder.WithObject(number, StreamBody($"/Length {data.Length}", data));
        }

        var input = builder.BuildClassic(1, includeXRef: false);
        using var started = new CancellationTokenSource();
        using var source = new CancelingSource(input, started, 0);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        _ = document.AddObject(new PdfDictionary());

        // The source counts the bytes read from the save's first read on; the save has no token.
        source.CancelAtRead = source.Reads + 1;

        document.Save(new MemoryStream(), Incremental).ObjectsWritten.Should().Be(2);

        source.BytesSinceCancel.Should().BeInRange(input.Length / 2, input.Length * 3L / 2);
    }

    public static TheoryData<string> RebuiltDocuments =>
        [.. Corpus.PathsWhere(document => document.Expect is { Encrypted: false, IndexRebuilt: true, CatalogRecoverable: true })];

    [Theory]
    [MemberData(nameof(RebuiltDocuments))]
    public void An_update_of_a_rebuilt_document_leaves_no_wrong_length_and_every_stream_s_data(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(An_update_of_a_rebuilt_document_leaves_no_wrong_length_and_every_stream_s_data)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry);
        using var document = new PdfReader(options).Open(Corpus.Read(file));
        document.SetInfo(Info());
        document.WasRepaired.Should().BeTrue($"the index of {entry.Name} is rebuilt");
        var output = new MemoryStream();

        _ = document.Save(output, Incremental with { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });

        using var updated = new PdfReader(options).Open(output.ToArray());
        var metadata = (document.Catalog.GetRaw(PdfName.Metadata) as PdfReference)?.Id.Number;

        foreach (var number in document.ObjectNumbers)
        {
            // The packet is brought in step with the title, and a cross-reference stream stands for nothing any more.
            if (number == metadata || document.GetObject(number) is not PdfStream before || before.Dictionary.IsOfType(PdfName.XRef))
            {
                continue;
            }

            var after = updated.GetObject(number).Should().BeOfType<PdfStream>($"object {number} of {entry.Name} is still a stream").Subject;
            after.GetRawBytes().Span.SequenceEqual(before.GetRawBytes().Span).Should().BeTrue($"stream {number} of {entry.Name} keeps its data");
        }

        WronglyDeclared(updated).Should().BeEmpty($"every stream of {entry.Name} updated declares the length of its data");
        updated.WasRepaired.Should().BeFalse($"{entry.Name} updated opens without repair");
    }

    /// <summary>
    /// Gives the streams of <paramref name="document"/> whose <c>/Length</c> is not the length of the data read, but for the
    /// cross-reference streams: what an update writes again where the index was rebuilt.
    /// </summary>
    internal static IEnumerable<int> WronglyDeclared(PdfDocument document) => document.ObjectNumbers.Where(number =>
        document.GetObject(number) is PdfStream stream && !stream.Dictionary.IsOfType(PdfName.XRef) &&
        (stream.Dictionary.Get(Length) as PdfInteger)?.Value != stream.RawLength);

    /// <summary>Asserts that stream <paramref name="number"/> holds <paramref name="data"/> under a length the file confirms, with no repair.</summary>
    private static void ShouldReadSound(PdfDocument document, int number, string data)
    {
        var stream = document.GetObject(number).Should().BeOfType<PdfStream>().Subject;
        Encoding.Latin1.GetString(stream.GetRawBytes().Span).Should().Be(data);
        stream.Dictionary.GetRaw(Length).Should().NotBeNull();
        document.Reader.TryGetStreamLengthFault(number, out _).Should().BeFalse();
        document.WasRepaired.Should().BeFalse();
    }

    /// <summary>A page whose content is object 4, with <paramref name="stream"/> as its body, and object 8, an integer.</summary>
    private static TestPdfBuilder Objects(string stream, int lengthObject = 3) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Contents 4 0 R >>")
        .WithObject(4, stream)
        .WithObject(8, lengthObject.ToString(CultureInfo.InvariantCulture));

    /// <summary>The same file with no index: the reader rebuilds it.</summary>
    private static byte[] Rebuilt(string stream) => Objects(stream).BuildClassic(1, includeXRef: false);

    private static string StreamBody(string length, string data = Data) => $"<< {length} >>\nstream\n{data}\nendstream";

    private static PdfDictionary Info()
    {
        var info = new PdfDictionary();
        info.Set(Title, PdfString.FromText("Updated"));
        return info;
    }

    /// <summary>Adds an object nothing refers to, which alone the update has to write, and saves the update.</summary>
    private static (PdfSaveResult Result, byte[] Output) Edit(byte[] input, PdfReaderOptions? options = null)
    {
        using var document = new PdfReader(options ?? new PdfReaderOptions()).Open(input);
        _ = document.AddObject(new PdfDictionary());
        var output = new MemoryStream();
        var result = document.Save(output, Incremental);
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("the file is copied as it is");
        return (result, output.ToArray());
    }

    private static string Tail(byte[] output, byte[] input) => Encoding.Latin1.GetString(output.AsSpan(input.Length));

    private sealed class Recorder(List<PdfProgress> reports) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => reports.Add(value);
    }
}
