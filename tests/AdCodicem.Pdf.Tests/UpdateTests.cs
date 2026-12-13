using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A document saved as an incremental update (M03, slice 6): the file copied as it is, the revision appended in the newest
/// section's kind, its trailer, the frame its offsets count in, the empty change set, the free entries, the version raised
/// through the catalog, what it refuses, and cancellation and progress.
/// </summary>
public sealed class UpdateTests
{
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName Prev = PdfName.Get("Prev");

    private static PdfSaveOptions Incremental { get; } = new() { Mode = PdfSaveMode.Incremental };

    public static TheoryData<string> Shapes => ["table", "stream", "hybrid", "updated", "linearized"];

    [Fact]
    public void An_empty_change_set_writes_the_file_as_it_is()
    {
        var input = Classic();
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var result = document.Save(output, Incremental);

        output.ToArray().Should().Equal(input);
        result.Mode.Should().Be(PdfSaveMode.Incremental);
        result.BytesWritten.Should().Be(input.Length);
        result.ObjectsWritten.Should().Be(0);
        result.Version.Should().Be(PdfVersion.Pdf17);
        result.Diagnostics.Should().BeEmpty();
        result.CrossReference.Should().Be(default(CrossReferencePlan));
    }

    [Fact]
    public void An_empty_change_set_written_in_the_version_the_file_declares_writes_it_as_it_is()
    {
        var input = Classic(version: "1.4");
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var result = document.Save(output, Incremental with { Version = PdfOutputVersion.Pdf17 });

        result.Version.Should().Be(PdfVersion.Pdf17);
        output.Length.Should().BeGreaterThan(input.Length, "1.7 is later than the 1.4 the file declares, which the catalog's /Version raises");

        using var same = new PdfReader().Open(Classic(version: "2.0"));
        var unchanged = new MemoryStream();
        var lower = same.Save(unchanged, Incremental with { Version = PdfOutputVersion.Pdf17 });
        unchanged.ToArray().Should().Equal(Classic(version: "2.0"), "a file is never written below the version it declares");
        lower.Version.Should().Be(PdfVersion.Pdf20);
        lower.Diagnostics.Contains(PdfDiagnosticCodes.WriteVersionRaised).Should().BeTrue();
    }

    [Fact]
    public void An_empty_change_set_copied_with_or_without_a_version_reports_the_same_unknown_version()
    {
        // 1.9, which ISO 32000 does not define, is read as 1.7: asking 1.7 or nothing copies the same bytes, and both report it.
        var input = Classic(version: "1.9");
        using var document = new PdfReader().Open(input);
        var plain = new MemoryStream();
        var versioned = new MemoryStream();

        var withoutVersion = document.Save(plain, Incremental);
        var withVersion = document.Save(versioned, Incremental with { Version = PdfOutputVersion.Pdf17 });

        plain.ToArray().Should().Equal(input);
        versioned.ToArray().Should().Equal(input);
        var unknown = withoutVersion.Diagnostics.Should().ContainSingle().Subject;
        unknown.Code.Should().Be(PdfDiagnosticCodes.WriteVersionUnknown);
        unknown.Message.Should().Be("The document declares the version 1.9, which ISO 32000 does not define: it was read as 1.7.");
        withVersion.Diagnostics.Should().ContainSingle().Which.Should().Be(unknown);
        withoutVersion.Version.Should().Be(withVersion.Version);
    }

    [Fact]
    public void An_empty_change_set_copied_without_a_version_reports_no_raise_it_does_not_write()
    {
        // A developer extension of base 2.0 would raise a document written anew; the copy keeps the file's 1.7, and says
        // nothing of a raise.
        var input = Minimal("/Extensions << /ADBE << /BaseVersion /2.0 /ExtensionLevel 3 >> >> ").WithObject(4, "<< /Title (Original) >>").BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var result = document.Save(output, Incremental);

        output.ToArray().Should().Equal(input);
        result.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void An_update_appends_a_section_of_the_newest_sections_kind_whose_prev_names_it(string shape)
    {
        var input = Shape(shape);
        using var document = new PdfReader().Open(input);
        document.WasRepaired.Should().BeFalse();
        var newest = document.Reader.Structure.Sections.First(section => section.State is XRefSectionState.Read or XRefSectionState.Relocated && !section.IsHybridStream);

        var output = SetTitle(document, "Updated", out var result);

        output.AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue();
        using var updated = new PdfReader().Open(output);
        updated.WasRepaired.Should().BeFalse();
        updated.Info.GetText(Title).Should().Be("Updated");

        var appended = updated.Reader.Structure.Sections[0];
        appended.Kind.Should().Be(newest.Kind);
        result.CrossReference.Should().Be(new CrossReferencePlan(newest.Kind == XRefSectionKind.Stream, ObjectStreams: false));
        appended.Trailer.GetInteger(Prev).Should().Be(newest.Offset);
        appended.Trailer!.ContainsKey(PdfName.Get("XRefStm")).Should().BeFalse("a hybrid file's update is a table of its own");
        updated.Reader.Structure.Sections[1].Offset.Should().Be(newest.Offset);
        Text(output)[input.Length..].Should().NotContain("/ObjStm", "an update writes no object stream");
    }

    [Fact]
    public void A_table_update_lists_its_objects_in_subsections_and_its_trailer_keeps_the_previous_entries()
    {
        var input = Classic(trailer: "/Info 4 0 R /Custom (kept) /ID [<0102> <0304>]");
        using var document = new PdfReader().Open(input);
        var page = (PdfDictionary)document.GetObject(3);
        var changed = page.Clone();
        changed.Set(PdfName.Get("Rotate"), PdfInteger.Create(90));
        document.SetObject(new PdfObjectId(3), changed);
        var added = document.AddObject(PdfString.FromText("new"));
        document.SetInfo(Info("Updated"));

        var output = new MemoryStream();
        var result = document.Save(output, Incremental);
        var tail = Text(output)[input.Length..];

        // The catalog and the packet the edit of /Info brings in step (#647) are written too, the packet as object 6.
        added.Id.Should().Be(new PdfObjectId(5));
        result.ObjectsWritten.Should().Be(5);
        result.BytesWritten.Should().Be(output.Length);
        tail.Should().StartWith("3 0 obj\n");
        tail.Should().MatchRegex(@"xref\n1 1\n\d{10} 00000 n\r\n3 4\n(\d{10} 00000 n\r\n){4}trailer\n");
        tail.Should().Contain("/Custom (kept)").And.Contain("/Size 7").And.Contain($"/Prev {StartXRef(input)}");
        tail.Should().EndWith("%%EOF\n");

        using var updated = new PdfReader().Open(output.ToArray());
        updated.GetObject(3).Should().BeOfType<PdfDictionary>().Which.GetInteger(PdfName.Get("Rotate")).Should().Be(90);
        updated.GetObject(5).Should().BeOfType<PdfString>().Which.ToText().Should().Be("new");
        updated.Info.GetText(Title).Should().Be("Updated");

        var id = updated.Trailer.GetArray(PdfName.ID)!;
        ((PdfString)id[0]).Bytes.ToArray().Should().Equal([1, 2], "the permanent identifier is kept");
        ((PdfString)id[1]).Bytes.ToArray().Should().NotEqual([3, 4], "the changing identifier changes").And.HaveCount(16);
    }

    [Fact]
    public void The_changing_identifier_is_computed_from_the_previous_one_and_the_bytes_appended()
    {
        byte[] Save(string id)
        {
            using var document = new PdfReader().Open(Classic(trailer: $"/ID [<0102> {id}]"));
            return SetTitle(document, "Updated", out _);
        }

        var first = Save("<0304>");
        Save("<0304>").Should().Equal(first, "the same update writes the same bytes");
        Changing(Save("<0305>")).Should().NotEqual(Changing(first), "the previous identifier is hashed first");

        using var supplied = new PdfReader().Open(Classic());
        supplied.SetInfo(Info("Updated"));
        var output = new MemoryStream();
        _ = supplied.Save(output, Incremental with { DocumentId = new PdfDocumentId([9], [8]) });
        using var reopened = new PdfReader().Open(output.ToArray());
        ((PdfString)reopened.Trailer.GetArray(PdfName.ID)![0]).Bytes.ToArray().Should().Equal([9]);
        Changing(output.ToArray()).Should().Equal([8]);

        static byte[] Changing(byte[] file)
        {
            using var document = new PdfReader().Open(file);
            return ((PdfString)document.Trailer.GetArray(PdfName.ID)![1]).Bytes.ToArray();
        }
    }

    [Theory]
    [InlineData("table", true)]
    [InlineData("table", false)]
    [InlineData("stream", true)]
    [InlineData("stream", false)]
    public void The_changing_identifier_hashes_the_previous_one_then_every_byte_appended_before_the_trailer(string shape, bool endsOnLineEnd)
    {
        var input = shape == "table"
            ? Classic(trailer: "/Info 4 0 R /ID [<0102> <0304>]")
            : Encoding.Latin1.GetBytes(Text(Shape("stream")).Replace("/Type /XRef", "/Type /XRef /ID [<0102> <0304>]", StringComparison.Ordinal));

        if (!endsOnLineEnd)
        {
            Text(input).Should().EndWith("%%EOF\n");
            input = input[..^1];
        }

        using var document = new PdfReader().Open(input);
        var output = SetTitle(document, "Updated", out var result);
        result.CrossReference.Stream.Should().Be(shape == "stream");
        var text = Text(output);

        // The bytes appended start with the line feed a file that does not end on one is given, and end where the trailer
        // starts: at the keyword after a table, at the cross-reference stream's object, which holds the trailer, otherwise.
        (text[input.Length] == '\n').Should().Be(!endsOnLineEnd);
        var end = shape == "table" ? text.LastIndexOf("trailer\n", StringComparison.Ordinal) : (int)StartXRef(output);
        end.Should().BeGreaterThan(input.Length);
        var hashed = System.Security.Cryptography.SHA256.HashData([3, 4, .. output.AsSpan(input.Length, end - input.Length)]);

        using var updated = new PdfReader().Open(output);
        var id = updated.Trailer.GetArray(PdfName.ID)!;
        ((PdfString)id[0]).Bytes.ToArray().Should().Equal([1, 2]);
        ((PdfString)id[1]).Bytes.ToArray().Should().Equal(hashed[..16], "the changing identifier is the first 16 bytes of the hash");
    }

    [Fact]
    public void Size_counts_the_numbers_the_sections_define_not_the_trailers_claim()
    {
        // A new object is numbered above what a trailer claims (#654), and /Size counts it once it is defined.
        foreach (var (claimed, number) in ((int, int)[])[(2, 5), (9, 9)])
        {
            var input = Encoding.Latin1.GetBytes(Text(Classic()).Replace("/Size 5", $"/Size {claimed}", StringComparison.Ordinal));
            using var document = new PdfReader().Open(input);
            var added = document.AddObject(PdfInteger.Create(1));
            var output = new MemoryStream();
            _ = document.Save(output, Incremental);

            added.Id.Number.Should().Be(number);
            Text(output)[input.Length..].Should().Contain($"/Size {number + 1}", $"a trailer claiming /Size {claimed} counts nothing");

            using var changed = new PdfReader().Open(input);
            changed.SetObject(new PdfObjectId(3), new PdfDictionary());
            var unchanged = new MemoryStream();
            _ = changed.Save(unchanged, Incremental);
            Text(unchanged)[input.Length..].Should().Contain("/Size 5", $"a trailer claiming /Size {claimed} counts nothing");
        }
    }

    [Fact]
    public void A_removed_object_is_a_free_entry_its_generation_raised_in_a_list_object_zero_heads()
    {
        var input = Minimal().WithObject(5, "(five)").WithObject(6, "(six)").BuildClassic(1, trailerEntries: "/Info 4 0 R");
        using var document = new PdfReader().Open(input);
        document.RemoveObject(new PdfObjectId(5));
        document.RemoveObject(new PdfObjectId(6, 65_535));

        var output = new MemoryStream();
        _ = document.Save(output, Incremental);
        var tail = Text(output)[input.Length..];

        tail.Should().Contain("xref\n0 1\n0000000005 65535 f\r\n5 2\n0000000006 00001 f\r\n0000000000 65535 f\r\n");
        using var updated = new PdfReader().Open(output.ToArray());
        updated.GetObject(5).Should().Be(PdfNull.Instance);
        updated.GetObject(6).Should().Be(PdfNull.Instance);
        updated.WasRepaired.Should().BeFalse();
    }

    [Fact]
    public void A_removal_under_a_stale_generation_frees_the_number_above_the_generation_the_file_gives_it()
    {
        // The file defines 5 at generation 2 and 6 at 0; the caller names 5 at 0, below it, and 6 at 3, above it: each free row
        // is raised past the later of the two, so that no reader takes the object in use for the free entry's next one.
        var input = WithGeneration(Minimal().WithObject(5, "(five)").WithObject(6, "(six)").BuildClassic(1), 5, 2);
        using var document = new PdfReader().Open(input);
        document.Reader.Index.TryGet(5, out var entry).Should().BeTrue();
        entry.Generation.Should().Be(2);
        document.RemoveObject(new PdfObjectId(5));
        document.RemoveObject(new PdfObjectId(6, 3));

        var output = new MemoryStream();
        _ = document.Save(output, Incremental);

        Text(output)[input.Length..].Should().Contain("5 2\n0000000006 00003 f\r\n0000000000 00004 f\r\n");
        using var updated = new PdfReader().Open(output.ToArray());
        updated.GetObject(5).Should().Be(PdfNull.Instance);
        updated.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, "/Extra <</Length 3>>stream\nabc\nendstream")]
    [InlineData(false, "/Extra [1 <</Length 3>>stream\nabc\nendstream]")]
    [InlineData(false, "/Extra << /Inner <</Length 3>>stream\nabc\nendstream >>")]
    [InlineData(true, "/Extra <</Length 3>>stream\nabc\nendstream")]
    [InlineData(false, "/Extra <</Length 3 /Inner <</Length 2>>stream\nxy\nendstream>>stream\nabc\nendstream")]
    public void A_stream_the_trailer_holds_direct_is_written_as_an_object_of_its_own_in_an_update(bool stream, string entry)
    {
        // Only an invalid file writes a stream in its trailer (#613); the update writes it before its section, as a full
        // rewrite does, and its trailer names it.
        var file = stream
            ? Text(Minimal().WithObject(4, "<< /Title (Original) >>").BuildWithXRefStream(1, compressedObjects: [2, 3])).Replace("/Type /XRef", $"/Type /XRef {entry}", StringComparison.Ordinal)
            : Text(Classic()).Replace("/Root 1 0 R", $"/Root 1 0 R {entry}", StringComparison.Ordinal);
        var input = Encoding.Latin1.GetBytes(file);
        using var document = new PdfReader().Open(input);
        document.WasRepaired.Should().BeFalse();
        document.SetInfo(Info("Updated"));

        var output = new MemoryStream();
        var result = document.Save(output, Incremental);

        result.CrossReference.Stream.Should().Be(stream);
        using var updated = new PdfReader().Open(output.ToArray());
        updated.WasRepaired.Should().BeFalse();
        updated.Info.GetText(Title).Should().Be("Updated");
        var extra = updated.Trailer.GetRaw(PdfName.Get("Extra"));
        var written = extra switch
        {
            PdfArray array => array[1],
            PdfDictionary dictionary => dictionary.GetRaw(PdfName.Get("Inner")),
            _ => extra,
        };
        var own = written.Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfStream>().Subject;
        own.GetRawBytes().ToArray().Should().Equal("abc"u8.ToArray());

        if (entry.Contains("xy", StringComparison.Ordinal))
        {
            // The stream its own dictionary holds directly is written after it, as an object's are.
            own.Dictionary.GetRaw(PdfName.Get("Inner")).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeOfType<PdfStream>()
                .Which.GetRawBytes().ToArray().Should().Equal("xy"u8.ToArray());
        }
    }

    [Theory]
    [InlineData("/DL")]
    [InlineData("/Size")]
    [InlineData("/Prev")]
    [InlineData("/XRefStm")]
    [InlineData("/ID")]
    public void A_stream_under_a_trailer_key_the_update_writes_itself_is_not_written(string key)
    {
        // The writer gives /Size, /Prev and /ID itself, and leaves out /XRefStm and the entries of a cross-reference stream's
        // dictionary, /DL among them: a stream the file wrote under one goes with the entry.
        const string Stream = "<</Length 3>>stream\nabc\nendstream";
        var text = Text(Classic());
        var input = Encoding.Latin1.GetBytes(key == "/Size"
            ? text.Replace("/Size 5", $"/Size {Stream}", StringComparison.Ordinal)
            : text.Replace("/Root 1 0 R", $"/Root 1 0 R {key} {Stream}", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);
        document.Trailer.GetRaw(PdfName.Get(key[1..])).Should().BeOfType<PdfStream>();
        document.SetInfo(Info("Updated"));

        var output = new MemoryStream();
        _ = document.Save(output, Incremental);

        Text(output)[input.Length..].Should().NotContain("abc", "no object holds the stream's data");
    }

    [Fact]
    public void A_stream_update_lists_free_entries_and_its_own_stream_in_its_rows()
    {
        var input = Minimal().WithObject(5, "(five)").BuildWithXRefStream(1, compressedObjects: [2, 3, 5]);
        using var document = new PdfReader().Open(input);
        document.RemoveObject(new PdfObjectId(5));
        document.SetInfo(Info("Updated"));

        var output = new MemoryStream();
        var result = document.Save(output, Incremental);

        result.CrossReference.Stream.Should().BeTrue();
        using var updated = new PdfReader().Open(output.ToArray());
        updated.WasRepaired.Should().BeFalse();
        updated.GetObject(5).Should().Be(PdfNull.Instance);
        updated.Info.GetText(Title).Should().Be("Updated");
        updated.Reader.Index.TryGet(5, out var free).Should().BeTrue();
        free.Kind.Should().Be(XRefEntryKind.Free);
        updated.GetObject(3).Should().BeOfType<PdfDictionary>("the objects of the file's object stream read through the previous section");
    }

    [Fact]
    public void An_update_after_a_file_that_ends_without_a_line_end_starts_on_a_line_feed()
    {
        var full = Classic();
        var input = full[..^1];
        using var document = new PdfReader().Open(input);
        var output = SetTitle(document, "Updated", out _);

        output[input.Length].Should().Be((byte)'\n');
        using var updated = new PdfReader().Open(output);
        updated.WasRepaired.Should().BeFalse();
        updated.Info.GetText(Title).Should().Be("Updated");

        var carriage = Encoding.Latin1.GetBytes(Text(input) + "\r");
        using var ended = new PdfReader().Open(carriage);
        var after = SetTitle(ended, "Updated", out _);
        after[carriage.Length].Should().NotBe((byte)'\n', "a carriage return ends the line");
    }

    [Fact]
    public void Offsets_are_written_in_the_frame_the_files_own_count_in()
    {
        var input = Encoding.Latin1.GetBytes("MacBinary junk\n" + Text(Classic()));
        using var document = new PdfReader().Open(input);
        var header = document.Reader.HeaderOffset;
        header.Should().Be(15);

        var output = SetTitle(document, "Updated", out _);
        var tail = Text(output)[input.Length..];
        var table = tail.IndexOf("xref", StringComparison.Ordinal) + input.Length;

        tail.Should().Contain($"startxref\n{table - header}\n");
        using var updated = new PdfReader().Open(output);
        updated.Info.GetText(Title).Should().Be("Updated");
        updated.Reader.Structure.Sections[0].WasRelocated.Should().BeFalse();
        updated.Reader.Structure.Sections[1].WasRelocated.Should().BeFalse();
    }

    [Fact]
    public void An_update_after_a_file_whose_older_section_was_found_moved_reads_it_as_the_file_did()
    {
        // The file's own update names its first table 3 bytes short of it, where the chain finds it: the revision's /Prev
        // names the update's table, and the chain goes on through it as it went on through the file.
        var built = Classic();
        var first = StartXRef(built);
        byte[] input =
        [
            .. built,
            .. Encoding.Latin1.GetBytes(string.Create(
                CultureInfo.InvariantCulture,
                $"xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 5 /Root 1 0 R /Info 4 0 R /Prev {first - 3} >>\nstartxref\n{built.Length}\n%%EOF\n")),
        ];
        using var document = new PdfReader().Open(input);
        document.Reader.Structure.Sections[1].State.Should().Be(XRefSectionState.Relocated);

        var output = SetTitle(document, "Updated", out _);

        Text(output)[input.Length..].Should().Contain($"/Prev {built.Length}");
        using var updated = new PdfReader().Open(output);
        updated.WasRepaired.Should().BeFalse();
        updated.Reader.Structure.Sections[2].State.Should().Be(XRefSectionState.Relocated);
        updated.Info.GetText(Title).Should().Be("Updated");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_whose_index_was_rebuilt_gets_a_section_listing_every_object_without_prev(bool stream)
    {
        var input = stream ? WithoutStartXRef(Minimal().BuildWithXRefStream(1, compressedObjects: [2, 3])) : Minimal().BuildClassic(1, includeXRef: false);
        using var document = new PdfReader().Open(input);
        document.SetInfo(Info("Updated"));
        document.WasRepaired.Should().BeTrue();

        var output = new MemoryStream();
        var result = document.Save(output, Incremental);

        result.CrossReference.Stream.Should().Be(stream);
        using var updated = new PdfReader().Open(output.ToArray());
        updated.WasRepaired.Should().BeFalse("the section appended lists every object where the reader found it");
        updated.Reader.Structure.Sections.Should().ContainSingle();
        updated.Reader.Structure.Sections[0].Trailer!.ContainsKey(Prev).Should().BeFalse();
        updated.Info.GetText(Title).Should().Be("Updated");
        updated.Catalog.Should().NotBeNull();
        ((PdfDictionary)updated.GetObject(3)).IsOfType(PdfName.Get("Page")).Should().BeTrue();
        updated.Reader.Index.TryGet(0, out var head).Should().BeTrue();
        head.Kind.Should().Be(XRefEntryKind.Free);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rows_a_cut_chain_carries_into_a_rebuilt_index_are_listed_or_refused_as_their_offsets_allow(bool beforeHeader)
    {
        // The newest table gives row 0 in use and the catalog at an offset past the file, and, when asked, object 3 at -1:
        // under a guard of one section, loading the catalog rebuilds the index, which carries the chain's rows over.
        var text = new StringBuilder("%PDF-1.4\n");
        var catalog = text.Length;
        text.Append("1 0 obj\n<</Type/Catalog/Pages 2 0 R>>\nendobj\n");
        var pages = text.Length;
        text.Append("2 0 obj\n<</Type/Pages/Kids[]/Count 0>>\nendobj\n");
        var first = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 3\n0000000000 65535 f \n{catalog:D10} 00000 n \n{pages:D10} 00000 n \n");
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<</Size 3/Root 1 0 R>>\nstartxref\n{first}\n%%EOF\n");
        var second = text.Length;
        text.Append("xref\n").Append(beforeHeader ? "3 1\n-000000001 00000 n \n" : string.Empty);
        text.Append(CultureInfo.InvariantCulture, $"0 2\n{catalog:D10} 00000 n \n0000099999 00000 n \n");
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<</Size 4/Root 1 0 R/Prev {first}>>\nstartxref\n{second}\n%%EOF\n");
        using var document = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxXRefSectionCount = 1 } }).Open(Encoding.ASCII.GetBytes(text.ToString()));
        _ = document.Catalog;
        document.WasRepaired.Should().BeTrue();
        document.Reader.Index.TryGet(0, out var zero).Should().BeTrue();
        zero.Kind.Should().Be(XRefEntryKind.Regular, "the chain's row 0 in use is carried over");

        var save = () => document.Save(new MemoryStream(), Incremental with { Version = PdfOutputVersion.Pdf20 });

        if (beforeHeader)
        {
            save.Should().Throw<PdfWriteException>().WithMessage("*Object 3 lies before the file's header*");
        }
        else
        {
            save().Version.Should().Be(PdfVersion.Pdf20, "row 0 heads the free list, which the section lists itself");
        }
    }

    [Fact]
    public void A_rebuilt_index_that_places_an_object_before_the_header_is_refused()
    {
        var input = Encoding.Latin1.GetBytes("9 0 obj\n(before)\nendobj\n" + Text(Minimal().BuildClassic(1, includeXRef: false)));
        using var document = new PdfReader().Open(input);
        document.SetInfo(Info("Updated"));
        document.Reader.Index.TryGet(9, out var entry).Should().BeTrue();
        entry.Offset.Should().BeNegative();

        var output = new MemoryStream();
        FluentActions.Invoking(() => document.Save(output, Incremental)).Should().Throw<PdfWriteException>().WithMessage("*Object 9 lies before the file's header*");
        output.Length.Should().Be(0, "the revision is built before a byte is written");
    }

    [Fact]
    public void The_version_is_raised_through_the_catalog_and_the_catalog_the_caller_changed_carries_it()
    {
        var input = Classic(version: "1.4");
        using var document = new PdfReader().Open(input);
        var output = new MemoryStream();

        var result = document.Save(output, Incremental with { Version = PdfOutputVersion.Pdf20 });

        result.Version.Should().Be(PdfVersion.Pdf20);
        // The catalog, the packet /Title is carried into, and /Info left empty (#647).
        result.ObjectsWritten.Should().Be(3);
        result.Diagnostics.Contains(PdfDiagnosticCodes.WriteVersionRaised).Should().BeTrue();
        Text(output)[input.Length..].Should().StartWith("1 0 obj\n").And.Contain("/Version /2.0 /Metadata 5 0 R>>");
        using (var updated = new PdfReader().Open(output.ToArray()))
        {
            updated.Version.Should().Be(PdfVersion.Pdf20);
        }

        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Lang"), PdfString.FromText("fr"));
        document.SetObject(new PdfObjectId(1), catalog);
        var edited = new MemoryStream();
        _ = document.Save(edited, Incremental with { Version = PdfOutputVersion.Pdf20 });

        using var reopened = new PdfReader().Open(edited.ToArray());
        reopened.Version.Should().Be(PdfVersion.Pdf20);
        reopened.Catalog.GetText(PdfName.Get("Lang")).Should().Be("fr");
        Text(edited)[input.Length..].Should().Contain("1 0 obj").And.NotContain("2 0 obj");
    }

    [Fact]
    public void A_utf8_string_the_caller_set_raises_the_version()
    {
        using var document = new PdfReader().Open(Classic());
        var info = new PdfDictionary();
        info.Set(Title, new PdfString(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a' }));
        document.SetInfo(info);
        var output = new MemoryStream();

        document.Save(output, Incremental).Version.Should().Be(PdfVersion.Pdf20);

        using var updated = new PdfReader().Open(output.ToArray());
        updated.Version.Should().Be(PdfVersion.Pdf20);
    }

    [Fact]
    public void A_catalog_the_caller_set_without_the_version_the_file_declared_is_given_it_back()
    {
        using var document = new PdfReader().Open(Minimal("/Version /1.7").BuildClassic(1, version: "1.4"));
        var catalog = new PdfDictionary();
        catalog.Set(PdfName.Type, PdfName.Get("Catalog"));
        catalog.Set(PdfName.Get("Pages"), document.Catalog!.GetRaw(PdfName.Get("Pages"))!);
        document.SetObject(new PdfObjectId(1), catalog);
        var output = new MemoryStream();

        document.Save(output, Incremental).Version.Should().Be(PdfVersion.Pdf17);

        using var updated = new PdfReader().Open(output.ToArray());
        updated.Version.Should().Be(PdfVersion.Pdf17, "the file declared 1.7, and is never written below it");
    }

    [Fact]
    public void A_raise_a_feature_needs_is_reported_once()
    {
        using var document = new PdfReader().Open(Classic(version: "1.4"));
        var info = new PdfDictionary();
        info.Set(Title, new PdfString(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a' }));
        document.SetInfo(info);

        var result = document.Save(new MemoryStream(), Incremental);

        result.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised).Should().Be(1);
    }

    [Fact]
    public void A_rebuilt_index_holding_objects_in_object_streams_is_listed_in_a_stream_whatever_section_was_read()
    {
        // A stream-based file updated with a classic table, whose row for its new object names a place inside the original
        // and whose object's header is damaged: the table is read, the index rebuilt, and objects 2 and 3 lie in an object
        // stream, which only a stream can say.
        var original = Minimal().WithObject(4, "<< /Title (Original) >>").BuildWithXRefStream(1, compressedObjects: [2, 3]);
        var text = Text(TestPdfBuilder.AppendIncrementalUpdate(original, 1, [(9, "<< /Title (Second) >>")]));
        var row = text.LastIndexOf("xref\n9 1\n", StringComparison.Ordinal) + 9;
        text = text[..row] + (original.Length - 40).ToString("D10", CultureInfo.InvariantCulture) + text[(row + 10)..];
        var at = text.LastIndexOf("9 0 obj", StringComparison.Ordinal);
        var input = Encoding.Latin1.GetBytes(text[..at] + "4 0 obX" + text[(at + 7)..]);
        using var document = new PdfReader().Open(input);
        _ = document.GetObject(9);
        document.SetInfo(Info("Updated"));
        document.WasRepaired.Should().BeTrue();

        var output = new MemoryStream();
        document.Save(output, Incremental).CrossReference.Stream.Should().BeTrue();

        using var reopened = new PdfReader().Open(output.ToArray());
        reopened.WasRepaired.Should().BeFalse();
        ((PdfDictionary)reopened.GetObject(3)).IsOfType(PdfName.Get("Page")).Should().BeTrue();
    }

    [Fact]
    public void A_raise_with_no_catalog_object_to_carry_it_is_refused()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder().WithObject(1, "5").BuildClassic(1));
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output, Incremental with { Version = PdfOutputVersion.Pdf20 }))
            .Should().Throw<PdfWriteException>().WithMessage("*no catalog object*");
        output.Length.Should().Be(0);
    }

    [Fact]
    public void Options_an_update_cannot_follow_are_refused()
    {
        using var table = new PdfReader().Open(Classic());
        table.SetInfo(Info("Updated"));
        using var stream = new PdfReader().Open(Minimal().BuildWithXRefStream(1));
        stream.SetInfo(Info("Updated"));

        FluentActions.Invoking(() => table.Save(new MemoryStream(), Incremental with { ObjectStreams = PdfObjectStreamMode.Generate }))
            .Should().Throw<ArgumentException>().WithMessage("*writes no object stream*");
        FluentActions.Invoking(() => table.Save(new MemoryStream(), Incremental with { CrossReference = PdfCrossReferenceFormat.Stream }))
            .Should().Throw<ArgumentException>().WithMessage("*newest section is a classic table*");
        FluentActions.Invoking(() => stream.Save(new MemoryStream(), Incremental with { CrossReference = PdfCrossReferenceFormat.Table }))
            .Should().Throw<ArgumentException>().WithMessage("*newest section is a cross-reference stream*");
        using var unedited = new PdfReader().Open(Classic());
        FluentActions.Invoking(() => unedited.Save(new MemoryStream(), Incremental with { CrossReference = PdfCrossReferenceFormat.Stream }))
            .Should().Throw<ArgumentException>("an empty change set is held to the same options");

        // /Info, and the catalog and packet it is brought in step with (#647); the stream's own section besides.
        table.Save(new MemoryStream(), Incremental with { CrossReference = PdfCrossReferenceFormat.Table, ObjectStreams = PdfObjectStreamMode.Never }).ObjectsWritten.Should().Be(3);
        stream.Save(new MemoryStream(), Incremental with { CrossReference = PdfCrossReferenceFormat.Stream }).ObjectsWritten.Should().Be(4);
    }

    [Fact]
    public void A_signed_document_is_updated_without_its_signatures_refusing_it()
    {
        var input = Minimal("/AcroForm << /Fields [4 0 R] >>")
            .WithObject(4, "<< /FT /Sig /T (Signature1) /V 5 0 R >>")
            .WithObject(5, "<< /Type /Sig /ByteRange [0 1 2 3] /Contents <00> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(input);
        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>().WithMessage("*PdfSaveMode.Incremental*");
        document.SetInfo(Info("Updated"));
        var output = new MemoryStream();

        var result = document.Save(output, Incremental);

        result.Diagnostics.Should().OnlyContain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteMetadataSynchronized, "the signature refuses nothing");
        output.ToArray().AsSpan(0, input.Length).SequenceEqual(input).Should().BeTrue();
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Incremental)).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void References_are_written_as_they_are_but_for_one_that_names_nothing_and_one_of_another_document()
    {
        using var document = new PdfReader().Open(Classic());
        var value = new PdfDictionary();
        value.Set(PdfName.Get("Page"), new PdfReference(new PdfObjectId(3), document.ObjectSource));
        value.Set(PdfName.Get("Nothing"), new PdfReference(new PdfObjectId(3)));
        value.Set(PdfName.Get("Items"), new PdfArray { new PdfReference(new PdfObjectId(2)) });
        document.AddObject(value);
        var output = new MemoryStream();

        var result = document.Save(output, Incremental);

        Text(output).Should().Contain("<</Page 3 0 R /Items [null]>>");
        result.Diagnostics.Contains(PdfDiagnosticCodes.WriteDanglingReference).Should().BeTrue();

        using var other = new PdfReader().Open(Classic());
        var foreign = new PdfDictionary();
        foreign.Set(PdfName.Get("Page"), new PdfReference(new PdfObjectId(3), other.ObjectSource));
        document.AddObject(foreign);
        var refused = new MemoryStream();
        FluentActions.Invoking(() => document.Save(refused, Incremental)).Should().Throw<PdfWriteException>().WithMessage("*another source*");
        refused.Length.Should().Be(0, "the revision is built before a byte is written");
    }

    [Fact]
    public void A_stream_the_caller_set_is_written_with_its_data_and_one_held_directly_as_an_object_of_its_own()
    {
        using var document = new PdfReader().Open(Classic());
        var data = new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes("BT ET")));
        var holder = new PdfDictionary();
        holder.Set(PdfName.Get("Direct"), data);
        holder.Set(PdfName.Get("Again"), data);
        var held = document.AddObject(holder);
        var own = document.AddObject(new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(Encoding.ASCII.GetBytes("q Q"))));
        var output = new MemoryStream();

        var result = document.Save(output, Incremental);

        result.ObjectsWritten.Should().Be(3);
        using var updated = new PdfReader().Open(output.ToArray());
        var written = (PdfDictionary)updated.GetObject(held.Id);
        var direct = written.GetRaw(PdfName.Get("Direct")).Should().BeOfType<PdfReference>().Subject;
        written.GetRaw(PdfName.Get("Again")).Should().BeOfType<PdfReference>().Which.Id.Should().Be(direct.Id, "the same stream of the caller's is one object");
        direct.Id.Number.Should().Be(7, "numbered above every number the file defines or the change set holds");
        Encoding.ASCII.GetString(((PdfStream)updated.GetObject(direct.Id)).Data.GetBytes().Span).Should().Be("BT ET");
        Encoding.ASCII.GetString(((PdfStream)updated.GetObject(own.Id)).Data.GetBytes().Span).Should().Be("q Q");
    }

    [Fact]
    public void A_source_cut_short_since_it_was_read_is_refused_as_it_is_copied()
    {
        var input = Classic();
        using var source = new CutShortSource(input);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.SetInfo(Info("Updated"));
        _ = document.GetObject(3);
        source.CutAt(input.Length - 10);

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Incremental)).Should().Throw<IOException>().WithMessage("*10 bytes short*");
        source.CutAt(input.Length - 1);
        FluentActions.Invoking(() => document.Save(new MemoryStream(), Incremental)).Should().Throw<IOException>().WithMessage("*1 bytes short*");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_update_canceled_at_each_of_its_checks_throws_and_the_next_writes_what_an_uninterrupted_one_writes(bool async)
    {
        var input = LongClassic();
        byte[] expected;
        long checks;

        using (var document = Edited(input))
        {
            expected = await Save(document, default, async);
            checks = document.Reader.LastOperationChecks;
        }

        checks.Should().BeGreaterThan(4, "a check per object, per piece of a stream's data and per piece of the file copied");

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var document = Edited(input);
            await FluentActions.Awaiting(async () => await Save(document, new OperationMonitor(null, default, cancelAt), async))
                .Should().ThrowAsync<OperationCanceledException>($"the update was canceled at its check {cancelAt}");
            (await Save(document, default, async)).Should().Equal(expected, $"an update canceled at check {cancelAt} leaves the document as it was");
        }

        static PdfDocument Edited(byte[] input)
        {
            var document = new PdfReader().Open(input);
            document.SetInfo(Info("Updated"));
            document.AddObject(new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory(new byte[(2 * DocumentRewriter.CopyBufferLength) + 1])));
            return document;
        }
    }

    [Fact]
    public async Task An_asynchronous_update_never_calls_the_streams_synchronous_write_and_writes_what_a_synchronous_one_writes()
    {
        using var document = new PdfReader().Open(LongClassic());
        document.SetInfo(Info("Updated"));
        var synchronous = new MemoryStream();
        _ = document.Save(synchronous, Incremental);
        using var output = new AsyncOnlyWriteStream(yields: true);

        var result = await document.SaveAsync(output, Incremental, cancellationToken: TestContext.Current.CancellationToken);

        output.Written.Should().Equal(synchronous.ToArray());
        result.BytesWritten.Should().Be(synchronous.Length);
        output.AsyncWrites.Should().Be(4, "the file in three pieces of a megabyte at most, then the revision");
    }

    [Fact]
    public void An_update_reports_its_objects_then_the_copy_of_the_file()
    {
        var input = LongClassic();
        using var document = new PdfReader().Open(input);
        document.SetInfo(Info("Updated"));
        var reports = new ProgressRecorder();

        _ = document.Save(new MemoryStream(), Incremental, reports);

        // The write guard reads the history and the signatures first (M04 slice 9): one section, no signature field.
        reports.Reports.Should().Equal(
            new PdfProgress(PdfProgressStage.Enumerating, 0, -1),
            new PdfProgress(PdfProgressStage.Enumerating, 1, 1),
            new PdfProgress(PdfProgressStage.Enumerating, 0, -1),
            new PdfProgress(PdfProgressStage.Enumerating, 0, 0),
            new PdfProgress(PdfProgressStage.Writing, 0, -1),
            new PdfProgress(PdfProgressStage.Writing, 3, 3),
            new PdfProgress(PdfProgressStage.Copying, 0, input.Length),
            new PdfProgress(PdfProgressStage.Copying, DocumentRewriter.CopyBufferLength, input.Length),
            new PdfProgress(PdfProgressStage.Copying, 2L * DocumentRewriter.CopyBufferLength, input.Length),
            new PdfProgress(PdfProgressStage.Copying, input.Length, input.Length));
    }

    [Fact]
    public void A_stream_the_trailer_holds_direct_is_counted_among_the_objects_the_update_reports_writing()
    {
        var input = Encoding.Latin1.GetBytes(Text(Classic()).Replace("/Root 1 0 R", "/Root 1 0 R /Extra <</Length 3>>stream\nabc\nendstream", StringComparison.Ordinal));
        using var document = new PdfReader().Open(input);
        document.SetInfo(Info("Updated"));
        var reports = new ProgressRecorder();

        var result = document.Save(new MemoryStream(), Incremental, reports);

        reports.Reports.Where(report => report.Stage == PdfProgressStage.Writing).Last()
            .Should().Be(new PdfProgress(PdfProgressStage.Writing, result.ObjectsWritten, result.ObjectsWritten));
    }

    [Fact]
    public void An_update_to_a_path_writes_the_file_and_its_revision()
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            using var document = new PdfReader().Open(Classic());
            document.SetInfo(Info("Updated"));
            var target = Path.Combine(directory.FullName, "updated.pdf");
            var expected = new MemoryStream();
            _ = document.Save(expected, Incremental);

            _ = document.Save(target, Incremental);

            File.ReadAllBytes(target).Should().Equal(expected.ToArray());
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static PdfDictionary Info(string title)
    {
        var info = new PdfDictionary();
        info.Set(Title, PdfString.FromText(title));
        return info;
    }

    private static byte[] SetTitle(PdfDocument document, string title, out PdfSaveResult result)
    {
        var info = document.Info?.Clone() ?? new PdfDictionary();
        info.Set(Title, PdfString.FromText(title));
        document.SetInfo(info);
        var output = new MemoryStream();
        result = document.Save(output, Incremental);
        return output.ToArray();
    }

    private static async Task<byte[]> Save(PdfDocument document, OperationMonitor monitor, bool async)
    {
        if (!async)
        {
            var output = new MemoryStream();
            _ = document.SaveUnder(output, Incremental, monitor);
            return output.ToArray();
        }

        using var stream = new AsyncOnlyWriteStream();
        _ = await document.SaveUnderAsync(stream, Incremental, monitor, TestContext.Current.CancellationToken);
        return stream.Written;
    }

    private static TestPdfBuilder Minimal(string catalogEntries = "") => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalogEntries}>>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>");

    private static byte[] Classic(string? trailer = null, string version = "1.7") =>
        Minimal().WithObject(4, "<< /Title (Original) >>").BuildClassic(1, trailerEntries: trailer ?? "/Info 4 0 R", version: version);

    /// <summary>A file of more than two megabytes: copied in three pieces.</summary>
    private static byte[] LongClassic() =>
        Minimal().WithObject(4, "<< /Title (Original) >>").Stream(5, "", new string('x', (2 * DocumentRewriter.CopyBufferLength) + 10)).BuildClassic(1, trailerEntries: "/Info 4 0 R");

    private static byte[] Shape(string shape) => shape switch
    {
        "table" => Classic(),
        "stream" => Minimal().WithObject(4, "<< /Title (Original) >>").BuildWithXRefStream(1, compressedObjects: [2, 3]),
        "hybrid" => HybridFiles.TablesNamingOneStream(1, 1, every: true),
        "updated" => TestPdfBuilder.AppendIncrementalUpdate(Classic(), 1, [(4, "<< /Title (Second) >>")]),
        _ => Corpus.Read("vendor/opf-format-corpus/pdfmaker5-distiller5-va-select-agents.pdf"),
    };

    private static byte[] WithoutStartXRef(byte[] file)
    {
        var text = Text(file);
        var at = text.LastIndexOf("startxref", StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(text[..at] + "%%EOF\n");
    }

    private static long StartXRef(byte[] file)
    {
        var text = Text(file);
        var rest = text[(text.LastIndexOf("startxref", StringComparison.Ordinal) + 10)..];
        return long.Parse(rest[..rest.IndexOf('\n', StringComparison.Ordinal)], CultureInfo.InvariantCulture);
    }

    /// <summary>Gives object <paramref name="number"/> of a classic file the generation <paramref name="generation"/>, in its header and its row.</summary>
    private static byte[] WithGeneration(byte[] file, int number, int generation)
    {
        var text = Text(file).Replace($"\n{number} 0 obj", $"\n{number} {generation} obj", StringComparison.Ordinal);
        var at = text.IndexOf($"\n{number} {generation} obj", StringComparison.Ordinal) + 1;
        var row = at.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n";
        return Encoding.Latin1.GetBytes(text.Replace(row, at.ToString("D10", CultureInfo.InvariantCulture) + $" {generation:D5} n", StringComparison.Ordinal));
    }

    private static string Text(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    private static string Text(MemoryStream stream) => Encoding.Latin1.GetString(stream.ToArray());
}
