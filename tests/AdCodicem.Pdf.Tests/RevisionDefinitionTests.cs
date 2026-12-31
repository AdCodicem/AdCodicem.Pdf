using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A signature dictionary a later revision wrote again is lexed where the revision its range ends with placed it (#713):
/// found in that revision's own cross-reference sections, or an older one's, without opening its view.
/// </summary>
public sealed class RevisionDefinitionTests
{
    [Fact]
    public void A_signature_a_later_revision_writes_again_unchanged_covers_the_revision_it_signed()
    {
        var signed = SignedFiles.WholeFile();
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signature_written_again_twice_is_found_in_the_revision_it_signed_past_a_later_one()
    {
        var signed = SignedFiles.WholeFile();
        var body = BodyOf(signed);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, body)]);
        updated = TestPdfBuilder.AppendIncrementalUpdate(updated, 1, [(5, body)]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signature_a_later_revision_frees_then_writes_again_falls_back_to_its_newest_definition()
    {
        // The signed revision's sections name object 5 free: no definition there to lex, the newest one is lexed.
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal) + 5) + 1 + (5 * 20);
        var freed = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes("0000000000 65535 f\r\n").CopyTo(freed, row);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(freed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_signature_whose_signed_revision_is_a_cross_reference_stream_is_found_in_its_rows(bool compressed)
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildWithXRefStream(1, compressXRefStream: compressed);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signature_the_signed_revision_keeps_in_an_object_stream_is_malformed_as_before()
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildWithXRefStream(1, compressedObjects: [5]);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Fact]
    public void A_signature_a_later_revision_moves_into_an_object_stream_is_placed_in_the_revision_it_signed()
    {
        // Revision 1 writes the signature dictionary again, unchanged, in object stream 20, indexed by stream 21 (#744).
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var prev = StartXRef(text);
        var member = "5 0 " + BodyOf(signed) + "\n";
        var holder = text.Length;
        text += $"20 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {member.Length} >>\nstream\n{member}endstream\nendobj\n";
        var at = text.Length;
        var rows = Row(2, 20, 0) + Row(1, holder, 0) + Row(1, at, 0);
        text += $"21 0 obj\n<< /Type /XRef /Size 22 /W [1 4 1] /Index [5 1 20 2] /Root 1 0 R /Prev {prev} /Length {rows.Length} >>\n"
            + $"stream\n{rows}\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n";
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        (signature.Coverage, signature.Revision, signature.Contents).Should().Be((PdfSignatureCoverage.WholeRevision, 0, ContentsOf(signed)));
    }

    [Theory]
    [InlineData("", 6, 8, 0)]
    [InlineData("junk before the header\n", 20, 21, 0)]
    [InlineData("", 6, 8, 1)]
    public void A_signature_a_later_revision_moves_into_an_object_stream_is_placed_where_that_stream_is_written(string junk, int holder, int index, int early)
    {
        // Object stream 6 has no 7 after it, the index 8; junk before the header shifts every offset the file gives (#744). A
        // row one byte early, on the signed revision's last end-of-line, still names a stream written past it.
        var (file, signed) = MovedIntoObjectStream(junk, holder, index, early);
        using var document = new PdfReader().Open(file);
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        (signature.Coverage, signature.Revision, signature.Contents).Should().Be((PdfSignatureCoverage.WholeRevision, 0, signed));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_signature_whose_newest_row_points_a_few_bytes_before_its_header_is_placed_in_the_revision_it_signed(int early)
    {
        // The newest row of object 5 points back into the signed revision's last line: on its end-of-line, the reader reads the
        // object there; on its %%EOF, it moves the offset. Either way the definition lies past the signed revision (#749).
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]));
        var row = text.LastIndexOf("\n5 1\n", StringComparison.Ordinal) + 5;
        var offset = long.Parse(text.AsSpan(row, 10), System.Globalization.CultureInfo.InvariantCulture);
        var moved = text[..row] + (offset - early).ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + text[(row + 10)..];
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(moved));
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        (signature.Coverage, signature.Revision, signature.Contents).Should().Be((PdfSignatureCoverage.WholeRevision, 0, ContentsOf(signed)));
    }

    [Fact]
    public void A_signature_whose_newest_dictionary_cannot_be_lexed_is_placed_in_the_revision_it_signed()
    {
        // Revision 1 writes object 5 again with a key that is no name, which the parser passes over and the lexing of its bytes
        // does not: no dictionary is lexed there, and the row's offset, past the signed revision, tells the definition a later one's.
        var signed = SignedFiles.WholeFile();
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, "<< 1 " + BodyOf(signed)[3..])]);
        using var document = new PdfReader().Open(updated);
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        (signature.Coverage, signature.Revision, signature.Contents).Should().Be((PdfSignatureCoverage.WholeRevision, 0, ContentsOf(signed)));
    }

    [Fact]
    public void A_locked_signature_its_signed_revision_keeps_in_an_object_stream_reads_its_lock_and_stays_malformed()
    {
        // A second field reaches the dictionary already handed, and its lock is read without a place in the file to read the
        // dictionary's bytes at.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /T (Second) /V 5 0 R /Lock << /Action /All >> >>")
            .BuildWithXRefStream(1, compressedObjects: [5]);
        using var document = new PdfReader().Open(SignedFiles.Cover(bytes, bytes.Length));
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
        signature.Permissions.Lock.Should().NotBeNull();
    }

    [Fact]
    public void A_signed_revision_whose_table_breaks_off_keeps_the_rows_it_gave_before()
    {
        // The signed revision's table declares one row more than it writes: the rows it gave stand, as the chain keeps them.
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var subsection = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal)) + 1;
        var count = text[subsection..text.IndexOf('\n', subsection)];
        var broken = Encoding.Latin1.GetBytes(text[..subsection] + count.Replace(" ", " 9", StringComparison.Ordinal) + text[(subsection + count.Length)..]);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(broken, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
    }

    [Fact]
    public void A_signature_rewritten_under_another_generation_keeps_the_newest_definition()
    {
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal) + 5) + 1 + (5 * 20);
        var other = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes("00001").CopyTo(other, row + 11);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(other, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.Malformed);
    }

    [Fact]
    public void A_signed_revisions_table_larger_than_the_first_window_is_read_whole()
    {
        var builder = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary());

        for (var number = 10; number < 3_800; number++)
        {
            builder.WithObject(number, "0");
        }

        var bytes = builder.BuildClassic(1);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
    }

    [Fact]
    public void Usage_rights_written_direct_in_a_catalog_a_later_revision_writes_again_cover_the_revision_they_signed()
    {
        // LiveCycle writes /UR3 direct in /Perms; an incremental save writes the catalog again, unchanged.
        var bytes = SignedFiles.Builder($"/AcroForm << /Fields [] >> /Perms << /UR3 {SignedFiles.Dictionary()} >>").BuildClassic(1);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(1, ObjectBody(signed, 1))]);
        using var document = new PdfReader().Open(updated);

        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        signature.Coverage.Should().Be(PdfSignatureCoverage.WholeRevision);
        signature.Revision.Should().Be(0);
    }

    [Fact]
    public void A_signed_revision_whose_table_cannot_be_read_reaches_no_older_definition()
    {
        // Revision 0 writes object 5 as another dictionary, whose /Contents lies where the signed range's gap would; revision
        // 1 writes the signature, signed over it, under a table that declares a row more than it writes; revision 2 writes
        // the signature again. The unread table settles object 5: revision 0's definition is not lexed.
        var older = SignedFiles.Builder().WithObject(5, "<< /Contents <00> >>").BuildClassic(1);
        var signature = SignedFiles.Dictionary();
        var withSignature = TestPdfBuilder.AppendIncrementalUpdate(older, 1, [(5, signature)]);
        var text = Encoding.Latin1.GetString(withSignature);
        var table = text.LastIndexOf("\nxref", StringComparison.Ordinal) + 1;
        var subsection = text.IndexOf('\n', table) + 1;
        var line = text[subsection..text.IndexOf('\n', subsection)];
        var parts = line.Split(' ');
        var broken = Encoding.Latin1.GetBytes(text[..subsection] + $"{parts[0]} {int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) + 1}" + text[(subsection + line.Length)..]);
        var signed = SignedFiles.Cover(broken, broken.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().NotBe(ContentsOf(older), "revision 0's /Contents is not the signature's");
    }

    [Fact]
    public void Two_signatures_rewritten_later_are_each_placed_in_the_revision_they_signed()
    {
        // Signature 5 signs revision 0; signature 6, added in revision 1, signs it; revision 2 writes both again.
        var first = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 7 0 R] >>").WithObject(5, SignedFiles.Dictionary()).WithObject(7, "<< /FT /Sig /T (Second) >>").BuildClassic(1);
        var signedOnce = SignedFiles.Cover(first, first.Length);
        var second = TestPdfBuilder.AppendIncrementalUpdate(
            signedOnce, 1, [(6, SignedFiles.Dictionary("<3082EFEF>")), (7, "<< /FT /Sig /T (Second) /V 6 0 R >>")]);
        var text = Encoding.Latin1.GetString(second);
        var slot = text.LastIndexOf("/ByteRange [", StringComparison.Ordinal);
        var start = text.IndexOf('<', text.IndexOf("/Contents", slot, StringComparison.Ordinal));
        var end = text.IndexOf('>', start) + 1;
        var values = System.FormattableString.Invariant($"[{0:D10} {start:D10} {end:D10} {second.Length - end:D10}]");
        var signedTwice = Encoding.Latin1.GetBytes(text[..(slot + "/ByteRange ".Length)] + values + text[(slot + "/ByteRange ".Length + values.Length)..]);
        var bodies = Encoding.Latin1.GetString(signedTwice);
        var five = BodyOf(signedTwice);
        var six = bodies[bodies.LastIndexOf("<< /Type /Sig", StringComparison.Ordinal)..(bodies.IndexOf(">>", bodies.LastIndexOf("/Contents", StringComparison.Ordinal), StringComparison.Ordinal) + 2)];
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signedTwice, 1, [(5, five), (6, six)]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Select(item => (item.Coverage, item.Revision)).Should().BeEquivalentTo(
            [(PdfSignatureCoverage.WholeRevision, (int?)0), (PdfSignatureCoverage.WholeRevision, (int?)1)]);
    }

    [Fact]
    public void A_signed_revisions_row_a_few_bytes_off_leaves_the_newest_definitions_description()
    {
        // The signed revision's row for object 5 is two bytes late: its definition cannot be lexed there, and the newest
        // definition's contents stand, as before the revision was looked up.
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal) + 5) + 1 + (5 * 20);
        var offset = long.Parse(text.AsSpan(row, 10), System.Globalization.CultureInfo.InvariantCulture);
        var late = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes((offset + 2).ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).CopyTo(late, row);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(late, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().NotBeNull();
    }

    [Fact]
    public void An_object_asked_for_twice_is_settled_once_and_one_never_asked_for_is_not_found()
    {
        var file = SignedFiles.WholeFile();
        using var document = new PdfReader().Open(file);
        var definitions = new RevisionDefinitions(document.Reader, Boundaries(file, new PdfXRefSection(XRefAt(file), PdfXRefSectionKind.Table)));

        definitions.Want(new PdfObjectId(5, 0), 0);
        definitions.Want(new PdfObjectId(5, 0), 0);
        definitions.Want(new PdfObjectId(5, 1), 0);
        definitions.Want(new PdfObjectId(5, 2), 0);
        definitions.Resolve();

        definitions.TryGet(new PdfObjectId(5, 0), 0, out var entry).Should().BeTrue();
        entry.Offset.Should().Be(Encoding.Latin1.GetString(file).IndexOf("5 0 obj", StringComparison.Ordinal));
        definitions.TryGet(new PdfObjectId(5, 2), 0, out _).Should().BeFalse();
        definitions.TryGet(new PdfObjectId(5, 0), 1, out _).Should().BeFalse();
        definitions.TryGet(new PdfObjectId(9, 0), 0, out _).Should().BeFalse();
    }

    [Fact]
    public void A_hybrid_tables_unreadable_stream_settles_what_the_table_leaves_out_not_found()
    {
        var file = SignedFiles.WholeFile();
        using var document = new PdfReader().Open(file);
        var definitions = new RevisionDefinitions(
            document.Reader, Boundaries(file, new PdfXRefSection(XRefAt(file), PdfXRefSectionKind.HybridTable, StreamOffset: -1)));

        definitions.Want(new PdfObjectId(5, 0), 0);
        definitions.Want(new PdfObjectId(90, 0), 0);
        definitions.Resolve();

        definitions.TryGet(new PdfObjectId(5, 0), 0, out _).Should().BeTrue();
        definitions.TryGet(new PdfObjectId(90, 0), 0, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("table with it", 1)]
    [InlineData("table without it", 0)]
    [InlineData("two tables, it in the newest", 1)]
    [InlineData("big table, it first", 1)]
    [InlineData("big table, it last", 1)]
    [InlineData("stream with it", 1)]
    [InlineData("stream without it", 0)]
    [InlineData("hybrid, in its stream", 1)]
    [InlineData("hybrid, in its table", 1)]
    [InlineData("hybrid, stream not found", 0)]
    [InlineData("hybrid without it", 0)]
    public void The_newest_revision_whose_sections_give_an_object_a_row_is_the_one_that_wrote_it_last(string shape, int expected)
    {
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var five = text.Length;
        text += $"5 0 obj\n{BodyOf(signed)}\nendobj\n";
        text += Section(shape, five, StartXRef(Encoding.Latin1.GetString(signed)), text.Length);
        using var document = (PdfDocument)new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        document.GetRevisions().Revisions.Should().HaveCount(2);
        var monitor = default(OperationMonitor);

        document.NewestRevisionNaming([90_000, 5], ref monitor).Should().Be(expected);

        monitor.Checks.Should().BeGreaterThan(1 - expected);
        document.NewestRevisionNaming([90_000], ref monitor).Should().BeNull();
    }

    [Fact]
    public void A_stream_many_hybrid_tables_name_is_read_once_for_the_revision_that_wrote_an_object_last()
    {
        // 30 tables name one stream of 200,000 free rows, which costs three checks of the token to read.
        const int Rows = 200_000;
        var text = Encoding.Latin1.GetString(SignedFiles.WholeFile());
        var stream = text.Length;
        var data = new string('\0', Rows * 3);
        text += $"90 0 obj\n<< /Type /XRef /Size {Rows + 100} /Index [100 {Rows}] /W [1 1 1] /Root 1 0 R /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n";

        for (var table = 0; table < 30; table++)
        {
            var previous = StartXRef(text);
            var at = text.Length;
            text += $"xref\n0 0\ntrailer\n<< /Size {Rows + 100} /Root 1 0 R /Prev {previous} /XRefStm {stream} >>\nstartxref\n{at}\n%%EOF\n";
        }

        using var document = (PdfDocument)new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        var revisions = document.GetRevisions().Revisions;
        revisions.SelectMany(revision => revision.Sections).Count(section => section.StreamOffset == stream).Should().Be(30);
        var monitor = default(OperationMonitor);

        document.NewestRevisionNaming([5], ref monitor).Should().Be(0);

        monitor.Checks.Should().BeLessThan(revisions.Count + 10);
    }

    [Theory]
    [InlineData(PdfXRefSectionKind.Missing)]
    [InlineData(PdfXRefSectionKind.Table)]
    [InlineData(PdfXRefSectionKind.Stream)]
    [InlineData(PdfXRefSectionKind.HybridTable)]
    public void No_revision_is_said_to_have_written_an_object_past_a_section_that_cannot_be_read(PdfXRefSectionKind kind)
    {
        // The older revision's table gives the object: the newer section, unreadable, may have too.
        var file = SignedFiles.WholeFile();
        using var document = new PdfReader().Open(file);
        var older = new PdfXRefSection(XRefAt(file), PdfXRefSectionKind.Table);
        RevisionDefinitions Reading(params PdfXRefSection[][] sections) =>
            new(document.Reader, new RevisionBoundaries([.. sections.Select(_ => (long)file.Length)], isReliable: true, sections: sections));

        Reading([older]).NewestNaming([5]).Should().Be(0);
        Reading([older], [new PdfXRefSection(-1, kind)]).NewestNaming([5]).Should().BeNull();
        Reading([older], [older with { Kind = PdfXRefSectionKind.HybridTable, StreamOffset = -1 }]).NewestNaming([5]).Should().BeNull();
    }

    [Fact]
    public void Nothing_asked_for_reads_no_section()
    {
        var file = SignedFiles.WholeFile();
        using var document = new PdfReader().Open(file);
        var definitions = new RevisionDefinitions(document.Reader, Boundaries(file, new PdfXRefSection(-1, PdfXRefSectionKind.Table)));

        definitions.Resolve();

        definitions.TryGet(new PdfObjectId(5, 0), 0, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("missing", "")]
    [InlineData("table", "before the file")]
    [InlineData("table", "past the file")]
    [InlineData("stream", "before the file")]
    [InlineData("stream", "past the file")]
    [InlineData("stream", "trailer")]
    [InlineData("stream", "1 x obj")]
    [InlineData("stream", "1 0 objx")]
    [InlineData("stream", "0 0 obj")]
    [InlineData("stream", "2147483648 0 obj")]
    [InlineData("stream", "1 -1 obj")]
    [InlineData("stream", "1 65536 obj")]
    [InlineData("stream", "1 0 obj")]
    public void A_section_that_cannot_be_read_where_it_is_said_to_be_settles_nothing_found(string kind, string at)
    {
        // Text past the file's end, which the reader never reads, gives each section an offset to be read at.
        var tail = "\n0 0 obj\n2147483648 0 obj\n1 x obj\n1 0 objx\n1 -1 obj\n1 65536 obj\n";
        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(SignedFiles.WholeFile()) + tail);
        var text = Encoding.Latin1.GetString(file);
        var offset = at switch
        {
            "" => 0,
            "before the file" => -1,
            "past the file" => file.Length,
            "trailer" => text.IndexOf("trailer", StringComparison.Ordinal),
            "1 0 obj" => text.IndexOf("1 0 obj", StringComparison.Ordinal),
            _ => text.IndexOf("\n" + at, StringComparison.Ordinal) + 1,
        };
        var section = kind switch
        {
            "missing" => new PdfXRefSection(offset, PdfXRefSectionKind.Missing),
            "table" => new PdfXRefSection(offset, PdfXRefSectionKind.Table),
            _ => new PdfXRefSection(offset, PdfXRefSectionKind.Stream),
        };
        using var document = new PdfReader().Open(file);
        var definitions = new RevisionDefinitions(document.Reader, Boundaries(file, section));

        definitions.Want(new PdfObjectId(5, 0), 0);
        definitions.Resolve();

        definitions.TryGet(new PdfObjectId(5, 0), 0, out _).Should().BeFalse();
    }

    [Fact]
    public void A_sink_that_keeps_only_rows_forgets_and_loses_nothing()
    {
        var sink = new OfferingSink();
        var monitor = default(OperationMonitor);

        sink.Undo();
        RevisionDefinitions.ParseStream(Dictionary("/W [1 2 1] /Index [5 3]"), [1, 0, 17, 0], headerOffset: 0, sink, ref monitor).Should().BeTrue();

        sink.Rows.Should().Equal(5);
    }

    [Fact]
    public void A_sink_that_keeps_only_rows_takes_a_row_of_a_reserved_type_as_any_row()
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        sink.Refused(5);
        RevisionDefinitions.ParseStream(Dictionary("/W [1 2 1] /Index [5 1]"), [3, 0, 17, 0], headerOffset: 0, sink, ref monitor).Should().BeTrue();

        sink.Rows.Should().Equal(new Dictionary<int, XRefEntry> { [5] = XRefEntry.Free });
    }

    [Fact]
    public void Boundaries_with_no_sections_give_none()
    {
        new RevisionBoundaries([10], isReliable: true).SectionsOf(0).Should().BeEmpty();
        new RevisionBoundaries([10], isReliable: true, sections: [[]]).SectionsOf(1).Should().BeEmpty();
    }

    [Fact]
    public void A_streams_rows_its_data_lacks_are_lost_whole()
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary("/W [1 2 1] /Index [5 3 9 2]"), [1, 0, 17, 0], headerOffset: 0, sink, ref monitor).Should().BeTrue();

        sink.Rows.Keys.Should().Equal(5);
        sink.LostRanges.Should().Equal((6L, 2L), (9L, 2L));
    }

    [Theory]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000 n \ntrailer", "Whole", 2)]
    [InlineData("xref\n0 1\n0000000000 65535 f\r\n3 1\n0000000099 00002 n\r\ntrailer", "Whole", 2)]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000 n", "Unreadable", 0)]
    [InlineData("xref\n0 2\n0000000000 65535 f \n00000000", "Unreadable", 0)]
    [InlineData("trailer", "Unreadable", 0)]
    [InlineData("xref\n-1 2\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 1\n0000000000 65535 x\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 1\n-5 0 n\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 1\n5 /G n\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n2147483647 2\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 /N\ntrailer", "NoTable", 0)]
    [InlineData("xref", "Unreadable", 0)]
    [InlineData("xref\n0 1\n0000000000 65535 f \n/N 1\ntrailer", "Unreadable", 0)]
    [InlineData("xref\n0 1\n0000000000 65535 f \n1 /N\ntrailer", "Unreadable", 0)]
    public void A_table_is_lexed_row_by_row_up_to_its_trailer(string table, string expected, int rows)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);
        var read = RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: false, headerOffset: 0, sink, ref monitor, out _);

        read.ToString().Should().Be(expected);
        (read == RevisionDefinitions.TableRead.Whole ? sink.Rows.Count : 0).Should().Be(rows);
    }

    [Theory]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000 n")]
    [InlineData("xref\n0 2\n0000000000 65535 f \n0000000017 00000")]
    [InlineData("xref\n0")]
    public void A_table_the_windows_edge_cuts_asks_for_a_larger_window(string table)
    {
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: true, headerOffset: 0, new CollectingSink(), ref monitor, out _)
            .Should().Be(RevisionDefinitions.TableRead.Cut);
    }

    [Fact]
    public void A_tables_rows_are_counted_from_the_header_and_the_first_row_a_number_has_is_its_own()
    {
        var table = "xref\n4 1\n0000000010 00000 n\r\n4 1\n0000000020 00000 n\r\ntrailer"u8;

        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(table, cut: false, headerOffset: 7, sink, ref monitor, out _).Should().Be(RevisionDefinitions.TableRead.Whole);

        sink.Rows[4].Should().Be(XRefEntry.Regular(17, 0));
    }

    [Theory]
    [InlineData("/W [1 2 1] /Size 3", new byte[] { 0, 0, 0, 0, 1, 0, 17, 0, 2, 0, 9, 3 }, true, 3)]
    [InlineData("/W [0 2 1] /Index [5 1]", new byte[] { 0, 17, 0 }, true, 1)]
    [InlineData("/W [1 2 1] /Index [5 1 7 1]", new byte[] { 1, 0, 17, 0, 1, 0, 30, 0 }, true, 2)]
    [InlineData("/W [1 2 1] /Size 3", new byte[] { 1, 0, 17 }, true, 0)]
    [InlineData("/W [1 2 1] /Index [-1 1]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    [InlineData("/W [1 2 1] /Index [5 /N]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    [InlineData("/W [1 2 1] /Index [5 1 7]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    [InlineData("/W [1 2 1] /Index [5 1 2147483647 1]", new byte[] { 1, 0, 17, 0 }, false, 0)]
    public void A_streams_rows_are_read_as_far_as_its_data_holds_when_its_numbering_reads(string entries, byte[] data, bool read, int rows)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary(entries), data, headerOffset: 0, sink, ref monitor).Should().Be(read);
        sink.Rows.Count.Should().Be(rows);
    }

    [Theory]
    [InlineData("/Size 1")]
    [InlineData("/W [1 2]")]
    [InlineData("/W [1 9 1]")]
    [InlineData("/W [1 -1 1]")]
    [InlineData("/W [0 0 0]")]
    [InlineData("/W [1 /X 1]")]
    public void A_stream_whose_widths_cannot_be_read_gives_no_rows(string entries)
    {
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary(entries), [1, 0, 17, 0], headerOffset: 0, new CollectingSink(), ref monitor).Should().BeFalse();
    }

    [Fact]
    public void A_streams_rows_of_each_type_are_read_as_their_type_says()
    {
        byte[] data = [0, 0, 0, 0, 1, 0, 17, 2, 2, 0, 9, 3, 7, 0, 1, 0];
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);
        RevisionDefinitions.ParseStream(Dictionary("/W [1 2 1] /Size 4"), data, headerOffset: 3, sink, ref monitor);
        var rows = sink.Rows;

        rows[0].Kind.Should().Be(XRefEntryKind.Free);
        rows[1].Should().Be(XRefEntry.Regular(20, 2));
        rows[2].Should().Be(XRefEntry.Compressed(9, 3));
        rows[3].Kind.Should().Be(XRefEntryKind.Free, "a type the specification does not define frees nothing it names");
    }

    [Theory]
    [InlineData("table without it", "older")]
    [InlineData("table broken before it", "newest")]
    [InlineData("big table, it last", "signed")]
    [InlineData("stream without it", "older")]
    [InlineData("stream not decoded", "newest")]
    [InlineData("stream numbered 1", "signed")]
    [InlineData("stream numbered 2147483647", "signed")]
    [InlineData("stream of generation 65535", "signed")]
    [InlineData("hybrid, in its stream", "signed")]
    [InlineData("hybrid, stream not found", "older")]
    [InlineData("hybrid without it", "older")]
    [InlineData("hybrid whose table breaks off", "newest")]
    [InlineData("stream losing it first", "newest")]
    [InlineData("stream losing the number before it", "older")]
    [InlineData("stream losing the number after it", "older")]
    [InlineData("stream losing it after giving it", "signed")]
    [InlineData("table whose count the first window's edge cuts", "signed")]
    [InlineData("table whose count the second window's edge cuts", "signed")]
    public void The_signed_revisions_section_places_the_signature_or_passes_it_to_an_older_one_as_the_chain_reads_it(string shape, string expected)
    {
        // Revision 0 writes object 5 as another dictionary; revision 1 writes the signature under a section of the given shape;
        // revision 2 writes it again. Its /Contents is lexed in revision 1, in revision 0, or in the newest definition.
        var file = Decoyed(shape);
        using var document = new PdfReader().Open(file);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().Be(Where(file, expected));
    }

    [Theory]
    [InlineData("table broken before it", "newest")]
    [InlineData("stream losing it first", "newest")]
    [InlineData("big table, it first", "signed")]
    public void A_section_that_settles_one_signature_leaves_another_to_an_older_revision(string shape, string expected)
    {
        // Object 5 signs revision 1 under a section of the given shape; object 7 signs revision 0; revision 2 writes both again.
        // Revision 0 is read for object 7 alone: what revision 1 settled of object 5 stays.
        var file = TwoSigned(shape);
        using var document = new PdfReader().Open(file);
        var signatures = document.GetSignatures();

        signatures.Should().HaveCount(2);
        signatures[0].Contents.Should().Be(Where(file, expected));
        (signatures[1].Coverage, signatures[1].Revision).Should().Be((PdfSignatureCoverage.WholeRevision, 0));
    }

    [Theory]
    [InlineData(false, "table")]
    [InlineData(true, "table")]
    [InlineData(false, "broken table")]
    [InlineData(true, "broken table")]
    [InlineData(false, "stream losing it")]
    [InlineData(true, "stream losing it")]
    public void Two_usage_rights_a_catalog_holds_are_each_placed_in_the_revision_they_signed(bool secondFirst, string section)
    {
        // /UR3 signs revision 0, /UR revision 1, both direct in the catalog that revision 2 writes again: one object asked for
        // in two revisions. A section of revision 1 that cannot give the catalog leaves /UR the newest definition, not /UR3.
        using var document = new PdfReader().Open(TwoUsageRights(secondFirst, section));

        document.GetSignatures().Select(item => (item.Coverage, item.Revision)).Should().BeEquivalentTo(
            section == "table"
                ? [(PdfSignatureCoverage.WholeRevision, 0), (PdfSignatureCoverage.WholeRevision, 1)]
                : new[] { (PdfSignatureCoverage.WholeRevision, (int?)0), (PdfSignatureCoverage.Malformed, null) });
    }

    [Theory]
    [InlineData("table with it")]
    [InlineData("table broken before it")]
    [InlineData("table broken after it")]
    [InlineData("big table, it first")]
    [InlineData("two tables, it in the newest")]
    [InlineData("hybrid, in its table")]
    [InlineData("stream losing it first")]
    public void A_signature_placed_again_costs_one_check_for_the_one_section_read_and_one_for_itself(string shape)
    {
        long Checks(int rewritten)
        {
            using var document = new PdfReader().Open(Decoyed(shape, rewritten));
            _ = document.GetSignatures();
            return document.Reader.LastOperationChecks;
        }

        // Revision 1's newest section settles the signature: no other section, and none of revision 0, is read.
        (Checks(5) - Checks(3)).Should().Be(2);
    }

    [Fact]
    public void A_signed_revisions_stream_a_guard_cut_past_its_rows_still_places_the_signature()
    {
        // Revision 1's stream decodes to its one row, then 4,000 bytes the guard cuts: the chain reads the row, and so does this.
        var file = Decoyed(string.Empty, five => FlateStream(Row(1, five, 0), "/Index [5 1]"));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 1_000 } }).Open(file);
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        (signature.Coverage, signature.Revision, signature.Contents).Should().Be((PdfSignatureCoverage.WholeRevision, 1, Where(file, "signed")));
    }

    [Fact]
    public void A_signed_revisions_stream_whose_header_a_comment_spreads_still_places_the_signature()
    {
        // The header's comment runs past the first window: it is lexed again in a larger one, as the chain lexes it (#750).
        var file = Decoyed("stream whose header a comment spreads");
        using var document = new PdfReader().Open(file);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().Be(Where(file, "signed"));
    }

    [Fact]
    public void A_signed_revisions_stream_whose_header_a_comment_spreads_places_the_signature_under_the_largest_guard()
    {
        // The windows grow up to the largest array, which the guard and the bytes of a header past it overrun.
        var file = Decoyed("stream whose header a comment spreads");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = int.MaxValue } }).Open(file);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().Be(Where(file, "signed"));
    }

    [Fact]
    public void A_signed_revisions_stream_left_encoded_with_no_row_passes_the_signature_to_an_older_revision()
    {
        // A guard leaves the stream encoded, and it declares no row: the chain loses none and reads on to revision 0 (#750).
        var file = Decoyed("stream left encoded with no row");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 1 } }).Open(file);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().Be(Where(file, "older"));
    }

    [Fact]
    public void A_headerless_files_first_revision_places_a_signature_its_table_at_offset_0_indexed()
    {
        var (file, signed, _) = Headerless(xrefStream: false);
        using var document = new PdfReader().Open(file);
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        document.GetRevisions().IsReliable.Should().BeTrue();
        signature.Contents.Should().Be(signed);
    }

    [Fact]
    public void A_headerless_files_first_revision_places_a_signature_its_stream_at_offset_0_compressed()
    {
        var (file, _, end) = Headerless(xrefStream: true);
        using var document = new PdfReader().Open(file);
        var signature = document.GetSignatures().Should().ContainSingle().Subject;

        document.GetRevisions().Revisions[0].End.Should().Be(end);
        (signature.Coverage, signature.Contents).Should().Be((PdfSignatureCoverage.Malformed, (PdfFileRange?)null));
    }

    [Fact]
    public void A_signature_its_signed_revision_never_indexed_keeps_the_newest_definition()
    {
        // Revision 0 writes object 5 but its table stops at 4: no section of it, or before it, names the signature.
        var text = Encoding.Latin1.GetString(SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildClassic(1));
        var xref = text.IndexOf("xref\n0 6\n", StringComparison.Ordinal);
        var row = text.IndexOf('\n', xref + 5) + 1 + (5 * 20);
        var unindexed = Encoding.Latin1.GetBytes(text[..xref] + "xref\n0 5\n" + text[(xref + 9)..row] + text[(row + 20)..]);
        var signed = SignedFiles.Cover(unindexed, unindexed.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().Be(Where(updated, "newest"));
    }

    [Fact]
    public void A_signature_the_signed_revision_keeps_in_an_object_stream_has_no_contents_lexed()
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildWithXRefStream(1, compressedObjects: [5]);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().BeNull();
    }

    [Fact]
    public void A_signature_of_another_generation_than_the_one_the_signed_revision_compresses_keeps_the_newest_definition()
    {
        // Revision 0 keeps object 5 in an object stream; revision 1 writes it again as 5 1 obj, which the field names.
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildWithXRefStream(1, compressedObjects: [5]);
        var signed = SignedFiles.Cover(bytes, bytes.Length);
        var text = Encoding.Latin1.GetString(signed);
        var previous = text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length)..].Trim().Split('\n')[0];
        var five = text.Length;
        text += $"5 1 obj\n{BodyOf(signed)}\nendobj\n";
        var four = text.Length;
        text += "4 0 obj\n<< /FT /Sig /T (Signature1) /V 5 1 R >>\nendobj\n";
        var xref = text.Length;
        text += $"xref\n4 2\n{four:D10} 00000 n \n{five:D10} 00001 n \ntrailer\n<< /Size 9 /Root 1 0 R /Prev {previous} >>\nstartxref\n{xref}\n%%EOF\n";
        var updated = Encoding.Latin1.GetBytes(text);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().Be(Where(updated, "newest"));
    }

    [Fact]
    public void A_signature_the_signed_revision_frees_has_the_newest_definitions_contents()
    {
        var signed = SignedFiles.WholeFile();
        var text = Encoding.Latin1.GetString(signed);
        var row = text.IndexOf('\n', text.IndexOf("xref", StringComparison.Ordinal) + 5) + 1 + (5 * 20);
        var freed = (byte[])signed.Clone();
        Encoding.ASCII.GetBytes("0000000000 65535 f\r\n").CopyTo(freed, row);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(freed, 1, [(5, BodyOf(signed))]);
        using var document = new PdfReader().Open(updated);

        document.GetSignatures().Should().ContainSingle().Which.Contents.Should().Be(Where(updated, "newest"));
    }

    [Theory]
    [InlineData("xref\n/N 1\n0000000017 00000 n\r\ntrailer")]
    [InlineData("xref ET\nendstream")]
    [InlineData("xref ET")]
    [InlineData("xref 1 of 3\ntrailer")]
    [InlineData("xref\n0 1.5\n0000000017 00000 n\r\ntrailer")]
    public void An_xref_keyword_no_subsection_number_follows_is_no_table(string table)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: false, headerOffset: 0, sink, ref monitor, out _).Should().Be(RevisionDefinitions.TableRead.NoTable);
        sink.Rows.Should().BeEmpty();
    }

    [Theory]
    [InlineData("xref ET")]
    [InlineData("xref 1 of")]
    public void A_word_the_window_s_edge_ends_after_an_xref_keyword_is_read_on_in_a_larger_window(string table)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: true, headerOffset: 0, sink, ref monitor, out _).Should().Be(RevisionDefinitions.TableRead.Cut);
    }

    [Theory]
    [InlineData("xref\n-1 1\n0000000017 00000 n\r\ntrailer")]
    [InlineData("xref\n0 -1\ntrailer")]
    [InlineData("xref\n2147483647 1\n0000000017 00000 n\r\ntrailer")]
    [InlineData("xref\n0 1\n/O 00000 n\r\ntrailer")]
    [InlineData("xref\n0 1\n0000000017 -1 n\r\ntrailer")]
    [InlineData("xref\n0 1\n0000000017 2147483648 n\r\ntrailer")]
    public void A_table_numbering_or_row_the_chain_refuses_gives_no_row(string table)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: false, headerOffset: 0, sink, ref monitor, out _).Should().Be(RevisionDefinitions.TableRead.Unreadable);
        sink.Rows.Should().BeEmpty();
    }

    [Theory]
    [InlineData("xref\n2147483646 1\n0000000017 00000 n\r\ntrailer", 0, 2147483646, 17L, 0)]
    [InlineData("xref\n0 1\n0000000017 2147483647 n\r\ntrailer", 0, 0, 17L, int.MaxValue)]
    [InlineData("xref\n0 1\n0000000017 00000 f\r\ntrailer", 0, 0, -1L, 0)]
    [InlineData("xref\n0 1\n9223372036854775800 00000 n\r\ntrailer", 7, 0, long.MaxValue, 0)]
    [InlineData("xref\n0 1\n9223372036854775801 00000 n\r\ntrailer", 7, 0, -1L, 0)]
    public void A_tables_row_at_the_edge_of_its_numbers_is_read_as_far_as_it_holds(string table, long headerOffset, int number, long offset, int generation)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table), cut: false, headerOffset, sink, ref monitor, out _).Should().Be(RevisionDefinitions.TableRead.Whole);
        sink.Rows.Should().Equal(new Dictionary<int, XRefEntry> { [number] = offset < 0 ? XRefEntry.Free : XRefEntry.Regular(offset, generation) });
    }

    [Fact]
    public void A_streams_fields_out_of_range_for_their_type_free_the_number()
    {
        // Widths 1, 8 and 8; offsets counted from a header 3 bytes in.
        long[][] rows =
        [
            [1, -1, 0], [1, long.MaxValue, 0], [1, long.MaxValue - 3, 0], [1, 17, 1L << 31], [1, 17, -1],
            [2, 1L << 31, 0], [2, -1, 0], [2, 9, 1L << 31], [2, 9, -1], [2, int.MaxValue, int.MaxValue],
        ];
        var data = new List<byte>();

        foreach (var row in rows)
        {
            data.Add((byte)row[0]);
            data.AddRange(Big(row[1]));
            data.AddRange(Big(row[2]));
        }

        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary($"/W [1 8 8] /Size {rows.Length}"), data.ToArray(), headerOffset: 3, sink, ref monitor).Should().BeTrue();
        sink.Rows.Values.Should().Equal(
            XRefEntry.Free, XRefEntry.Free, XRefEntry.Regular(long.MaxValue, 0), XRefEntry.Free, XRefEntry.Free,
            XRefEntry.Free, XRefEntry.Free, XRefEntry.Free, XRefEntry.Free, XRefEntry.Compressed(int.MaxValue, int.MaxValue));
        sink.LostRanges.Should().BeEmpty("the data holds every row its numbering declares");

        static byte[] Big(long value) => [.. Enumerable.Range(0, 8).Select(i => (byte)(value >> (56 - (8 * i))))];
    }

    [Theory]
    [InlineData("/W [1 -1 1] /Size 1", false, 0)]
    [InlineData("/W [1 9 1] /Size 1", false, 0)]
    [InlineData("/W [0 0 0] /Size 1", false, 0)]
    [InlineData("/W [1 2 1] /Size 1 /Index 5", false, 0)]
    [InlineData("/W [1 2 1] /Size 1 /Index []", false, 0)]
    [InlineData("/W [1 2 1] /Size 1 /Index [5 -1]", false, 0)]
    [InlineData("/W [1 8 1] /Size 1", true, 1)]
    [InlineData("/W [1 2 1] /Size 1 /Index null", true, 1)]
    [InlineData("/W [1 2 1] /Index [5 0]", true, 0)]
    [InlineData("/W [1 2 1] /Index [2147483646 1]", true, 1)]
    public void A_streams_widths_and_numbering_read_as_the_chain_reads_them(string entries, bool read, int rows)
    {
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary(entries), [1, 0, 0, 0, 0, 0, 0, 0, 17, 0], headerOffset: 0, sink, ref monitor).Should().Be(read);
        sink.Rows.Count.Should().Be(rows);
    }

    [Fact]
    public void A_streams_index_that_resolves_to_null_numbers_its_rows_from_zero_up_to_its_size()
    {
        using var document = new PdfReader().Open(SignedFiles.Builder().WithObject(9, "<< /W [1 2 1] /Size 1 /Index 99 0 R >>").BuildClassic(1));
        var sink = new CollectingSink();
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream((PdfDictionary)document.GetObject(9), [1, 0, 17, 0], headerOffset: 0, sink, ref monitor).Should().BeTrue();
        sink.Rows.Should().Equal(new Dictionary<int, XRefEntry> { [0] = XRefEntry.Regular(17, 0) });
    }

    [Theory]
    [InlineData(65_534, 0)]
    [InlineData(65_535, 1)]
    public void A_table_checks_the_token_once_every_65536_rows_its_subsection_counted(int rows, int checks)
    {
        var table = new StringBuilder($"xref\n0 {rows}\n");

        for (var i = 0; i < rows; i++)
        {
            table.Append("0000000000 00000 f\r\n");
        }

        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table.Append("trailer").ToString()), cut: false, headerOffset: 0, new CollectingSink(), ref monitor, out _)
            .Should().Be(RevisionDefinitions.TableRead.Whole);
        monitor.Checks.Should().Be(checks);
    }

    [Fact]
    public void A_table_of_empty_subsections_checks_the_token_once_every_65536_of_them()
    {
        var table = new StringBuilder("xref\n");

        for (var i = 0; i < 65_536; i++)
        {
            table.Append("0 0\n");
        }

        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseTable(Encoding.ASCII.GetBytes(table.Append("trailer").ToString()), cut: false, headerOffset: 0, new CollectingSink(), ref monitor, out _)
            .Should().Be(RevisionDefinitions.TableRead.Whole);
        monitor.Checks.Should().Be(1);
    }

    [Theory]
    [InlineData(65_535, 0)]
    [InlineData(65_536, 1)]
    public void A_stream_checks_the_token_once_every_65536_rows(int rows, int checks)
    {
        var monitor = default(OperationMonitor);

        RevisionDefinitions.ParseStream(Dictionary($"/W [1 0 0] /Size {rows}"), new byte[rows], headerOffset: 0, new CollectingSink(), ref monitor).Should().BeTrue();
        monitor.Checks.Should().Be(checks);
    }

    /// <summary>Where the <c>/Contents</c> lexed in revision 0 (older), revision 1 (signed) or the newest definition lies.</summary>
    private static PdfFileRange Where(byte[] file, string definition)
    {
        var text = Encoding.Latin1.GetString(file);
        return definition switch
        {
            "older" => new PdfFileRange(text.IndexOf("<00>", StringComparison.Ordinal), 4),
            "signed" => new PdfFileRange(text.IndexOf("<3082ABCD>", StringComparison.Ordinal), 10),
            _ => new PdfFileRange(text.LastIndexOf("<3082ABCD>", StringComparison.Ordinal), 10),
        };
    }

    /// <summary>A cross-reference stream row of widths 1, 4 and 1.</summary>
    private static string Row(int type, long field, int third) =>
        Encoding.Latin1.GetString([(byte)type, (byte)(field >> 24), (byte)(field >> 16), (byte)(field >> 8), (byte)field, (byte)third]);

    /// <summary>
    /// What a revision whose object 5, at <paramref name="five"/>, is followed at <paramref name="at"/> by: a section of shape
    /// <paramref name="shape"/>, its <c>/Prev</c> <paramref name="prev"/>, its trailer and its <c>%%EOF</c>.
    /// </summary>
    private static string Section(string shape, long five, long prev, long at)
    {
        string Trailer(long previous, string extra = "") => $"trailer\n<< /Size 9 /Root 1 0 R /Prev {previous} {extra}>>\n";
        string Table(string rows, long xref, string extra = "") => $"xref\n{rows}{Trailer(prev, extra)}startxref\n{xref}\n%%EOF\n";
        string Stream(string entries, string data, string header = "6 0") =>
            $"{header} obj\n<< /Type /XRef /Size 9 /Root 1 0 R /Prev {prev} /W [1 4 1] {entries} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n";
        string Alone(string stream) => stream + $"startxref\n{at}\n%%EOF\n";
        string Hybrid(string stream, string xrefStm, string row = "6 1\n{0:D10} 00000 n \n") =>
            stream + Table(string.Format(System.Globalization.CultureInfo.InvariantCulture, row, at, five), at + stream.Length, $"/XRefStm {xrefStm} ");
        var free = string.Concat(Enumerable.Repeat("0000000000 00000 f \n", 3_400));

        switch (shape)
        {
            case "two tables, it in the newest":
                // The newest table names the older one, written past it in the same save, by an offset ten digits wide.
                var newest = $"xref\n5 1\n{five:D10} 00000 n \n" + Trailer(9_999_999_999);
                newest = newest.Replace("9999999999", (at + newest.Length).ToString("D10", System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
                return newest + $"xref\n3 1\n{five:D10} 00000 n \n{Trailer(prev)}startxref\n{at}\n%%EOF\n";
            default:
                return shape switch
                {
                    "table with it" => Table($"5 1\n{five:D10} 00000 n \n", at),
                    "table without it" => Table($"3 1\n{five:D10} 00000 n \n", at),
                    "table broken before it" => Table($"3 1\nbad\n5 1\n{five:D10} 00000 n \n", at),
                    "table broken after it" => Table($"5 1\n{five:D10} 00000 n \n3 1\nbad\n", at),
                    "big table, it first" => Table($"5 1\n{five:D10} 00000 n \n10 3400\n{free}", at),
                    // A count's sign on the window's last byte, the rest past it: "xref\n" and the count line put it there.
                    "table whose count the first window's edge cuts" =>
                        Table($"10 3270\n{free[..(3_270 * 20)]}5{new string(' ', 121)}+1\n{five:D10} 00000 n \n", at),
                    "table whose count the second window's edge cuts" =>
                        Table($"10 26200\n{string.Concat(Enumerable.Repeat("0000000000 00000 f \n", 26_200))}5{new string(' ', 272)}+1\n{five:D10} 00000 n \n", at),
                    "stream whose header a comment spreads" =>
                        Alone(Stream("/Index [5 1]", Row(1, five, 0), "6 0 %" + new string('x', 90) + "\n")),
                    "stream left encoded with no row" =>
                        Alone(Stream("/Index [5 0] /Filter [/ASCIIHexDecode /ASCIIHexDecode]", "3030>")),
                    "big table, it last" => Table($"10 3400\n{free}5 1\n{five:D10} 00000 n \n", at),
                    "stream without it" => Alone(Stream("/Index [6 1]", Row(1, at, 0))),
                    "stream not decoded" => Alone(Stream("/Index [5 2] /Filter /FooDecode", Row(1, five, 0) + Row(1, at, 0))),
                    "stream numbered 1" => Alone(Stream("/Index [5 1]", Row(1, five, 0), "1 0")),
                    "stream numbered 2147483647" => Alone(Stream("/Index [5 1]", Row(1, five, 0), "2147483647 0")),
                    "stream of generation 65535" => Alone(Stream("/Index [5 1]", Row(1, five, 0), "6 65535")),
                    "hybrid, in its stream" => Hybrid(Stream("/Index [5 1]", Row(1, five, 0)), $"{at}"),
                    "hybrid, in its table" => Hybrid(Stream("/Index [4 1]", Row(1, 9, 0)), $"{at}", "5 1\n{1:D10} 00000 n \n6 1\n{0:D10} 00000 n \n"),
                    "hybrid, stream not found" => Hybrid(Stream("/Index [5 1]", Row(1, five, 0)), "3"),
                    "hybrid without it" => Hybrid(Stream("/Index [4 1]", Row(1, 9, 0)), $"{at}"),
                    "hybrid whose table breaks off" => Hybrid(Stream("/Index [5 1]", Row(1, five, 0)), $"{at}", "6 1\n{0:D10} 00000 nx\n"),
                    "stream losing it first" => Alone(Stream("/Index [6 1 5 2]", Row(1, at, 0))),
                    "stream losing the number before it" => Alone(Stream("/Index [6 1 4 1]", Row(1, at, 0))),
                    "stream losing the number after it" => Alone(Stream("/Index [6 2]", Row(1, at, 0))),
                    _ => Alone(Stream("/Index [5 1 4 3]", Row(1, five, 0))),
                };
        }
    }

    /// <summary>
    /// A signed file, <paramref name="junk"/> before its header, whose revision 1 writes the signature dictionary again,
    /// unchanged, in object stream <paramref name="holder"/>, indexed by stream <paramref name="index"/>. Gives the file and
    /// where the signed <c>/Contents</c> lies. The object stream's row points <paramref name="early"/> bytes before its header.
    /// </summary>
    private static (byte[] File, PdfFileRange Signed) MovedIntoObjectStream(string junk, int holder, int index, int early)
    {
        var unsigned = Encoding.Latin1.GetBytes(junk + Encoding.Latin1.GetString(SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildClassic(1)));
        var signed = SignedFiles.Cover(unsigned, unsigned.Length);
        var text = Encoding.Latin1.GetString(signed);
        var member = "5 0 " + BodyOf(signed) + "\n";
        var stream = text.Length;
        text += $"{holder} 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {member.Length} >>\nstream\n{member}endstream\nendobj\n";
        var at = text.Length;
        var rows = Row(2, holder, 0) + Row(1, stream - junk.Length - early, 0) + Row(1, at - junk.Length, 0);
        text += $"{index} 0 obj\n<< /Type /XRef /Size {index + 1} /W [1 4 1] /Index [5 1 {holder} 1 {index} 1] /Root 1 0 R /Prev {StartXRef(text)} /Length {rows.Length} >>\n"
            + $"stream\n{rows}\nendstream\nendobj\nstartxref\n{at - junk.Length}\n%%EOF\n";
        var start = text.IndexOf('<', text.IndexOf("/Contents", StringComparison.Ordinal));
        return (Encoding.Latin1.GetBytes(text), new PdfFileRange(start, text.IndexOf('>', start) + 1 - start));
    }

    /// <summary>The <c>startxref</c> offset of the newest revision of <paramref name="text"/>.</summary>
    private static long StartXRef(string text)
    {
        var keyword = text.LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length;
        return long.Parse(text.AsSpan(keyword, text.IndexOf("%%EOF", keyword, StringComparison.Ordinal) - keyword).Trim(), System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Revision 0 writes object 5 as a dictionary with a <c>/Contents</c> of its own; revision 1 writes the signature as object
    /// 5 under a section of shape <paramref name="shape"/>, signed up to its end; revision 2 writes object
    /// <paramref name="rewritten"/> again.
    /// </summary>
    private static byte[] Decoyed(string shape, int rewritten = 5) => Decoyed(shape, null, rewritten);

    /// <summary>As the other overload, revision 1's section the stream <paramref name="stream"/> makes of object 5's offset.</summary>
    private static byte[] Decoyed(string shape, Func<long, (string Entries, string Data)>? stream, int rewritten = 5)
    {
        var text = Encoding.Latin1.GetString(SignedFiles.Builder().WithObject(5, "<< /Contents <00> >>").BuildClassic(1));
        var prev = StartXRef(text);
        var five = text.Length;
        text += $"5 0 obj\n{SignedFiles.Dictionary()}\nendobj\n";
        if (stream is null)
        {
            text += Section(shape, five, prev, text.Length);
        }
        else
        {
            var (entries, data) = stream(five);
            var at = text.Length;
            text += $"6 0 obj\n<< /Type /XRef /Size 9 /Root 1 0 R /Prev {prev} /W [1 4 1] {entries} /Length {data.Length} >>\n"
                + $"stream\n{data}\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n";
        }

        var signed = SignedFiles.Cover(Encoding.Latin1.GetBytes(text), text.Length);
        return TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(rewritten, rewritten == 5 ? BodyOf(signed) : ObjectBody(signed, rewritten))]);
    }

    /// <summary>
    /// As <see cref="Decoyed"/>, with a second signature, object 7 in field 8, signing revision 0; revision 2 writes both again.
    /// </summary>
    private static byte[] TwoSigned(string shape)
    {
        var first = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 8 0 R] >>")
            .WithObject(5, "<< /Contents <00> >>").WithObject(7, SignedFiles.Dictionary("<3082EFEF>")).WithObject(8, "<< /FT /Sig /T (Second) /V 7 0 R >>")
            .BuildClassic(1);
        var text = Encoding.Latin1.GetString(SignedFiles.Cover(first, first.Length));
        var prev = StartXRef(text);
        var five = text.Length;
        text += $"5 0 obj\n{SignedFiles.Dictionary()}\nendobj\n";
        text += Section(shape, five, prev, text.Length);

        // The second range slot is the signature of revision 1's.
        var slot = text.LastIndexOf("/ByteRange [", StringComparison.Ordinal) + "/ByteRange ".Length;
        var start = text.IndexOf('<', text.IndexOf("/Contents", slot, StringComparison.Ordinal));
        var end = text.IndexOf('>', start) + 1;
        text = text[..slot] + System.FormattableString.Invariant($"[{0:D10} {start:D10} {end:D10} {text.Length - end:D10}]") + text[(slot + SignedFiles.RangeSlot.Length)..];
        var body = text[(five + "5 0 obj\n".Length)..text.IndexOf("\nendobj", five, StringComparison.Ordinal)];
        var signed = Encoding.Latin1.GetBytes(text);
        return TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(5, body), (7, ObjectBody(signed, 7))]);
    }

    /// <summary>The <c>/Contents</c> every usage rights dictionary of <see cref="TwoUsageRights"/> writes.</summary>
    private static readonly string Rights = "<3082" + string.Concat(Enumerable.Repeat("ab", 98)) + ">";

    /// <summary>
    /// A catalog holding <c>/UR3</c> direct, signing revision 0; revision 1 writes it again with <c>/UR</c> as well, signing
    /// revision 1, before or after <c>/UR3</c>, under <paramref name="section"/>; revision 2 writes it again.
    /// </summary>
    private static byte[] TwoUsageRights(bool secondFirst, string section)
    {
        const string Unpatched = "[0 0000000000 0000000000 0000000000]";
        static string Rights(string tag, string range) =>
            $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.s5 /ByteRange {range} /Contents {RevisionDefinitionTests.Rights}"
            + $" /Reference [<< /TransformMethod /UR3 /TransformParams << /Type /TransformParams /V /2.2 /Document [/FullSave] >> >>] /Name ({tag}) >>";
        static string Catalog(string perms) => $"<< /Type /Catalog /Pages 2 0 R /Perms << {perms} >> >>";
        static string Cover(string text, int from, string tag, out string range)
        {
            var dictionary = text.LastIndexOf("<< /Type /Sig", text.IndexOf($"/Name ({tag})", from, StringComparison.Ordinal), StringComparison.Ordinal);
            var contents = text.IndexOf("/Contents <", dictionary, StringComparison.Ordinal) + "/Contents ".Length;
            var slot = text.IndexOf("/ByteRange [", dictionary, StringComparison.Ordinal) + "/ByteRange ".Length;
            var end = contents + RevisionDefinitionTests.Rights.Length;
            range = System.FormattableString.Invariant($"[0 {contents:D10} {end:D10} {text.Length - end:D10}]");
            return text[..slot] + range + text[(slot + range.Length)..];
        }

        var text = "%PDF-1.7\n";
        var catalog = text.Length;
        text += $"1 0 obj\n{Catalog("/UR3 " + Rights("A", Unpatched))}\nendobj\n";
        var pages = text.Length;
        text += "2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n";
        var first = text.Length;
        text += $"xref\n0 3\n0000000000 65535 f \n{catalog:D10} 00000 n \n{pages:D10} 00000 n \ntrailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n{first}\n%%EOF\n";
        text = Cover(text, catalog, "A", out var a);
        string Perms(string ur) => secondFirst ? $"/UR {ur} /UR3 {Rights("A", a)}" : $"/UR3 {Rights("A", a)} /UR {ur}";
        catalog = text.Length;
        text += $"1 0 obj\n{Catalog(Perms(Rights("B", Unpatched)))}\nendobj\n";
        var second = text.Length;
        text += section switch
        {
            "table" => $"xref\n0 1\n0000000000 65535 f \n1 1\n{catalog:D10} 00000 n \ntrailer\n<< /Size 3 /Root 1 0 R /Prev {first} >>\nstartxref\n{second}\n%%EOF\n",
            "broken table" => $"xref\n0 1\n0000000000 65535 f \n2 1\nbad\n1 1\n{catalog:D10} 00000 n \ntrailer\n<< /Size 3 /Root 1 0 R /Prev {first} >>\nstartxref\n{second}\n%%EOF\n",
            _ => $"3 0 obj\n<< /Type /XRef /Size 4 /Root 1 0 R /Prev {first} /W [1 4 1] /Index [1 1] /Length 0 >>\nstream\n\nendstream\nendobj\nstartxref\n{second}\n%%EOF\n",
        };
        text = Cover(text, catalog, "B", out var b);
        catalog = text.Length;
        text += $"1 0 obj\n{Catalog(Perms(Rights("B", b)))}\nendobj\n";
        var third = text.Length;
        text += $"xref\n0 1\n0000000000 65535 f \n1 1\n{catalog:D10} 00000 n \ntrailer\n<< /Size 4 /Root 1 0 R /Prev {second} >>\nstartxref\n{third}\n%%EOF\n";
        return Encoding.Latin1.GetBytes(text);
    }

    /// <summary>The body of object <paramref name="number"/> as <paramref name="bytes"/> first write it.</summary>
    private static string ObjectBody(byte[] bytes, int number)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var header = $"{number} 0 obj\n";
        var start = text.IndexOf(header, StringComparison.Ordinal) + header.Length;
        return text[start..text.IndexOf("\nendobj", start, StringComparison.Ordinal)];
    }

    /// <summary>Where the first <c>/Contents</c> string of <paramref name="bytes"/> lies.</summary>
    private static PdfFileRange ContentsOf(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var start = text.IndexOf('<', text.IndexOf("/Contents", StringComparison.Ordinal));
        return new PdfFileRange(start, text.IndexOf('>', start) + 1 - start);
    }

    /// <summary>A sink that takes the rows offered, and keeps the base's forgetting and losing.</summary>
    private sealed class OfferingSink : RevisionDefinitions.RowSink
    {
        public List<int> Rows { get; } = [];

        public override void Offer(int number, XRefEntry entry) => Rows.Add(number);
    }

    /// <summary>Boundaries of <paramref name="file"/>'s one revision, read from <paramref name="section"/> alone.</summary>
    private static RevisionBoundaries Boundaries(byte[] file, PdfXRefSection section) =>
        new([file.Length], isReliable: true, sections: [[section]]);

    /// <summary>Where <paramref name="file"/>'s first <c>xref</c> keyword is.</summary>
    private static long XRefAt(byte[] file) => Encoding.Latin1.GetString(file).IndexOf("\nxref", StringComparison.Ordinal) + 1;

    /// <summary>A sink that keeps the first row each number is given.</summary>
    private sealed class CollectingSink : RevisionDefinitions.RowSink
    {
        public Dictionary<int, XRefEntry> Rows { get; } = [];

        public List<(long First, long Count)> LostRanges { get; } = [];

        public override void Offer(int number, XRefEntry entry) => Rows.TryAdd(number, entry);

        public override void Lost(long first, long count) => LostRanges.Add((first, count));
    }

    private static PdfDictionary Dictionary(string entries)
    {
        using var document = new PdfReader().Open(SignedFiles.Builder().WithObject(9, $"<< {entries} >>").BuildClassic(1));
        return (PdfDictionary)document.GetObject(9);
    }

    /// <summary>The signature dictionary as <paramref name="bytes"/> write it, its range patched.</summary>
    private static string BodyOf(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var dictionary = text.IndexOf("<< /Type /Sig", StringComparison.Ordinal);
        var end = text.IndexOf(">>", text.IndexOf("/Contents", dictionary, StringComparison.Ordinal), StringComparison.Ordinal) + 2;
        return text[dictionary..end];
    }

    /// <summary>A Flate stream's entries and data: <paramref name="rows"/> and 4,000 zero bytes, compressed.</summary>
    private static (string Entries, string Data) FlateStream(string rows, string index)
    {
        using var buffer = new MemoryStream();
        using (var deflater = new System.IO.Compression.ZLibStream(buffer, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            deflater.Write(Encoding.Latin1.GetBytes(rows));
            deflater.Write(new byte[4_000]);
        }

        return ($"{index} /Filter /FlateDecode", Encoding.Latin1.GetString(buffer.ToArray()));
    }

    /// <summary>
    /// A file with no header: revision 0's section at offset 0 — a table, or a stream that keeps object 5 in object stream 7 —,
    /// its objects past its <c>%%EOF</c>, object 5 signing it; revision 1 writes object 5 again in the file. Gives the file,
    /// where revision 0's <c>/Contents</c> lies, and revision 0's end.
    /// </summary>
    private static (byte[] File, PdfFileRange Signed, long End) Headerless(bool xrefStream)
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>",
            "<< /FT /Sig /T (Signature1) /V 5 0 R >>",
        ];
        var head = xrefStream
            ? "9 0 obj\n<< /Type /XRef /Size 10 /Root 1 0 R /W [1 4 1] /Length 60 >>\nstream\n"
            : "xref\n0 6\n";
        var tail = xrefStream ? "\nendstream\nendobj\nstartxref\n0\n%%EOF\n" : "trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n0\n%%EOF\n";
        var end = head.Length + (xrefStream ? 60 : 6 * 20) + tail.Length;
        var signature = $"<< /Type /Sig /Filter /Adobe.PPKLite /ByteRange [0 10 20 {end - 20:D10}] /Contents <3082AAAA> >>";
        var offsets = new long[10];
        var body = new StringBuilder();

        for (var i = 0; i < objects.Length; i++)
        {
            offsets[i + 1] = end + body.Length;
            body.Append(invariant, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        offsets[xrefStream ? 7 : 5] = end + body.Length;
        if (xrefStream)
        {
            body.Append(invariant, $"7 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length {signature.Length + 4} >>\nstream\n5 0 {signature}\nendstream\nendobj\n");
        }
        else
        {
            body.Append(invariant, $"5 0 obj\n{signature}\nendobj\n");
        }

        var section = new StringBuilder();

        if (xrefStream)
        {
            section.Append(Row(0, 0, 255));
            for (var n = 1; n <= 9; n++)
            {
                section.Append(n switch { 5 => Row(2, 7, 0), 6 or 8 => Row(0, 0, 0), 9 => Row(1, 0, 0), _ => Row(1, offsets[n], 0) });
            }
        }
        else
        {
            section.Append("0000000000 65535 f \n");
            for (var n = 1; n <= 5; n++)
            {
                section.Append(invariant, $"{offsets[n]:D10} 00000 n \n");
            }
        }

        var text = head + section + tail + body;
        var five = text.Length;
        text += $"5 0 obj\n{signature.Replace("AAAA", "BBBB", StringComparison.Ordinal)}\nendobj\n";
        var xref = text.Length;
        text += $"xref\n0 1\n0000000000 65535 f \n5 1\n{five:D10} 00000 n \ntrailer\n<< /Size 10 /Root 1 0 R /Prev 0 >>\n"
            + $"startxref\n{xref}\n%%EOF\n";
        return (Encoding.Latin1.GetBytes(text), new PdfFileRange(text.IndexOf("<3082AAAA>", StringComparison.Ordinal), 10), end);
    }
}
