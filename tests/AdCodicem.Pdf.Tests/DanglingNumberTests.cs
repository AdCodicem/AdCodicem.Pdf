using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A new object is numbered above every number the file names — defined, named by a trailer, or by a reference inside an
/// object it defines —, so that no reference the file holds to an object it lacks comes to read it (#654); the revision's
/// <c>/Size</c> stays one above the highest number defined.
/// </summary>
public sealed class DanglingNumberTests
{
    private static readonly PdfName First = PdfName.Get("First");
    private static readonly PdfName Title = PdfName.Get("Title");

    private static PdfSaveOptions Incremental { get; } = new() { Mode = PdfSaveMode.Incremental };

    /// <summary>
    /// Objects 1 to 9, <c>/Size 10</c>, and an outline whose <c>/First 10 0 R</c> names nothing: the shape of OCRmyPDF's Kodak
    /// Capture scan, <c>remote/ocrmypdf/kodak-capture-scan-broken-outline.pdf</c>.
    /// </summary>
    internal static byte[] KodakTwin(int padding = 0)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /Type /Outlines /First 10 0 R /Last 4 0 R /Count 1 >>");

        // Padded, objects 5 to 9 are streams of that many bytes each: each read in a window of its own.
        for (var number = 5; number <= 9; number++)
        {
            builder = padding == 0 ? builder.WithObject(number, $"<< /N {number} >>") : builder.Stream(number, $"/N {number}", new string('x', padding));
        }

        return builder.BuildClassic(1);
    }

    [Fact]
    public void An_added_object_takes_no_number_a_dangling_reference_names()
    {
        using var document = new PdfReader().Open(KodakTwin());

        var added = document.AddObject(PdfString.FromText("note"));

        added.Id.Should().Be(new PdfObjectId(11), "the outline's /First names 10, which the file lacks");
        document.GetObject(4).Should().BeOfType<PdfDictionary>().Which.Get(First).Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void An_update_of_the_kodak_shape_leaves_the_dangling_reference_reading_null()
    {
        using var document = new PdfReader().Open(KodakTwin());
        var added = document.AddObject(PdfString.FromText("note"));
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Note"), added);
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = new PdfReader().Open(output.ToArray());
        updated.WasRepaired.Should().BeFalse();
        updated.GetObject(4).Should().BeOfType<PdfDictionary>().Which.Get(First).Should().BeOfType<PdfNull>();
        updated.GetObject(11).Should().BeOfType<PdfString>().Which.ToText().Should().Be("note");
        updated.Reader.Structure.Sections[0].Trailer.GetInteger(PdfName.Size).Should().Be(12, "/Size is one above the highest number defined");
        updated.ObjectNumbers.Should().NotContain(10, "the number between stays undefined");
    }

    [Fact]
    public void A_full_rewrite_of_the_kodak_shape_leaves_the_dangling_reference_out()
    {
        using var document = new PdfReader().Open(KodakTwin());
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Note"), document.AddObject(PdfString.FromText("note")));
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        var result = document.Save(output);

        result.Diagnostics.Contains(PdfDiagnosticCode.WriteDanglingReference).Should().BeTrue();
        using var rewritten = new PdfReader().Open(output.ToArray());
        var outlines = rewritten.Catalog!.GetDictionary(PdfName.Get("Outlines"))!;
        outlines.ContainsKey(First).Should().BeFalse("the reference the file held to nothing is left out, not given the caller's object");
        rewritten.Catalog.Get(PdfName.Get("Note")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("note");
    }

    [Fact]
    public void The_remote_kodak_scan_updated_keeps_its_outlines_dangling_first_reading_null()
    {
        const string File = "remote/ocrmypdf/kodak-capture-scan-broken-outline.pdf";
        Assert.SkipUnless(Corpus.Paths.Contains(File), $"{File} is a remote document this machine did not fetch");
        using var document = new PdfReader().Open(Corpus.Read(File));
        var outlines = (PdfReference)document.Catalog![PdfName.Get("Outlines")]!;
        var first = ((PdfReference)((PdfDictionary)outlines.Resolve())[First]!).Id.Number;
        document.ObjectNumbers.Should().NotContain(first, "the outline's /First dangles");

        var added = document.AddObject(PdfString.FromText("note"));
        var catalog = document.Catalog.Clone();
        catalog.Set(PdfName.Get("Note"), added);
        document.SetObject(((PdfReference)document.Trailer[PdfName.Root]!).Id, catalog);
        var output = new MemoryStream();
        document.Save(output, Incremental);

        added.Id.Number.Should().BeGreaterThan(first);
        using var updated = new PdfReader().Open(output.ToArray());
        ((PdfDictionary)updated.GetObject(outlines.Id)).Get(First).Should().BeOfType<PdfNull>();
        updated.Catalog!.Get(PdfName.Get("Note")).Should().BeOfType<PdfString>();
    }

    [Fact]
    public void An_update_numbers_its_own_objects_above_a_dangling_reference_and_keeps_its_size_to_the_numbers_defined()
    {
        // No number given before the save: the update scans, and numbers the stream a value of the caller's holds above 10.
        using var document = new PdfReader().Open(KodakTwin());
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Extra"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        document.SetObject(new PdfObjectId(1), catalog);

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = new PdfReader().Open(output.ToArray());
        updated.Catalog!.Get(PdfName.Get("Extra")).Should().BeOfType<PdfStream>();
        ((PdfReference)updated.Catalog![PdfName.Get("Extra")]!).Id.Should().Be(new PdfObjectId(11));
        updated.GetObject(4).Should().BeOfType<PdfDictionary>().Which.Get(First).Should().BeOfType<PdfNull>();
        updated.Reader.Structure.Sections[0].Trailer.GetInteger(PdfName.Size).Should().Be(12);
    }

    [Fact]
    public void An_update_that_writes_no_object_of_its_own_keeps_the_size_of_the_numbers_defined()
    {
        using var document = new PdfReader().Open(KodakTwin());
        document.SetObject(new PdfObjectId(5), new PdfDictionary());

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = new PdfReader().Open(output.ToArray());
        updated.Reader.Structure.Sections[0].Trailer.GetInteger(PdfName.Size).Should().Be(10, "the dangling 10 is named, not defined");
    }

    [Fact]
    public void An_update_in_a_stream_numbers_its_cross_reference_stream_above_a_dangling_reference()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 30 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildWithXRefStream(1, compressedObjects: [2, 3]);
        using var document = new PdfReader().Open(input);
        document.SetObject(new PdfObjectId(3), new PdfDictionary());

        var output = new MemoryStream();
        document.Save(output, Incremental);

        using var updated = new PdfReader().Open(output.ToArray());
        updated.Reader.Structure.Sections[0].Offset.Should().Be(Text(output.ToArray()).LastIndexOf("31 0 obj", StringComparison.Ordinal));
        updated.Catalog!.Get(PdfName.Get("Outlines")).Should().BeOfType<PdfNull>();
        updated.Reader.Structure.Sections[0].Trailer.GetInteger(PdfName.Size).Should().Be(32);
    }

    [Fact]
    public void An_update_that_only_raises_the_version_numbers_its_cross_reference_stream_above_a_dangling_reference()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 30 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .BuildWithXRefStream(1, compressedObjects: [2, 3]);
        using var document = new PdfReader().Open(input);

        var output = new MemoryStream();
        document.Save(output, Incremental with { Version = PdfOutputVersion.Pdf20 });

        output.Length.Should().BeGreaterThan(input.Length, "the version is raised through the catalog");
        using var updated = new PdfReader().Open(output.ToArray());
        updated.Reader.Structure.Sections[0].Offset.Should().Be(Text(output.ToArray()).LastIndexOf("31 0 obj", StringComparison.Ordinal));
        updated.Catalog!.Get(PdfName.Get("Outlines")).Should().BeOfType<PdfNull>();
    }

    [Fact]
    public void A_new_information_dictionary_takes_no_number_the_trailers_root_names()
    {
        // iPRES 2017 T02-01-001: the trailer's /Root names 5, which no object defines.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /Producer (hand) >>")
            .BuildClassic(5);
        using var document = new PdfReader().Open(input);
        var info = new PdfDictionary();
        info.Set(Title, PdfString.FromText("Updated"));

        document.SetInfo(info);

        ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number.Should().Be(6);
        var output = new MemoryStream();
        document.Save(output, Incremental);
        using var updated = new PdfReader().Open(output.ToArray());
        updated.Info.GetText(Title).Should().Be("Updated");
        updated.Catalog.Should().NotBeSameAs(updated.Info);
        updated.Catalog?.GetText(Title).Should().BeNull("the catalog is not the information dictionary");
    }

    [Theory]
    [InlineData("[1 20 0 R]")]
    [InlineData("<< /A 20 0 R >>")]
    [InlineData("<< /A [(x) << /B [1 20 0 R] >>] >>")]
    [InlineData("20 0 R")]
    public void A_reference_anywhere_inside_an_object_is_named(string body)
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, body)
            .BuildClassic(1);
        using var document = new PdfReader().Open(input);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(21);
    }

    [Fact]
    public void A_reference_inside_a_streams_dictionary_is_named()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, "/Resources << /Font 20 0 R >>", "BT ET")
            .BuildClassic(1);
        using var document = new PdfReader().Open(input);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(21);
    }

    [Fact]
    public void A_reference_under_more_containers_than_the_walk_first_has_room_for_is_named()
    {
        // The reference sits in the first of forty arrays: the bottom of the walk's array once it has grown past its room.
        var arrays = new StringBuilder("[[20 0 R]");

        for (var i = 1; i < 40; i++)
        {
            arrays.Append(" [").Append(i).Append(']');
        }

        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, arrays.Append(']').ToString())
            .BuildClassic(1);
        using var document = new PdfReader().Open(input);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(21);
    }

    [Fact]
    public void A_reference_inside_a_compressed_object_is_named()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [40 0 R] >>")
            .BuildWithXRefStream(1, compressedObjects: [2, 3]);
        using var document = new PdfReader().Open(input);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(41);
    }

    [Fact]
    public void The_object_stream_a_compressed_entry_names_is_named_though_nothing_defines_it()
    {
        // Object 4's entry places it in object stream 9, which no entry defines and /Size leaves out.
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
        Row(2, 9, 0);
        Write($"3 0 obj\n<< /Type /XRef /Size 5 /W [1 4 2] /Root 1 0 R /Length {rows.Length} >>\nstream\n");
        file.Write(rows.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{offsets[3]}\n%%EOF\n");
        using var document = new PdfReader().Open(file.ToArray());
        document.ObjectNumbers.Should().NotContain(9);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(10);
    }

    [Fact]
    public void An_objects_size_entry_claims_no_number()
    {
        // A /Size an object holds — a function's, or a writer's own key — is no trailer's.
        using var document = new PdfReader().Open(Small(trailer: null, extra: "<< /Size 50 >>"));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(6);
    }

    [Fact]
    public void A_reference_in_the_trailer_is_named()
    {
        using var document = new PdfReader().Open(Small(trailer: "/Info 20 0 R"));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(21);
    }

    [Theory]
    [InlineData("/Prev 297298 0 R")]
    [InlineData("/XRefStm 297298 0 R")]
    public void A_reference_where_a_trailer_holds_an_offset_names_no_number(string entry)
    {
        // An offset written as a reference, as a linearized tiff2pdf scan's first trailer holds /Prev 297298 0 R: its number
        // is a byte offset, not an object's.
        using var document = new PdfReader().Open(Small(trailer: entry + " /Info 4 0 R"));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(5);
    }

    [Theory]
    [InlineData("/Prev 50 0 R")]
    [InlineData("/XRefStm 50 0 R")]
    public void A_reference_where_a_cross_reference_streams_dictionary_holds_an_offset_names_no_number(string entry)
    {
        // The stream's dictionary is its section's trailer, walked again as the object the index defines.
        var file = new MemoryStream();
        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));
        Write("%PDF-1.5\n");
        var one = file.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var two = file.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        var three = file.Position;
        byte[] rows = [0, 0, 0, 255, 1, 0, (byte)one, 0, 1, 0, (byte)two, 0, 1, 0, (byte)three, 0];
        Write($"3 0 obj\n<< /Type /XRef /Size 4 /W [1 2 1] /Root 1 0 R {entry} /Length {rows.Length} >>\nstream\n");
        file.Write(rows);
        Write($"\nendstream\nendobj\nstartxref\n{three}\n%%EOF\n");
        three.Should().BeLessThan(256, "each offset fits the row's byte");
        using var document = new PdfReader().Open(file.ToArray());

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(4);
    }

    [Theory]
    [InlineData("/Type /XObject /Subtype /Form /Prev 20 0 R")]
    [InlineData("/Prev 20 0 R")]
    public void A_prev_in_a_stream_that_is_no_cross_reference_stream_is_named(string dictionary)
    {
        // Only a cross-reference stream's dictionary is a section's trailer.
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .Stream(3, dictionary, "data")
            .BuildClassic(1));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(21);
    }

    [Fact]
    public void An_outline_items_prev_is_named_as_any_reference_inside_an_object()
    {
        // Only a trailer's /Prev is an offset: an outline item's names its previous sibling, an object.
        using var document = new PdfReader().Open(Small(extra: "<< /Title (Item) /Prev 20 0 R >>"));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(21);
    }

    [Fact]
    public void A_reference_in_an_older_trailer_is_named()
    {
        // The newer trailer's /Info hides the older one's from the merged trailer: only the older section names 30.
        var updated = TestPdfBuilder.AppendIncrementalUpdate(Small(trailer: "/Info 30 0 R"), 1, [(4, "<< /Title (Second) >>")]);
        var text = Text(updated);
        var at = text.LastIndexOf("/Prev", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text[..at] + "/Info 4 0 R " + text[at..]));
        ((PdfReference)document.Trailer[PdfName.Info]!).Id.Number.Should().Be(4);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(31);
    }

    [Fact]
    public void A_reference_in_the_trailer_a_rebuild_found_is_named()
    {
        var text = Text(Small(trailer: "/Info 20 0 R"));
        var at = text.LastIndexOf("startxref", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text[..at] + "%%EOF\n"));
        document.WasRepaired.Should().BeTrue();

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(21);
    }

    [Theory]
    [InlineData("30", 30)]
    [InlineData("0", 5)]
    [InlineData("-3", 5)]
    [InlineData("-9223372036854775808", 5)]
    public void A_trailers_size_claims_the_numbers_below_it(string size, int expected)
    {
        var text = Text(Small()).Replace("/Size 5", $"/Size {size}", StringComparison.Ordinal);
        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(expected);
    }

    [Fact]
    public void A_change_at_the_last_object_number_leaves_none_to_give()
    {
        // A huge number the file names is left out (#662): only the caller's own can take the last number.
        using var document = new PdfReader().Open(Small());
        document.SetObject(new PdfObjectId(int.MaxValue), PdfNull.Instance);
        var value = new PdfDictionary();
        value.Set(PdfName.Get("Extra"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        document.SetObject(new PdfObjectId(4), value);

        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("*No object number is left*");
        FluentActions.Invoking(() => document.Save(new MemoryStream(), Incremental)).Should().Throw<InvalidOperationException>().WithMessage("*Every object number is taken*");
    }

    [Fact]
    public void Numbers_taken_together_are_given_all_or_none()
    {
        // The caller's own object takes number 2147483645: two numbers are left, and three are refused without one taken —
        // an edit takes the numbers it needs before its first change (#935).
        using var document = new PdfReader().Open(Small());
        document.SetObject(new PdfObjectId(int.MaxValue - 2), PdfNull.Instance);
        var version = document.ChangeVersion;

        FluentActions.Invoking(() => document.NumberObjects(3)).Should().Throw<InvalidOperationException>().WithMessage("*No object number is left*");
        document.ChangeVersion.Should().Be(version, "nothing is recorded");

        var taken = document.NumberObjects(2);

        taken.Should().Equal(new PdfObjectId(int.MaxValue - 1), new PdfObjectId(int.MaxValue));
        document.GetObject(int.MaxValue).Should().Be(PdfNull.Instance, "a number taken reads as null until set");
        document.Changes!.TryGet(int.MaxValue, out var change).Should().BeTrue();
        change.Kind.Should().Be(PdfChangeKind.Added);
        document.SetObject(taken[0], PdfInteger.Create(7));
        document.Changes.TryGet(int.MaxValue - 1, out change).Should().BeTrue();
        change.Kind.Should().Be(PdfChangeKind.Added, "a value set in a number taken is still an object added");
        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<InvalidOperationException>().WithMessage("*No object number is left*");
    }

    [Fact]
    public void Taking_no_number_starts_no_edit()
    {
        using var document = new PdfReader().Open(Small());

        document.NumberObjects(0).Should().BeEmpty();
        document.Changes.Should().BeNull();
    }

    [Fact]
    public void A_reference_inside_a_value_of_the_callers_is_the_callers()
    {
        using var document = new PdfReader().Open(Small());
        var value = new PdfDictionary();
        value.Set(PdfName.Get("Next"), new PdfReference(new PdfObjectId(50), document.ObjectSource));
        document.SetObject(new PdfObjectId(4), value);

        document.AddObject(PdfNull.Instance).Id.Number.Should().Be(5);
    }

    [Fact]
    public void A_guard_thrown_through_while_the_objects_are_scanned_gives_no_number_and_keeps_nothing()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "[[[[[[20 0 R]]]]]]")
            .BuildClassic(1);
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxNestingDepth = 4 } }).Open(input);

        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<PdfLimitExceededException>();
        FluentActions.Invoking(() => document.AddObject(PdfNull.Instance)).Should().Throw<PdfLimitExceededException>("the scan kept nothing, and runs again");
        document.Changes!.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_canceled_save_stops_the_scan_and_the_next_save_scans_again()
    {
        using var source = new CallbackSource(KodakTwin(padding: 512 * 1024));
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.SetObject(new PdfObjectId(5), new PdfDictionary { });
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Get("Extra"), new PdfStream(new PdfDictionary(), PdfStreamData.FromMemory("abc"u8.ToArray())));
        document.SetObject(new PdfObjectId(1), catalog);
        var stages = new List<PdfProgressStage>();
        using var cancellation = new CancellationTokenSource();

        // The write guard's reads — the history and the signatures, kept once read — are made first, so that the first read
        // the save makes is the scan's (M04 slice 9).
        _ = document.GetSignatures(cancellationToken: TestContext.Current.CancellationToken);
        var readsAfter = -1;
        source.OnNextRead = () =>
        {
            cancellation.Cancel();
            readsAfter = 0;
            source.OnEveryRead = () => readsAfter++;
        };

        FluentActions.Invoking(() => document.Save(new MemoryStream(), Incremental, new Progress(stages), cancellation.Token)).Should().Throw<OperationCanceledException>();
        stages.Should().BeEmpty("the scan stopped before the update wrote anything");
        readsAfter.Should().BeGreaterThanOrEqualTo(0).And.BeLessThan(ReadsOfAScan(), "the scan reads no further object once canceled");
        source.OnEveryRead = null;

        var output = new MemoryStream();
        document.Save(output, Incremental);
        using var updated = new PdfReader().Open(output.ToArray());
        ((PdfReference)updated.Catalog![PdfName.Get("Extra")]!).Id.Should().Be(new PdfObjectId(11));
    }

    private static byte[] Small(string? trailer = null, string? extra = null)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /Title (Original) >>");
        return (extra is null ? builder : builder.WithObject(5, extra)).BuildClassic(1, trailerEntries: trailer);
    }

    private static string Text(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    /// <summary>How many reads the padded Kodak twin's scan makes after its first, as the first number given makes it.</summary>
    private static int ReadsOfAScan()
    {
        using var source = new CallbackSource(KodakTwin(padding: 512 * 1024));
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.SetObject(new PdfObjectId(5), new PdfDictionary());
        _ = ((PdfDictionary)document.GetObject(1)).Clone();
        var reads = 0;
        source.OnNextRead = () => source.OnEveryRead = () => reads++;
        _ = document.AddObject(PdfNull.Instance);
        return reads;
    }

    /// <summary>Records each stage a progress report names, synchronously.</summary>
    private sealed class Progress(List<PdfProgressStage> stages) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => stages.Add(value.Stage);
    }
}
