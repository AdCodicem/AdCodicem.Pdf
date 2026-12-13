using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The pages a repair attaches again at the page tree root's end, held in the change set by number and written by the save
/// as it comes to each (#849): what the document reads of them meanwhile, what each mode of saving writes, an edit recorded
/// after them, and the version their text strings ask for.
/// </summary>
public sealed class PageReattachmentTests
{
    private const string Id = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<PdfSaveMode> SaveModes => [PdfSaveMode.Incremental, PdfSaveMode.FullRewrite];

    [Fact]
    public void The_document_reads_the_pages_attached_and_their_root_as_the_save_writes_them()
    {
        using var document = new PdfReader().Open(Orphans());

        Attach(document);

        var changes = document.Changes!;
        changes.Reattachment.Should().NotBeNull();
        changes.TryGet(5, out _).Should().BeFalse("the page is held by number, not as a change");
        changes.Holds(5).Should().BeTrue();
        changes.Holds(6).Should().BeTrue();
        changes.Holds(7).Should().BeFalse("object 7 is a node, not a page attached");
        changes.IsEmpty.Should().BeFalse();
        changes.HighestNumber.Should().BeGreaterThanOrEqualTo(8);
        changes.Clone().Reattachment.Should().BeSameAs(changes.Reattachment);

        foreach (var page in new[] { document.GetObject(new PdfObjectId(5, 0)).AsDictionary()!, document.GetObject(5).AsDictionary()! })
        {
            page.IsReadOnly.Should().BeFalse("each read is a copy of its own");
            page.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(2);
            page.GetInteger(PdfName.Rotate).Should().Be(90, "node 4 gave the page its rotation");
            page.GetArray(PdfName.MediaBox)![2].AsNumber().Should().Be(300, "node 7, above node 4, gave it its media box");
        }

        // A page with /Contents and no /Parent inherits nothing, and takes the root as its parent.
        var unparented = document.GetObject(8).AsDictionary()!;
        unparented.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(2);
        unparented.ContainsKey(PdfName.Rotate).Should().BeFalse();

        var root = document.GetObject(new PdfObjectId(2, 0)).AsDictionary()!;
        root.GetArray(PdfName.Kids)!.Select(kid => ((PdfReference)kid).Id.Number).Should().Equal(3, 5, 6, 8);
        root.GetInteger(PdfName.Count).Should().Be(4);
        document.GetObject(2).AsDictionary()!.GetArray(PdfName.Kids)!.Should().HaveCount(4);
        document.GetRecorded(new PdfObjectId(2, 0)).AsDictionary()!.GetArray(PdfName.Kids)!.Should().ContainSingle("the root as recorded holds none of the pages attached");
        document.GetRecorded(new PdfObjectId(5, 0)).AsDictionary()!.IsReadOnly.Should().BeTrue("a page attached is recorded as the file holds it");
        document.GetObject(new PdfObjectId(4, 0)).AsDictionary()!.ContainsKey(PdfName.Kids).Should().BeTrue("any other object reads as it is");
    }

    [Fact]
    public void The_document_reads_an_array_of_content_streams_a_page_attached_names_as_the_save_writes_it()
    {
        // Orphan 5 names array 10, an object of its own, which lists object 11, which the file lacks, then stream 9 (#859).
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /Resources << >> /Contents 10 0 R >>")
            .WithObject(9, "<< /Length 0 >>\nstream\n\nendstream")
            .WithObject(10, "[11 0 R 9 0 R]")
            .BuildClassic(1, trailerEntries: Id));

        Attach(document);

        document.Changes!.Holds(10).Should().BeTrue("the array is written again from the file");
        document.Changes.TryGet(10, out _).Should().BeFalse("it is held by number, not as a change");

        foreach (var array in new[] { document.GetObject(new PdfObjectId(10, 0)), document.GetObject(10) })
        {
            array.Should().BeOfType<PdfArray>().Which.Should().ContainSingle("the reference to nothing is left out")
                .Which.Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(9);
        }

        document.GetRecorded(new PdfObjectId(10, 0)).Should().BeOfType<PdfArray>().Which.Should().HaveCount(2, "the array is recorded as the file holds it");
    }

    [Theory]
    [MemberData(nameof(SaveModes))]
    public void Each_save_writes_the_pages_attached_under_the_root_with_what_they_inherited(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(Orphans());
        Attach(document);
        var output = new MemoryStream();

        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: Token);

        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(4);
        var pages = Enumerable.Range(1, 3).Select(index => saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == index).Key).AsDictionary()!).ToList();
        pages.Select(page => page.GetInteger(PdfName.Rotate)).Should().Equal(90, 90, null);
        saved.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(SaveModes))]
    public void An_edit_recorded_over_a_page_attached_is_what_the_save_writes(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(Orphans());
        Attach(document);
        var edited = document.GetObject(new PdfObjectId(5, 0)).AsDictionary()!;
        edited.Set(PdfName.Get("Edited"), PdfBoolean.True);
        document.SetObject(new PdfObjectId(5, 0), edited);
        var output = new MemoryStream();

        document.GetObject(5).Should().BeSameAs(edited);
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: Token);

        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(4);
        saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!.GetBoolean(PdfName.Get("Edited"), defaultValue: false).Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(SaveModes))]
    public void An_edit_that_takes_from_a_page_attached_what_the_repair_gave_it_is_written_as_recorded(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(Orphans());
        Attach(document);
        var edited = document.GetObject(new PdfObjectId(5, 0)).AsDictionary()!;
        _ = edited.Remove(PdfName.Parent);
        document.SetObject(new PdfObjectId(5, 0), edited);
        var output = new MemoryStream();

        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: Token);

        using var saved = new PdfReader().Open(output.ToArray());
        var root = saved.GetObject(((PdfReference)saved.Catalog!.GetRaw(PdfName.Pages)!).Id).AsDictionary()!;
        var page = saved.GetObject(((PdfReference)root.GetArray(PdfName.Kids)![1]).Id).AsDictionary()!;
        page.ContainsKey(PdfName.Parent).Should().BeFalse("the save writes the edit, not the page as the repair attached it");
        page.GetInteger(PdfName.Rotate).Should().Be(90);
    }

    [Fact]
    public void A_conservative_repair_of_a_file_whose_index_was_rebuilt_lists_each_page_attached_once()
    {
        // The index's offsets are wrong and the reader rebuilds it: the update lists every object the reader found, but for those
        // it writes, page 5 attached among them.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .BuildClassic(1, offsetError: 7, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer();
        var output = new MemoryStream();

        _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(2);
        saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!.GetInteger(PdfName.Rotate).Should().Be(90);
    }

    [Fact]
    public void The_version_a_lost_roots_rebuild_writes_follows_the_first_utf8_text_string_of_the_pages_it_gathers()
    {
        // The catalog names, as /Pages, an object the file lacks: the rebuild gathers pages 21, 22 and 30, in that order in the
        // file, each holding a UTF-8 text string.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 50 0 R >>")
            .WithObject(21, "<< /Type /Page /MediaBox [0 0 200 200] /Resources << >> /Title <EFBBBF41> >>")
            .WithObject(22, "<< /Type /Page /MediaBox [0 0 200 200] /Resources << >> /Title <EFBBBF42> >>")
            .WithObject(30, "<< /Type /Page /MediaBox [0 0 200 200] /Resources << >> /Title <EFBBBF43> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();

        var report = repairer.Apply(plan, output, cancellationToken: Token);

        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised)
            .Which.Message.Should().Contain("the UTF-8 text string in object 21 0,");
        using var saved = new PdfReader().Open(output.ToArray());
        PageTreeWalk.Run(saved).PageCount.Should().Be(3);
    }

    [Fact]
    public void A_page_attached_that_the_trailer_names_as_its_information_counts_as_information_the_save_changes()
    {
        // A damaged file's /Info names page 5, which the repair attaches: the save brings the metadata in line with what it
        // writes there, as it does for any information dictionary the change set holds.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> /Title (T) >>")
            .BuildClassic(1, trailerEntries: $"/Info 5 0 R {Id}");
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer();
        var output = new MemoryStream();

        _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        using var saved = new PdfReader().Open(output.ToArray());
        saved.Catalog!.ContainsKey(PdfName.Metadata).Should().BeTrue("the title the information gives is written in the metadata too");
        PageTreeWalk.Run(saved).PageCount.Should().Be(2);
    }

    [Fact]
    public void Pages_attached_that_another_remedy_changed_are_attached_as_changed()
    {
        // Page 5, which the catalog reaches but no node lists, names a font the file lacks: the conservative repair nulls it, and
        // the page is attached as that edit; it is the only page attached.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Extra [5 0 R] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 99 0 R >> >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer();
        var output = new MemoryStream();

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(2);
        var page = saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!;
        page.GetInteger(PdfName.Rotate).Should().Be(90);
        page.GetDictionary(PdfName.Resources)!.GetDictionary(PdfName.Font)!.ContainsKey(PdfName.Get("F1")).Should().BeFalse("the reference to nothing was nulled");
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative, 0, "21 0")]
    [InlineData(PdfRepairMode.Rebuild, 0, "21 0")]
    [InlineData(PdfRepairMode.Conservative, 15, "15 0")]
    [InlineData(PdfRepairMode.Conservative, 40, "21 0")]
    [InlineData(PdfRepairMode.Conservative, 41, "21 0")]
    public void The_version_written_follows_the_first_utf8_text_string_of_the_pages_attached(PdfRepairMode mode, int changed, string first)
    {
        // Pages 22 and 21, in that order in the file, and page 30 hold a UTF-8 text string; where asked, a page the catalog
        // reaches and a remedy changes: page 15 or page 41, which hold one too, or page 40, which holds none.
        var builder = new TestPdfBuilder()
            .WithObject(1, changed == 0 ? "<< /Type /Catalog /Pages 2 0 R >>" : $"<< /Type /Catalog /Pages 2 0 R /Extra [{changed} 0 R] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(22, "<< /Type /Page /Parent 4 0 R /Title <EFBBBF41> >>")
            .WithObject(21, "<< /Type /Page /Parent 4 0 R /Title <EFBBBF42> >>")
            .WithObject(30, "<< /Type /Page /Parent 4 0 R /Title <EFBBBF43> >>")
            .WithObject(20, "<< /Type /Page /Parent 4 0 R >>");

        if (changed != 0)
        {
            var title = changed is 15 or 41 ? "/Title <EFBBBF44> " : string.Empty;
            builder.WithObject(changed, $"<< /Type /Page /Parent 4 0 R {title}/Resources << /Font << /F1 99 0 R >> >> >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(1, trailerEntries: Id));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Any(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference).Should().Be(changed != 0);
        report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised)
            .Which.Message.Should().Contain($"the UTF-8 text string in object {first},");
        using var saved = new PdfReader().Open(output.ToArray());
        PageTreeWalk.Run(saved).PageCount.Should().Be(changed == 0 ? 5 : 6);
    }

    [Fact]
    public void A_page_attached_whose_inherited_attribute_holds_a_utf8_text_string_raises_the_version()
    {
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Resources << /Note <EFBBBF41> >> >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer();

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised && diagnostic.Message.Contains("object 5 0,", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 2)]
    [InlineData(true, 2)]
    public void A_page_takes_only_what_the_node_its_parent_names_gives_by_number_and_generation(bool staleFirst, int generation)
    {
        // Page 5 names node 4 under a generation the file does not define it under, and so inherits nothing; page 6 names node
        // 4 as the file defines it, and takes its rotation — whichever of the two the repair resolves first.
        var stale = $"<< /Type /Page /Parent 4 {(generation == 0 ? 3 : 0)} R /Resources << >> >>";
        var sound = $"<< /Type /Page /Parent 4 {generation} R /Resources << >> >>";
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>");
        builder = staleFirst ? builder.WithObject(5, stale).WithObject(6, sound) : builder.WithObject(6, sound).WithObject(5, stale);
        var input = WithGeneration(builder.BuildClassic(1, trailerEntries: Id), 4, generation);

        foreach (var mode in new[] { PdfRepairMode.Conservative, PdfRepairMode.Rebuild })
        {
            using var document = new PdfReader().Open(input);
            var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
            var output = new MemoryStream();

            _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

            using var saved = new PdfReader().Open(output.ToArray());
            var walk = PageTreeWalk.Run(saved);
            walk.PageCount.Should().Be(3);
            var rotations = Enumerable.Range(1, 2)
                .Select(index => saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == index).Key).AsDictionary()!)
                .Select(page => page.GetInteger(PdfName.Rotate))
                .ToList();
            rotations.Should().Equal(staleFirst ? [null, 90] : [(int?)90, null], $"only the node as the file defines it gives a rotation ({mode})");
        }
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative)]
    [InlineData(PdfRepairMode.Rebuild)]
    public void A_node_up_a_page_s_chain_takes_only_what_the_node_its_parent_names_gives_by_number_and_generation(PdfRepairMode mode)
    {
        // Page 6, first in the file, names node 4, which rotates; node 8 names node 4 under generation 3, which the file does
        // not define, and gives page 7 under it nothing.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(6, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .WithObject(8, "<< /Type /Pages /Parent 4 3 R /Kids [] /Count 0 >>")
            .WithObject(7, "<< /Type /Page /Parent 8 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(3);
        Enumerable.Range(1, 2)
            .Select(index => saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == index).Key).AsDictionary()!.GetInteger(PdfName.Rotate))
            .Should().Equal([90, null], "only the node as the file defines it gives a rotation, at any height of the chain");
    }

    [Fact]
    public void A_catalog_typed_as_a_page_that_a_lost_root_gathers_is_repaired_once_for_all()
    {
        // The catalog is typed /Page and names, as /Pages, an object the file lacks: the rebuild gathers it with the pages, and
        // mends it, both edits written.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Page /Pages 50 0 R /Parent 4 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 50 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        Assert.SkipWhen(!plan.Remedies.Any(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree), "the analysis does not gather the pages of this shape");
        var output = new MemoryStream();

        _ = repairer.Apply(plan, output, cancellationToken: Token);

        using var saved = new PdfReader().Open(output.ToArray());
        var again = repairer.Analyze(saved, cancellationToken: Token);
        again.Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree, "the catalog gathered as a page names the new root as its parent");
        var catalog = saved.Catalog!;
        catalog.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Which.Id.Should().Be(((PdfReference)catalog.GetRaw(PdfName.Pages)!).Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_catalog_typed_as_a_page_that_holds_the_first_utf8_text_string_gathered_names_it_as_an_edit(bool another)
    {
        // The catalog, typed /Page, holds a UTF-8 text string, and is gathered first; where asked, page 5 holds one too. The
        // catalog is mended, an edit, and the version written names it whether or not a page gathered holds one after it.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Page /Pages 50 0 R /Parent 4 0 R /Title <EFBBBF41> >>")
            .WithObject(3, "<< /Type /Page /Parent 50 0 R /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 /Rotate 90 >>")
            .WithObject(5, another ? "<< /Type /Page /Parent 4 0 R /Resources << >> /Title <EFBBBF42> >>" : "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        var plan = repairer.Analyze(document, cancellationToken: Token);
        var output = new MemoryStream();

        var report = repairer.Apply(plan, output, cancellationToken: Token);

        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised)
            .Which.Message.Should().Contain("the UTF-8 text string in object 1 0,");
        using var saved = new PdfReader().Open(output.ToArray());
        repairer.Analyze(saved, cancellationToken: Token).Remedies.Should().NotContain(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
    }

    /// <summary>
    /// The repaired file's SHA-256 in each mode, as main wrote it on 2026-12-11 (11d8f025), before the pages attached were held
    /// by number, each a copy then: a page with what it inherits through two nodes, one with no parent, the root continued.
    /// </summary>
    [Theory]
    [InlineData(PdfRepairMode.Conservative, "A595AA2850FAD939F1D39F9D6D782D1AA497F41C947DD850B49C93DC79D3C098")]
    [InlineData(PdfRepairMode.Rebuild, "CF6D0FD90BDD87AB42727E9B07A46B08B9E1F3B4E85C5B122297786EE1229571")]
    public void Holding_the_pages_by_number_writes_the_bytes_their_copies_wrote(PdfRepairMode mode, string sha256)
    {
        using var document = new PdfReader().Open(Orphans());
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        _ = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        Convert.ToHexString(SHA256.HashData(output.ToArray())).Should().Be(sha256, "the output is the one a copy of each page wrote (invariant 6)");
    }

    [Theory]
    [MemberData(nameof(SaveModes))]
    public void A_value_that_weighs_is_reserved_a_number_and_read_from_its_node_by_the_document_and_the_save(PdfSaveMode mode)
    {
        // Node 4 gives orphans 5 and 6 resources naming forty fonts and holding a UTF-8 text string: the repair reserves a
        // number for them, recorded null, and the document and the save read them from the node (#853).
        var fonts = string.Concat(Enumerable.Range(0, 40).Select(index => $"/F{index} 7 0 R "));
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, $"<< /Type /Pages /Kids [] /Count 0 /Resources << /Note <EFBBBF41> /Font << {fonts}>> >> >>")
            .WithObject(5, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] >>")
            .WithObject(6, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] >>")
            .WithObject(7, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);

        Attach(document);

        var shared = document.GetObject(new PdfObjectId(5, 0)).AsDictionary()!.GetRaw(PdfName.Resources).Should().BeOfType<PdfReference>().Which.Id;
        document.GetObject(new PdfObjectId(6, 0)).AsDictionary()!.GetRaw(PdfName.Resources).Should().BeOfType<PdfReference>().Which.Id.Should().Be(shared);
        document.Changes!.TryGet(shared.Number, out var reserved).Should().BeTrue();
        reserved.Value.Should().BeSameAs(PdfNull.Instance, "the change set holds the number, not the value");
        document.GetObject(shared).AsDictionary()!.GetDictionary(PdfName.Font)!.Count.Should().Be(40);
        document.GetObject(shared.Number).AsDictionary()!.GetDictionary(PdfName.Font)!.Count.Should().Be(40);
        var output = new MemoryStream();

        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: Token);

        result.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised, "the value the node gives holds a UTF-8 text string");
        using var saved = new PdfReader().Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == 2).Key).AsDictionary()!.GetDictionary(PdfName.Resources)!
            .GetDictionary(PdfName.Font)!.Count.Should().Be(40);
    }

    [Fact]
    public void A_page_attached_as_an_edit_is_attached_without_the_content_stream_it_names_that_the_file_lacks()
    {
        // Orphan 5 draws with object 11, which the file lacks, then with stream 4; an edit recorded over it before the tree
        // repair, as another remedy records one, is what is attached, the reference to nothing left out of it (#851).
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [11 0 R 4 0 R] >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = new PdfRepairer().Analyze(document, cancellationToken: Token);
        var page = new PdfObjectId(5, 0);
        document.SetObject(page, document.GetObject(page).AsDictionary()!.Clone());
        var losses = new List<PdfRepairLoss>();
        var nulled = 0;
        var monitor = default(OperationMonitor);

        PageTreeRepair.Apply(document, plan.Remedies, [], everyOrphan: false, losses, ref nulled, ref monitor).Should().BeTrue();

        nulled.Should().Be(1);
        losses.Select(loss => (int?)loss.PageIndex).Should().Equal([1], "the page draws with what it lost, at the index it gets");
        document.Changes!.Reattachment!.Rewrites(5).Should().BeFalse("the edit is attached, not the page as the file holds it");
        document.GetObject(page).AsDictionary()!.GetArray(PdfName.Contents)!.Should().ContainSingle()
            .Which.Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(4);
    }

    [Fact]
    public void A_tree_derived_again_with_no_page_left_to_attach_records_no_reattachment()
    {
        // The root's /Count lies and nothing else is wrong: told to attach every orphan, the repair finds none.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        using var document = new PdfReader().Open(input);
        var plan = new PdfRepairer().Analyze(document, cancellationToken: Token);
        var nulled = 0;
        var monitor = default(OperationMonitor);

        PageTreeRepair.Apply(document, plan.Remedies, [], everyOrphan: true, [], ref nulled, ref monitor).Should().BeTrue("the root's /Count is mended");

        document.Changes!.Reattachment.Should().BeNull("no page is left to attach");
    }

    [Fact]
    public void A_dictionary_read_from_a_file_cannot_be_cleared()
    {
        var scratch = new PdfDictionary();
        scratch.Set(PdfName.Type, PdfName.Page);
        scratch.Clear();
        scratch.Set(PdfName.Parent, PdfNull.Instance);
        scratch.Set(PdfName.Type, PdfName.Page);

        scratch.Keys.Should().Equal([PdfName.Parent, PdfName.Type], "entries set after a clear are in the order they are set");
        FluentActions.Invoking(() => PdfDictionary.CreateReadOnly().Clear()).Should().Throw<InvalidOperationException>();
    }

    /// <summary>
    /// A page tree whose root's <c>/Count</c> lies, beside three pages nothing reaches: pages 5 and 6 under node 4, which
    /// rotates and hangs under node 7, which gives a media box; page 8 with contents and no parent.
    /// </summary>
    private static byte[] Orphans() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 /MediaBox [0 0 200 200] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << >> >>")
        .WithObject(4, "<< /Type /Pages /Parent 7 0 R /Kids [] /Count 0 /Rotate 90 >>")
        .WithObject(5, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
        .WithObject(6, "<< /Type /Page /Parent 4 0 R /Resources << >> >>")
        .WithObject(7, "<< /Type /Pages /Kids [] /Count 0 /MediaBox [0 0 300 300] >>")
        .WithObject(8, "<< /Type /Page /Contents 9 0 R /Resources << >> >>")
        .WithObject(9, "<< /Length 0 >>\nstream\n\nendstream")
        .BuildClassic(1, trailerEntries: Id);

    /// <summary>Gives object <paramref name="number"/> of <paramref name="file"/>, which <see cref="TestPdfBuilder"/> wrote, the generation <paramref name="generation"/>, in its header and its row.</summary>
    private static byte[] WithGeneration(byte[] file, int number, int generation)
    {
        var text = Encoding.Latin1.GetString(file);
        var header = text.IndexOf($"\n{number} 0 obj", StringComparison.Ordinal) + 1;
        var row = $"{header:D10} 00000 n";
        text = text.Replace($"\n{number} 0 obj", $"\n{number} {generation} obj", StringComparison.Ordinal)
            .Replace(row, $"{header:D10} {generation:D5} n", StringComparison.Ordinal);
        return Encoding.Latin1.GetBytes(text);
    }

    /// <summary>Records in the document's change set what the page tree remedies of a conservative plan ask for.</summary>
    private static void Attach(PdfDocument document)
    {
        var plan = new PdfRepairer().Analyze(document, cancellationToken: Token);
        var nulled = 0;
        var monitor = default(OperationMonitor);

        PageTreeRepair.Apply(document, plan.Remedies, [], everyOrphan: false, [], ref nulled, ref monitor).Should().BeTrue();
    }
}
