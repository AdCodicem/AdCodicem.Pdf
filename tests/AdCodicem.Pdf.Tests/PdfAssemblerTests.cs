using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's eleventh slice: the assembly service plans a document made of parts — a file, a stream, an open document — then writes
/// it, the pages each part names following one another in order.
/// </summary>
public class PdfAssemblerTests
{
    private readonly PdfAssembler _assembler = new();

    [Fact]
    public void Parts_from_a_file_a_stream_and_an_open_document_follow_one_another()
    {
        var path = System.IO.Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, Bytes(3, 'a'));
            using var open = new PdfReader().Open(Bytes(4, 'c'));
            var streams = new List<TrackingStream>();
            var parts = new[]
            {
                PdfAssemblyPart.FromFile(path),
                PdfAssemblyPart.FromStream(() => Track(streams, Bytes(2, 'b')), new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] }),
                PdfAssemblyPart.FromDocument(open, new PdfAssemblyPartOptions { Pages = [2..4, 0] }),
            };

            var plan = _assembler.Analyze(parts);

            plan.PageCount.Should().Be(7);
            plan.Parts.Select(p => (p.SourcePageCount, p.PageCount)).Should().Equal((3, 3), (2, 1), (4, 3));
            plan.Parts[1].Part.Should().BeSameAs(parts[1]);
            plan.Parts.Should().NotBeAssignableTo<PdfAssemblyPartPlan[]>("a plan is immutable");
            streams.Should().ContainSingle().Which.Disposed.Should().BeTrue("the analysis closes what it opened");

            using var merged = Write(plan);

            Marks(merged).Should().Equal("a0", "a1", "a2", "b1", "c2", "c3", "c0");
            streams.Should().HaveCount(3, "the write opens a part again for the merges' analysis, then for its copy")
                .And.OnlyContain(s => s.Disposed, "the write closes what it opened");
            open.Pages.Count.Should().Be(4, "a document the caller gave is read, and left open");
            File.Delete(path);
            File.Exists(path).Should().BeFalse("the file the part read was closed");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_certified_part_is_written_only_where_the_save_options_allow_voiding_its_certification()
    {
        var certified = PdfAssemblyPart.FromFile(Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf"));
        var output = new MemoryStream();

        FluentActions.Invoking(() => _assembler.Analyze([certified])).Should().Throw<PdfSignatureInvalidationException>("the plan refuses it, before a byte is written");

        var insisting = new PdfAssembler(new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { AllowInvalidatingSignatures = true } });
        var report = insisting.Write(insisting.Analyze([certified]), output);

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.CertificationVoided);
        report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.SignatureNotCarried);
    }

    [Fact]
    public void The_same_parts_write_the_same_bytes()
    {
        using var first = new PdfReader().Open(Bytes(5, 'a'));
        using var second = new PdfReader().Open(Bytes(3, 'b'));
        var plan = _assembler.Analyze([PdfAssemblyPart.FromDocument(first), PdfAssemblyPart.FromDocument(second)]);

        using var one = new MemoryStream();
        using var two = new MemoryStream();
        _ = _assembler.Write(plan, one);
        _ = new PdfAssembler().Write(_assembler.Analyze([PdfAssemblyPart.FromDocument(first), PdfAssemblyPart.FromDocument(second)]), two);

        two.ToArray().Should().Equal(one.ToArray());
    }

    [Fact]
    public void The_report_names_the_part_an_entry_is_about()
    {
        using var first = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Next 4 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));
        using var second = new PdfReader().Open(Bytes(1, 'b'));
        var page = new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] };

        var report = _assembler.Write(_assembler.Analyze([PdfAssemblyPart.FromDocument(second), PdfAssemblyPart.FromDocument(first, page)]), new MemoryStream());

        report.Entries.Should().ContainSingle(e => e.Code == PdfOperationCode.PageReferenceDropped).Which.Part.Should().Be(1);
    }

    [Fact]
    public void The_write_follows_the_save_options()
    {
        using var document = new PdfReader().Open(Bytes(2, 'a'));
        var assembler = new PdfAssembler(new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 } });

        using var output = new MemoryStream();
        _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromDocument(document)]), output);

        Encoding.ASCII.GetString(output.ToArray(), 0, 8).Should().Be("%PDF-2.0");
    }

    [Fact]
    public void A_part_is_opened_under_the_reader_options()
    {
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = new PdfReaderOptions { ThrowOnEncrypted = true } });

        var act = () => assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(Encrypted()))]);

        act.Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void The_analysis_reports_its_pages_and_stops_when_canceled()
    {
        using var first = new PdfReader().Open(Bytes(2, 'a'));
        using var second = new PdfReader().Open(Bytes(3, 'b'));
        var reports = new List<PdfProgress>();

        _ = _assembler.Analyze([PdfAssemblyPart.FromDocument(first), PdfAssemblyPart.FromDocument(second)], new SynchronousProgress(reports.Add));

        reports[0].Should().Be(new PdfProgress(PdfProgressStage.Analyzing, 0, -1));
        reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Analyzing, 5, 5));

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var analyze = () => _assembler.Analyze([PdfAssemblyPart.FromDocument(first)], null, canceled.Token);
        analyze.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void The_write_reports_its_pages_and_stops_when_canceled()
    {
        using var document = new PdfReader().Open(Bytes(3, 'a'));
        var plan = _assembler.Analyze([PdfAssemblyPart.FromDocument(document)]);
        var reports = new List<PdfProgress>();

        _ = _assembler.Write(plan, new MemoryStream(), new SynchronousProgress(reports.Add));

        reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Writing, 3, 3));

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var write = () => _assembler.Write(plan, new MemoryStream(), null, canceled.Token);
        write.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_part_that_changed_since_its_analysis_is_refused()
    {
        using var document = new PdfReader().Open(Bytes(3, 'a'));
        var plan = _assembler.Analyze([PdfAssemblyPart.FromDocument(document)]);
        document.Pages.RemoveAt((PdfPageIndex)0);

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<ArgumentException>().WithMessage("Part 0 has 2 pages, and the plan counted 3*").WithParameterName("plan");
    }

    [Fact]
    public void A_plan_no_assembler_made_is_refused()
    {
        var act = () => _assembler.Write(Substitute.For<IPdfAssemblyPlan>(), new MemoryStream());

        act.Should().Throw<ArgumentException>().WithParameterName("plan");
        FluentNull(() => _assembler.Write(null!, new MemoryStream()), "plan");
        FluentNull(() => _assembler.Write(Substitute.For<IPdfAssemblyPlan>(), null!), "output");
    }

    [Fact]
    public void Parts_that_take_no_page_are_refused()
    {
        FluentNull(() => _assembler.Analyze(null!), "parts");
        FluentNull(() => _assembler.Analyze([null!]), "parts");

        var none = () => _assembler.Analyze([]);
        none.Should().Throw<ArgumentException>().WithParameterName("parts");

        var empty = () => _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(Bytes(0, 'a')))]);
        empty.Should().Throw<ArgumentException>().WithMessage("Part 0 takes no page*").WithParameterName("parts");
    }

    [Fact]
    public void A_page_a_part_lacks_or_names_twice_is_refused()
    {
        using var document = new PdfReader().Open(Bytes(3, 'a'));

        Analyzing(document, new PdfPageRange((PdfPageIndex)1, (PdfPageIndex)3)).Should().Throw<ArgumentOutOfRangeException>()
            .WithMessage("Part 1 names page 4, past the last page, 3.*").WithParameterName("parts");
        Analyzing(document, new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)1), PdfPageRange.Of((PdfPageIndex)1)).Should().Throw<ArgumentException>()
            .WithMessage("Part 1 names page 2 twice*").WithParameterName("parts");
        Analyzing(document, new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)2), new((PdfPageIndex)0, (PdfPageIndex)2)).Should().Throw<ArgumentException>()
            .WithMessage("Part 1 names page 1 twice*");

        using var one = new PdfReader().Open(Bytes(1, 'b'));
        var single = () => _assembler.Analyze([PdfAssemblyPart.FromDocument(one, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] })]);
        single.Should().Throw<ArgumentOutOfRangeException>().WithMessage("Part 0 names page 2, past the last page, 1.*");
    }

    [Fact]
    public void A_part_whose_document_another_library_opened_or_whose_factory_gives_nothing_is_refused()
    {
        var foreign = () => _assembler.Analyze([PdfAssemblyPart.FromDocument(Substitute.For<IPdfDocument>())]);
        foreign.Should().Throw<ArgumentException>().WithParameterName("parts");

        var nothing = () => _assembler.Analyze([PdfAssemblyPart.FromStream(() => null!)]);
        nothing.Should().Throw<InvalidOperationException>();

        var disposed = new PdfReader().Open(Bytes(1, 'a'));
        disposed.Dispose();
        var closed = () => _assembler.Analyze([PdfAssemblyPart.FromDocument(disposed)]);
        closed.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_stream_whose_document_cannot_be_opened_is_disposed()
    {
        var streams = new List<TrackingStream>();

        var act = () => _assembler.Analyze([PdfAssemblyPart.FromStream(() => Track(streams, Encrypted()))]);

        act.Should().Throw<PdfEncryptedException>();
        streams.Should().ContainSingle().Which.Disposed.Should().BeTrue();
    }

    [Fact]
    public void The_options_are_checked_as_they_are_set()
    {
        new PdfAssembler().Options.Should().BeSameAs(PdfAssemblyOptions.Default);
        PdfAssemblyOptions.Default.ReaderOptions.Should().BeSameAs(PdfReaderOptions.Default);
        PdfAssemblyOptions.Default.SaveOptions.Should().BeSameAs(PdfSaveOptions.Default);

        var incremental = () => new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { Mode = PdfSaveMode.Incremental } };
        incremental.Should().Throw<ArgumentException>().WithParameterName("SaveOptions");
        FluentNull(() => new PdfAssemblyOptions { SaveOptions = null! }, "SaveOptions");
        FluentNull(() => new PdfAssemblyOptions { ReaderOptions = null! }, "ReaderOptions");

        var classic = () => new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate, CrossReference = PdfCrossReferenceFormat.Table } };
        classic.Should().Throw<ArgumentException>().WithParameterName("SaveOptions");
        _ = new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate } };
        _ = new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { CrossReference = PdfCrossReferenceFormat.Table } };
    }

    [Fact]
    public void A_part_takes_every_page_or_a_selection_that_names_one()
    {
        PdfAssemblyPartOptions.Default.Pages.Should().BeNull();
        new PdfAssemblyPartOptions { Pages = null }.Pages.Should().BeNull();
        new PdfAssemblyPartOptions { Pages = [1] }.Should().Be(new PdfAssemblyPartOptions { Pages = PdfPageSelection.Parse("2") }, "a selection is compared by its items");

        var empty = () => new PdfAssemblyPartOptions { Pages = [] };
        empty.Should().Throw<ArgumentException>().WithParameterName("Pages");

        using var document = new PdfReader().Open(Bytes(3, 'a'));
        var none = () => _assembler.Analyze([PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = PdfPageSelection.Parse("1-2,!z-1") })]);
        none.Should().Throw<ArgumentException>().WithParameterName("parts").WithMessage("Part 0 takes no page: its selection, 1-2,!z-1, names none of its document's.*");
    }

    [Fact]
    public void A_part_says_where_its_pages_come_from()
    {
        Func<Stream> open = () => new MemoryStream();
        using var document = new PdfReader().Open(Bytes(1, 'a'));

        var file = PdfAssemblyPart.FromFile("a.pdf");
        var stream = PdfAssemblyPart.FromStream(open);
        var given = PdfAssemblyPart.FromDocument(document, PdfAssemblyPartOptions.Default);

        (file.Source, file.Path, file.OpenStream, file.Document).Should().Be((PdfAssemblyPartSource.File, "a.pdf", null, null));
        (stream.Source, stream.Path, stream.OpenStream, stream.Document).Should().Be((PdfAssemblyPartSource.Stream, null, open, null));
        (given.Source, given.Path, given.OpenStream, given.Document).Should().Be((PdfAssemblyPartSource.Document, null, null, document));
        file.Options.Should().BeSameAs(PdfAssemblyPartOptions.Default);

        FluentNull(() => PdfAssemblyPart.FromFile(null!), "path");
        var blank = () => PdfAssemblyPart.FromFile(string.Empty);
        blank.Should().Throw<ArgumentException>().WithParameterName("path");
        FluentNull(() => PdfAssemblyPart.FromStream(null!), "openStream");
        FluentNull(() => PdfAssemblyPart.FromDocument(null!), "document");
    }

    [Fact]
    public void A_range_is_never_reversed()
    {
        var range = new PdfPageRange((PdfPageIndex)2, (PdfPageIndex)5);

        (range.First, range.Last, range.Count).Should().Be(((PdfPageIndex)2, (PdfPageIndex)5, 4));
        PdfPageRange.Of((PdfPageIndex)7).Count.Should().Be(1);

        var reversed = () => new PdfPageRange((PdfPageIndex)3, (PdfPageIndex)2);
        reversed.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("last");

        var widest = new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)(int.MaxValue - 1));
        widest.Count.Should().Be(int.MaxValue);
        var past = () => new PdfPageRange((PdfPageIndex)0, (PdfPageIndex)int.MaxValue);
        past.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("last");
    }

    [Fact]
    public void A_page_object_the_tree_lists_twice_is_refused_before_a_byte_is_written()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));

        var all = () => _assembler.Analyze([PdfAssemblyPart.FromDocument(document)]);
        all.Should().Throw<ArgumentException>().WithMessage("Part 0 takes page 1, a page object its tree lists twice*").WithParameterName("parts");

        var plan = _assembler.Analyze([PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] })]);
        plan.PageCount.Should().Be(1, "one index of the page object is taken once");
    }

    [Fact]
    public void An_encrypted_part_is_refused_by_the_analysis()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Encrypted());

        var act = () => _assembler.Analyze([PdfAssemblyPart.FromDocument(document)]);

        act.Should().Throw<PdfEncryptedException>().WithMessage("Part 0 is encrypted*");
    }

    [Fact]
    public void A_file_or_a_stream_given_as_several_parts_is_one_document()
    {
        // Each part copies the page the other's named destination goes to: one document, read once, keeps both.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Dests << /a [3 0 R /Fit] /b [4 0 R /Fit] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1);
        var path = System.IO.Path.GetTempFileName();
        var first = new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] };
        var second = new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] };
        Func<Stream> open = () => new MemoryStream(bytes);

        try
        {
            File.WriteAllBytes(path, bytes);

            foreach (var parts in new[]
            {
                new[] { PdfAssemblyPart.FromFile(path, first), PdfAssemblyPart.FromFile(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, ".", System.IO.Path.GetFileName(path)), second) },
                [PdfAssemblyPart.FromStream(open, first), PdfAssemblyPart.FromStream(open, second)],
            })
            {
                var report = _assembler.Write(_assembler.Analyze(parts), new MemoryStream());

                report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved, "each destination's page is copied by one part of its document");
            }

            var apart = _assembler.Write(_assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes), first), PdfAssemblyPart.FromStream(() => new MemoryStream(bytes), second)]), new MemoryStream());
            apart.Entries.Count(entry => entry.Code == PdfOperationCode.NamedDestinationRemoved).Should().Be(2, "two factories are two documents, each lacking a page");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_file_part_that_changed_since_its_analysis_is_refused_and_closed()
    {
        var path = System.IO.Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, Bytes(3, 'a'));
            var plan = _assembler.Analyze([PdfAssemblyPart.FromFile(path)]);
            File.WriteAllBytes(path, Edited(Bytes(3, 'a'), "/Kids [3 0 R 5 0 R 7 0 R ] /Count 3", "/Kids [3 0 R 5 0 R ]       /Count 2"));

            var act = () => _assembler.Write(plan, new MemoryStream());

            act.Should().Throw<ArgumentException>().WithMessage("Part 0 has 2 pages, and the plan counted 3*");
            File.Delete(path);
            File.Exists(path).Should().BeFalse("the file the write opened was closed");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_file_part_whose_pages_are_no_longer_those_found_is_refused_by_the_plan()
    {
        var path = System.IO.Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, Bytes(2, 'a'));
            var plan = _assembler.Analyze([PdfAssemblyPart.FromFile(path)]);
            File.WriteAllBytes(path, Moved());

            var act = () => _assembler.Write(plan, new MemoryStream());

            act.Should().Throw<ArgumentException>().WithMessage("A part no longer gives the pages the plan found*").WithParameterName("plan")
                .WithInnerException<ArgumentException>().WithParameterName("indexes");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_write_that_fails_on_a_part_closes_those_it_opened()
    {
        var streams = new List<TrackingStream>();
        var calls = 0;
        var plan = _assembler.Analyze(
        [
            PdfAssemblyPart.FromStream(() => Track(streams, Bytes(1, 'a'))),
            PdfAssemblyPart.FromStream(() => ++calls == 1 ? new MemoryStream(Bytes(1, 'b')) : null!),
        ]);
        streams.Clear();

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<InvalidOperationException>();
        streams.Should().ContainSingle().Which.Disposed.Should().BeTrue();
    }

    [Fact]
    public void A_part_whose_stream_fails_to_close_leaves_the_others_closed()
    {
        var streams = new List<TrackingStream>();
        var calls = 0;
        var plan = _assembler.Analyze(
        [
            PdfAssemblyPart.FromStream(() => Track(streams, Bytes(1, 'a'))),
            PdfAssemblyPart.FromStream(() => ++calls == 1 ? new MemoryStream(Bytes(1, 'b')) : new FailingStream(Bytes(1, 'b'))),
        ]);
        streams.Clear();

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<IOException>();
        streams.Should().ContainSingle("the first part is closed before the second opens").Which.Disposed.Should().BeTrue();
    }

    [Theory]
    [InlineData("/Dests << /x [3 0 R /Fit] >>")]
    [InlineData("/AcroForm << /Fields [] >>")]
    public void A_part_that_lost_what_its_analysis_read_before_its_copy_is_refused(string entry)
    {
        var calls = 0;
        var plan = _assembler.Analyze(
        [
            PdfAssemblyPart.FromStream(() => new MemoryStream(Bytes(1, 'a'))),
            PdfAssemblyPart.FromStream(() => new MemoryStream(++calls < 3 ? With(entry) : With(new string(' ', entry.Length)))),
        ]);

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<ArgumentException>().WithParameterName("plan").WithMessage("A part changed since it was analyzed*");
    }

    [Fact]
    public void A_part_whose_joined_field_is_no_dictionary_at_its_copy_is_refused()
    {
        // The second part's Nom, a field merged with its widget, joins the first's: its actions are parted as it is copied,
        // when it is no longer a dictionary. The file keeps its length and its offsets, which the plan holds it to.
        const string Joined = "<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (2) /Rect [0 0 1 1] /P 3 0 R /AA << /K << /S /JavaScript /JS (k) >> >> >>";
        var calls = 0;
        var assembler = new PdfAssembler(new PdfAssemblyOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });
        var plan = assembler.Analyze(
        [
            PdfAssemblyPart.FromStream(() => new MemoryStream(Field("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (1) /Rect [0 0 1 1] /P 3 0 R >>"))),
            PdfAssemblyPart.FromStream(() => new MemoryStream(Field(++calls < 3 ? Joined : "(gone)".PadRight(Joined.Length)))),
        ]);

        var act = () => assembler.Write(plan, new MemoryStream());

        act.Should().Throw<ArgumentException>().WithParameterName("plan").WithMessage("A part changed since it was analyzed: a field or a widget*");

        static byte[] Field(string body) => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>")
            .WithObject(5, body)
            .BuildClassic(rootNumber: 1);
    }

    [Fact]
    public void A_part_opened_again_writes_a_destination_whose_operand_is_an_object_of_its_own()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .Stream(4, string.Empty, "a0")
            .WithObject(5, "<< /Type /Outlines /First 6 0 R /Last 6 0 R /Count 1 >>")
            .WithObject(6, "<< /Title (One) /Parent 5 0 R /Dest 8 0 R >>")
            .WithObject(7, "5")
            .WithObject(8, "[0 /XYZ 7 0 R null null]")
            .BuildClassic(rootNumber: 1);
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes))]);

        using var merged = Write(plan);

        merged.Pages.Count.Should().Be(1);
        merged.Catalog!.GetDictionary(PdfName.Get("Outlines")).Should().NotBeNull();
    }

    [Fact]
    public void A_part_opened_again_with_other_pages_is_refused_and_closed()
    {
        var streams = new List<TrackingStream>();
        var calls = 0;
        var other = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1);
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => Track(streams, ++calls == 1 ? Bytes(2, 'a') : other))]);

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<ArgumentException>().WithParameterName("plan");
        streams.Should().HaveCount(2).And.OnlyContain(stream => stream.Disposed);
    }

    [Fact]
    public void A_part_encrypted_since_its_analysis_is_refused_and_closed()
    {
        var streams = new List<TrackingStream>();
        var calls = 0;
        var encrypted = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [4 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1, trailerEntries: "/Encrypt 3 0 R /ID [<01> <01>]");
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => Track(streams, ++calls == 1 ? Bytes(1, 'a') : encrypted))]);

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<PdfEncryptedException>();
        streams.Should().HaveCount(2).And.OnlyContain(stream => stream.Disposed);
    }

    [Theory]
    [InlineData("/Names << /JavaScript << /Names [(a) 5 0 R] >> >>", "<< /S /JavaScript /JS (x) /Next << /S /GoTo /D [0 /Fit] >> >>")]
    [InlineData("/Names << /JavaScript << /Names [(a) 5 0 R] >> >>", "<< /S /JavaScript /JS (x) /Next << /S /GoTo /D [3 0 R /Fit] /SD [6 0 R /Fit] >> >>")]
    [InlineData("/MyKey 5 0 R", "<< /S /GoTo /D [0 /Fit] >>")]
    public void A_destination_a_merge_after_the_destinations_carries_is_rewritten_with_its_part(string entry, string action)
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entry} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .Stream(4, string.Empty, "a0")
            .WithObject(5, action)
            .WithObject(6, "<< /Type /StructElem /S /P >>")
            .BuildClassic(rootNumber: 1);
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes)), PdfAssemblyPart.FromStream(() => new MemoryStream(Bytes(1, 'b')))]);

        using var merged = Write(plan);

        merged.Pages.Count.Should().Be(2, "the part's catalog is carried while its copier writes, after the destinations' merge collected it");
    }

    [Fact]
    public void An_asynchronous_write_refuses_at_the_call_what_no_write_takes()
    {
        FluentNull(() => _ = _assembler.WriteAsync(null!, new MemoryStream()).AsTask(), "plan");
        FluentNull(() => _ = _assembler.WriteAsync(Substitute.For<IPdfAssemblyPlan>(), null!).AsTask(), "output");

        Action foreign = () => _ = _assembler.WriteAsync(Substitute.For<IPdfAssemblyPlan>(), new MemoryStream()).AsTask();

        foreign.Should().Throw<ArgumentException>().WithParameterName("plan");
    }

    [Fact]
    public async Task An_asynchronous_write_refuses_a_part_that_changed_under_the_plan()
    {
        var calls = 0;
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(++calls < 3 ? With("/Dests << /x [3 0 R /Fit] >>") : With(string.Empty)))]);

        var act = async () => await _assembler.WriteAsync(plan, new AsyncOnlyWriteStream(yields: true), cancellationToken: TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<ArgumentException>()).WithParameterName("plan");
    }

    [Fact]
    public async Task An_asynchronous_write_whose_pages_moved_names_the_plan()
    {
        var calls = 0;
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(++calls == 1 ? Bytes(2, 'a') : Moved()))]);

        var act = async () => await _assembler.WriteAsync(plan, new AsyncOnlyWriteStream(), cancellationToken: TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<ArgumentException>()).WithMessage("A part no longer gives the pages the plan found*").WithParameterName("plan");
    }

    [Fact]
    public async Task An_asynchronous_write_canceled_before_it_starts_writes_nothing()
    {
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(Bytes(2, 'a')))]);
        var output = new AsyncOnlyWriteStream();

        var act = async () => await _assembler.WriteAsync(plan, output, cancellationToken: new CancellationToken(canceled: true));

        await act.Should().ThrowAsync<OperationCanceledException>();
        output.AsyncWrites.Should().Be(0);
    }

    /// <summary>A one-page document whose catalog holds <paramref name="entry"/>.</summary>
    private static byte[] With(string entry) => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entry} >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
        .Stream(4, string.Empty, "b0")
        .BuildClassic(rootNumber: 1);

    [Fact]
    public void A_write_whose_output_does_not_write_is_refused()
    {
        using var document = new PdfReader().Open(Bytes(1, 'a'));
        var plan = _assembler.Analyze([PdfAssemblyPart.FromDocument(document)]);

        var act = () => _assembler.Write(plan, new MemoryStream([], writable: false));

        act.Should().Throw<ArgumentException>().WithParameterName("output");
    }

    [Fact]
    public void A_case_file_opens_on_its_bookmarks_and_shows_its_title_by_default()
    {
        using var document = new PdfReader().Open(Bytes(1, 'a'));

        using var merged = Write(_assembler.Analyze([PdfAssemblyPart.FromDocument(document)]));

        merged.Catalog!.GetName(PdfName.Get("PageMode"))!.Value.Should().Be("UseOutlines");
        merged.Catalog!.GetDictionary(PdfName.Get("ViewerPreferences"))!.GetBoolean(PdfName.Get("DisplayDocTitle"), false).Should().BeTrue();
    }

    [Fact]
    public void Options_left_null_keep_the_first_part_s_viewer_settings()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageMode /UseThumbs /PageLayout /TwoColumnLeft >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));
        var keep = new PdfAssembler(new PdfAssemblyOptions { PageMode = null, ViewerPreferences = null });
        var layout = new PdfAssembler(new PdfAssemblyOptions { PageLayout = PdfPageLayout.SinglePage });

        var output = new MemoryStream();
        _ = keep.Write(keep.Analyze([PdfAssemblyPart.FromDocument(document)]), output);
        using var kept = new PdfReader().Open(output.ToArray());
        output = new MemoryStream();
        _ = layout.Write(layout.Analyze([PdfAssemblyPart.FromDocument(document)]), output);
        using var laid = new PdfReader().Open(output.ToArray());

        kept.Catalog!.GetName(PdfName.Get("PageMode"))!.Value.Should().Be("UseThumbs");
        kept.Catalog!.ContainsKey(PdfName.Get("ViewerPreferences")).Should().BeFalse();
        laid.Catalog!.GetName(PdfName.Get("PageLayout"))!.Value.Should().Be("SinglePage");
    }

    [Fact]
    public void A_titled_part_s_outline_goes_under_a_bookmark_of_its_title()
    {
        using var first = new PdfReader().Open(Bytes(1, 'a'));
        using var second = new PdfReader().Open(Bytes(2, 'b'));

        using var merged = Write(_assembler.Analyze(
        [
            PdfAssemblyPart.FromDocument(first),
            PdfAssemblyPart.FromDocument(second, new PdfAssemblyPartOptions { Title = "Annexes" }),
        ]));

        var outlines = merged.Catalog!.GetDictionary(PdfName.Outlines)!;
        var item = (PdfDictionary)outlines.Get(PdfName.First)!;
        item.GetText(PdfName.Get("Title")).Should().Be("Annexes", "the untitled part has no bookmark to go under");
        item.ContainsKey(PdfName.Get("Next")).Should().BeFalse();
    }

    [Fact]
    public void A_part_s_version_is_honored_not_reported_dropped()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Version /2.0 >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));

        using var output = new MemoryStream();
        var report = _assembler.Write(_assembler.Analyze([PdfAssemblyPart.FromDocument(document)]), output);

        Encoding.ASCII.GetString(output.ToArray(), 0, 8).Should().Be("%PDF-2.0");
        report.Entries.Should().NotContain(e => e.Code == PdfOperationCode.CatalogEntryDropped);
    }

    [Fact]
    public void The_report_carries_what_reading_a_part_raised_under_the_part_and_the_raised_version()
    {
        var damaged = Damaged();

        using var output = new MemoryStream();
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(Bytes(1, 'a'))), PdfAssemblyPart.FromStream(() => new MemoryStream(damaged))]);
        var report = _assembler.Write(plan, output);

        report.Diagnostics.Should().Contain(d => d.Part == 1 && d.Diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid);
        report.Diagnostics.Should().NotContain(d => d.Part == 0);
        report.Diagnostics.Should().ContainSingle(d => d.Diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised)
            .Which.Part.Should().BeNull("the writer raised it, the message naming the part");
        report.Diagnostics[^1].Diagnostic.Code.Should().Be(PdfDiagnosticCode.WriteVersionRaised, "the writer's follow the parts'");
        report.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void A_document_given_as_parts_carries_what_its_analysis_and_write_raised_and_once()
    {
        // Offsets shifted by what comes before the header: opening the document repairs them, before any assembly.
        using var document = new PdfReader().Open("junk\n"u8.ToArray().Concat(Damaged()).ToArray());
        var opened = document.Diagnostics.Count;
        opened.Should().BePositive();
        using var output = new MemoryStream();
        var plan = _assembler.Analyze([PdfAssemblyPart.FromDocument(document), PdfAssemblyPart.FromDocument(document)]);

        var report = _assembler.Write(plan, output);

        var raised = document.Diagnostics.Count - opened;
        raised.Should().BePositive("copying the stream repairs its length");
        report.Diagnostics.Where(d => d.Part is not null).Should().HaveCount(raised).And.OnlyContain(d => d.Part == 0);

        using var alone = new PdfReader().Open(Damaged());
        var single = _assembler.Write(_assembler.Analyze([PdfAssemblyPart.FromDocument(alone)]), new MemoryStream());
        single.Diagnostics.Should().Contain(d => d.Part == 0 && d.Diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid, "a single part is part 0");
        report.Diagnostics.Should().NotContain(d => document.Diagnostics.Take(opened).Contains(d.Diagnostic));
    }

    [Theory]
    [InlineData(PdfAssemblyPartSource.Document)]
    [InlineData(PdfAssemblyPartSource.Stream)]
    public void What_the_analysis_of_a_part_raised_is_reported_under_it(PdfAssemblyPartSource source)
    {
        // A page tree that names its page under a generation the file does not write, reported as the analysis lists the pages.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 1 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);
        var opened = document.Diagnostics.Count;
        var part = source == PdfAssemblyPartSource.Document ? PdfAssemblyPart.FromDocument(document) : PdfAssemblyPart.FromStream(() => new MemoryStream(bytes));

        var report = _assembler.Write(_assembler.Analyze([part]), new MemoryStream());

        _ = document.Pages.Count;
        var counted = document.Diagnostics.Skip(opened).Select(d => d.Code).ToArray();
        counted.Should().Contain(PdfDiagnosticCode.ObjectGenerationMismatch, "listing the pages resolves the kid");
        report.Diagnostics.Where(d => d.Part == 0).Select(d => d.Diagnostic.Code).Should().Contain(counted);
        report.Diagnostics.Where(d => d.Part == 0).Select(d => d.Diagnostic).Should().OnlyHaveUniqueItems("each reading of the tree meets it once, and the analysis and two passes read it");
    }

    [Fact]
    public void What_only_the_analysis_of_a_part_opened_again_read_is_reported_under_it()
    {
        // The value of a signature field names its object under a generation the file does not write: the analysis reads it
        // to find the part's signatures, and the write leaves it out unread.
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /FT /Sig /T (s) /V 6 1 R >>")
            .WithObject(6, "<< /Type /Sig >>")
            .BuildClassic(rootNumber: 1);

        var report = _assembler.Write(_assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes))]), new MemoryStream());

        report.Diagnostics.Should().ContainSingle(d => d.Part == 0 && d.Diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch);
    }

    [Theory]
    [InlineData(PdfAssemblyPartSource.Document)]
    [InlineData(PdfAssemblyPartSource.Stream)]
    public void What_a_part_s_reading_counted_without_keeping_is_reported_as_suppressed(PdfAssemblyPartSource source)
    {
        var options = PdfReaderOptions.Default with { DiagnosticCapacity = 0 };
        var assembler = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = options });
        using var document = new PdfReader(options).Open(Damaged());
        var part = source == PdfAssemblyPartSource.Document ? PdfAssemblyPart.FromDocument(document) : PdfAssemblyPart.FromStream(() => new MemoryStream(Damaged()));

        var report = assembler.Write(assembler.Analyze([part]), new MemoryStream());

        report.Diagnostics.Should().NotContain(d => d.Part != null, "a record of no capacity keeps nothing");
        report.SuppressedCount.Should().BePositive("copying the stream repairs its length, counted");
        report.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void A_stream_given_as_parts_reports_what_its_readings_raised_once_under_the_first()
    {
        Func<Stream> open = () => new MemoryStream(Damaged());
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(Bytes(1, 'a'))), PdfAssemblyPart.FromStream(open), PdfAssemblyPart.FromStream(open)]);

        var report = _assembler.Write(plan, new MemoryStream());

        var read = report.Diagnostics.Where(d => d.Part is not null).ToArray();
        read.Should().Contain(d => d.Diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid);
        read.Should().OnlyContain(d => d.Part == 1, "the third part reads the second's document");
        read.Select(d => d.Diagnostic).Should().OnlyHaveUniqueItems("each part's readings repeat the others'");
    }

    [Fact]
    public void A_part_opened_again_is_read_under_the_options_of_the_analysis_whatever_assembler_writes()
    {
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(Damaged()))]);
        var writer = new PdfAssembler(new PdfAssemblyOptions { ReaderOptions = PdfReaderOptions.Default with { DiagnosticCapacity = 0 } });

        var report = writer.Write(plan, new MemoryStream());

        report.Diagnostics.Should().Contain(d => d.Part == 0 && d.Diagnostic.Code == PdfDiagnosticCode.StreamLengthInvalid, "the analysis kept what it read");
        report.SuppressedCount.Should().Be(0, "the write reads the part as the analysis did, under a record that keeps it");
    }

    [Fact]
    public void A_file_part_whose_reading_rebuilds_its_trailer_is_written_from_the_plan()
    {
        // The newest section names object 3 out of the file and has no /ID: listing the pages rebuilds the index,
        // which takes the older trailer's /ID. The plan's fingerprint is the opening's, as each pass's is.
        var text = new StringBuilder("%PDF-1.4\n");
        var o1 = text.Length;
        text.Append("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        var o2 = text.Length;
        text.Append("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>\nendobj\n");
        var o3 = text.Length;
        text.Append("3 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n");
        var older = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 4\n0000000000 65535 f \n{o1:D10} 00000 n \n{o2:D10} 00000 n \n{o3:D10} 00000 n \n");
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 4 /Root 1 0 R /ID [<AABB> <AABB>] >>\nstartxref\n{older}\n%%EOF\n");
        var newer = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n0 4\n0000000000 65535 f \n{o1:D10} 00000 n \n{o2:D10} 00000 n \n{99999:D10} 00000 n \n");
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{newer}\n%%EOF\n");
        var bytes = Encoding.Latin1.GetBytes(text.ToString());
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(bytes))]);
        using var output = new MemoryStream();

        assembler.Write(plan, output);

        using var written = new PdfReader().Open(output.ToArray());
        written.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_file_part_whose_bytes_changed_since_its_analysis_is_refused()
    {
        var path = System.IO.Path.GetTempFileName();

        try
        {
            File.WriteAllBytes(path, Bytes(3, 'a'));
            var plan = _assembler.Analyze([PdfAssemblyPart.FromFile(path)]);
            File.AppendAllText(path, "% a comment the plan never saw\n");

            var act = () => _assembler.Write(plan, new MemoryStream());

            act.Should().Throw<ArgumentException>().WithParameterName("plan").WithMessage("Part 0's file is not the one analyzed*");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("[<AABB> <CC>]", "[<AA> <BBCC>]")]
    [InlineData("[<AABB> <CC>]", "[<AABB> <CD>]")]
    [InlineData("[<AABB> <>]", "[<AABB> 12]")]
    public void A_file_part_whose_identifier_changed_since_its_analysis_is_refused(string analyzed, string written)
    {
        // As long, every offset kept: the identifier alone tells the files apart.
        written.Length.Should().Be(analyzed.Length);
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1, trailerEntries: $"/ID {analyzed}");
        var current = bytes;
        var plan = _assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(current))]);
        _ = _assembler.Write(plan, new MemoryStream());
        current = Edited(bytes, analyzed, written);

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<ArgumentException>().WithParameterName("plan").WithMessage("Part 0's file is not the one analyzed*");
    }

    [Fact]
    public void A_document_part_edited_since_its_analysis_is_refused()
    {
        using var document = new PdfReader().Open(Bytes(2, 'a'));
        var plan = _assembler.Analyze([PdfAssemblyPart.FromDocument(document)]);
        document.SetInfo(new PdfDictionary());

        var act = () => _assembler.Write(plan, new MemoryStream());

        act.Should().Throw<ArgumentException>().WithParameterName("plan").WithMessage("Part 0's document was edited since it was analyzed*");
    }

    [Fact]
    public void The_writing_assembler_s_signature_policy_refuses_what_the_analyzing_one_took()
    {
        var certified = PdfAssemblyPart.FromFile(Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf"));
        var insisting = new PdfAssembler(new PdfAssemblyOptions { CertifiedParts = PdfCertifiedPartPolicy.Insist });
        var plan = insisting.Analyze([certified]);
        var output = new MemoryStream();

        var act = () => _assembler.Write(plan, output);

        act.Should().Throw<PdfSignatureInvalidationException>();
        output.Length.Should().Be(0, "the refusal comes before the header");
    }

    [Fact]
    public void The_options_become_the_policies_of_the_catalog_s_merges()
    {
        var assembler = new PdfAssembler(new PdfAssemblyOptions
        {
            SignedParts = PdfSignedPartPolicy.AttachOriginal,
            CertifiedParts = PdfCertifiedPartPolicy.Insist,
            FieldCollisions = PdfFieldCollisionPolicy.Nest,
            Structure = PdfStructurePolicy.Drop,
            PageLabels = PdfPageLabelPlan.PerPart,
            PageLayout = PdfPageLayout.OneColumn,
        });
        using var document = new PdfReader().Open(Bytes(2, 'a'));
        var plan = assembler.Analyze(
        [
            PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)], LabelPrefix = "A-", FieldGroupName = "first" }),
            PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] }),
        ]);

        var settings = assembler.Settings(plan);

        settings.SignedParts.Should().Be(PdfSignedPartPolicy.AttachOriginal);
        settings.CertifiedParts.Should().Be(PdfCertifiedPartPolicy.Insist);
        settings.FieldCollision.Should().Be(PdfFieldCollisionPolicy.Nest);
        settings.Structure.Should().Be(PdfStructurePolicy.Drop);
        settings.PageLabels.Should().BeSameAs(PdfPageLabelPlan.PerPart);
        settings.PageLabelPrefixes.Should().Equal("A-", string.Empty);
        settings.FieldGroupNames.Should().Equal("first", null);
        settings.PageMode.Should().Be(PdfPageMode.UseOutlines);
        settings.PageLayout.Should().Be(PdfPageLayout.OneColumn);
        settings.ViewerPreferences.Should().Be(new PdfViewerPreferences { DisplayDocTitle = true });

        var allowed = new PdfAssembler(new PdfAssemblyOptions { SaveOptions = new PdfSaveOptions { AllowInvalidatingSignatures = true } });
        allowed.Settings(plan).CertifiedParts.Should().Be(PdfCertifiedPartPolicy.Insist, "a save that may invalidate signatures copies a certified part");
        _assembler.Settings(plan).CertifiedParts.Should().Be(PdfCertifiedPartPolicy.Refuse);
    }

    [Fact]
    public void A_part_s_label_prefix_labels_its_pages_under_the_per_part_plan()
    {
        var assembler = new PdfAssembler(new PdfAssemblyOptions { PageLabels = PdfPageLabelPlan.PerPart });
        using var document = new PdfReader().Open(Bytes(2, 'a'));
        var plan = assembler.Analyze(
        [
            PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { LabelPrefix = "A-" }),
            PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { LabelPrefix = "B-" }),
            PdfAssemblyPart.FromDocument(document),
        ]);
        var output = new MemoryStream();
        _ = assembler.Write(plan, output);

        using var written = new PdfReader().Open(output.ToArray());
        PageLabelTests.Labels(written.Pages.Labels, 6).Should().Equal("A-1", "A-2", "B-1", "B-2", "1", "2");
    }

    [Fact]
    public void A_field_group_name_is_a_partial_field_name()
    {
        new PdfAssemblyPartOptions { FieldGroupName = "Section 1" }.FieldGroupName.Should().Be("Section 1");
        new PdfAssemblyPartOptions { FieldGroupName = null }.FieldGroupName.Should().BeNull();
        var dotted = () => new PdfAssemblyPartOptions { FieldGroupName = "Section 1.2" };
        dotted.Should().Throw<ArgumentException>().WithParameterName("FieldGroupName");
        var empty = () => new PdfAssemblyPartOptions { FieldGroupName = string.Empty };
        empty.Should().Throw<ArgumentException>().WithParameterName("FieldGroupName");
    }

    [Fact]
    public void A_part_nests_its_outline_only_under_a_title()
    {
        PdfAssembler.Placement(PdfAssemblyPartOptions.Default).Should().Be(PdfOutlinePlacement.Keep);
        PdfAssembler.Placement(new PdfAssemblyPartOptions { Title = string.Empty }).Should().Be(PdfOutlinePlacement.Keep);
        PdfAssembler.Placement(new PdfAssemblyPartOptions { Title = "A" }).Should().Be(PdfOutlinePlacement.Nest);
        PdfAssembler.Placement(new PdfAssemblyPartOptions { Title = "A", Outline = PdfOutlinePlacement.Drop }).Should().Be(PdfOutlinePlacement.Drop);
        PdfAssembler.Placement(new PdfAssemblyPartOptions { Outline = PdfOutlinePlacement.Drop }).Should().Be(PdfOutlinePlacement.Drop);
    }

    [Fact]
    public void The_policies_are_checked_as_they_are_set()
    {
        var options = PdfAssemblyOptions.Default;
        (options.SignedParts, options.CertifiedParts, options.FieldCollisions, options.Structure)
            .Should().Be((PdfSignedPartPolicy.CarryUnsigned, PdfCertifiedPartPolicy.Refuse, PdfFieldCollisionPolicy.Rename, PdfStructurePolicy.Nest));
        options.PageLabels.Should().BeSameAs(PdfPageLabelPlan.Keep);
        options.PageMode.Should().Be(PdfPageMode.UseOutlines);
        options.PageLayout.Should().BeNull();
        PdfAssemblyPartOptions.Default.Outline.Should().Be(PdfOutlinePlacement.Nest);
        (PdfAssemblyPartOptions.Default.Title, PdfAssemblyPartOptions.Default.LabelPrefix, PdfAssemblyPartOptions.Default.FieldGroupName).Should().Be((null, null, null));

        Out(() => new PdfAssemblyOptions { SignedParts = (PdfSignedPartPolicy)9 }, "SignedParts");
        Out(() => new PdfAssemblyOptions { CertifiedParts = (PdfCertifiedPartPolicy)9 }, "CertifiedParts");
        Out(() => new PdfAssemblyOptions { FieldCollisions = (PdfFieldCollisionPolicy)9 }, "FieldCollisions");
        Out(() => new PdfAssemblyOptions { Structure = (PdfStructurePolicy)9 }, "Structure");
        Out(() => new PdfAssemblyPartOptions { Outline = (PdfOutlinePlacement)9 }, "Outline");
        FluentNull(() => new PdfAssemblyOptions { PageLabels = null! }, "PageLabels");

        var mode = () => new PdfAssemblyOptions { PageMode = default(PdfPageMode?).GetValueOrDefault() };
        mode.Should().Throw<ArgumentException>().WithParameterName("PageMode");
        var layout = () => new PdfAssemblyOptions { PageLayout = default(PdfPageLayout?).GetValueOrDefault() };
        layout.Should().Throw<ArgumentException>().WithParameterName("PageLayout");
    }

    private static void Out(Func<object> act, string parameter) => act.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(parameter);

    private Func<IPdfAssemblyPlan> Analyzing(PdfDocument document, params PdfPageRange[] ranges) =>
        () => _assembler.Analyze([PdfAssemblyPart.FromDocument(document), PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [.. ranges] })]);

    private PdfDocument Write(IPdfAssemblyPlan plan)
    {
        var output = new MemoryStream();
        _ = _assembler.Write(plan, output);
        return new PdfReader().Open(output.ToArray());
    }

    private static void FluentNull(Action act, string parameter) => act.Should().Throw<ArgumentNullException>().WithParameterName(parameter);

    private static void FluentNull(Func<object> act, string parameter) => act.Should().Throw<ArgumentNullException>().WithParameterName(parameter);

    private static TrackingStream Track(List<TrackingStream> streams, byte[] bytes)
    {
        var stream = new TrackingStream(bytes);
        streams.Add(stream);
        return stream;
    }
    [Fact]
    public void A_document_given_a_part_a_page_costs_each_part_its_own_page()
    {
        // The pages and nodes the copy keeps clear of are a document's, built once for all its parts (#977): a part costs
        // its page, so twice the parts of twice the pages cost about twice, not four times.
        var smaller = WrittenAPageAPart(150);
        var larger = WrittenAPageAPart(600);

        ((double)larger / smaller).Should().BeLessThan(6, "four times the parts of four times the pages cost about four times what they did, not sixteen");
    }

    [Fact]
    public void A_form_document_given_a_part_a_page_has_its_annotations_read_once()
    {
        // Where the document's annotations lie is read at its first part and shared (#976): a part reads its own pages.
        var smaller = WrittenAPageAPart(150, form: true);
        var larger = WrittenAPageAPart(600, form: true);

        ((double)larger / smaller).Should().BeLessThan(6, "four times the parts of four times the pages cost about four times what they did, not sixteen");
    }

    /// <summary>A document of <paramref name="count"/> pages, each with an annotation, whose form's one field lies on the first.</summary>
    private static byte[] FormBytes(int count)
    {
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();
        var widget = 3 + (2 * count);

        for (var i = 0; i < count; i++)
        {
            kids.Append(3 + (2 * i)).Append(" 0 R ");
        }

        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{widget} 0 R] >> >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {count} /MediaBox [0 0 10 10] >>");

        for (var i = 0; i < count; i++)
        {
            var annotations = i == 0 ? $"{widget} 0 R {4 + (2 * i)} 0 R" : $"{4 + (2 * i)} 0 R";
            builder.WithObject(3 + (2 * i), $"<< /Type /Page /Parent 2 0 R /Annots [{annotations}] >>");
            builder.WithObject(4 + (2 * i), "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] >>");
        }

        builder.WithObject(widget, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (F) /Rect [0 0 1 1] /P 3 0 R >>");
        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>A document of <paramref name="count"/> pages, each with a content stream naming it.</summary>
    private static byte[] Bytes(int count, char mark)
    {
        var builder = new TestPdfBuilder();
        var kids = new StringBuilder();

        for (var i = 0; i < count; i++)
        {
            kids.Append(3 + (2 * i)).Append(" 0 R ");
        }

        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {count} /MediaBox [0 0 10 10] >>");

        for (var i = 0; i < count; i++)
        {
            builder.WithObject(3 + (2 * i), $"<< /Type /Page /Parent 2 0 R /Contents {4 + (2 * i)} 0 R >>");
            builder.Stream(4 + (2 * i), string.Empty, $"{mark}{i}");
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>What writing a held document of <paramref name="count"/> pages, given a part a page, allocates.</summary>
    private static long WrittenAPageAPart(int count, bool form = false)
    {
        using var document = new PdfReader().Open(form ? FormBytes(count) : Bytes(count, 'p'));
        var parts = new PdfAssemblyPart[count];

        for (var i = 0; i < count; i++)
        {
            parts[i] = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)i)] });
        }

        var assembler = new PdfAssembler();
        var plan = assembler.Analyze(parts);
        _ = assembler.Write(plan, Stream.Null);
        return Allocations.Least(() => assembler.Write(plan, Stream.Null), out _);
    }

    /// <summary>
    /// Gives <paramref name="bytes"/> with <paramref name="from"/> written as <paramref name="to"/>, as long: every offset, the
    /// length and the <c>startxref</c> kept, a change the plan's fingerprint of the file cannot see.
    /// </summary>
    private static byte[] Edited(byte[] bytes, string from, string to)
    {
        to.Length.Should().Be(from.Length);
        var text = Encoding.Latin1.GetString(bytes);
        text.Should().Contain(from);
        return Encoding.Latin1.GetBytes(text.Replace(from, to, StringComparison.Ordinal));
    }

    /// <summary>Gives <see cref="Bytes"/>' two pages with the tree listing the first twice, the file as long.</summary>
    private static byte[] Moved() => Edited(Bytes(2, 'a'), "/Kids [3 0 R 5 0 R ]", "/Kids [3 0 R 3 0 R ]");

    private static byte[] Damaged() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Version /2.0 >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
        .WithObject(4, "<< /Length 99 >>\nstream\nq Q\nendstream")
        .BuildClassic(rootNumber: 1);

    private static byte[] Encrypted() =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >>")
            .BuildClassic(rootNumber: 1, trailerEntries: "/Encrypt 3 0 R /ID [<01> <01>]");

    private static List<string> Marks(PdfDocument document)
    {
        var marks = new List<string>();

        foreach (var page in document.Pages)
        {
            marks.Add(Encoding.ASCII.GetString(((PdfStream)page.Dictionary.Get(PdfName.Contents)!).GetRawBytes().Span));
        }

        return marks;
    }

    /// <summary>Reports on the calling thread, so that every report is in the list when the call returns.</summary>
    private sealed class SynchronousProgress(Action<PdfProgress> report) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => report(value);
    }

    /// <summary>A stream over bytes that says whether it was disposed.</summary>
    private sealed class TrackingStream(byte[] bytes) : MemoryStream(bytes)
    {
        public bool Disposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    /// <summary>A stream over bytes whose disposal fails.</summary>
    private sealed class FailingStream(byte[] bytes) : MemoryStream(bytes)
    {
        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            throw new IOException("The stream failed to close.");
        }
    }
}
