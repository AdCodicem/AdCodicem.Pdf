using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The repair of a document (M05, ADR 62): each remedy on a document that needs exactly it, in both modes; nothing changed
/// that no finding justifies; a repaired document needing no repair again; the caller's document left as it was.
/// </summary>
public sealed class RepairTests
{
    private const string Id = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

    private static readonly PdfRepairer Conservative = new();

    private static readonly PdfRepairer Rebuild = new(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });

    public static TheoryData<PdfRepairMode> Modes => [PdfRepairMode.Conservative, PdfRepairMode.Rebuild];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A one-page document every reader takes as sound.</summary>
    private static TestPdfBuilder Sound() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
        .Stream(4, string.Empty, "BT ET");

    [Fact]
    public void A_sound_document_gives_an_empty_plan_and_is_written_byte_for_byte()
    {
        var input = Sound().BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();
        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        plan.IsEmpty.Should().BeTrue(string.Join("; ", plan.Validation.Findings));
        report.IsEmpty.Should().BeTrue();
        report.Revision.Should().BeNull();
        output.ToArray().Should().Equal(input);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_missing_index_is_rebuilt(PdfRepairMode mode) =>
        RepairsExactly(Sound().BuildClassic(1, includeXRef: false), PdfRepairRemedyKind.RebuildIndex, mode);

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_index_whose_offsets_are_wrong_is_rebuilt(PdfRepairMode mode) =>
        RepairsExactly(Sound().BuildClassic(1, offsetError: 7, trailerEntries: Id), PdfRepairRemedyKind.RebuildIndex, mode);

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_index_whose_offsets_name_the_white_space_before_each_object_is_written_at_each_header(PdfRepairMode mode)
    {
        // Every row names the line feed before its object, as Microsoft Print to PDF writes them (#846).
        var input = Sound().BuildClassic(1, offsetError: -1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, mode);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();
        _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);
        var written = output.ToArray();
        using var repaired = new PdfReader().Open(written);

        foreach (var number in new[] { 1, 2, 3, 4 })
        {
            repaired.Reader.Index.TryGet(number, out var entry).Should().BeTrue();
            var header = Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{number} 0 obj"));
            written.AsSpan((int)entry.Offset).StartsWith(header).Should().BeTrue($"the index names object {number} at its header's first byte ({mode})");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_index_whose_offsets_name_a_long_run_of_white_space_before_each_object_is_written_at_each_header(PdfRepairMode mode)
    {
        // Each row names the start of a run of white space longer than the first bytes a header is read in (#846).
        var padding = new string(' ', 300) + "\n";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>",
            "<< /Length 5 >>\nstream\nBT ET\nendstream",
        };
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new List<int>();

        for (var index = 0; index < objects.Length; index++)
        {
            offsets.Add(text.Length);
            text.Append(CultureInfo.InvariantCulture, $"{padding}{index + 1} 0 obj\n{objects[index]}\nendobj\n");
        }

        var xref = text.Length;
        text.Append("xref\n0 5\n0000000000 65535 f \n");

        foreach (var offset in offsets)
        {
            text.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 5 /Root 1 0 R {Id} >>\nstartxref\n{xref}\n%%EOF\n");
        var input = Encoding.ASCII.GetBytes(text.ToString());

        RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, mode);
    }

    [Fact]
    public void A_section_listing_an_object_again_names_the_header_a_row_names_the_white_space_before_and_no_other()
    {
        // Object 1 starts at 15: "%PDF-1.7\n" and a binary comment line before it.
        using var document = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id));
        var reader = document.Reader;
        var reading = new AdCodicem.Pdf.IO.XRef.HeaderReading(reader.HeaderReadingAllowance);

        reader.HeaderStartOf(1, AdCodicem.Pdf.IO.XRef.XRefEntry.Regular(14, 0), reading).Should().Be(15, "the row names the line feed before the header");
        reader.HeaderStartOf(1, AdCodicem.Pdf.IO.XRef.XRefEntry.Regular(15, 0), reading).Should().Be(15, "the row names the header");
        reader.HeaderStartOf(2, AdCodicem.Pdf.IO.XRef.XRefEntry.Regular(14, 0), reading).Should().Be(14, "the header there is another object's");
        reader.HeaderStartOf(1, AdCodicem.Pdf.IO.XRef.XRefEntry.Regular(1_000_000, 0), reading).Should().Be(1_000_000, "no byte of the file lies there");
        reader.HeaderStartOf(1, AdCodicem.Pdf.IO.XRef.XRefEntry.Found(14, 0), reading).Should().Be(14, "the reader found the object there");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_stream_whose_length_lies_is_written_under_its_real_length(PdfRepairMode mode)
    {
        var input = Sound()
            .WithObject(5, "<< /Length 2 >>\nstream\nBT ET\nendstream")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .BuildClassic(6, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RecomputeStreamLength, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_reference_to_an_object_the_file_lacks_is_written_null(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null, "the references written null are counted");
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == 0, "the page draws with the font it lost");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_object_without_endobj_is_written_as_recovered(PdfRepairMode mode)
    {
        var input = Encoding.ASCII.GetString(Sound().BuildClassic(1, trailerEntries: Id));
        var damaged = Encoding.ASCII.GetBytes(input.Replace("/Count 1 >>\nendobj", "/Count 1 >>\n      ", StringComparison.Ordinal));

        RepairsExactly(damaged, PdfRepairRemedyKind.ReconstructObject, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_size_too_large_is_computed_again(PdfRepairMode mode)
    {
        var input = Encoding.ASCII.GetString(Sound().BuildClassic(1, trailerEntries: Id));
        var damaged = Encoding.ASCII.GetBytes(input.Replace("/Size 5 ", "/Size 9 ", StringComparison.Ordinal));

        RepairsExactly(damaged, PdfRepairRemedyKind.RecomputeSize, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_missing_identifier_is_derived(PdfRepairMode mode) =>
        // A 2.0 file requires one.
        RepairsExactly(Sound().BuildClassic(1, version: "2.0"), PdfRepairRemedyKind.DeriveId, mode);

    [Fact]
    public void A_missing_identifier_of_a_file_with_several_revisions_is_derived_in_an_update_that_keeps_them()
    {
        var input = TestPdfBuilder.AppendIncrementalUpdate(
            Sound().BuildClassic(1, version: "2.0"),
            1,
            [(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Resources << >> /Contents 4 0 R >>")]);

        var report = RepairsExactly(input, PdfRepairRemedyKind.DeriveId, PdfRepairMode.Conservative);
        using var repaired = Repaired(input, PdfRepairMode.Conservative, out _);

        report.Revision.Should().Be(2, "the update follows the two revisions the file has");
        report.Losses.Should().BeEmpty();
        repaired.GetRevisions(cancellationToken: Token).Revisions.Should().HaveCount(3, "the update names the file's newest section by /Prev");
        repaired.Trailer.GetRaw(PdfName.ID).Should().BeOfType<PdfArray>();
    }

    [Fact]
    public void A_missing_identifier_beside_another_remedy_rides_on_its_update()
    {
        var input = Sound()
            .WithObject(5, "<< /Length 2 >>\nstream\nBT ET\nendstream")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .BuildClassic(6, version: "2.0");
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);

        report.Applied.Select(remedy => remedy.Kind).Should().BeEquivalentTo([PdfRepairRemedyKind.RecomputeStreamLength, PdfRepairRemedyKind.DeriveId]);
        appended.Should().Contain("5 0 obj").And.NotContain("6 0 obj", "the stream's update carries the identifier: the catalog is not written again");
    }

    [Fact]
    public void A_missing_identifier_beside_an_index_written_again_rides_on_that_index()
    {
        var input = Sound().BuildClassic(1, offsetError: 7, version: "2.0");
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.DeriveId);
        report.Revision.Should().Be(0, "the index written again starts the history again");
        appended.Should().NotContain(" obj", "the section lists the objects where they are: nothing is written again");
    }

    /// <summary>
    /// A document whose object 5, which the catalog names, the reader cannot produce: its row leads to bytes that hold no
    /// object (<c>entry</c>), or to an object stream whose header does not list it (<c>member</c>), or to one whose header
    /// cannot be read (<c>stream</c>).
    /// </summary>
    private static byte[] Unproducible(string shape)
    {
        // Unreferenced, the object is read by nothing before the repair asks for it.
        var catalog = shape.EndsWith("-unreferenced", StringComparison.Ordinal) ? "<< /Type /Catalog /Pages 2 0 R >>" : "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>";
        var builder = Sound().WithObject(5, "<< /A 1 >>").WithObject(6, catalog);

        return shape switch
        {
            "entry" => Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(builder.BuildClassic(6, trailerEntries: Id)).Replace("5 0 obj", "% x xxx", StringComparison.Ordinal)),
            "member" or "member-unreferenced" => builder.BuildWithXRefStream(6, compressedObjects: [5], objectStreamHeader: header => header.Replace("5 0", "9 0", StringComparison.Ordinal)),
            _ => builder.BuildWithXRefStream(6, compressedObjects: [5], objectStreamHeader: _ => "garbage "),
        };
    }

    public static TheoryData<string, PdfRepairMode> UnproducibleShapes => new()
    {
        { "entry", PdfRepairMode.Conservative },
        { "entry", PdfRepairMode.Rebuild },
        { "member", PdfRepairMode.Conservative },
        { "member", PdfRepairMode.Rebuild },
        { "member-unreferenced", PdfRepairMode.Conservative },
        { "stream", PdfRepairMode.Conservative },
        { "stream", PdfRepairMode.Rebuild },
        { "stream-unreferenced", PdfRepairMode.Conservative },
    };

    [Theory]
    [MemberData(nameof(UnproducibleShapes))]
    public void An_object_in_use_the_reader_cannot_produce_is_dropped_and_reported(string shape, PdfRepairMode mode)
    {
        var input = Unproducible(shape);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, mode);
        using var repaired = Repaired(input, mode, out _);

        var loss = report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.ObjectContent).Which;
        loss.Description.Should().Contain("Object 5 0");
        (loss.Position is not null).Should().Be(shape == "entry", "a row of an object stream places its object at no offset");
        var extra = repaired.Catalog!.GetRaw(PdfName.Get("Extra"));
        (extra is null || (extra is PdfReference reference && repaired.GetObject(reference.Id) is PdfNull)).Should().BeTrue("what referred to the object reads null");
    }

    [Fact]
    public void Objects_the_reader_cannot_produce_in_the_index_and_in_the_chain_alone_are_each_dropped_once()
    {
        // Object 8's row leads to nothing, which takes it out of the index the reader reads with, keeping the chain's apart;
        // object 5's object stream does not list it, which keeps it in both.
        var builder = Sound().WithObject(5, "<< /A 1 >>").WithObject(8, "<< /B 1 >>").WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra [5 0 R 8 0 R] >>");
        var built = builder.BuildWithXRefStream(6, compressedObjects: [5], objectStreamHeader: header => header.Replace("5 0", "9 0", StringComparison.Ordinal));
        var input = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(built).Replace("8 0 obj", "% x xxx", StringComparison.Ordinal));

        var report = RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, PdfRepairMode.Conservative);

        report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.ObjectContent).Select(loss => loss.Description[..10])
            .Should().BeEquivalentTo(["Object 5 0", "Object 8 0"]);
    }

    [Fact]
    public void A_conservative_update_writes_again_what_it_read_of_an_object_stream_it_could_read_only_in_part()
    {
        // The object stream holds 7, 8 and 5, its header placing 5 past its data; object 8's value is a reference. The update
        // lists no member in the broken stream, whose data another reader decodes otherwise (#856).
        var builder = Sound().WithObject(7, "<< /B 2 >>").WithObject(8, "7 0 R").WithObject(5, "<< /A 1 >>")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra [5 0 R 7 0 R 8 0 R] >>");
        var input = builder.BuildWithXRefStream(6, compressedObjects: [7, 8, 5], objectStreamHeader: header => header[..header.LastIndexOf("5 ", StringComparison.Ordinal)] + "5 9999 ");

        var report = RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, PdfRepairMode.Conservative);
        using var repaired = Repaired(input, PdfRepairMode.Conservative, out _);

        report.Applied.Should().Contain(remedy => remedy.Finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken);
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.ObjectContent).Which.Description.Should().Contain("Object 5 0");

        foreach (var number in new[] { 5, 7, 8 })
        {
            repaired.Reader.Index.TryGet(number, out var entry).Should().BeTrue();
            entry.Kind.Should().Be(XRefEntryKind.Regular, $"object {number} is an object of the update's own, not a member of the broken stream");
        }

        repaired.GetObject(new PdfObjectId(7, 0)).Should().BeOfType<PdfDictionary>().Which.GetInteger(PdfName.Get("B")).Should().Be(2);
        repaired.GetObject(new PdfObjectId(8, 0)).Should().BeOfType<PdfReference>().Which.Id.Should().Be(new PdfObjectId(7, 0), "a value that is a reference is written as read");
        repaired.GetObject(new PdfObjectId(5, 0)).Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void A_conservative_update_writes_its_changes_and_the_members_it_writes_again_in_number_order()
    {
        // The root's /Count lies; object stream 12 holds 7, 8 and 11, its header placing 11 past its data. The update writes
        // the root, 7 and 8 again, and 11 as null.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "<< /B 2 >>").WithObject(8, "<< /C 3 >>").WithObject(11, "<< /A 1 >>")
            .BuildWithXRefStream(1, compressedObjects: [7, 8, 11], objectStreamHeader: header => header[..header.LastIndexOf("11 ", StringComparison.Ordinal)] + "11 9999 ");
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);
        var written = System.Text.RegularExpressions.Regex.Matches(appended, @"(?m)^(\d+) 0 obj").Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        written.Should().StartWith([2, 7, 8, 11], "the update writes its objects in the order of their numbers, its section last");
    }

    [Fact]
    public void Members_a_rebuilt_index_records_out_of_number_order_are_written_again_in_number_order()
    {
        // Object 3's row leads to no object, so that the index is rebuilt; object stream 12 lists 8 before 7, then 11 past its
        // data, which the rebuilt index records in that order.
        var input = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(Sound()
            .WithObject(8, "<< /C 3 >>").WithObject(7, "<< /B 2 >>").WithObject(11, "<< /A 1 >>")
            .BuildWithXRefStream(1, compressedObjects: [8, 7, 11], objectStreamHeader: header => header[..header.LastIndexOf("11 ", StringComparison.Ordinal)] + "11 9999 "))
            .Replace("\n3 0 obj", "\n% x xxx", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken);
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);
        var written = System.Text.RegularExpressions.Regex.Matches(appended, @"(?m)^(\d+) 0 obj").Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToList();
        written.Should().Contain([7, 8]).And.BeInAscendingOrder();
        using var repaired = new PdfReader().Open(output.ToArray());

        foreach (var number in new[] { 7, 8 })
        {
            repaired.Reader.Index.TryGet(number, out var entry).Should().BeTrue();
            entry.Kind.Should().Be(XRefEntryKind.Regular);
        }
    }

    [Theory]
    [InlineData(10)]
    [InlineData(20)]
    public void A_member_of_a_broken_object_stream_a_limit_left_out_of_the_rebuilt_index_is_neither_dropped_nor_written_again(int entries)
    {
        // The rebuild reaches the limit before object stream 9: its members 7 and 8 are the guard's, not the file's (#856).
        var input = UnindexedMembers();
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = entries } }).Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken);
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.ObjectContent);
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);
        System.Text.RegularExpressions.Regex.IsMatch(appended, "(?m)^[78] 0 obj").Should().BeFalse("what the limit left out is not written");
    }

    [Fact]
    public void A_member_of_a_broken_object_stream_a_guard_cut_is_neither_dropped_nor_written_again()
    {
        // Object 7 nests deeper than the limit lets the reader read: what the reader holds of it is the guard's, and the limit
        // lifted reads it whole (#862).
        var builder = Sound().WithObject(7, "<< /Deep [[[[[[[[[[[[1]]]]]]]]]]]] >>").WithObject(8, "<< /C 3 >>").WithObject(5, "<< /A 1 >>")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra [5 0 R 7 0 R 8 0 R] >>");
        var input = builder.BuildWithXRefStream(6, compressedObjects: [7, 8, 5], objectStreamHeader: header => header[..header.LastIndexOf("5 ", StringComparison.Ordinal)] + "5 9999 ");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestingDepth = 6 } }).Open(input);
        var output = new MemoryStream();

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken);
        var appended = Encoding.Latin1.GetString(output.ToArray(), input.Length, (int)output.Length - input.Length);
        System.Text.RegularExpressions.Regex.IsMatch(appended, "(?m)^7 0 obj").Should().BeFalse("what the guard cut is not written as the object");
        System.Text.RegularExpressions.Regex.IsMatch(appended, "(?m)^8 0 obj").Should().BeTrue("a member read whole is written again");
        using var repaired = new PdfReader().Open(output.ToArray());
        repaired.Reader.Index.TryGet(7, out var entry).Should().BeTrue();
        entry.Kind.Should().Be(XRefEntryKind.Compressed, "the member stays where its row places it");
        var deep = repaired.GetObject(new PdfObjectId(7, 0)).Should().BeOfType<PdfDictionary>().Which.Get(PdfName.Get("Deep"));

        for (var depth = 0; depth < 12; depth++)
        {
            deep = deep.Should().BeOfType<PdfArray>().Which[0];
        }

        deep.Should().BeOfType<PdfInteger>("read without the limit, the member is whole");
    }

    /// <summary>
    /// A file indexed by a cross-reference stream whose row for the page, object 3, leads to no object, so that a read rebuilds
    /// the index; twenty objects no row indexes, written before object stream 9, which holds 7, 8 and 5, its header placing 5
    /// past its data.
    /// </summary>
    private static byte[] UnindexedMembers()
    {
        var text = new StringBuilder("%PDF-1.5\n");
        var rows = new (int Type, long Second, int Third)[11];
        rows[0] = (0, 0, 65_535);

        foreach (var (number, body) in new[]
        {
            (1, "<< /Type /Catalog /Pages 2 0 R /Extra [5 0 R 7 0 R 8 0 R] >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>"),
        })
        {
            rows[number] = (1, text.Length, 0);
            text.Append(CultureInfo.InvariantCulture, $"{(number == 3 ? "% x xxx" : $"{number} 0 obj")}\n{body}\nendobj\n");
        }

        for (var number = 20; number < 40; number++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Filler true >>\nendobj\n");
        }

        const string Contents = "<< /B 2 >>\n<< /C 3 >>\n<< /A 1 >>\n";
        const string Header = "7 0 8 11 5 9999 ";
        rows[7] = (2, 9, 0);
        rows[8] = (2, 9, 1);
        rows[5] = (2, 9, 2);
        rows[9] = (1, text.Length, 0);
        text.Append(CultureInfo.InvariantCulture, $"9 0 obj\n<< /Type /ObjStm /N 3 /First {Header.Length} /Length {Header.Length + Contents.Length} >>\nstream\n{Header}{Contents}\nendstream\nendobj\n");

        var xref = text.Length;
        rows[10] = (1, xref, 0);
        var data = new StringBuilder();

        foreach (var (type, second, third) in rows)
        {
            data.Append((char)type);

            for (var shift = 24; shift >= 0; shift -= 8)
            {
                data.Append((char)((second >> shift) & 0xFF));
            }

            data.Append((char)((third >> 8) & 0xFF)).Append((char)(third & 0xFF));
        }

        text.Append(CultureInfo.InvariantCulture, $"10 0 obj\n<< /Type /XRef /W [1 4 2] /Size 11 /Root 1 0 R {Id} /Length {data.Length} >>\nstream\n")
            .Append(data).Append(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative, 40)]
    [InlineData(PdfRepairMode.Rebuild, 40)]
    [InlineData(PdfRepairMode.Conservative, 16)]
    public void Many_objects_the_reader_cannot_produce_are_reported_in_a_few_losses(PdfRepairMode mode, int objects)
    {
        // Objects from 10 lead to bytes that hold no object; objects 50 to 89 lie in an object stream whose header is broken.
        var builder = Sound().WithObject(6, "<< /Type /Catalog /Pages 2 0 R >>");

        for (var number = 10; number < 90; number++)
        {
            builder.WithObject(number, $"<< /N {number} >>");
        }

        var text = Encoding.Latin1.GetString(builder.BuildWithXRefStream(6, compressedObjects: [.. Enumerable.Range(50, 40)], objectStreamHeader: _ => "garbage "));

        for (var number = 10; number < 10 + objects; number++)
        {
            text = text.Replace($"\n{number} 0 obj", $"\n%{new string('x', $"{number} 0 obj".Length - 1)}", StringComparison.Ordinal);
        }

        var input = Encoding.Latin1.GetBytes(text);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, mode);

        var dropped = report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.ObjectContent).Select(loss => loss.Description).ToList();
        dropped.Count(description => description.StartsWith("Object ", StringComparison.Ordinal)).Should().Be(16, "sixteen objects of their own are reported one loss each");
        dropped.Count(description => description.StartsWith("24 more objects", StringComparison.Ordinal)).Should().Be(objects - 16 > 0 ? 1 : 0, "the rest are counted in one loss");
        dropped.Should().ContainSingle(description => description.StartsWith("40 objects the index places in object stream", StringComparison.Ordinal));
        dropped.Should().HaveCount(objects > 16 ? 18 : 17);

        if (objects > 16)
        {
            report.Losses.Single(loss => loss.Description.StartsWith("24 more objects", StringComparison.Ordinal)).Position
                .Should().NotBeNull("the loss that counts the rest is placed at the first of them");
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    public void Members_of_many_object_streams_the_reader_cannot_produce_are_reported_in_a_few_losses(int streams)
    {
        // Object 10 + k is the one member of object stream 100 + k, whose header is broken.
        var text = new StringBuilder("%PDF-1.5\n");
        var rows = new (int Type, long Second, int Third)[201];
        rows[0] = (0, 0, 65_535);

        foreach (var (number, body) in new[]
        {
            (1, "<< /Type /Catalog /Pages 2 0 R >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>"),
        })
        {
            rows[number] = (1, text.Length, 0);
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        for (var k = 0; k < streams; k++)
        {
            rows[10 + k] = (2, 100 + k, 0);
            rows[100 + k] = (1, text.Length, 0);
            text.Append(CultureInfo.InvariantCulture, $"{100 + k} 0 obj\n<< /Type /ObjStm /N 1 /First 8 /Length 8 >>\nstream\ngarbage \nendstream\nendobj\n");
        }

        var xref = text.Length;
        rows[200] = (1, xref, 0);
        var data = new StringBuilder();

        foreach (var (type, second, third) in rows)
        {
            data.Append((char)type);

            for (var shift = 24; shift >= 0; shift -= 8)
            {
                data.Append((char)((second >> shift) & 0xFF));
            }

            data.Append((char)((third >> 8) & 0xFF)).Append((char)(third & 0xFF));
        }

        text.Append(CultureInfo.InvariantCulture, $"200 0 obj\n<< /Type /XRef /W [1 4 2] /Size 201 /Root 1 0 R {Id} /Length {data.Length} >>\nstream\n")
            .Append(data).Append(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        var input = Encoding.Latin1.GetBytes(text.ToString());

        var report = RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, PdfRepairMode.Conservative);

        var dropped = report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.ObjectContent).Select(loss => loss.Description).ToList();
        dropped.Count(description => description.Contains(", which the index places in object stream ", StringComparison.Ordinal)).Should().Be(16);
        dropped.Should().HaveCount(streams > 16 ? 17 : 16);

        if (streams > 16)
        {
            dropped[^1].Should().StartWith("4 objects the index places in 4 more object streams");
        }
    }

    [Fact]
    public void An_object_placed_at_the_greatest_offset_behind_leading_bytes_is_dropped_at_the_greatest_position()
    {
        // Eight bytes before the header; object 10's row, eight bytes wide, places it at 2^63 - 2, which the header's offset
        // added takes past a long's greatest.
        var text = new StringBuilder("garbage\n");
        var header = text.Length;
        text.Append("%PDF-1.5\n");
        var rows = new (int Type, long Second, int Third)[12];
        rows[0] = (0, 0, 65_535);
        rows[10] = (1, long.MaxValue - 1, 0);

        foreach (var (number, body) in new[]
        {
            (1, "<< /Type /Catalog /Pages 2 0 R /Extra 10 0 R >>"),
            (2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>"),
        })
        {
            rows[number] = (1, text.Length - header, 0);
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var xref = text.Length - header;
        rows[11] = (1, xref, 0);
        var data = new StringBuilder();

        foreach (var (type, second, third) in rows)
        {
            data.Append((char)type);

            for (var shift = 56; shift >= 0; shift -= 8)
            {
                data.Append((char)((second >> shift) & 0xFF));
            }

            data.Append((char)((third >> 8) & 0xFF)).Append((char)(third & 0xFF));
        }

        text.Append(CultureInfo.InvariantCulture, $"11 0 obj\n<< /Type /XRef /W [1 8 2] /Size 12 /Root 1 0 R {Id} /Length {data.Length} >>\nstream\n")
            .Append(data).Append(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        var input = Encoding.Latin1.GetBytes(text.ToString());

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.ObjectContent)
            .Which.Position.Should().Be(long.MaxValue, "the position saturates rather than wrapping below the file's start");
        repaired.GetObject(new PdfObjectId(10)).Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void An_index_remedy_the_caller_takes_out_drops_nothing()
    {
        var input = Unproducible("entry");
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();

        var report = Conservative.Apply(plan.Without(plan.Remedies.First(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex)), output, cancellationToken: Token);

        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.ObjectContent);
        output.ToArray().Should().Equal(input, "nothing is left to apply");
    }

    /// <summary>
    /// A page tree whose root lists <paramref name="kids"/>, which may name page 3, node 4 of pages 5 and 6 — written only
    /// where something names it, so that its pages are no orphans —, and object 7, an array.
    /// </summary>
    private static byte[] Kids(string kids, string array = "[3 0 R]")
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids {kids} /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, array);

        if (kids.Contains("4 0 R", StringComparison.Ordinal) || array.Contains("4 0 R", StringComparison.Ordinal))
        {
            builder
                .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids [5 0 R 6 0 R] /Count 2 >>")
                .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
                .WithObject(6, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        return builder.BuildClassic(1, trailerEntries: Id);
    }

    /// <summary>
    /// Page trees whose root lists kids the tree derived again leaves out, the pages they leave, and the loss each reports:
    /// its first page in the damaged tree, and the pages it spans.
    /// </summary>
    public static TheoryData<string, int, int, string> DroppedKids => new()
    {
        { "[3 0 R 9 0 R]", 1, 1, "/Kids[1] what names no page or node the file holds, which readers count as a page with nothing on it, counted as page 2 " },
        { "[3 0 R 9 0 R 10 0 R 11 0 R 4 0 R]", 3, 1, "3 kids, the first under /Kids[1], " },
        { "[3 0 R 3 0 R]", 1, 1, "page 2 " },
        { "[3 0 R 4 0 R 4 0 R]", 3, 3, "2 pages from page 4 " },
        { "[3 0 R null 4 0 R]", 3, 1, "page 2 " },
        { "[3 0 R 7 0 R]", 1, 1, "page 2 " },
    };

    [Theory]
    [MemberData(nameof(DroppedKids))]
    public void A_kid_the_tree_derived_again_leaves_out_is_reported_at_its_page(string kids, int pages, int pageIndex, string span)
    {
        foreach (var mode in new[] { PdfRepairMode.Conservative, PdfRepairMode.Rebuild })
        {
            var report = RepairsExactly(Kids(kids), PdfRepairRemedyKind.RederivePageTree, mode);

            PagesAfter(Kids(kids), mode).Should().Be(pages, $"the kids that name a page the tree lists once are kept ({mode})");
            var loss = report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Page, $"one run of kids is left out ({mode})").Which;
            loss.PageIndex.Should().Be((PdfPageIndex)pageIndex);
            loss.Description.Should().Contain(span);
        }
    }

    [Fact]
    public void Kids_left_out_for_another_reason_are_reported_apart_and_those_for_one_reason_together()
    {
        // /Kids[1] names nothing, /Kids[2] loops back to the root, /Kids[3] names nothing, /Kids[4] lists page 3 again.
        var report = RepairsExactly(Kids("[3 0 R 9 0 R 2 0 R 10 0 R 3 0 R]"), PdfRepairRemedyKind.RederivePageTree, PdfRepairMode.Conservative);

        var dropped = report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.Page).ToList();
        dropped.Select(loss => loss.PageIndex).Should().Equal((PdfPageIndex)1, (PdfPageIndex)3);
        dropped[0].Description.Should().Contain("lists 2 kids, the first under /Kids[1], that name no page", "the kids that name nothing are counted together");
        dropped[1].Description.Should().Contain("/Kids[4] a page or a node the tree lists already, whose pages readers count again, counted as page 4 ");
    }

    [Fact]
    public void A_page_left_out_at_the_greatest_page_index_is_named_by_it()
    {
        // Node 100 + k counts 2^k pages, listing node 99 + k twice: the root lists nodes 130 down to 100, 2^31 − 1 pages, then
        // a kid that names nothing, at index 2^31 − 1.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [" + string.Join(' ', Enumerable.Range(0, 31).Select(k => $"{130 - k} 0 R")) + " 99 0 R] /Count 1 >>")
            .WithObject(100, "<< /Type /Page /Parent 101 0 R /MediaBox [0 0 200 200] /Resources << >> >>");

        for (var k = 1; k <= 30; k++)
        {
            builder.WithObject(100 + k, $"<< /Type /Pages /Parent {(k == 30 ? 2 : 101 + k)} 0 R /Kids [{99 + k} 0 R {99 + k} 0 R] /Count 2 >>");
        }

        using var repaired = Repaired(builder.BuildClassic(1, trailerEntries: Id), PdfRepairMode.Conservative, out var report);

        report.Losses.Should().ContainSingle(loss => loss.Description.Contains("/Kids[31]", StringComparison.Ordinal))
            .Which.PageIndex.Should().Be((PdfPageIndex)int.MaxValue);
    }

    [Fact]
    public void Nodes_listed_twice_down_a_long_chain_report_their_pages_without_overflowing()
    {
        // Each node lists the next twice: the damaged tree counts 2^70 pages, past what a long holds.
        const int Levels = 70;
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");

        for (var level = 0; level < Levels; level++)
        {
            var number = 2 + level;
            var parent = level == 0 ? string.Empty : $"/Parent {number - 1} 0 R ";
            builder.WithObject(number, $"<< /Type /Pages {parent}/Kids [{number + 1} 0 R {number + 1} 0 R] /Count 2 >>");
        }

        builder.WithObject(2 + Levels, $"<< /Type /Page /Parent {1 + Levels} 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        var input = builder.BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        PageTreeWalk.Run(repaired).PageCount.Should().Be(1);
        var dropped = report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.Page).ToList();
        dropped.Should().HaveCount(Levels);
        dropped.Should().OnlyContain(loss => loss.PageIndex == null || loss.PageIndex >= 0, "a page index past an int's greatest is none");
        dropped.Should().Contain(loss => loss.PageIndex == null);
        dropped.Should().Contain(loss => loss.Description.Contains("counted as 9223372036854775807 pages from page ", StringComparison.Ordinal), "the count saturates");
    }

    [Fact]
    public void An_array_of_kids_many_nodes_name_is_walked_once_and_its_losses_grow_with_the_nodes()
    {
        // Each of 2,000 nodes names array 7 as its /Kids, which lists page 3, then 2,000 kids that alternately name nothing and
        // list page 3 again: walked once, the array costs its length once, and each node naming it again one loss.
        const int Nodes = 2_000;
        const int Pairs = 1_000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [" + string.Join(' ', Enumerable.Range(10, Nodes).Select(number => $"{number} 0 R")) + "] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 10 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "[3 0 R " + string.Join(' ', Enumerable.Repeat("9 0 R 3 0 R", Pairs)) + "]");

        for (var number = 10; number < 10 + Nodes; number++)
        {
            builder.WithObject(number, "<< /Type /Pages /Parent 2 0 R /Kids 7 0 R /Count 1 >>");
        }

        var input = builder.BuildClassic(1, trailerEntries: Id);
        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        PageTreeWalk.Run(repaired).PageCount.Should().Be(1);
        var dropped = report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.Page).ToList();
        dropped.Should().HaveCount(Nodes + 1, "the node that walks the array reports its kids a reason at a time, each other node its array named again");
        dropped.Count(loss => loss.Description.Contains("names as its /Kids array 7, which the tree lists already", StringComparison.Ordinal)).Should().Be(Nodes - 1);
    }

    [Fact]
    public void A_node_naming_an_array_of_kids_again_counts_its_pages_again_where_it_is_listed()
    {
        // Nodes 4 and 8 name array 7, of page 5; the root lists node 8 twice, then object 9, which the file lacks. The damaged
        // tree counts page 5, again under node 8, again under node 8 listed again, then a page for object 9.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [4 0 R 8 0 R 8 0 R 9 0 R] /Count 4 >>")
            .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids 7 0 R /Count 1 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "[5 0 R]")
            .WithObject(8, "<< /Type /Pages /Parent 2 0 R /Kids 7 0 R /Count 1 >>")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, PdfRepairMode.Conservative);

        PagesAfter(input, PdfRepairMode.Conservative).Should().Be(1);
        report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.Page).Select(loss => (int?)loss.PageIndex)
            .Should().Equal([1, 3, 2], "node 8's array at page 2, object 9 at page 4, node 8 listed again at page 3");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_node_or_an_array_of_kids_listing_no_page_named_again_loses_nothing(PdfRepairMode mode)
    {
        // Node 4 lists no kid and is listed twice; nodes 8 and 10 name array 7, which lists none.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 4 0 R 8 0 R 10 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids [] /Count 0 >>")
            .WithObject(7, "[]")
            .WithObject(8, "<< /Type /Pages /Parent 2 0 R /Kids 7 0 R /Count 0 >>")
            .WithObject(10, "<< /Type /Pages /Parent 2 0 R /Kids 7 0 R /Count 0 >>")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);

        PagesAfter(input, mode).Should().Be(1);
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.Page, "what is listed again shows no page");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_array_of_kids_a_node_below_names_again_counts_for_nothing_there(PdfRepairMode mode)
    {
        // Node 4's kids are array 7, which lists page 5 and node 8, whose kids are array 7 again: a loop, which no reader counts.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids 7 0 R /Count 1 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "[5 0 R 8 0 R]")
            .WithObject(8, "<< /Type /Pages /Parent 4 0 R /Kids 7 0 R /Count 1 >>")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);

        PagesAfter(input, mode).Should().Be(2);
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.Page, "the loop shows no page");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_written_in_its_node_array_is_made_an_object_of_its_own(PdfRepairMode mode)
    {
        var input = Kids("[3 0 R << /Type /Page /MediaBox [0 0 200 200] /Resources << >> >>]");

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);

        PagesAfter(input, mode).Should().Be(2, "the page readers show is kept");
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.Page);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Kids_an_array_of_their_own_holds_are_kept(PdfRepairMode mode)
    {
        var input = Kids("7 0 R", "[3 0 R 4 0 R]");

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);

        PagesAfter(input, mode).Should().Be(3, "the kids the array lists are the node's");
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.Page);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_node_without_kids_or_whose_kids_name_no_array_is_written_empty(PdfRepairMode mode)
    {
        // Node 4 has no /Kids, node 8's names a dictionary: neither lists a page, and nothing readers counted is left out.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 8 0 R] /Count 5 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Count 2 >>")
            .WithObject(8, "<< /Type /Pages /Parent 2 0 R /Kids 9 0 R /Count 2 >>")
            .WithObject(9, "<< /A 1 >>")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);

        PagesAfter(input, mode).Should().Be(1);
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.Page);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_written_as_a_stream_with_data_is_kept_and_its_data_reported(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R 6 0 R] /Count 3 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(5, "/Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >>", "BT ET")
            .Stream(6, "/Type /Pages /Parent 2 0 R /Kids [] /Count 0", "x")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);

        PagesAfter(input, mode).Should().Be(2, "the page readers show is kept");
        report.Losses.Where(loss => loss.Kind == PdfRepairLossKind.StreamData).Select(loss => loss.PageIndex).Should().Equal((PdfPageIndex)1, null);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_count_that_lies_is_derived_again(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 4 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_tree_that_is_one_cycle_is_cut_where_it_closes(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Pages /Parent 2 0 R /Kids [2 0 R 5 0 R] /Count 1 >>")
            .BuildClassic(1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        PagesAfter(input, mode).Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_tree_root_that_names_a_parent_loses_it_and_keeps_what_the_parent_gave_its_pages(PdfRepairMode mode)
    {
        // The root names node 5 as its parent, which gives the page its media box, its rotation, and resources naming forty
        // fonts (#823).
        var fonts = string.Concat(Enumerable.Range(0, 40).Select(index => $"/F{index} 6 0 R "));
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Parent 5 0 R /Kids [3 0 R] /Count 1 /Rotate 90 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(5, $"<< /Type /Pages /MediaBox [0 0 300 300] /Rotate 180 /Kids [2 0 R] /Count 1 /Resources << /Font << {fonts}>> >> >>")
            .WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .BuildClassic(1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        using var repaired = Repaired(input, mode, out _);
        var root = repaired.Catalog!.GetDictionary(PdfName.Pages)!;

        root.ContainsKey(PdfName.Parent).Should().BeFalse("the root names no parent");
        root.GetArray(PdfName.MediaBox)![2].AsNumber().Should().Be(300, "the parent gave the page its media box, which the root now gives");
        root.GetInteger(PdfName.Rotate).Should().Be(90, "the root's own rotation stands before its parent's");
        root.GetRaw(PdfName.Resources).Should().BeOfType<PdfDictionary>("the root alone takes the resources, written in it however they weigh");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphaned_page_beside_a_broken_tree_is_attached_at_its_end(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 /MediaBox [0 0 300 300] >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        using var repaired = Repaired(input, mode, out _);
        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(2, "the orphan is attached at the end");

        // The page keeps what it inherited through its own parent, which the root it moves under does not give.
        var number = walk.PageIndexes.Single(entry => entry.Value == 1).Key;
        var page = repaired.GetObject(number).AsDictionary()!;
        page.GetInteger(PdfName.Rotate).Should().Be(90);
        page.GetArray(PdfName.MediaBox)![2].AsNumber().Should().Be(300);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_document_repaired_lists_its_own_pages_again_whatever_number_of_edits_follows(PdfRepairMode mode)
    {
        // The repair attaches the orphan, which its save lists, and takes its remedies back: however many edits of the catalog
        // follow, bringing the count of edits back where the save listed the pages or not, the document lists the one page its
        // own tree holds (#1000).
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 /MediaBox [0 0 300 300] >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        for (var edits = 0; edits <= 32; edits++)
        {
            using var document = new PdfReader().Open(input);
            var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
            _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

            for (var at = 0; at < edits; at++)
            {
                document.SetObject(new PdfObjectId(1), catalog);
            }

            document.Pages.Should().ContainSingle($"{edits} edits follow the repair").Which.Id.Should().Be(new PdfObjectId(3));
        }
    }

    [Fact]
    public void An_orphaned_page_beside_a_sound_tree_is_left_alone()
    {
        var input = Sound()
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);

        plan.IsEmpty.Should().BeTrue();
        plan.LeftAlone.Should().ContainSingle(exclusion =>
            exclusion.Finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned && exclusion.Reason == PdfRepairExclusionReason.Informational);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_beside_an_object_stream_read_in_part_is_found_and_left_alone_as_beside_a_sound_one(PdfRepairMode mode)
    {
        // Object 5, which the catalog names, lies in an object stream whose header is garbage; page 7, written directly, names
        // the root as its /Parent, which does not list it. The page is found as beside a sound stream, and left alone beside a
        // sound tree, its omission said by its finding (#866).
        var input = Sound()
            .WithObject(5, "<< /A 1 >>")
            .WithObject(7, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .BuildWithXRefStream(6, compressedObjects: [5], objectStreamHeader: _ => "garbage ");
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var plan = repairer.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();
        var report = repairer.Apply(plan, output, cancellationToken: Token);

        plan.Validation.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeTrue();
        var orphan = report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned).Which;
        orphan.Finding.Location.Object.Should().Be(new PdfObjectId(7));
        orphan.Reason.Should().Be(PdfRepairExclusionReason.Informational);
        using var repaired = new PdfReader().Open(output.ToArray());
        PageTreeWalk.Run(repaired).PageCount.Should().Be(1, "an orphan beside a sound tree stays out of it");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_whose_tree_root_the_index_lost_are_gathered_under_a_new_root_by_a_rebuild(PdfRepairMode mode)
    {
        // The root's entry leads to bytes that hold no object: pages 3 and 5, which name it as their /Parent, are orphaned, and
        // the tree is derived again under a new root, which only a rebuild does, as where the file lacks the root (#865).
        var input = Lose(Sound().WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>").BuildClassic(1, trailerEntries: Id), 2);
        using var document = new PdfReader().Open(input);

        var plan = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(document, cancellationToken: Token);
        using var repaired = Repaired(input, mode, out var report);

        var derived = plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).Which;
        derived.RequiresRebuild.Should().BeTrue("the pages are gathered under a new root");
        derived.Finding.RuleId.Should().Be(PdfValidationRuleId.PageTreePageOrphaned);
        derived.Object.Should().Be(new PdfObjectId(3), "the first orphan's finding justifies it");
        derived.Description.Should().Contain("the index having lost the catalog's");
        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage).Which.RequiresRebuild.Should().BeTrue();

        if (mode == PdfRepairMode.Conservative)
        {
            report.LeftAlone.Should().Contain(exclusion =>
                exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RederivePageTree);
            PageTreeWalk.Run(repaired).PageCount.Should().Be(0, "a conservative repair leaves the lost root to a rebuild");
            return;
        }

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.Page);
        PageTreeWalk.Run(repaired).PageCount.Should().Be(2, "the rebuild gathers every page the rebuilt index holds");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_below_a_node_the_index_lost_are_attached_at_the_end_of_the_tree_derived_again(PdfRepairMode mode)
    {
        // Node 4's entry leads to bytes that hold no object: its pages 5 and 6 are orphaned, the tree is derived again without
        // the kid that names nothing — a page readers count, lost —, and the pages are attached at its end (#865).
        var input = Lose(PageTreeOfTwoLevels(), 4);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        using var repaired = Repaired(input, mode, out _);

        var derived = report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).Which;
        derived.RequiresRebuild.Should().BeFalse("the root holds");
        derived.Object.Should().Be(new PdfObjectId(5));
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Page).Which.PageIndex.Should().Be((PdfPageIndex)1);
        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(3);

        if (mode == PdfRepairMode.Conservative)
        {
            walk.PageIndexes.OrderBy(entry => entry.Value).Select(entry => entry.Key).Should().Equal(3, 5, 6);
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_below_a_node_the_index_lost_are_attached_where_every_orphan_lies_past_the_cap(PdfRepairMode mode)
    {
        // More references to nothing than the validation keeps findings, judged before the page tree: the orphans below the
        // lost node 4 are counted past the cap, and a finding made from the rule's count justifies the tree derived again.
        var references = new PdfValidatorOptions().FindingCapacity + 10;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra [" + string.Join(' ', Enumerable.Range(10, references).Select(number => $"{number} 0 R")) + "] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 3 /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids [5 0 R 6 0 R] /Count 2 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 4 0 R >>");

        for (var index = 0; index < references; index++)
        {
            builder.WithObject(10 + index, $"[{10_000 + index} 0 R]");
        }

        var input = Lose(builder.BuildClassic(1, trailerEntries: Id), 4);
        using var document = new PdfReader().Open(input);
        var plan = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(document, cancellationToken: Token);

        plan.Validation.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeTrue();
        plan.Validation.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned);
        var derived = plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).Subject;
        derived.Finding.RuleId.Should().Be(PdfValidationRuleId.PageTreePageOrphaned);
        derived.Finding.Location.IsDocument.Should().BeTrue("the count places no finding");
        derived.RequiresRebuild.Should().BeFalse("the root holds");
        plan.Remedies[^1].Should().BeSameAs(derived, "a remedy planned from a count lands after those the findings kept justify");

        PagesAfter(input, mode).Should().Be(3, "the pages below the lost node are attached");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_below_a_node_the_index_lost_are_attached_below_a_root_the_catalog_holds_direct(PdfRepairMode mode)
    {
        // The catalog writes its tree's root in place, which no index can lose: node 4's pages are attached to the tree derived
        // again, without a rebuild.
        var input = Lose(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages << /Type /Pages /Kids [3 0 R 4 0 R] /Count 3 /MediaBox [0 0 200 200] /Resources << >> >> >>")
            .WithObject(3, "<< /Type /Page >>")
            .WithObject(4, "<< /Type /Pages /Kids [5 0 R 6 0 R] /Count 2 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 4 0 R >>")
            .BuildClassic(1, trailerEntries: Id), 4);
        using var document = new PdfReader().Open(input);
        var plan = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(document, cancellationToken: Token);

        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree)
            .Which.RequiresRebuild.Should().BeFalse("the root holds");
    }

    [Fact]
    public void A_node_the_index_lost_with_its_pages_derives_no_tree_again()
    {
        // Node 4's entry, and its pages', lead to bytes that hold no object: nothing is orphaned, and no finding justifies the
        // tree derived again.
        var input = Lose(Lose(Lose(PageTreeOfTwoLevels(), 4), 5), 6);
        using var document = new PdfReader().Open(input);

        var plan = Rebuild.Analyze(document, cancellationToken: Token);

        plan.Validation.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeFalse();
        plan.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
    }

    [Fact]
    public void A_tree_another_finding_derives_again_is_derived_once_beside_a_node_the_index_lost()
    {
        // Page 3 names the catalog as its parent, which plans the tree derived again; node 4's entry leads to bytes that hold
        // no object, and its pages 5 and 6 are orphaned. The tree is derived once, and the orphans keep their own remedies.
        var input = Lose(PageTreeOfTwoLevels(), 4);
        var text = Encoding.Latin1.GetString(input);
        input = Encoding.Latin1.GetBytes(text.Replace("<< /Type /Page /Parent 2 0 R >>", "<< /Type /Page /Parent 1 0 R >>", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);

        var plan = Rebuild.Analyze(document, cancellationToken: Token);

        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree)
            .Which.Finding.RuleId.Should().Be(PdfValidationRuleId.PageTreeParentWrong);
        plan.Remedies.Where(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage).Select(remedy => remedy.Object!.Value.Number)
            .Should().Equal(5, 6);
    }

    [Fact]
    public void A_page_nothing_reaches_is_not_attached_for_a_remedy_another_rule_gives_it_where_a_guard_hid_the_orphans()
    {
        // A limit cut object stream 8 short, so the orphan rule judges nothing; the root's /Count lies, which derives the tree
        // again, and page 5, which nothing in the tree reaches, holds a reference to nothing, whose remedy names it. That
        // remedy attaches nothing: only an orphan's does.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 99 0 R >>")
            .WithObject(8, $"<< /Type /ObjStm /N 1 /First 4 /Junk ({new string('x', 20_000)}) /Length 9 >>\nstream\n9 0 <<>> \nendstream")
            .BuildClassic(1, includeXRef: false, trailerEntries: Id);
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } };
        using var document = new PdfReader(options).Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeFalse();
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        plan.Remedies.Should().Contain(remedy => remedy.Object == new PdfObjectId(5));
        var output = new MemoryStream();

        _ = Conservative.Apply(plan, output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        PageTreeWalk.Run(repaired).PageCount.Should().Be(1, "no orphan's finding names page 5");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_a_node_lists_in_an_array_the_index_lost_are_attached_again(PdfRepairMode mode)
    {
        // The root names its kids through array 7, whose entry leads to bytes that hold no object: pages 3 and 5 are orphaned,
        // the first of which justifies the tree derived again, and both are attached (#865).
        var input = Lose(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids 7 0 R /Count 2 /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(7, "[3 0 R 5 0 R]")
            .BuildClassic(1, trailerEntries: Id), 7);

        RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);

        PagesAfter(input, mode).Should().Be(2);
    }

    [Fact]
    public void A_page_an_update_deleted_is_not_gathered_under_a_new_root_where_a_rebuild_found_it_again()
    {
        // An update names a new root, 9, and frees the old one, 2, and page 5; root 9's entry leads to bytes that hold no
        // object. The rebuild's scan finds 2 and 5 again, which it frees as the update did: page 3 alone is gathered (#866).
        var original = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(1, trailerEntries: Id);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(
            original,
            1,
            [(1, "<< /Type /Catalog /Pages 9 0 R >>"), (9, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] /Resources << >> >>")],
            freed: [2, 5]);
        var input = Lose(updated, 9);
        using var document = new PdfReader().Open(input);

        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        using var repaired = Repaired(input, PdfRepairMode.Rebuild, out _);

        document.Reader.Index.TryGet(5, out _).Should().BeTrue("the rebuild's scan found page 5 again");
        plan.Validation.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned)
            .Select(finding => finding.Location.Object).Should().Equal(new PdfObjectId(3));
        PageTreeWalk.Run(repaired).PageCount.Should().Be(1, "the update deleted page 5");
    }

    /// <summary>Page 3 and node 4 under the root 2, pages 5 and 6 under node 4.</summary>
    private static byte[] PageTreeOfTwoLevels() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 3 /MediaBox [0 0 200 200] /Resources << >> >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids [5 0 R 6 0 R] /Count 2 >>")
        .WithObject(5, "<< /Type /Page /Parent 4 0 R >>")
        .WithObject(6, "<< /Type /Page /Parent 4 0 R >>")
        .BuildClassic(1, trailerEntries: Id);

    /// <summary><paramref name="file"/> with the header of object <paramref name="number"/> made a comment of its length.</summary>
    private static byte[] Lose(byte[] file, int number)
    {
        var header = $"\n{number} 0 obj";
        var text = Encoding.Latin1.GetString(file);
        text.Should().Contain(header);
        return Encoding.Latin1.GetBytes(text.Replace(header, "\n%" + new string('x', header.Length - 2), StringComparison.Ordinal));
    }

    /// <summary>A page tree whose root's <c>/Count</c> lies, beside more pages nothing reaches than the validation has room for findings.</summary>
    private static byte[] OrphansPastTheCap(out int orphans, bool cutOrphan = false, bool strippedOrphan = false)
    {
        orphans = new PdfValidatorOptions().FindingCapacity + 200;
        var builder = new TestPdfBuilder()
            .WithObject(1, strippedOrphan ? "<< /Type /Catalog /Pages 2 0 R /Extra [5000 0 R 5001 0 R] >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 >>")
            // Typed /Page with neither /Parent nor /Contents, as a marked-content property list is: no page, never attached.
            .WithObject(5, "<< /Type /Page /MediaBox [0 0 200 200] >>");

        for (var index = 0; index < orphans; index++)
        {
            builder.WithObject(10 + index, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        if (cutOrphan)
        {
            // A page whose dictionary runs past a limit of 400 bytes: what follows the cut is unknown.
            builder.WithObject(6, $"<< /Type /Page /Parent 4 0 R /Junk ({new string('x', 600)}) >>");
        }

        if (strippedOrphan)
        {
            // Past the cap, pages whose /Parent and /Contents name nothing the file holds, which the remedies of the references
            // null — the catalog reaches them, so that the reference rule judges them —: one with both, one with a /Contents
            // alone.
            builder
                .WithObject(5000, "<< /Type /Page /Parent 5999 0 R /Contents 5998 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
                .WithObject(5001, "<< /Type /Page /Contents 5998 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        return builder.BuildClassic(1, trailerEntries: Id);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Orphans_past_the_validation_cap_are_attached_with_the_others(PdfRepairMode mode)
    {
        var input = OrphansPastTheCap(out var orphans);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().BePositive("the orphans outnumber the room for findings");
        plan.Remedies.Count(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage).Should().BeLessThan(orphans);

        RepairsExactly(input, PdfRepairRemedyKind.ReattachPage, mode);

        PagesAfter(input, mode).Should().Be(orphans + 1, "every page the file holds is reachable");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_whose_parent_and_contents_name_nothing_is_attached_past_the_cap(PdfRepairMode mode)
    {
        var input = OrphansPastTheCap(out var orphans, strippedOrphan: true);

        PagesAfter(input, mode).Should().Be(orphans + 3, "the orphan rule judges a page as the file writes it, before its references are nulled");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_a_remedy_names_is_attached_though_its_parent_and_contents_name_nothing(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 99 0 R /Contents 98 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        PageTreeWalk.Run(repaired).PageCount.Should().Be(2, "a page whose remedy is applied is attached");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_tree_whose_every_finding_lies_past_the_cap_is_derived_again(PdfRepairMode mode)
    {
        // More references to nothing than the validation keeps findings, which the profile judges before the page tree: the
        // lying /Count, and the page nothing reaches, are counted past the cap, and kept by no finding.
        var references = new PdfValidatorOptions().FindingCapacity + 10;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra [" + string.Join(' ', Enumerable.Range(10, references).Select(number => $"{number} 0 R")) + "] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>");

        for (var index = 0; index < references; index++)
        {
            builder.WithObject(10 + index, $"[{10_000 + index} 0 R]");
        }

        var input = builder.BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().BePositive("the references to nothing outnumber the room for findings");
        plan.Validation.Contains(PdfValidationRuleId.PageTreeCountMismatch).Should().BeTrue();
        plan.Validation.Findings.Should().NotContain(finding => finding.RuleId.Value.StartsWith("page-tree.", StringComparison.Ordinal));
        var derived = plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).Subject;
        derived.Finding.RuleId.Should().Be(PdfValidationRuleId.PageTreeCountMismatch);
        derived.Finding.Location.IsDocument.Should().BeTrue("the count places no finding");
        derived.IsInevitable.Should().BeFalse("only the page tree's remedies are the plan's to apply or not");
        plan.Remedies[^1].Should().BeSameAs(derived, "a remedy planned from a count lands after those the findings kept justify");

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(2, "every page the file holds is reachable, the one counted past the cap included");
        repaired.Trailer.GetDictionary(PdfName.Root).GetDictionary(PdfName.Pages).GetInteger(PdfName.Count)
            .Should().Be(2, "the tree's /Count is derived again");
        new PdfValidator(new PdfValidatorOptions { Profile = ValidationProfile.Structural }).Validate(repaired)
            .Findings.Should().NotContain(finding => finding.RuleId.Value.StartsWith("page-tree.", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_index_whose_every_finding_lies_past_the_cap_is_written_again(PdfRepairMode mode)
    {
        // More updates, each giving a /Size too high, than the validation keeps findings, then one whose /Size leaves objects
        // in use above it: the sizes too high, judged first, keep every finding, and the one too low is counted past the cap.
        var updates = new PdfValidatorOptions().FindingCapacity + 1;
        var input = new MemoryStream();
        input.Write(Sound().BuildClassic(1, trailerEntries: Id));

        for (var update = 0; update <= updates; update++)
        {
            var previous = StartXRefOf(input.ToArray());
            var position = input.Position;
            input.Write(Encoding.ASCII.GetBytes("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>\nendobj\n"));
            var section = input.Position;
            input.Write(Encoding.ASCII.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"xref\n3 1\n{position:D10} 00000 n \ntrailer\n<< /Size {(update < updates ? 50 : 3)} /Root 1 0 R /Prev {previous} {Id} >>\nstartxref\n{section}\n%%EOF\n")));
        }

        using var document = new PdfReader().Open(input.ToArray());
        var plan = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().BePositive("the sizes too high outnumber the room for findings");
        plan.Validation.Contains(PdfValidationRuleId.XRefObjectPastSize).Should().BeTrue();
        plan.Validation.Findings.Should().OnlyContain(finding => finding.RuleId == PdfValidationRuleId.FileSizeWrong);
        var written = plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex).Subject;
        written.Finding.RuleId.Should().Be(PdfValidationRuleId.XRefObjectPastSize);
        written.RequiresRebuild.Should().BeFalse("no signature covers a revision");

        using var repaired = Repaired(input.ToArray(), mode, out var report);

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex);
        new PdfValidator(new PdfValidatorOptions { Profile = ValidationProfile.Structural }).Validate(repaired)
            .Contains(PdfValidationRuleId.XRefObjectPastSize).Should().BeFalse("the index is written again, under a /Size that counts every object");
    }

    private static long StartXRefOf(byte[] file)
    {
        var text = Encoding.Latin1.GetString(file);
        var start = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        return long.Parse(text.AsSpan(start, text.IndexOf('\n', start) - start), CultureInfo.InvariantCulture);
    }

    [Fact]
    public void A_page_tree_remedy_planned_from_a_count_goes_with_the_caller_taking_it_out()
    {
        var references = new PdfValidatorOptions().FindingCapacity + 10;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra [" + string.Join(' ', Enumerable.Range(10, references).Select(number => $"{number} 0 R")) + "] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");

        for (var index = 0; index < references; index++)
        {
            builder.WithObject(10 + index, $"[{10_000 + index} 0 R]");
        }

        var input = builder.BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var narrowed = plan.Without(plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree));
        var output = new MemoryStream();

        _ = Conservative.Apply(narrowed, output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        new PdfValidator(new PdfValidatorOptions { Profile = ValidationProfile.Structural }).Validate(repaired)
            .Contains(PdfValidationRuleId.PageTreeCountMismatch).Should().BeTrue("the caller took the tree's remedy out");
    }

    [Fact]
    public void A_page_nothing_reaches_is_not_attached_past_the_cap_of_findings_the_orphan_rule_made_none_of()
    {
        // An index the reader rebuilt, where a limit cut object stream 8 short: the orphan rule judges nothing, a guard having
        // hidden what the stream holds, and the findings past the cap are streams' lengths, which the profile judges after the
        // page tree.
        var findings = new PdfValidatorOptions().FindingCapacity + 10;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 7 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "[" + string.Join(' ', Enumerable.Range(10, findings).Select(number => $"{number} 0 R")) + "]")
            .WithObject(8, $"<< /Type /ObjStm /N 1 /First 4 /Junk ({new string('x', 20_000)}) /Length 9 >>\nstream\n9 0 <<>> \nendstream");

        for (var index = 0; index < findings; index++)
        {
            builder.WithObject(10 + index, "<< /Length 2 >>\nstream\nBT ET\nendstream");
        }

        var input = builder.BuildClassic(1, includeXRef: false, trailerEntries: Id);
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } };
        using var document = new PdfReader(options).Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().BePositive();
        plan.Validation.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeFalse();
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        var output = new MemoryStream();

        _ = Conservative.Apply(plan, output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        PageTreeWalk.Run(repaired).PageCount.Should().Be(1, "no finding names the page, and none was counted past the cap");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_nothing_reaches_in_a_rebuilt_index_is_attached_beside_a_tree_derived_again(PdfRepairMode mode)
    {
        // The index is rebuilt, the file having none: the orphan rule judges the objects the rebuilt index holds, and page 5,
        // which nothing reaches, is attached at the end of the tree whose /Count lies (#865).
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, includeXRef: false, trailerEntries: Id);

        RepairsExactly(input, PdfRepairRemedyKind.ReattachPage, mode);

        PagesAfter(input, mode).Should().Be(2);
    }

    [Fact]
    public void An_orphan_a_limit_cut_is_not_attached_past_the_cap()
    {
        var input = OrphansPastTheCap(out var orphans, cutOrphan: true);
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 400 } }).Open(input);
        var repairer = new PdfRepairer();
        var output = new MemoryStream();

        _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        PageTreeWalk.Run(repaired).PageCount.Should().Be(orphans + 1, "the page whose end the limit cut off is not judged a page");
    }

    [Fact]
    public void An_orphan_the_caller_takes_out_stays_out_when_the_others_past_the_cap_are_attached()
    {
        var input = OrphansPastTheCap(out var orphans);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var kept = plan.Remedies.First(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        var output = new MemoryStream();

        _ = Conservative.Apply(plan.Without(kept), output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(orphans, "every orphan but the one the caller kept out is attached");
        walk.PageIndexes.ContainsKey(kept.Object!.Value.Number).Should().BeFalse();
    }

    [Fact]
    public void A_page_written_as_a_stream_with_no_data_becomes_the_dictionary_it_is()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 1 >>")
            .Stream(3, "/Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >>", string.Empty)
            .Stream(5, "/Type /Pages /Parent 2 0 R /Kids [] /Count 0", string.Empty)
            .BuildClassic(1, trailerEntries: Id);

        foreach (var mode in new[] { PdfRepairMode.Conservative, PdfRepairMode.Rebuild })
        {
            var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
            PagesAfter(input, mode).Should().Be(1, $"the page is kept ({mode})");
            report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.StreamData, "a page or a node written as a stream with no data loses nothing");
        }
    }

    [Fact]
    public void Bytes_before_the_header_are_dropped_by_a_rebuild_only()
    {
        byte[] input = [.. "junk junk junk\n"u8, .. Sound().BuildClassic(1, trailerEntries: Id)];
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.RewriteHeader && remedy.RequiresRebuild);

        var kept = new MemoryStream();
        var conservative = Conservative.Apply(plan, kept, cancellationToken: Token);
        conservative.Applied.Should().BeEmpty();
        conservative.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild);
        conservative.Losses.Should().BeEmpty("a conservative repair drops no byte");
        conservative.LeavesFaults.Should().BeTrue("a header after bytes of another kind is a warning a rebuild answers");
        kept.ToArray().Should().Equal(input, "a conservative repair moves no byte");

        var rebuilt = new MemoryStream();
        var rebuild = Rebuild.Apply(plan, rebuilt, cancellationToken: Token);
        rebuild.Applied.Should().ContainSingle();
        rebuild.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.LeadingBytes);
        rebuilt.ToArray().AsSpan(0, 5).SequenceEqual("%PDF-"u8).Should().BeTrue();
    }

    [Fact]
    public void A_remedy_the_caller_removes_is_not_applied()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var remedy = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);

        var narrowed = plan.Without(remedy);
        var output = new MemoryStream();
        var report = Conservative.Apply(narrowed, output, cancellationToken: Token);

        plan.Remedies.Should().Contain(remedy, "the plan narrowed is a new one");
        narrowed.Remedies.Should().NotContain(remedy);
        narrowed.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller && exclusion.Remedy == remedy);
        report.Applied.Should().BeEmpty();
        output.ToArray().Should().Equal(input, "nothing else needed a change");
        FluentActions.Invoking(() => narrowed.Without(remedy)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Every_remedy_answers_a_finding_of_the_plan()
    {
        byte[] input = [.. "junk\n"u8, .. Sound().WithObject(5, "<< /Type /Pages /Kids [9 0 R] /Count 3 >>").BuildClassic(1, offsetError: 3)];
        using var document = new PdfReader().Open(input);

        var plan = Rebuild.Analyze(document, cancellationToken: Token);

        plan.Remedies.Should().NotBeEmpty();

        // The validation keeps every finding here: a remedy planned from a count, whose findings all lie past the cap, names
        // one it did not keep (A_page_tree_whose_every_finding_lies_past_the_cap_is_derived_again).
        plan.Validation.SuppressedCount.Should().Be(0);
        plan.Remedies.Should().OnlyContain(remedy => plan.Validation.Findings.Contains(remedy.Finding));
        plan.Remedies.Select(remedy => remedy.Finding).Concat(plan.LeftAlone.Select(exclusion => exclusion.Finding))
            .Should().BeEquivalentTo(plan.Validation.Findings, "every finding has one remedy or one reason");
    }

    [Fact]
    public void A_plan_of_a_document_changed_since_is_refused()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1));
        var plan = Conservative.Analyze(document, cancellationToken: Token);

        document.SetInfo(new PdfDictionary());

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token))
            .Should().Throw<InvalidOperationException>().WithMessage("*changed since the plan was made*");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_document_repaired_is_left_as_it_was(PdfRepairMode mode)
    {
        var input = Sound().BuildClassic(1, includeXRef: false);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: Token);

        var first = new MemoryStream();
        _ = repairer.Apply(plan, first, cancellationToken: Token);
        var second = new MemoryStream();
        _ = repairer.Apply(plan, second, cancellationToken: Token);

        second.ToArray().Should().Equal(first.ToArray(), "the plan applies again, to the same bytes");
        var unchanged = new MemoryStream();
        _ = document.Save(unchanged, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: Token);
        unchanged.ToArray().Should().Equal(input, "the remedies were taken back from the change set");
    }

    [Fact]
    public void A_canceled_repair_leaves_the_document_as_it_was()
    {
        var input = Sound().BuildClassic(1, includeXRef: false);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream(), cancellationToken: canceled.Token))
            .Should().Throw<OperationCanceledException>();

        var output = new MemoryStream();
        var report = Conservative.Apply(plan, output, cancellationToken: Token);
        report.Applied.Should().NotBeEmpty("the plan still applies");
        var unchanged = new MemoryStream();
        _ = document.Save(unchanged, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: Token);
        unchanged.ToArray().Should().Equal(input);
    }

    [Fact]
    public void The_options_refuse_a_mode_they_do_not_know() =>
        FluentActions.Invoking(() => new PdfRepairOptions { Mode = (PdfRepairMode)7 }).Should().Throw<ArgumentOutOfRangeException>();

    [Fact]
    public void A_repairer_takes_the_default_options_when_given_none()
    {
        new PdfRepairer().Options.Should().BeSameAs(PdfRepairOptions.Default);
        PdfRepairOptions.Default.Mode.Should().Be(PdfRepairMode.Conservative);
        PdfRepairOptions.Default.IncludeContentRules.Should().BeTrue("the analysis checks the streams unless told not to");
        Rebuild.Options.Mode.Should().Be(PdfRepairMode.Rebuild);
    }

    [Fact]
    public void A_repair_to_a_path_writes_the_file()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1, includeXRef: false));
        var path = Path.Combine(Path.GetTempPath(), $"repair-{Guid.NewGuid():N}.pdf");

        try
        {
            var report = Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: Token), path, cancellationToken: Token);
            new FileInfo(path).Length.Should().Be(report.BytesWritten);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_repair_to_the_file_its_document_reads_is_refused_and_leaves_the_file_as_it_was()
    {
        // The document holds its file open until it is disposed, so the save the repair writes through refuses that file
        // (#895): the caller writes beside it, and moves the repaired file into place once the document is disposed.
        using var directory = new TempDirectory();
        var bytes = Sound().BuildClassic(1, includeXRef: false);
        var path = ToolRun.WriteFile(directory, bytes, "damaged.pdf");

        using (var document = new PdfReader().Open(path))
        {
            var plan = Rebuild.Analyze(document, cancellationToken: Token);

            FluentActions.Invoking(() => Rebuild.Apply(plan, path, cancellationToken: Token))
                .Should().Throw<ArgumentException>().WithParameterName("path").WithMessage("The path names the file the document reads*");
        }

        File.ReadAllBytes(path).Should().Equal(bytes);
        Directory.GetFiles(directory.Path).Should().Equal([path], "nothing is written beside it");
    }

    [Fact]
    public void A_repair_reports_its_remedies_as_it_prepares_them()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1, includeXRef: false));
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var reports = new List<PdfProgress>();

        _ = Conservative.Apply(plan, new MemoryStream(), new SynchronousProgress(reports.Add), Token);

        reports.Should().Contain(report => report.Stage == PdfProgressStage.Repairing && report.Total == plan.Remedies.Count);
    }

    [Fact]
    public void A_page_tree_whose_root_is_lost_is_derived_again_from_the_pages_the_file_holds_by_a_rebuild_only()
    {
        const PdfRepairMode mode = PdfRepairMode.Rebuild;
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R /AcroForm 8 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 7 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "<< /Type /Pages /Parent 9 0 R /Kids [5 0 R] /Count 1 /Rotate 90 >>")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.RederivePageTree, mode);
        using (var repaired = Repaired(input, mode, out _))
        {
            var walk = PageTreeWalk.Run(repaired);
            var second = repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!;
            second.GetInteger(PdfName.Rotate).Should().Be(90, "a gathered page keeps what the node it hung under gave it");
        }

        report.Applied.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference, "the catalog's finding asks for the tree, which nulls the rest");
        PagesAfter(input, mode).Should().Be(2, "both pages are gathered under the new root");

        using var document = new PdfReader().Open(input);
        var conservative = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);
        conservative.LeftAlone.Should().Contain(exclusion => exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RederivePageTree,
            "the pages a lost root held were out of the analysis's reach");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_trailer_information_dictionary_the_file_lacks_is_removed(PdfRepairMode mode)
    {
        var input = Sound().BuildClassic(1, trailerEntries: Id + " /Info 9 0 R");

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference);
    }

    [Fact]
    public void A_chain_of_references_that_loops_is_left_alone_as_not_restorable()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources 6 0 R >>")
            .WithObject(6, "7 0 R")
            .WithObject(7, "6 0 R")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var plan = Conservative.Analyze(document, cancellationToken: Token);

        plan.LeftAlone.Should().Contain(exclusion =>
            exclusion.Finding.RuleId == PdfValidationRuleId.ObjectReferenceChainUnresolved && exclusion.Reason == PdfRepairExclusionReason.NotRestorable);
        plan.Remedies.Should().NotContain(remedy => remedy.Finding.RuleId == PdfValidationRuleId.ObjectReferenceChainUnresolved);
        var report = Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token);
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference, "a chain that never reaches a value reads as null");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Dangling_references_are_nulled_inside_streams_arrays_and_nested_values(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 6 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 5 /Extra [9 0 R << /X 9 0 R >> [9 0 R]] >>\nstream\nBT ET\nendstream")
            .WithObject(6, "[9 0 R 3 0 R [9 0 R] << /Y 9 0 R >>]")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference);
    }

    [Fact]
    public void A_document_with_edits_pending_is_refused_by_the_analysis()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 2 /Extra 9 0 R >>\nstream\nBT ET\nendstream")
            .BuildClassic(1, trailerEntries: Id);

        using (var document = new PdfReader().Open(input))
        {
            var page = document.GetObject(new PdfObjectId(3, 0)).AsDictionary()!.Clone();
            page.Set(PdfName.Get("Edited"), PdfBoolean.True);
            document.SetObject(new PdfObjectId(3, 0), page);

            FluentActions.Invoking(() => Conservative.Analyze(document, cancellationToken: Token))
                .Should().Throw<InvalidOperationException>("the repair's save would write the edit, which no finding justifies")
                .WithMessage("*edits not yet saved*");
            document.Changes!.Count.Should().Be(1, "the caller's edit is still the document's");
        }

        using (var document = new PdfReader().Open(input))
        {
            document.SetInfo(new PdfDictionary());

            FluentActions.Invoking(() => Rebuild.Analyze(document, cancellationToken: Token))
                .Should().Throw<InvalidOperationException>("an information dictionary set is an edit too");
        }
    }

    [Fact]
    public void Two_remedies_on_one_object_both_land_in_what_is_written()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .WithObject(4, "<< /Length 2 /Extra 9 0 R >>\nstream\nBT ET\nendstream")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var output = new MemoryStream();
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RecomputeStreamLength, "both remedies act on the stream, the second on what the first wrote");
        (document.Changes?.IsEmpty ?? true).Should().BeTrue("the repair's edits are taken back");
        using var repaired = new PdfReader().Open(output.ToArray());
        repaired.GetObject(new PdfObjectId(4, 0)).AsStream()!.Dictionary.ContainsKey(PdfName.Get("Extra")).Should().BeFalse();
        repaired.GetObject(new PdfObjectId(4, 0)).AsStream()!.Dictionary.GetInteger(PdfName.Length).Should().Be(5);
    }

    [Fact]
    public void A_repair_refuses_an_output_it_cannot_write()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id));
        var plan = Conservative.Analyze(document, cancellationToken: Token);

        FluentActions.Invoking(() => Conservative.Apply(plan, new MemoryStream([], writable: false), cancellationToken: Token))
            .Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_report_whose_remedies_were_all_taken_out_still_reports_what_was_lost()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var remedy = plan.Remedies.Single();

        var report = Conservative.Apply(plan.Without(remedy), new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().BeEmpty();
        report.LeftAlone.Should().ContainSingle(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller)
            .Which.ToString().Should().Contain(PdfValidationRuleIds.ObjectReferenceMissing);
        remedy.ToString().Should().Contain(nameof(PdfRepairRemedyKind.NullReference));
    }

    [Fact]
    public void A_loss_names_its_kind()
    {
        using var document = new PdfReader().Open(Corpus.Read("documents/damaged/invoice-truncated-tail.pdf"));
        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.IsEmpty.Should().BeFalse();
        report.Losses[0].ToString().Should().StartWith(report.Losses[0].Kind.ToString());
    }

    [Fact]
    public void A_conservative_repair_that_writes_the_index_again_names_the_one_revision_the_file_then_has()
    {
        var input = Sound().BuildClassic(1, offsetError: 7, trailerEntries: Id);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        report.Revision.Should().Be(0);
        repaired.GetRevisions(cancellationToken: Token).Revisions.Should().ContainSingle("the section written lists every object and names no previous one");
    }

    [Fact]
    public void Taking_out_a_page_tree_remedy_leaves_the_whole_tree_as_it_was()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [4 0 R] /Count 9 >>")
            .WithObject(4, "<< /Type /Pages /Parent 2 0 R /Kids [3 0 R] /Count 5 >>")
            .WithObject(3, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var trees = plan.Remedies.Where(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree).ToList();
        trees.Should().HaveCountGreaterThan(1, "both nodes miscount");
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);

        var narrowed = plan.Without(trees[^1]);
        var output = new MemoryStream();
        var report = Conservative.Apply(narrowed, output, cancellationToken: Token);

        narrowed.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree || remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        narrowed.LeftAlone.Count(exclusion => exclusion.Reason == PdfRepairExclusionReason.RemovedByCaller).Should().Be(trees.Count + 1);
        report.Applied.Should().BeEmpty();
        output.ToArray().Should().Equal(input, "the tree the caller kept is not mended");
    }

    [Fact]
    public void Taking_out_an_index_remedy_takes_out_every_remedy_that_writes_the_index()
    {
        var input = Sound().WithObject(5, "<< /Dangling 9 0 R >>").WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>").BuildClassic(6, offsetError: 7);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var narrowed = plan.Without(plan.Remedies.First(remedy => remedy.Kind == PdfRepairRemedyKind.RebuildIndex));
        var output = new MemoryStream();
        _ = Conservative.Apply(narrowed, output, cancellationToken: Token);

        narrowed.Remedies.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference, "the reference is not the index's");
        narrowed.Without(narrowed.Remedies[0]).Remedies.Should().BeEmpty();
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_trailer_root_that_names_no_catalog_adopts_the_one_the_file_holds(PdfRepairMode mode) =>
        RepairsExactly(Sound().BuildClassic(2, trailerEntries: Id), PdfRepairRemedyKind.AdoptCatalog, mode);

    [Fact]
    public void Pages_gathered_under_a_long_chain_of_nodes_walk_it_once()
    {
        const int Depth = 8000;
        var builder = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");

        // A chain of nodes whose top names the lost root, and as many pages under its bottom, none inheriting anything.
        for (var index = 0; index < Depth; index++)
        {
            var parent = index == 0 ? 2 : 10 + index - 1;
            builder.WithObject(10 + index, $"<< /Type /Pages /Parent {parent} 0 R /Kids [] /Count 0 >>");
            builder.WithObject(10 + Depth + index, $"<< /Type /Page /Parent {10 + Depth - 1} 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: Id));
        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        _ = Rebuild.Apply(plan, new MemoryStream(), cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "each node of the chain is resolved once, not once a page");
    }

    [Fact]
    public void Orphans_attached_again_under_a_long_chain_of_nodes_walk_it_once()
    {
        const int Depth = 20000;
        const int Orphans = 1000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");

        for (var index = 0; index < Depth; index++)
        {
            var parent = index == 0 ? "" : $"/Parent {10 + index - 1} 0 R ";
            builder.WithObject(10 + index, $"<< /Type /Pages {parent}/Kids [] /Count 0 >>");
        }

        for (var index = 0; index < Orphans; index++)
        {
            builder.WithObject(10 + Depth + index, $"<< /Type /Page /Parent {10 + Depth - 1} 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: Id));
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        _ = Conservative.Apply(plan, new MemoryStream(), cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "each node of the chain is resolved once, not once an orphan");
    }

    [Fact]
    public void Orphans_entering_a_loop_of_nodes_at_each_of_its_nodes_walk_it_once()
    {
        // 16,000 nodes, each the parent of the next, the last the parent of the first; past the validation's cap, 16,000
        // orphans, each under another node of the loop. Walked once an orphan, the loop costs 256 million reads — over a minute,
        // where resolving each node once takes about a second.
        const int Loop = 16_000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");

        for (var index = 0; index < Loop; index++)
        {
            var box = index == 0 ? "/MediaBox [0 0 300 300] " : string.Empty;
            builder.WithObject(10 + index, $"<< /Type /Pages /Parent {10 + ((index + 1) % Loop)} 0 R {box}/Kids [] /Count 0 >>");
            builder.WithObject(10 + Loop + index, $"<< /Type /Page /Parent {10 + index} 0 R /Resources << >> >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: Id));
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().BePositive();
        var output = new MemoryStream();
        var watch = System.Diagnostics.Stopwatch.StartNew();

        _ = Conservative.Apply(plan, output, cancellationToken: Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10), "each node of the loop is resolved once, not once an orphan");
        using var repaired = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(Loop + 1);
        var last = walk.PageIndexes.Single(entry => entry.Value == Loop).Key;
        repaired.GetObject(last).AsDictionary()!.GetArray(PdfName.MediaBox)![2].AsNumber().Should().Be(300, "every node of the loop reaches the one that gives a media box");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_inherits_nothing_from_a_node_below_the_one_it_hangs_under(PdfRepairMode mode)
    {
        // Node 10, under node 11, rotates; page 5 hangs under node 10, page 6 under node 11, which gives no rotation.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 10 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(6, "<< /Type /Page /Parent 11 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(10, "<< /Type /Pages /Parent 11 0 R /Rotate 90 /Kids [] /Count 0 >>")
            .WithObject(11, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out _);

        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(3);
        repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!.GetInteger(PdfName.Rotate).Should().Be(90);
        repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 2).Key).AsDictionary()!.ContainsKey(PdfName.Rotate).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_under_a_loop_of_nodes_inherits_from_the_node_it_enters_by(PdfRepairMode mode)
    {
        // Nodes 10 and 11 are each other's parent, each with a rotation of its own, node 10 with a media box; node 12, under
        // node 10, has a crop box. Page 4 enters the loop through node 12, page 5 at node 10, page 6 at node 11: each takes the
        // first value going up from where it enters, round the loop, and none takes node 12's but the page under it.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Page /Parent 12 0 R /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 10 0 R /Resources << >> >>")
            .WithObject(6, "<< /Type /Page /Parent 11 0 R /Resources << >> >>")
            .WithObject(10, "<< /Type /Pages /Parent 11 0 R /Rotate 90 /MediaBox [0 0 300 300] /Kids [] /Count 0 >>")
            .WithObject(11, "<< /Type /Pages /Parent 10 0 R /Rotate 180 /Kids [] /Count 0 >>")
            .WithObject(12, "<< /Type /Pages /Parent 10 0 R /CropBox [0 0 50 50] /Kids [] /Count 0 >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out _);

        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(4);
        var pages = Enumerable.Range(1, 3).Select(index => repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == index).Key).AsDictionary()!).ToList();
        pages.Select(page => page.GetInteger(PdfName.Rotate)).Should().Equal(90, 90, 180);
        pages.Should().OnlyContain(page => page.GetArray(PdfName.MediaBox)![2].AsNumber() == 300, "node 10's media box is above every node of the loop");
        pages.Select(page => page.GetArray(PdfName.CropBox) != null).Should().Equal(true, false, false);
    }

    [Fact]
    public void Taking_out_a_page_a_lost_root_gathers_takes_out_the_tree_with_it()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        var orphan = plan.Remedies.FirstOrDefault(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        Assert.SkipWhen(orphan is null, "the structural profile reports no orphan beside a lost root");

        var narrowed = plan.Without(orphan!);

        narrowed.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree || remedy.Kind == PdfRepairRemedyKind.ReattachPage);
    }

    [Fact]
    public void A_catalog_written_as_a_stream_whose_root_is_lost_has_the_reference_nulled()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R /Length 0 >>\nstream\n\nendstream")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var plan = Rebuild.Analyze(document, cancellationToken: Token);

        plan.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree, "a stream is not the catalog's shape to gather pages under");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_its_tree_names_under_another_generation_is_attached_again(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 1 R 4 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        PageTreeWalk.Run(repaired).PageCount.Should().Be(2, "the page the stale reference missed is attached again");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_object_whose_value_is_a_reference_to_nothing_is_written_null(PdfRepairMode mode)
    {
        var input = Sound()
            .WithObject(7, "9 0 R")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 7 0 R >>")
            .BuildClassic(6, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Orphans_with_no_parent_or_a_parent_chain_that_loops_are_attached_with_what_they_hold(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Resources << >> /Contents 4 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 7 0 R /Resources << >> >>")
            .WithObject(7, "<< /Type /Pages /Parent 8 0 R /Kids [6 0 R] /Count 1 >>")
            .WithObject(8, "<< /Type /Pages /Parent 7 0 R /Kids [7 0 R] /Count 1 /Rotate 180 >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);
        var walk = PageTreeWalk.Run(repaired);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        walk.PageCount.Should().Be(3, "both orphans are attached at the end");
        repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 2).Key).AsDictionary()!
            .GetInteger(PdfName.Rotate).Should().Be(180, "a chain that loops still gives what lies above the page");
    }

    [Fact]
    public void Taking_out_a_remedy_outside_every_group_takes_out_that_remedy_alone()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 9 0 R >> >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        var orphan = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        var reference = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);

        orphan.RequiresRebuild.Should().BeFalse("the root survives");
        plan.Without(orphan).Remedies.Should().HaveCount(plan.Remedies.Count - 1).And.NotContain(orphan);
        plan.Without(reference).Remedies.Should().HaveCount(plan.Remedies.Count - 1).And.NotContain(reference);
    }

    [Fact]
    public void A_conservative_repair_places_a_finding_on_a_compressed_object_in_the_revision_of_its_stream()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
            .BuildWithXRefStream(1, compressedObjects: [3]);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        report.Revision.Should().NotBeNull();
        repaired.GetObject(3).AsDictionary()!.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Font)!.ContainsKey(PdfName.Get("F1")).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_an_object_stream_holds_is_attached_where_its_stream_lies(PdfRepairMode mode)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .BuildWithXRefStream(1, compressedObjects: [3, 4]);

        PagesAfter(input, mode).Should().Be(2, "the orphan in the object stream is attached at the end");
    }

    [Fact]
    public void Nulling_gives_back_a_value_that_holds_no_dangling_reference_as_it_is()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id));
        var nulled = 0;
        PdfObject[] values =
        [
            document.GetObject(new PdfObjectId(3, 0)),
            document.GetObject(new PdfObjectId(4, 0)),
            document.GetObject(new PdfObjectId(2, 0)).AsDictionary()!.GetRaw(PdfName.Kids)!,
            new PdfReference(new PdfObjectId(3, 0), document.ObjectSource),
            PdfInteger.Create(5),
        ];

        foreach (var value in values)
        {
            ReferenceNulling.Null(document, value, ref nulled).Should().BeSameAs(value);
        }

        nulled.Should().Be(0);
        ReferenceNulling.Dangles(document, new PdfReference(new PdfObjectId(3, 0))).Should().BeTrue("a reference no document reads names nothing");
    }

    /// <summary>Two pages, the second drawn by the content stream <paramref name="second"/> names, after its object 8.</summary>
    private static TestPdfBuilder TwoPages(string second) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
        .Stream(4, string.Empty, "BT ET")
        .WithObject(5, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents {second} >>");

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_whose_content_names_an_object_the_file_lacks_is_reported_by_its_index(PdfRepairMode mode)
    {
        var input = TwoPages("[4 0 R 9 0 R]").BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().ContainSingle(loss => loss.PageIndex != null)
            .Which.Should().Match<PdfRepairLoss>(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == 1, "the second page lost part of its content");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_whose_content_stream_the_file_cut_short_is_reported_by_its_index(PdfRepairMode mode)
    {
        var whole = TwoPages("8 0 R").Stream(8, string.Empty, "BT /F1 12 Tf (A page cut short) Tj ET").BuildClassic(1, includeXRef: false);
        var cut = Encoding.Latin1.GetString(whole).LastIndexOf("Tj ET", StringComparison.Ordinal);
        var input = whole.AsSpan(0, cut).ToArray();
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.StreamData && loss.PageIndex == 1, "the second page's content stream lost its end");
        report.Losses.Should().NotContain(loss => loss.PageIndex == 0, "the first page lost nothing");
        report.SkippedRuleIds.Should().BeEmpty("the analysis decoded the streams");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_repair_whose_analysis_leaves_the_content_rules_out_answers_the_same_findings_and_says_it_did_not_check_the_streams(PdfRepairMode mode)
    {
        // The second page's content stream is whole and ends where its /Length says, but its Flate data turns corrupt half
        // way: only decoding it tells, which the content rules do. The file has lost its index besides.
        var data = Flate(string.Concat(Enumerable.Repeat("BT /F1 12 Tf (A page whose data is lost) Tj ET\n", 80)));
        data[data.Length / 2] ^= 0xFF;
        data[(data.Length / 2) + 1] ^= 0xFF;
        var bytes = TwoPages("8 0 R").Stream(8, "/Filter /FlateDecode", data).BuildClassic(1, includeXRef: false);
        using var checkedDocument = new PdfReader().Open(bytes);
        using var quickDocument = new PdfReader().Open(bytes);
        var checking = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var quick = new PdfRepairer(new PdfRepairOptions { Mode = mode, IncludeContentRules = false });
        var content = ValidationProfile.Structural.ContentRuleIds;

        var full = checking.Analyze(checkedDocument, cancellationToken: Token);
        var plan = quick.Analyze(quickDocument, cancellationToken: Token);
        var report = quick.Apply(plan, new MemoryStream(), cancellationToken: Token);

        plan.Remedies.Select(remedy => (remedy.Kind, remedy.Finding.RuleId, remedy.Finding.Location))
            .Should().Equal(full.Remedies.Select(remedy => (remedy.Kind, remedy.Finding.RuleId, remedy.Finding.Location)))
            .And.NotBeEmpty("the file lost its index");
        full.LeftAlone.Should().Contain(exclusion => exclusion.Finding.RuleId == PdfValidationRuleId.StreamDataLost, "the full analysis decodes the stream");
        checking.Apply(full, new MemoryStream(), cancellationToken: Token).Losses
            .Should().Contain(loss => loss.Kind == PdfRepairLossKind.StreamData && loss.PageIndex == 1, "the second page's data is lost");
        plan.LeftAlone.Should().NotContain(exclusion => content.Contains(exclusion.Finding.RuleId), "no content rule ran");
        plan.Validation.SkippedRuleIds.Should().Equal(content);
        report.SkippedRuleIds.Should().Equal(content);
        report.Losses.Should().NotContain(loss => loss.Kind == PdfRepairLossKind.StreamData, "no stream was decoded");
    }

    private static byte[] Flate(string text)
    {
        using var output = new MemoryStream();

        using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal))
        {
            zlib.Write(Encoding.Latin1.GetBytes(text));
        }

        return output.ToArray();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_an_array_two_pages_name_lists_is_reported_on_the_first_of_them_when_cut_short(PdfRepairMode mode)
    {
        // Pages 5 and 6 name array 7, stored as an object of its own and walked once (#872), whose second part, stream 8, the
        // file was cut inside: the loss is placed on the first page that draws with it.
        var whole = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R 6 0 R] /Count 3 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7 0 R >>")
            .WithObject(7, "[4 0 R 8 0 R]")
            .Stream(8, string.Empty, "BT /F1 12 Tf (A part cut short) Tj ET")
            .BuildClassic(1, includeXRef: false);
        var input = whole.AsSpan(0, Encoding.Latin1.GetString(whole).LastIndexOf("Tj ET", StringComparison.Ordinal)).ToArray();
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be((PdfPageIndex)1, "the second page is the first that draws with the array");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_the_file_writes_first_and_cut_short_is_reported_on_its_page(PdfRepairMode mode)
    {
        // As pdfTeX writes a page: its content stream first, here with no endstream, its endobj after the data it declared.
        var input = new TestPdfBuilder()
            .WithObject(4, "<< /Length 5 >>\nstream\nBT ET\n")
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be((PdfPageIndex)0, "the file's first object is the page's content");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_an_array_names_on_a_page_an_object_stream_holds_is_reported_on_its_page(PdfRepairMode mode)
    {
        // The pages packed in an object stream, the second drawing an array of contents — one part a direct integer, which
        // names nothing — whose last part does not decode.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [4 0 R 7 8 0 R] >>")
            .Stream(8, "/Filter /FlateDecode", "not deflated data")
            .BuildWithXRefStream(1, compressedObjects: [2, 3, 5]);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be((PdfPageIndex)1);
    }

    [Fact]
    public void A_content_stream_two_pages_draw_is_reported_on_the_first()
    {
        var whole = TwoPages("8 0 R").Stream(8, string.Empty, "BT /F1 12 Tf (Drawn twice) Tj ET").BuildClassic(1, includeXRef: false);
        var text = Encoding.Latin1.GetString(whole).Replace("/Contents 4 0 R", "/Contents 8 0 R", StringComparison.Ordinal);
        var cut = text.LastIndexOf("Tj ET", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text[..cut]));

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be((PdfPageIndex)0);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_whose_data_does_not_decode_is_reported_on_its_page(PdfRepairMode mode)
    {
        var input = TwoPages("8 0 R").Stream(8, "/Filter /FlateDecode", "not deflated data").BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.StreamData).Which.PageIndex.Should().Be((PdfPageIndex)1);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_index_row_whose_generation_the_object_contradicts_lists_the_object_under_its_own(PdfRepairMode mode)
    {
        // The row of the page, object 3, gives generation 7; the object is written 3 0 obj, and the tree names it 3 0 R.
        var input = WithRowGeneration(Sound().BuildClassic(1, trailerEntries: Id), 3, 7);

        RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, mode);
        using var repaired = Repaired(input, mode, out _);

        repaired.Reader.Index.TryGet(3, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(0, "the object carries generation 0 where the reader found it (#838)");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(1, "the tree's reference reads the page");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Object_stream_members_the_index_places_at_the_wrong_index_are_listed_where_the_header_lists_them(PdfRepairMode mode)
    {
        // The stream's header lists 3 first and 2 second, swapped from the order the index gives them, and each body is
        // written where the header places its number.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(3, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .BuildWithXRefStream(1, compressedObjects: [2, 3], objectStreamHeader: SwapFirstTwoNumbers);

        using var document = new PdfReader().Open(input);
        Conservative.Analyze(document, cancellationToken: Token).Remedies.Should().Contain(remedy => remedy.Finding.RuleId == PdfValidationRuleId.XRefEntryShifted);

        RepairsExactly(input, PdfRepairRemedyKind.RebuildIndex, mode);
        using var repaired = Repaired(input, mode, out _);
        PageTreeWalk.Run(repaired).PageCount.Should().Be(1);

        if (mode == PdfRepairMode.Conservative)
        {
            repaired.Reader.Index.TryGet(2, out var pages).Should().BeTrue();
            pages.IndexInObjectStream.Should().Be(1, "the update lists the member where the stream's header lists it (#839)");
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_content_array_naming_nothing_drawable_leaves_the_reference_out_rather_than_writing_null(PdfRepairMode mode)
    {
        var input = TwoPages("[9 0 R 4 0 R 9 0 R]").BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);
        using var repaired = Repaired(input, mode, out _);

        var second = repaired.Catalog.GetDictionary(PdfName.Pages).GetArray(PdfName.Kids)![1].AsDictionary()!;
        var contents = second.GetRaw(PdfName.Contents).Should().BeOfType<PdfArray>().Which;
        contents.Should().ContainSingle($"the array of content streams lists streams only, which readers hold it to (#840, {mode})")
            .Which.Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfStream>();
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == 1);
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null && loss.Description.StartsWith("2 references", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_array_stored_as_an_object_of_its_own_leaves_the_reference_out_rather_than_writing_null(PdfRepairMode mode)
    {
        // The second page names its content array, object 7, which names object 11, missing, before the page's stream (#848).
        var input = TwoPages("7 0 R").WithObject(7, "[11 0 R 4 0 R 11 0 R]").BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);
        using var repaired = Repaired(input, mode, out _);

        var second = repaired.Catalog.GetDictionary(PdfName.Pages).GetArray(PdfName.Kids)![1].AsDictionary()!;
        var named = second.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>($"the page still names its array ({mode})").Which;
        named.Resolve().Should().BeOfType<PdfArray>().Which.Should().ContainSingle($"the array of content streams lists streams only (#848, {mode})")
            .Which.Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfStream>();
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == 1, "the second page lost part of its content");
        report.Losses.Should().NotContain(loss => loss.PageIndex == 0, "the first page lost nothing");
        report.Losses.Should().Contain(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null && loss.Description.StartsWith("2 references", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_array_no_page_draws_with_still_gets_null_for_a_reference_to_nothing(PdfRepairMode mode)
    {
        // Object 7 is an array the catalog names, no page's content: an ordinary array, whose item is written null (ISO 32000-1, 7.3.10).
        var input = Sound()
            .WithObject(7, "[11 0 R 4 0 R]")
            .WithObject(6, "<< /Type /Catalog /Pages 2 0 R /Extra 7 0 R >>")
            .BuildClassic(6, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);
        using var repaired = Repaired(input, mode, out _);

        var array = repaired.Catalog.GetRaw(PdfName.Get("Extra")).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfArray>().Which;
        array.Should().HaveCount(2, $"only a page's array of content streams has its references to nothing left out ({mode})");
        array[1].Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfStream>();
        report.Losses.Should().NotContain(loss => loss.PageIndex != null, "no page draws with the array");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_content_stream_whose_dictionary_names_nothing_takes_no_content_from_its_page(PdfRepairMode mode)
    {
        // The page's content stream, object 4, names a missing object under a key no reader draws with: only the arrays of
        // content streams are a page's content to leave references out of.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .Stream(4, "/Extra 9 0 R", "BT ET")
            .BuildClassic(1, trailerEntries: Id);

        var report = RepairsExactly(input, PdfRepairRemedyKind.NullReference, mode);

        report.Losses.Should().NotContain(loss => loss.PageIndex != null, $"the page draws as it did ({mode})");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_array_a_page_names_as_its_contents_that_lists_no_stream_still_gets_null(PdfRepairMode mode)
    {
        // The second page's /Contents names object 7, an array that names a dictionary, as a stored /Annots does: no array of
        // content streams, whose reference to nothing is written null as in any array, and no page walked to tell.
        var input = TwoPages("7 0 R").WithObject(7, "[11 0 R 9 0 R]").WithObject(9, "<< /Type /Annot >>").BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 7);
        report.Losses.Should().NotContain(loss => loss.PageIndex != null, $"the array lists no content stream ({mode})");
    }

    [Fact]
    public void A_content_array_of_its_own_is_copied_with_only_what_dangles_left_out()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id));
        var kept = new PdfReference(new PdfObjectId(4, 0), document.ObjectSource);
        var missing = new PdfReference(new PdfObjectId(9, 0), document.ObjectSource);
        var nulled = 0;

        ReferenceNulling.LeaveOutOfContentArray(document, new PdfArray { kept, kept }, ref nulled).Should().BeNull("the array holds no reference to nothing");
        nulled.Should().Be(0);

        var dangling = new PdfArray { missing, kept, missing };
        ReferenceNulling.LeaveOutOfContentArray(document, dangling, ref nulled).Should().NotBeNull().And.NotBeSameAs(dangling).And.Subject.Should().Equal(kept);
        dangling.Should().HaveCount(3, "the value given is copied, not changed");
        nulled.Should().Be(2);
    }

    [Fact]
    public void A_rebuild_leaves_out_of_a_content_array_only_what_dangles_and_changes_no_page_that_holds_none()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id));
        var kept = new PdfReference(new PdfObjectId(4, 0), document.ObjectSource);
        var missing = new PdfReference(new PdfObjectId(9, 0), document.ObjectSource);
        var sound = new PdfDictionary();
        sound.Set(PdfName.Contents, new PdfArray { kept, kept });
        var dangling = new PdfDictionary();
        dangling.Set(PdfName.Contents, new PdfArray { kept, missing });
        dangling.Set(PdfName.Get("Other"), missing);
        var nulled = 0;

        ReferenceNulling.LeaveOutOfContents(document, sound, ref nulled).Should().BeNull("the array holds no reference to nothing");
        ReferenceNulling.LeaveOutOfContents(document, new PdfArray { missing }, ref nulled).Should().BeNull("only a dictionary's /Contents is a page's");
        ReferenceNulling.LeaveOutOfContents(document, kept, ref nulled).Should().BeNull();
        nulled.Should().Be(0);

        var written = ReferenceNulling.LeaveOutOfContents(document, dangling, ref nulled).Should().NotBeNull().And.NotBeSameAs(dangling).And.Subject.Should().BeOfType<PdfDictionary>().Which;
        written.GetRaw(PdfName.Contents).Should().BeOfType<PdfArray>().Which.Should().Equal(kept);
        written.GetRaw(PdfName.Get("Other")).Should().BeSameAs(missing, "the full rewrite takes the other references out itself");
        dangling.GetRaw(PdfName.Contents).Should().BeOfType<PdfArray>().Which.Should().HaveCount(2, "the value given is copied, not changed");
        nulled.Should().Be(1);

        var first = new PdfDictionary();
        first.Set(PdfName.Contents, new PdfArray { missing, kept });
        ReferenceNulling.LeaveOutOfContents(document, first, ref nulled).Should().BeOfType<PdfDictionary>("the array's first item dangles")
            .Which.GetRaw(PdfName.Contents).Should().BeOfType<PdfArray>().Which.Should().Equal(kept);
        nulled.Should().Be(2);
    }

    [Fact]
    public void Leaving_references_out_of_a_content_array_is_linear_in_its_items()
    {
        // Half a million references to nothing before as many to a stream: taken out one by one where they lie, each moved
        // every item after it — about ten seconds at this size —; compacted, each item kept moves once.
        const int Half = 250_000;
        using var document = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id));
        var missing = new PdfReference(new PdfObjectId(9, 0), document.ObjectSource);
        var kept = new PdfReference(new PdfObjectId(4, 0), document.ObjectSource);
        var contents = new PdfArray(2 * Half);

        for (var index = 0; index < Half; index++)
        {
            contents.Add(missing);
        }

        for (var index = 0; index < Half; index++)
        {
            contents.Add(kept);
        }

        var page = new PdfDictionary();
        page.Set(PdfName.Contents, contents);
        var nulled = 0;

        var started = ThreadCpuTime.Used;
        var written = (PdfDictionary)ReferenceNulling.Null(document, page, ref nulled);
        var used = ThreadCpuTime.Used - started;

        nulled.Should().Be(Half);
        var left = written.GetRaw(PdfName.Contents).Should().BeOfType<PdfArray>().Which;
        left.Should().HaveCount(Half).And.OnlyContain(item => ReferenceEquals(item, kept), "the items kept keep their order");
        used.Should().BeLessThan(TimeSpan.FromSeconds(2), "each item kept moves once");
    }

    [Fact]
    public void Nulling_leaves_a_dangling_reference_out_of_a_content_array_and_writes_it_null_in_any_other()
    {
        using var document = new PdfReader().Open(Sound().BuildClassic(1, trailerEntries: Id));
        var missing = new PdfReference(new PdfObjectId(9, 0), document.ObjectSource);
        var kept = new PdfReference(new PdfObjectId(4, 0), document.ObjectSource);
        var page = new PdfDictionary();
        page.Set(PdfName.Contents, new PdfArray { missing, kept });
        page.Set(PdfName.Get("Other"), new PdfArray { missing, kept });
        var nulled = 0;

        var written = ReferenceNulling.Null(document, page, ref nulled).Should().BeOfType<PdfDictionary>().Which;

        written.GetRaw(PdfName.Contents).Should().BeOfType<PdfArray>().Which.Should().Equal(kept);
        written.GetRaw(PdfName.Get("Other")).Should().BeOfType<PdfArray>().Which.Should().Equal(PdfNull.Instance, kept);
        nulled.Should().Be(2);
    }

    [Theory]
    [InlineData("/Resources << >> /Contents 11 0 R", 1)]
    [InlineData("/Resources << /Font << /F1 11 0 R >> >>", 1)]
    [InlineData("/Resources << >> /Contents 6 0 R", 1)]
    [InlineData("/Resources 7 0 R", 1)]
    [InlineData("/Resources 11 0 R", 1)]
    [InlineData("", 1, 10)]
    [InlineData("/Resources << >>", null, 10)]
    [InlineData("/Resources << >> /Contents 4 0 R", null)]
    [InlineData("/Resources << >>", null)]
    [InlineData("", null)]
    public void A_page_a_lost_root_gathers_that_draws_with_nothing_is_reported_at_its_new_index(string entries, int? page, int parent = 9)
    {
        // The root, 9, is lost. Object 6 is an array of content streams of its own whose second part names nothing, object 7
        // resources of their own whose font names nothing, and node 10, under the lost root, gives its pages such a font.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, $"<< /Type /Page /Parent {parent} 0 R /MediaBox [0 0 200 200] {entries} >>")
            .WithObject(6, "[4 0 R 8 0 R]")
            .WithObject(7, "<< /Font << /F1 8 0 R >> >>")
            .WithObject(10, "<< /Type /Pages /Parent 9 0 R /Kids [5 0 R] /Count 1 /Resources << /Font << /F1 8 0 R >> >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var report = Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal(
            page is null ? [] : [page], "a page written with what it drew lost is named, also once the tree is derived again (#841)");
    }

    [Fact]
    public void A_conservative_repair_leaves_a_lost_root_s_pages_to_a_rebuild_and_names_none_of_them()
    {
        // The shape of #841: the root, 9, is lost, and page 5 draws with a content stream, 11, the file lacks. Only a rebuild
        // gathers the pages under a new root, so a conservative repair places no page loss on a tree it does not write.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 11 0 R >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.LeftAlone.Should().Contain(exclusion =>
            exclusion.Reason == PdfRepairExclusionReason.NeedsRebuild && exclusion.Remedy!.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Should().NotContain(loss => loss.PageIndex != null, "no tree written gives the pages an index");
    }

    public static TheoryData<bool, PdfRepairMode> AttachedPages => new()
    {
        { false, PdfRepairMode.Conservative },
        { false, PdfRepairMode.Rebuild },
        { true, PdfRepairMode.Rebuild },
    };

    [Theory]
    [MemberData(nameof(AttachedPages))]
    public void A_page_attached_again_or_gathered_is_written_without_the_content_stream_it_names_that_the_file_lacks(bool lostRoot, PdfRepairMode mode)
    {
        // The shape of #851: pages 7 and 5, in that order in the file, which no node lists — the root's /Count lies — or whose
        // root, 9, is lost, draw with objects 12 and 11, which the file lacks, then with stream 4. The analysis reaches neither
        // page, and makes no finding on them.
        var input = new TestPdfBuilder()
            .WithObject(1, lostRoot ? "<< /Type /Catalog /Pages 9 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(7, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [12 0 R 4 0 R] >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [11 0 R 4 0 R] >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Applied.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference, "the analysis reached neither page");
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1, 2], "each page is named once, at the index it gets");
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null)
            .Which.Description.Should().StartWith(lostRoot ? "3 references " : "2 references ", "each reference is left out once, beside the catalog's to the lost root");
        var walk = PageTreeWalk.Run(repaired);
        walk.PageCount.Should().Be(3);

        foreach (var index in new[] { 1, 2 })
        {
            var contents = repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == index).Key).AsDictionary()!.GetArray(PdfName.Contents)!;
            contents.Should().ContainSingle("the reference to nothing is left out, neither null nor a reference to a null object")
                .Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
        }

        var again = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(repaired, cancellationToken: Token);
        again.Remedies.Should().BeEmpty($"the repaired file needs no repair: {string.Join("; ", again.Remedies)}");
        again.Validation.Findings.Should().BeEmpty($"the repaired file is sound: {string.Join("; ", again.Validation.Findings)}");
    }

    [Theory]
    [MemberData(nameof(AttachedPages))]
    public void A_page_attached_again_or_gathered_is_written_without_the_content_stream_its_stored_array_names_that_the_file_lacks(bool lostRoot, PdfRepairMode mode)
    {
        // Pages 7 and 5, which no node lists or whose root is lost, both name array 8, an object of its own, which draws with
        // object 12, which the file lacks, then with stream 4. The array is written without the reference, left out once
        // (#859). Page 6 names array 10, which names nothing the file lacks: written as the file holds it, it is not written again.
        var input = new TestPdfBuilder()
            .WithObject(1, lostRoot ? "<< /Type /Catalog /Pages 9 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(7, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>")
            .WithObject(8, "[12 0 R 4 0 R]")
            .WithObject(6, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 10 0 R >>")
            .WithObject(10, "[4 0 R]")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1, 2], "each page is named once, at the index it gets");
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null)
            .Which.Description.Should().StartWith(lostRoot ? "2 references " : "1 reference ", "the array's reference is left out once, beside the catalog's to the lost root");

        if (mode == PdfRepairMode.Conservative)
        {
            repaired.Reader.Index.TryGet(10, out var sound).Should().BeTrue();
            sound.Offset.Should().BeLessThan(input.Length, "the update does not write again an array that names nothing the file lacks");
            repaired.Reader.Index.TryGet(8, out var mended).Should().BeTrue();
            mended.Offset.Should().BeGreaterThan(input.Length, "the update writes the array again without the reference");
        }
        var walk = PageTreeWalk.Run(repaired);

        foreach (var index in new[] { 1, 2 })
        {
            repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == index).Key).AsDictionary()!.GetArray(PdfName.Contents)!
                .Should().ContainSingle("the reference to nothing is left out of the array the page names")
                .Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
        }

        var again = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(repaired, cancellationToken: Token);
        again.Remedies.Should().BeEmpty($"the repaired file needs no repair: {string.Join("; ", again.Remedies)}");
        again.Validation.Findings.Should().BeEmpty($"the repaired file is sound: {string.Join("; ", again.Validation.Findings)}");
    }

    public static TheoryData<PdfRepairMode, bool> StoredArraysReached => new()
    {
        { PdfRepairMode.Conservative, false },
        { PdfRepairMode.Rebuild, false },
        { PdfRepairMode.Conservative, true },
    };

    [Theory]
    [MemberData(nameof(StoredArraysReached))]
    public void A_stored_content_array_the_analysis_reaches_is_left_out_of_where_a_page_attached_names_it(PdfRepairMode mode, bool pageEdited)
    {
        // The catalog's /OpenAction reaches orphan 5, whose array 8 names object 11, which the file lacks. A conservative caller
        // takes the array's NullReference out of the plan. Where the array lacks endobj, the update rewrites it as recovered,
        // which the tree repair leaves the reference out of; a rebuild's remedy finds the array as the save writes it. Where
        // the page names object 12, which the file lacks, too, the page is attached as its remedy's edit, and the array, which
        // no remedy writes, is written from the file without the reference.
        var text = Encoding.Latin1.GetString(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [5 0 R /Fit] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R{(pageEdited ? " /Foo 12 0 R" : string.Empty)} >>")
            .WithObject(8, "[11 0 R 4 0 R]")
            .BuildClassic(1, trailerEntries: Id));
        var input = Encoding.Latin1.GetBytes(pageEdited ? text : text.Replace("[11 0 R 4 0 R]\nendobj", "[11 0 R 4 0 R]\n      ", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var nulling = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 8);
        plan = mode == PdfRepairMode.Conservative ? plan.Without(nulling) : plan;
        var output = new MemoryStream();

        var report = repairer.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => pageEdited
            ? remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 5
            : remedy.Kind == PdfRepairRemedyKind.ReconstructObject && remedy.Object!.Value.Number == 8);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1]);
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.Description.StartsWith(pageEdited ? "2 references to " : "1 reference to ", StringComparison.Ordinal));
        using var repaired = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(repaired);
        repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!.GetArray(PdfName.Contents)!
            .Should().ContainSingle().Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
    }

    public static TheoryData<PdfRepairMode, bool> OrphansNamingStoredArrays => new()
    {
        { PdfRepairMode.Conservative, false },
        { PdfRepairMode.Rebuild, false },
        { PdfRepairMode.Conservative, true },
        { PdfRepairMode.Rebuild, true },
    };

    [Theory]
    [MemberData(nameof(OrphansNamingStoredArrays))]
    public void A_stored_content_array_an_orphan_names_leaves_the_reference_out_where_its_own_remedy_takes_it(PdfRepairMode mode, bool broken)
    {
        // The catalog's /OpenAction reaches orphan 5, whose array 8 names object 11, which the file lacks: the array's own
        // finding and remedy, kept in the plan, leave the reference out, as in a page's of the tree (#870). Beside a tree whose
        // /Count lies, the orphan is attached and reported lost at its new index; beside a sound one it stays an orphan, on no
        // page, and the loss is the count's alone, in both modes alike.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [5 0 R /Fit] >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R] /Count {(broken ? 7 : 1)} >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>")
            .WithObject(8, "[11 0 R 4 0 R 11 0 R]")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 8);
        var orphan = repaired.Catalog.GetArray(PdfName.Get("OpenAction"))![0].AsDictionary()!;
        orphan.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>($"the orphan still names its array ({mode})").Which
            .Resolve().Should().BeOfType<PdfArray>().Which.Should().ContainSingle($"the array of content streams an orphan names lists streams only (#870, {mode})")
            .Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal(broken ? [1] : [], "the orphan has a page only once attached");
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null)
            .Which.Description.Should().StartWith("2 references to ", "each reference is counted once");
        PageTreeWalk.Run(repaired).PageCount.Should().Be(broken ? 2 : 1);
        var again = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(repaired, cancellationToken: Token);
        again.Remedies.Should().BeEmpty($"the repaired file needs no repair: {string.Join("; ", again.Remedies)}");
    }

    public static TheoryData<PdfRepairMode, string> OrphansPastTheCapNamingArrays => new()
    {
        { PdfRepairMode.Conservative, "page" },
        { PdfRepairMode.Rebuild, "page" },
        { PdfRepairMode.Conservative, "no-parent" },
        { PdfRepairMode.Conservative, "not-page" },
    };

    [Theory]
    [MemberData(nameof(OrphansPastTheCapNamingArrays))]
    public void A_stored_content_array_an_orphan_past_the_cap_names_leaves_the_reference_out_where_its_own_remedy_takes_it(PdfRepairMode mode, string kind)
    {
        // More orphans than the validation keeps findings, each before orphan 9,000 by number, which the catalog's /OpenAction
        // reaches and whose array 8 names object 11, which the file lacks: the array's finding is kept, the orphan's falls past
        // the cap, and the page is attached all the same, the array's reference left out (#870). Where object 9,000 is no page,
        // the array is no array of content streams, and the reference is written null; a page with no /Parent is an orphan
        // still, which its /Contents makes one, as the orphan rule takes it.
        var orphans = new PdfValidatorOptions().FindingCapacity + 10;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [9000 0 R /Fit] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(8, "[11 0 R 4 0 R]")
            .WithObject(9000, kind switch
            {
                "page" => "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>",
                "no-parent" => "<< /Type /Page /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>",
                _ => "<< /Type /Foo /Contents 8 0 R >>",
            });

        for (var index = 0; index < orphans; index++)
        {
            builder.WithObject(20 + index, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        using var repaired = Repaired(builder.BuildClassic(1, trailerEntries: Id), mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 8);
        var holder = repaired.Catalog.GetArray(PdfName.Get("OpenAction"))![0].AsDictionary()!;
        var written = holder.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfArray>().Which;

        if (kind == "not-page")
        {
            written.Should().HaveCount(2, "only an array of content streams has its references to nothing left out");
            written[0].Should().BeOfType<PdfNull>();
            return;
        }

        written.Should().ContainSingle($"the array of content streams an orphan names lists streams only (#870, {mode})")
            .Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1], "the orphan, which the file writes first, is attached first");
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null)
            .Which.Description.Should().StartWith("1 reference to ");
    }

    [Theory]
    [InlineData("8 0 R", "[11 0 R 3 0 R]")]
    [InlineData("8 1 R", "[11 0 R 4 0 R]")]
    public void An_array_an_orphan_does_not_draw_with_still_gets_null_for_a_reference_to_nothing(string named, string array)
    {
        // Orphan 5 names array 8, the catalog's /Extra too, which lists page 3, no stream; or names it under a generation the
        // file does not hold, which reads as null: neither is the orphan's array of content streams (#870), and the reference
        // to nothing is written null, as in any array. Array 7, of streams that no page draws with, has the orphans looked
        // through.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 8 0 R /More 7 0 R /OpenAction [5 0 R /Fit] >>")
            .WithObject(7, "[12 0 R 4 0 R]")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents {named} >>")
            .WithObject(8, array)
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 8);
        var written = repaired.Catalog.GetRaw(PdfName.Get("Extra")).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfArray>().Which;
        written.Should().HaveCount(2, "only an array of content streams has its references to nothing left out");
        written[0].Should().BeOfType<PdfNull>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stored_content_array_a_page_the_orphan_rule_did_not_judge_names_gets_null_as_the_tree_repair_leaves_the_page(bool pastTheCap)
    {
        // A limit cut object stream 8 short, so the orphan rule judges nothing: page 5, which nothing in the tree reaches and
        // the catalog's /Extra names, is no orphan the plan lists or counts, and the tree's repair attaches it in no case. Its
        // array 6, whose reference to nothing has its own remedy, is written as any array, its reference null — whether or not
        // fonts the first page draws with, none of them embedded, fill the validation's cap after it.
        var fonts = pastTheCap ? new PdfValidatorOptions().FindingCapacity + 10 : 0;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << {string.Concat(Enumerable.Range(0, fonts).Select(index => $"/F{index} {20 + index} 0 R "))}>> >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 6 0 R >>")
            .WithObject(6, "[11 0 R 4 0 R]")
            .WithObject(8, $"<< /Type /ObjStm /N 1 /First 4 /Junk ({new string('x', 20_000)}) /Length 9 >>\nstream\n9 0 <<>> \nendstream");

        for (var index = 0; index < fonts; index++)
        {
            builder.WithObject(20 + index, $"<< /Type /Font /Subtype /TrueType /BaseFont /Unembedded{index} >>");
        }

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(1, includeXRef: false, trailerEntries: Id));
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.Contains(PdfValidationRuleId.PageTreePageOrphaned).Should().BeFalse("a guard hid the orphans");
        (plan.Validation.SuppressedCount > 0).Should().Be(pastTheCap);
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object == new PdfObjectId(6));
        var output = new MemoryStream();

        _ = Conservative.Apply(plan, output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        var written = repaired.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfArray>().Which;
        written.Should().HaveCount(2, "the repair takes for an array of content streams only one an orphan it may attach names");
        written[0].Should().BeOfType<PdfNull>();
    }

    public static TheoryData<PdfRepairMode, bool> ModesAndCap => new()
    {
        { PdfRepairMode.Conservative, false },
        { PdfRepairMode.Rebuild, false },
        { PdfRepairMode.Conservative, true },
        { PdfRepairMode.Rebuild, true },
    };

    [Theory]
    [MemberData(nameof(ModesAndCap))]
    public void A_stored_content_array_a_page_a_limit_cut_names_gets_null_beside_the_orphans_the_rule_judged(PdfRepairMode mode, bool pastTheCap)
    {
        // A limit cut page 5, past its /Contents, which names array 6: the orphan rule judges every page outside the tree but
        // that one, and lists orphan 7, which the tree's repair attaches no more than page 5 beside a sound tree. Array 6, whose
        // reference to nothing has its own remedy, is written as any array, its reference null — whether or not more orphans
        // than the validation keeps findings have the repair look through the index for them, which passes over page 5 as the
        // rule does.
        var orphans = pastTheCap ? new PdfValidatorOptions().FindingCapacity + 10 : 0;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, $"<< /Type /Page /Parent 2 0 R /Contents 6 0 R /Junk ({new string('x', 20_000)}) >>")
            .WithObject(6, "[11 0 R 4 0 R]")
            .WithObject(7, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>");

        for (var index = 0; index < orphans; index++)
        {
            builder.WithObject(20 + index, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 16 * 1024 } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(1, trailerEntries: Id));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        plan.LeftAlone.Should().Contain(exclusion => exclusion.Finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned && exclusion.Finding.Location.Object == new PdfObjectId(7));
        plan.LeftAlone.Should().NotContain(exclusion => exclusion.Finding.RuleId == PdfValidationRuleId.PageTreePageOrphaned && exclusion.Finding.Location.Object == new PdfObjectId(5));
        (plan.Validation.SuppressedCount > 0).Should().Be(pastTheCap);
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object == new PdfObjectId(6));
        var output = new MemoryStream();

        _ = repairer.Apply(plan, output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        var page = repaired.Catalog.GetRaw(PdfName.Get("Extra")).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfDictionary>().Which;
        var written = page.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfArray>().Which;
        written.Should().HaveCount(2, $"the repair takes for an array of content streams only one an orphan the rule judges names ({mode})");
        written[0].Resolved().Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void The_loss_accounting_walks_each_array_of_content_streams_once()
    {
        // Page 3 holds its array; pages 5 and 9 name array 7, page 6 array 8: one, two and three items, each array walked once.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R 6 0 R 9 0 R] /Count 4 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [4 0 R] >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>")
            .WithObject(7, "[4 0 R 4 0 R]")
            .WithObject(8, "[4 0 R 4 0 R 4 0 R]")
            .WithObject(9, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7 0 R >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var monitor = default(OperationMonitor);

        var contents = LossAccounting.PageContents.Of(document, ref monitor);

        contents.ItemsWalked.Should().Be(6);
        contents.PageOf(7).Should().Be(1, "the second page is the first that names array 7");
        contents.PageOf(8).Should().Be(2);
    }

    [Fact]
    public void A_stored_content_array_a_node_typed_as_a_page_names_gets_null_where_orphans_lie_past_the_cap()
    {
        // Node 10, typed /Page, lists page 3 and names array 6 as its /Contents: the tree takes it for a node, the orphan rule
        // for no orphan, and the repair looking through the index for the orphans past the cap passes over it as the rule does.
        var orphans = new PdfValidatorOptions().FindingCapacity + 10;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [10 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 10 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(6, "[11 0 R 4 0 R]")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Kids [3 0 R] /Count 1 /Contents 6 0 R >>");

        for (var index = 0; index < orphans; index++)
        {
            builder.WithObject(20 + index, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: Id));
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().BePositive();
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object == new PdfObjectId(6));
        var output = new MemoryStream();

        _ = Conservative.Apply(plan, output, cancellationToken: Token);

        using var repaired = new PdfReader().Open(output.ToArray());
        var written = repaired.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfArray>().Which;
        written.Should().HaveCount(2, "a node of the tree is no orphan");
        written[0].Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void The_look_through_the_index_for_orphans_reads_no_page_of_the_tree_again()
    {
        // Orphan 9,000, past the cap and last in the file, names array 8,000: the loss accounting looks through the index for
        // it, passing over the hundred pages of the tree as the orphan rule does, without reading them but in its walk of the
        // tree, the cache holding as few objects as it may (#870).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [9000 0 R /Fit] >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(" ", Enumerable.Range(10000, 100).Select(number => $"{number} 0 R"))}] /Count 100 >>")
            .Stream(4, string.Empty, "BT ET");

        for (var number = 10000; number < 10100; number++)
        {
            builder.WithObject(number, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        for (var index = 0; index < new PdfValidatorOptions().FindingCapacity + 10; index++)
        {
            builder.WithObject(20 + index, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        var input = builder
            .WithObject(8000, "[11 0 R 4 0 R]")
            .WithObject(9000, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8000 0 R >>")
            .BuildClassic(1, trailerEntries: Id);

        var (looked, walked) = ReadsInTheLook(input, 10050, pastTheCap: true);

        walked.Should().BePositive("the look walks the tree, which reads its pages");
        looked.Should().Be(0, "the look through the index reads no page the tree lists but in its walk");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_loss_accounting_looks_through_the_index_for_no_orphan_where_none_lies_past_the_cap(bool named)
    {
        // Array 8, which the catalog's /Extra names, is of streams no page of the tree draws with; orphan 9 names it, or not.
        // No finding lies past the cap: the plan lists every orphan, and the loss accounting neither walks the tree again nor
        // looks through the index for them, reading none of the hundred pages of the tree there (#870).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra 8 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(" ", Enumerable.Range(100, 100).Select(number => $"{number} 0 R"))}] /Count 100 >>");

        for (var number = 100; number < 200; number++)
        {
            builder.WithObject(number, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        var input = builder
            .Stream(4, string.Empty, "BT ET")
            .WithObject(8, "[11 0 R 4 0 R]")
            .WithObject(9, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >>{(named ? " /Contents 8 0 R" : string.Empty)} >>")
            .BuildClassic(1, trailerEntries: Id);

        var (looked, walked) = ReadsInTheLook(input, 150, pastTheCap: false);

        (looked + walked).Should().Be(0, "with no finding past the cap, the look for orphans reads only those the plan lists");
    }

    /// <summary>
    /// The reads of the source starting where object <paramref name="number"/> does that the loss accounting's look for the
    /// orphans naming a stored content array makes, outside its walk of the tree and inside it, on <paramref name="input"/>
    /// opened with as small a cache as the reader allows and analyzed beforehand.
    /// </summary>
    private static (int Looked, int Walked) ReadsInTheLook(byte[] input, int number, bool pastTheCap)
    {
        var start = Encoding.Latin1.GetString(input).IndexOf($"\n{number} 0 obj", StringComparison.Ordinal) + 1;
        using var source = new StartCountingSource(input, start);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(source, ownsSource: false);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        (plan.Validation.SuppressedCount > 0).Should().Be(pastTheCap);
        source.Armed = true;
        var monitor = default(OperationMonitor);

        _ = LossAccounting.Before(document, plan, rebuild: false, ref monitor);

        return (source.Looked, source.Walked);
    }

    /// <summary>
    /// A source in memory that counts, once armed, the reads starting just before byte <paramref name="at"/>, an object's header, that
    /// the loss accounting's look for orphans makes: outside the page tree's walk, and inside it.
    /// </summary>
    private sealed class StartCountingSource(byte[] bytes, long at) : PdfFileSource
    {
        public bool Armed { get; set; }

        public int Looked { get; private set; }

        public int Walked { get; private set; }

        public override long Length => bytes.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var read = (int)Math.Max(0, Math.Min(buffer.Length, bytes.Length - offset));
            bytes.AsSpan((int)offset, read).CopyTo(buffer);

            // A read of the object starts at its row's offset, at most a few bytes before its header; one of another object
            // starts where that object does, a whole object away.
            if (Armed && offset <= at && at - offset < 8)
            {
                var frames = new System.Diagnostics.StackTrace().GetFrames();

                if (frames.Any(frame => frame.GetMethod() is { Name: "FindOrphanContentArrays" }))
                {
                    if (frames.Any(frame => frame.GetMethod()?.DeclaringType == typeof(PageTreeWalk)))
                    {
                        Walked++;
                    }
                    else
                    {
                        Looked++;
                    }
                }
            }

            return read;
        }
    }

    public static TheoryData<PdfRepairMode, bool, string> NodesARemedyNulls => new()
    {
        { PdfRepairMode.Conservative, true, "font" },
        { PdfRepairMode.Rebuild, true, "font" },
        { PdfRepairMode.Conservative, false, "font" },
        { PdfRepairMode.Rebuild, false, "font" },
        { PdfRepairMode.Conservative, true, "whole" },
        { PdfRepairMode.Conservative, false, "whole" },
        { PdfRepairMode.Conservative, true, "stored" },
        { PdfRepairMode.Rebuild, true, "stored" },
    };

    [Theory]
    [MemberData(nameof(NodesARemedyNulls))]
    public void A_page_attached_that_inherits_from_a_node_a_remedy_nulls_first_is_reported_for_what_it_lost(PdfRepairMode mode, bool reached, string resources)
    {
        // Orphan 5 inherits from node 4 resources whose font, or which themselves, name object 99, which the file lacks — the
        // resources written in the node, or object 9 of their own, which a remedy nulls in its turn. The
        // analysis reaches node 4 — through the orphan, which the catalog's /OpenAction names, or through the catalog's /Junk —,
        // and a conservative repair nulls the reference in the node before the tree repair attaches the page, which is
        // reported lost at its new index all the same, as a rebuild reports it (#861). Orphan 7, which names no parent and
        // draws with what it has, loses nothing.
        var input = new TestPdfBuilder()
            .WithObject(1, reached ? "<< /Type /Catalog /Pages 2 0 R /OpenAction [5 0 R /Fit] >>" : "<< /Type /Catalog /Pages 2 0 R /Junk 4 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, resources switch
            {
                "whole" => "<< /Type /Pages /Kids [] /Count 0 /Resources 99 0 R >>",
                "stored" => "<< /Type /Pages /Kids [] /Count 0 /Resources 9 0 R >>",
                _ => "<< /Type /Pages /Kids [] /Count 0 /Resources << /Font << /F1 99 0 R >> >> >>",
            })
            .WithObject(9, "<< /Font << /F1 99 0 R >> >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Contents 6 0 R >>")
            .Stream(6, string.Empty, "BT ET")
            .WithObject(7, "<< /Type /Page /MediaBox [0 0 200 200] /Contents 6 0 R >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1], "the page draws with the font node 4 gave it, which names nothing");
    }

    public static TheoryData<bool, PdfRepairMode, bool> PagesNamingPages => new()
    {
        { false, PdfRepairMode.Conservative, false },
        { false, PdfRepairMode.Rebuild, false },
        { true, PdfRepairMode.Rebuild, false },
        { false, PdfRepairMode.Conservative, true },
        { false, PdfRepairMode.Rebuild, true },
        { true, PdfRepairMode.Rebuild, true },
    };

    [Theory]
    [MemberData(nameof(PagesNamingPages))]
    public void A_page_attached_whose_content_array_names_a_page_attached_is_written_without_what_it_lacks(bool lostRoot, PdfRepairMode mode, bool each)
    {
        // Orphan 5 lists among its content streams object 11, which the file lacks, and itself; or orphans 5 and 6 each the
        // other. Telling what dangles reads the page named as recorded, not put together as it is attached, which would ask
        // again what its own array leaves out (#851).
        var input = new TestPdfBuilder()
            .WithObject(1, lostRoot ? "<< /Type /Catalog /Pages 9 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [11 0 R {(each ? 6 : 5)} 0 R] >>")
            .WithObject(6, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [12 0 R 5 0 R] >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);

        foreach (var index in new[] { 1, 2 })
        {
            saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == index).Key).AsDictionary()!.GetArray(PdfName.Contents)!
                .Should().ContainSingle("the reference to nothing is left out, the page named kept").Which.Should().BeOfType<PdfReference>();
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void An_orphan_another_remedy_mends_first_is_reported_at_its_new_index_for_what_it_lost(PdfRepairMode mode)
    {
        // The catalog's /OpenAction names orphan 5, which draws with object 11, which the file lacks: a conservative repair nulls
        // it before the tree repair attaches the page, which reports the loss at its new index as a rebuild does.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [5 0 R /Fit] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [11 0 R 4 0 R] >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1], "the page draws with what it lost, named once");
        var walk = PageTreeWalk.Run(repaired);
        repaired.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!.GetArray(PdfName.Contents)!
            .Should().ContainSingle().Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
    }

    [Fact]
    public void An_orphan_another_remedy_mends_first_is_reported_for_what_a_node_past_the_cap_gave_it()
    {
        // Object 20 lists 1,100 objects each naming one the file lacks, which fill the validation's cap of findings before node
        // 4000, whose font names object 99, which the file lacks too: no remedy nulls it. Orphan 5, which the catalog's
        // /OpenAction reaches and whose /Foo a remedy nulls first, inherits the font, and is reported lost at its new index.
        var references = string.Concat(Enumerable.Range(100, 1100).Select(number => $"{number} 0 R "));
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Junk 20 0 R /OpenAction [5 0 R /Fit] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 4000 0 R /MediaBox [0 0 200 200] /Contents 6 0 R /Foo 11 0 R >>")
            .Stream(6, string.Empty, "BT ET")
            .WithObject(20, $"[{references}]");

        for (var number = 100; number < 1200; number++)
        {
            builder.WithObject(number, $"<< /X {number + 5000} 0 R >>");
        }

        builder.WithObject(4000, "<< /Type /Pages /Kids [] /Count 0 /Resources << /Font << /F1 99 0 R >> >> >>");
        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: Id));

        var report = Conservative.Apply(Conservative.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1], "the page draws with the font node 4000 gave it, which names nothing");
    }

    public static TheoryData<PdfRepairMode, string, bool> RewrittenPastTheCap => new()
    {
        { PdfRepairMode.Conservative, "parent", false },
        { PdfRepairMode.Rebuild, "parent", false },
        { PdfRepairMode.Rebuild, "offset", false },
        { PdfRepairMode.Rebuild, "parent", true },
        { PdfRepairMode.Rebuild, "offset", true },
    };

    [Theory]
    [MemberData(nameof(RewrittenPastTheCap))]
    public void A_page_rewritten_whose_finding_falls_past_the_cap_is_written_without_the_content_stream_it_names_that_the_file_lacks(
        PdfRepairMode mode, string damage, bool stored)
    {
        // Page 7003 draws with object 11, which the file lacks, then with stream 4. The 1,100 objects array 20 lists, each
        // naming one the file lacks, fill the validation's cap first: no NullReference remedy names the page (#859). Another
        // remedy does: the tree derived again gives it its /Parent, or the index written again places it, whose offset is
        // a byte short — or array 7007 it names, where it is stored. The reference is left out all the same, counted once,
        // and the page reported lost.
        var input = ContentsPastTheCap(stored, shared: false, damage);
        var rewritten = stored && damage == "offset" ? 7007 : 7003;

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number >= 7003, "the page's finding falls past the cap");
        report.Applied.Should().Contain(remedy => damage == "parent" ? remedy.Kind == PdfRepairRemedyKind.RederivePageTree : remedy.Kind == PdfRepairRemedyKind.RebuildIndex && remedy.Object!.Value.Number == rewritten);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([0], "the page lost what it drew with, named once");
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference &&
            loss.Description.StartsWith(mode == PdfRepairMode.Rebuild ? "1 reference to " : "1001 references to ", StringComparison.Ordinal));
        ContentsOfFirstPage(repaired).Should().ContainSingle("the reference to nothing is left out, neither null nor a reference to a null object")
            .Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
    }

    public static TheoryData<bool, bool, bool> PagesPastTheCap => new()
    {
        { false, false, false },
        { true, false, false },
        { true, true, false },
        { false, false, true },
    };

    [Theory]
    [MemberData(nameof(PagesPastTheCap))]
    public void A_rebuild_writes_a_page_whose_finding_falls_past_the_cap_without_the_content_stream_it_names_that_the_file_lacks(
        bool stored, bool shared, bool compressed)
    {
        // The shape above, the page sound but for its content: no remedy names it, nor array 7007 it may name, and the full
        // rewrite writes the page or the array from the file without the reference to nothing, noted by number. Pages 7003
        // and 7006 may both name array 7007, whose reference is then left out once, both pages losing what it named. The page
        // may lie in an object stream.
        var input = ContentsPastTheCap(stored, shared, compressed: compressed);

        using var repaired = Repaired(input, PdfRepairMode.Rebuild, out var report);

        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal(shared ? [0, 1] : [0]);
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.Description.StartsWith("1 reference to ", StringComparison.Ordinal),
            "the reference is left out once, the others the full rewrite writes as references to a null object");
        ContentsOfFirstPage(repaired).Should().ContainSingle().Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
        repaired.Catalog!.GetDictionary(PdfName.Get("Other"))!.GetArray(PdfName.Contents)!.Should().HaveCount(2, "only the pages of the tree are left out of");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_conservative_repair_leaves_in_a_page_rewritten_the_reference_whose_kept_finding_s_remedy_the_caller_took_out(bool pastTheCap)
    {
        // Page 3 lacks endobj and draws with object 11, which the file lacks: the findings are kept, and the caller takes the
        // page's NullReference out of the plan. The update writes the page again as recovered, the reference kept: only the
        // plan's remedies are applied, and the pages past the cap alone are left out of whatever the plan says (#859) — where
        // the 999 names holding a null character that array 20 lists push a finding past the cap, too.
        var builder = new TestPdfBuilder()
            .WithObject(1, pastTheCap ? "<< /Type /Catalog /Pages 2 0 R /Junk 20 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [11 0 R 4 0 R] >>")
            .Stream(4, string.Empty, "BT ET");

        if (pastTheCap)
        {
            builder.WithObject(20, $"[{string.Concat(Enumerable.Range(100, 999).Select(number => $"{number} 0 R "))}]");

            for (var number = 100; number < 1099; number++)
            {
                builder.WithObject(number, "<< /A#00 1 >>");
            }
        }

        var input = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(builder.BuildClassic(1, trailerEntries: Id))
            .Replace("[11 0 R 4 0 R] >>\nendobj", "[11 0 R 4 0 R] >>\n      ", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().Be(pastTheCap ? 1 : 0);
        plan = plan.Without(plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference));
        var output = new MemoryStream();

        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().ContainSingle(remedy => remedy.Kind == PdfRepairRemedyKind.ReconstructObject);
        report.Losses.Should().NotContain(loss => loss.PageIndex != null);
        using var repaired = new PdfReader().Open(output.ToArray());
        ContentsOfFirstPage(repaired).Should().HaveCount(2);
    }

    [Fact]
    public void A_conservative_repair_leaves_a_page_it_does_not_rewrite_whose_finding_falls_past_the_cap_as_the_file_holds_it()
    {
        // Page 3, the tree's second, draws with object 12, which the file lacks: its finding, within the cap, has the reference
        // left out by its own remedy, which the pass over the pages past the cap does not count again.
        var input = ContentsPastTheCap(stored: false, shared: false, early: true);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 3);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1], "page 7003 is written as the file holds it");
        ContentsOfFirstPage(repaired).Should().HaveCount(2);
    }

    [Fact]
    public void A_stored_content_array_whose_finding_the_validation_kept_keeps_the_reference_whose_remedy_the_caller_took_out_when_findings_fall_past_the_cap()
    {
        // Page 3 names a font and, in array 8, a content stream the file lacks; the array lacks endobj. The findings on both
        // are kept, and the 998 names holding a null character that array 20 lists fill the cap, the last one past it. The
        // caller takes the array's NullReference out of the plan: the update rewrites the array as recovered, the reference
        // kept though findings fell past the cap, whose pass leaves alone an array whose finding was kept (#859). The page is
        // reported lost once, for its font.
        var names = string.Concat(Enumerable.Range(100, 998).Select(number => $"{number} 0 R "));
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Junk 20 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 99 0 R >> >> /Contents 8 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(8, "[11 0 R 4 0 R]")
            .WithObject(20, $"[{names}]");

        for (var number = 100; number < 1098; number++)
        {
            builder.WithObject(number, "<< /A#00 1 >>");
        }

        var input = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(builder.BuildClassic(1, trailerEntries: Id))
            .Replace("[11 0 R 4 0 R]\nendobj", "[11 0 R 4 0 R]\n      ", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().Be(1, "one finding falls past the cap");
        plan = plan.Without(plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Object!.Value.Number == 8));
        var output = new MemoryStream();

        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.ReconstructObject && remedy.Object!.Value.Number == 8);
        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([0], "the page is named once");
        using var repaired = new PdfReader().Open(output.ToArray());
        ContentsOfFirstPage(repaired).Should().HaveCount(2, "the caller took the array's remedy out");
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative)]
    [InlineData(PdfRepairMode.Rebuild)]
    public void A_stored_content_array_a_page_of_the_tree_and_a_page_attached_name_past_the_cap_is_left_out_of_once_both_pages_reported_lost(PdfRepairMode mode)
    {
        // Page 7003 and orphan 7010 both name array 7007, past the cap: the reattachment writes the array left out of, and
        // counts its reference once; the pass past the cap reports the tree's page lost without counting it again, in both
        // modes, the update included, which writes the array the reattachment gives.
        var input = ContentsPastTheCap(stored: true, shared: false, damage: "orphan");

        using var repaired = Repaired(input, mode, out var report);

        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([0, 1]);
        // The update counts the references its remedies wrote null with it, the 1,000 the validation kept findings of.
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference &&
            loss.Description.StartsWith(mode == PdfRepairMode.Rebuild ? "1 reference to " : "1001 references to ", StringComparison.Ordinal));
        ContentsOfFirstPage(repaired).Should().ContainSingle().Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
    }

    [Fact]
    public void A_rebuild_reports_once_a_page_whose_font_a_remedy_writes_null_and_whose_stored_content_array_falls_past_the_cap()
    {
        // Page 3 names font 99, which the file lacks, a finding kept, and array 7007, whose finding falls past the cap: the
        // font's remedy and the array left out each place a loss on the page, said once.
        var input = ContentsPastTheCap(stored: true, shared: false, damage: "font");

        using var repaired = Repaired(input, PdfRepairMode.Rebuild, out var report);

        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([0]);
        ContentsOfFirstPage(repaired).Should().ContainSingle();
    }

    [Fact]
    public void A_rebuild_leaves_out_of_a_page_past_the_cap_the_tree_reaches_after_one_its_index_places_under_another_generation()
    {
        // The tree's first page, 7004, is under generation 1 in the file and 0 in its index: the pass skips it and goes on to
        // page 7003, the second, whose reference to nothing the full rewrite leaves out (#859).
        var input = ContentsPastTheCap(stored: false, shared: false, damage: "generation");

        using var repaired = Repaired(input, PdfRepairMode.Rebuild, out var report);

        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_rebuild_leaves_out_of_a_page_the_reference_to_nothing_whose_finding_the_cap_of_generation_findings_left_out(bool stored)
    {
        // Each of the 1,001 objects from 100 is under generation 1, which the index gives as 0: their findings, which come
        // first, fill the cap, and the validation keeps no finding of a reference to nothing — neither page 3's, in an array
        // it holds or in array 8, nor any other. The full rewrite leaves the reference out all the same, the page reported lost (#859).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents {(stored ? "8 0 R" : "[11 0 R 4 0 R]")} >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(8, "[11 0 R 4 0 R]");

        for (var number = 100; number < 1101; number++)
        {
            builder.WithObject(number, "<< >>");
        }

        var text = Encoding.Latin1.GetString(builder.BuildClassic(1, trailerEntries: Id));

        for (var number = 100; number < 1101; number++)
        {
            text = text.Replace(string.Create(CultureInfo.InvariantCulture, $"\n{number} 0 obj"), string.Create(CultureInfo.InvariantCulture, $"\n{number} 1 obj"), StringComparison.Ordinal);
        }

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        plan.Validation.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing);
        plan.Validation.Contains(PdfValidationRuleId.ObjectReferenceMissing).Should().BeTrue();
        var output = new MemoryStream();

        var report = Rebuild.Apply(plan, output, cancellationToken: Token);

        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([0]);
        using var repaired = new PdfReader().Open(output.ToArray());
        ContentsOfFirstPage(repaired).Should().ContainSingle().Which.Should().BeOfType<PdfReference>().Which.Resolved().Should().BeOfType<PdfStream>();
    }

    [Fact]
    public void A_conservative_repair_reports_lost_a_page_whose_content_array_is_a_node_s_kids_reconstructed_past_the_cap()
    {
        // Array 7 is node 2's /Kids and the /Contents of page 3 and of orphan 6; it lacks endobj and names object 99, which
        // the file lacks. As kids, its items are reported as kids that are no page, not as references to nothing: its endobj
        // finding is kept, before the 1,100 names holding a null character that fill the cap, and the array, reconstructed,
        // is in the change set when the pass past the cap comes to it, the attachment having left 99 out of it already. The
        // page draws with the array written without 99, and is reported lost.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Junk 98 0 R /Names2 20 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids 7 0 R /Count 1 >>"), 0),
            [3] = (1, file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7 0 R >>"), 0),
            [4] = (1, file.Object(4, "<< /Length 5 >>\nstream\nBT ET\nendstream"), 0),
            [6] = (1, file.Object(6, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7 0 R >>"), 0),
        };
        rows[7] = (1, file.Position, 0);
        file.Raw("7 0 obj\n[3 0 R 99 0 R]\n");
        rows[20] = (1, file.Object(20, $"[{string.Concat(Enumerable.Range(100, 1100).Select(number => $"{number} 0 R "))}]"), 0);

        for (var number = 100; number < 1200; number++)
        {
            rows[number] = (1, file.Object(number, "<< /A#00 1 >>"), 0);
        }

        file.CrossReferenceStream(1300, 1301, rows, $"/Root 1 0 R {Id}");
        using var document = new PdfReader().Open(file.Bytes);
        var plan = Conservative.Analyze(document, cancellationToken: Token);
        plan.Validation.SuppressedCount.Should().BePositive();
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.ReconstructObject && remedy.Object!.Value.Number == 7);
        var output = new MemoryStream();

        var report = Conservative.Apply(plan, output, cancellationToken: Token);

        report.Losses.Select(loss => loss.PageIndex).Should().Contain((PdfPageIndex)0);
        using var repaired = new PdfReader().Open(output.ToArray());
        repaired.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfArray>().Which.Should().NotContain(item => item is PdfReference && ((PdfReference)item).Id.Number == 99);
    }

    /// <summary>The array of content streams the first page of <paramref name="document"/> draws with.</summary>
    private static PdfArray ContentsOfFirstPage(PdfDocument document)
    {
        var walk = PageTreeWalk.Run(document);
        return document.GetObject(walk.PageIndexes.Single(entry => entry.Value == 0).Key).AsDictionary()!.GetArray(PdfName.Contents)!;
    }

    /// <summary>
    /// A document whose page 7003 draws with object 11, which the file lacks, and with stream 4, in an array it holds or in
    /// array 7007 it names, which page 7006 names too where <paramref name="shared"/>. The 1,100 objects array 20 lists, each
    /// naming one the file lacks, fill the validation's cap of findings before the page's and the array's. The page names the
    /// catalog as its parent where <paramref name="damage"/> is <c>parent</c>, and the index places it — or array 7007,
    /// where <paramref name="stored"/> — a byte short where it is <c>offset</c>. Page 3, which draws with object 12, which the file lacks, is the tree's second where
    /// <paramref name="early"/>: its finding is within the cap. Page 7003 lies in an object stream where
    /// <paramref name="compressed"/>. Object 7021, which the catalog names and which is no page, holds a <c>/Contents</c> array
    /// naming object 13, which the file lacks. Where <paramref name="damage"/> is <c>orphan</c>, page 7010, which the tree does
    /// not reach though its count holds it, names array 7007 too; where it is <c>font</c>, page 3, the tree's only one, names array 7007 and a font
    /// the file lacks, whose finding is within the cap; where it is <c>generation</c>, the tree's first page is 7004, which
    /// the file holds under generation 1 and its index under generation 0.
    /// </summary>
    private static byte[] ContentsPastTheCap(bool stored, bool shared, string damage = "none", bool early = false, bool compressed = false)
    {
        var references = string.Concat(Enumerable.Range(100, 1100).Select(number => $"{number} 0 R "));
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Junk 20 0 R /Pages 2 0 R /Other 7021 0 R >>")
            .WithObject(2, shared ? "<< /Type /Pages /Kids [7003 0 R 7006 0 R] /Count 2 >>"
                : early ? "<< /Type /Pages /Kids [7003 0 R 3 0 R] /Count 2 >>"
                : damage == "font" ? "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"
                : damage == "orphan" ? "<< /Type /Pages /Kids [7003 0 R] /Count 2 >>"
                : damage == "generation" ? "<< /Type /Pages /Kids [7004 1 R 7003 0 R] /Count 2 >>" : "<< /Type /Pages /Kids [7003 0 R] /Count 1 >>")
            .WithObject(7003, $"<< /Type /Page /Parent {(damage == "parent" ? 1 : 2)} 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents {(stored ? "7007 0 R" : "[11 0 R 4 0 R]")} >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(7007, "[11 0 R 4 0 R]")
            .WithObject(7021, "<< /Contents [13 0 R 4 0 R] >>")
            .WithObject(20, $"[{references}]");

        if (early)
        {
            builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [12 0 R 4 0 R] >>");
        }

        if (shared)
        {
            builder.WithObject(7006, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7007 0 R >>");
        }

        switch (damage)
        {
            case "orphan":
                builder.WithObject(7010, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 7007 0 R >>");
                break;
            case "font":
                builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 99 0 R >> >> /Contents 7007 0 R >>");
                break;
            case "generation":
                builder.WithObject(7004, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [14 0 R 4 0 R] >>");
                break;
        }

        for (var number = 100; number < 1200; number++)
        {
            builder.WithObject(number, $"<< /X {number + 5000} 0 R >>");
        }

        var bytes = compressed ? builder.BuildWithXRefStream(1, compressedObjects: [7003]) : builder.BuildClassic(1, trailerEntries: Id);

        if (damage == "generation")
        {
            return Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(bytes).Replace("\n7004 0 obj", "\n7004 1 obj", StringComparison.Ordinal));
        }

        if (damage != "offset")
        {
            return bytes;
        }

        var text = Encoding.Latin1.GetString(bytes);
        var offset = text.IndexOf(stored ? "\n7007 0 obj" : "\n7003 0 obj", StringComparison.Ordinal) + 1;
        var row = string.Create(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n");
        return Encoding.Latin1.GetBytes(text.Replace(row, string.Create(CultureInfo.InvariantCulture, $"{offset - 1:D10} 00000 n"), StringComparison.Ordinal));
    }

    [Fact]
    public void A_value_a_lost_root_s_catalog_gave_that_its_remedy_drops_is_not_given_to_the_page_attached()
    {
        // Orphan 5 names the catalog as its parent, which gives it a /Rotate naming object 99, which the file lacks: the catalog's
        // remedy drops the entry, and the page is written without it.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R /Rotate 99 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 1 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var report = Rebuild.Apply(Rebuild.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(1);
        saved.GetObject(walk.PageIndexes.Single().Key).AsDictionary()!.ContainsKey(PdfName.Rotate).Should().BeFalse("the node that gave it holds it no more");
    }

    [Fact]
    public void A_catalog_typed_as_a_page_that_a_lost_root_gathers_counts_the_content_stream_it_leaves_out_once()
    {
        // The catalog is typed /Page, names as /Pages an object the file lacks, and draws with object 11, which it lacks too:
        // gathered as a page, then mended as the catalog, it leaves each reference out once.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Page /Pages 50 0 R /Parent 4 0 R /Contents [11 0 R 6 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 50 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .Stream(6, string.Empty, "BT ET")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = Rebuild.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();

        var report = Rebuild.Apply(plan, output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Should().ContainSingle(loss => loss.Kind == PdfRepairLossKind.Reference && loss.PageIndex == null)
            .Which.Description.Should().StartWith("2 references ", "the catalog's /Pages and its content stream are left out, each once");
        using var saved = new PdfReader().Open(output.ToArray());
        saved.Catalog!.GetArray(PdfName.Contents)!.Should().ContainSingle().Which.Resolved().Should().BeOfType<PdfStream>();
    }

    [Theory]
    [MemberData(nameof(AttachedPages))]
    public void An_inherited_value_that_weighs_is_written_once_for_every_page_attached_again_and_a_light_one_in_each(bool lostRoot, PdfRepairMode mode)
    {
        // Node 4 gives orphans 5 and 6 resources naming forty fonts, written in it, and a media box: the resources are written
        // once, an object of its own both pages name (#853); the media box, light, in each page.
        var fonts = string.Concat(Enumerable.Range(0, 40).Select(index => $"/F{index} 7 0 R "));
        var input = new TestPdfBuilder()
            .WithObject(1, lostRoot ? "<< /Type /Catalog /Pages 9 0 R >>" : "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, $"<< /Type /Pages /Kids [] /Count 0 /MediaBox [0 0 300 300] /Resources << /Font << {fonts}>> >> >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R >>")
            .WithObject(6, "<< /Type /Page /Parent 4 0 R >>")
            .WithObject(7, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, mode, out var report);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Losses.Should().NotContain(loss => loss.PageIndex != null, "the pages draw with all they inherited");
        var walk = PageTreeWalk.Run(repaired);
        var pages = walk.PageIndexes.Where(entry => entry.Value > 0 || lostRoot).Select(entry => repaired.GetObject(entry.Key).AsDictionary()!)
            .Where(page => page.GetRaw(PdfName.MediaBox) is PdfArray box && box[2].AsNumber() == 300).ToList();
        pages.Should().HaveCount(2);
        pages.Select(page => page.GetRaw(PdfName.Resources)).Should().AllBeOfType<PdfReference>()
            .And.Subject.Cast<PdfReference>().Select(reference => reference.Id).Distinct().Should().ContainSingle("both pages name one object");
        pages[0].GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Font)!.Count.Should().Be(40);
        var again = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(repaired, cancellationToken: Token);
        again.Remedies.Should().BeEmpty($"the repaired file needs no repair: {string.Join("; ", again.Remedies)}");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_that_take_a_value_that_weighs_naming_nothing_are_each_reported_at_their_new_index(PdfRepairMode mode)
    {
        // Node 4 gives orphans 5 and 6 resources naming forty fonts, the first object 99, which the file lacks.
        var fonts = string.Concat(Enumerable.Range(1, 39).Select(index => $"/F{index} 7 0 R "));
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, $"<< /Type /Pages /Kids [] /Count 0 /Resources << /Font << /F0 99 0 R {fonts}>> >> >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] >>")
            .WithObject(6, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] >>")
            .WithObject(7, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Losses.Where(loss => loss.PageIndex != null).Select(loss => (int?)loss.PageIndex).Should().Equal([1, 2], "each page draws with the font it lost");
    }

    [Theory]
    [InlineData("(", 56, ")", false)]
    [InlineData("(", 57, ")", true)]
    [InlineData("/", 57, "", false)]
    [InlineData("/", 58, "", true)]
    [InlineData("[(", 54, ")]", false)]
    [InlineData("[(", 55, ")]", true)]
    public void An_inherited_value_is_written_as_an_object_of_its_own_once_it_weighs_past_sixty_four(string open, int length, string close, bool named)
    {
        // Node 4 gives orphan 5 resources holding one value under /X: the dictionary weighs four, its key two, a string its
        // bytes and two, a name its bytes and one, an array two and what it holds.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, $"<< /Type /Pages /Kids [] /Count 0 /Resources << /X {open}{new string('a', length)}{close} >> >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] >>")
            .BuildClassic(1, trailerEntries: Id);

        using var repaired = Repaired(input, PdfRepairMode.Conservative, out _);

        var page = repaired.GetObject(PageTreeWalk.Run(repaired).PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!;
        (page.GetRaw(PdfName.Resources) is PdfReference).Should().Be(named);
        page.GetDictionary(PdfName.Resources)!.ContainsKey(PdfName.Get("X")).Should().BeTrue();
    }

    /// <summary>Rewrites the first two numbers of an object stream's header, <c>2 0 3 57 </c>, the other way round.</summary>
    private static string SwapFirstTwoNumbers(string header)
    {
        var parts = header.Split(' ');
        (parts[0], parts[2]) = (parts[2], parts[0]);
        return string.Join(' ', parts);
    }

    /// <summary>Gives the classic table's row of object <paramref name="number"/> the generation <paramref name="generation"/>.</summary>
    private static byte[] WithRowGeneration(byte[] file, int number, int generation)
    {
        var text = Encoding.Latin1.GetString(file);
        var row = text.LastIndexOf("xref\n0 ", StringComparison.Ordinal);
        row = text.IndexOf('\n', text.IndexOf('\n', row) + 1) + 1 + (20 * number);
        var written = generation.ToString("D5", CultureInfo.InvariantCulture);
        return Encoding.Latin1.GetBytes(text[..(row + 11)] + written + text[(row + 16)..]);
    }

    private static PdfRepairReport RepairsExactly(byte[] input, PdfRepairRemedyKind kind, PdfRepairMode mode)
    {
        using var repaired = Repaired(input, mode, out var report);
        report.Applied.Should().Contain(remedy => remedy.Kind == kind, $"the document needs {kind}");
        report.Mode.Should().Be(mode);

        if (mode == PdfRepairMode.Conservative && report.Applied.Count > 0)
        {
            report.Revision.Should().NotBeNull("the remedies land in the revision the update appends");
        }

        repaired.WasRepaired.Should().BeFalse("the repaired file opens without repair");
        report.LeavesFaults.Should().BeFalse("the repair answered every finding");
        var again = new PdfRepairer(new PdfRepairOptions { Mode = mode }).Analyze(repaired, cancellationToken: Token);
        again.Remedies.Should().BeEmpty($"a repaired document needs no repair again: {string.Join("; ", again.Remedies)}");
        return report;
    }

    private static PdfDocument Repaired(byte[] input, PdfRepairMode mode, out PdfRepairReport report)
    {
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();
        report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        if (mode == PdfRepairMode.Conservative)
        {
            output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue("a conservative repair copies the file's bytes unchanged");
        }

        return new PdfReader().Open(output.ToArray());
    }

    private static int PagesAfter(byte[] input, PdfRepairMode mode)
    {
        using var repaired = Repaired(input, mode, out _);
        return PageTreeWalk.Run(repaired).PageCount;
    }

    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }
}
