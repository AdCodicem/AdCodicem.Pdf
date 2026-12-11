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
        using var document = PdfDocument.Open(Orphans());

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

    [Theory]
    [MemberData(nameof(SaveModes))]
    public void Each_save_writes_the_pages_attached_under_the_root_with_what_they_inherited(PdfSaveMode mode)
    {
        using var document = PdfDocument.Open(Orphans());
        Attach(document);
        var output = new MemoryStream();

        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: Token);

        using var saved = PdfDocument.Open(output.ToArray());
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
        using var document = PdfDocument.Open(Orphans());
        Attach(document);
        var edited = document.GetObject(new PdfObjectId(5, 0)).AsDictionary()!;
        edited.Set(PdfName.Get("Edited"), PdfBoolean.True);
        document.SetObject(new PdfObjectId(5, 0), edited);
        var output = new MemoryStream();

        document.GetObject(5).Should().BeSameAs(edited);
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: Token);

        using var saved = PdfDocument.Open(output.ToArray());
        var walk = PageTreeWalk.Run(saved);
        walk.PageCount.Should().Be(4);
        saved.GetObject(walk.PageIndexes.Single(entry => entry.Value == 1).Key).AsDictionary()!.GetBoolean(PdfName.Get("Edited"), defaultValue: false).Should().BeTrue();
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
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer();
        var output = new MemoryStream();

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference);
        using var saved = PdfDocument.Open(output.ToArray());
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
    public void The_version_written_follows_the_first_utf8_text_string_of_the_pages_attached(PdfRepairMode mode, int changed, string first)
    {
        // Pages 22 and 21, in that order in the file, and page 30 hold a UTF-8 text string; where asked, a page the catalog
        // reaches and a remedy changes: page 15, which holds one too, or page 40, which holds none.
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
            var title = changed == 15 ? "/Title <EFBBBF44> " : string.Empty;
            builder.WithObject(changed, $"<< /Type /Page /Parent 4 0 R {title}/Resources << /Font << /F1 99 0 R >> >> >>");
        }

        using var document = PdfDocument.Open(builder.BuildClassic(1, trailerEntries: Id));
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        var output = new MemoryStream();

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), output, cancellationToken: Token);

        report.Applied.Any(remedy => remedy.Kind == PdfRepairRemedyKind.NullReference).Should().Be(changed != 0);
        report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised)
            .Which.Message.Should().Contain($"the UTF-8 text string in object {first},");
        using var saved = PdfDocument.Open(output.ToArray());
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
        using var document = PdfDocument.Open(input);
        var repairer = new PdfRepairer();

        var report = repairer.Apply(repairer.Analyze(document, cancellationToken: Token), new MemoryStream(), cancellationToken: Token);

        report.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCodes.WriteVersionRaised && diagnostic.Message.Contains("object 5 0,", StringComparison.Ordinal));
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

    /// <summary>Records in the document's change set what the page tree remedies of a conservative plan ask for.</summary>
    private static void Attach(PdfDocument document)
    {
        var plan = new PdfRepairer().Analyze(document, cancellationToken: Token);
        var nulled = 0;
        var monitor = default(OperationMonitor);

        PageTreeRepair.Apply(document, plan.Remedies, [], everyOrphan: false, [], ref nulled, ref monitor).Should().BeTrue();
    }
}
