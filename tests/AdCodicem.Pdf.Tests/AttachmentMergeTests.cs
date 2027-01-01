using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's eighth slice, in a merge: the parts' <c>/EmbeddedFiles</c> trees are merged into one, a key held already renamed and
/// reported, the file's names untouched, and their catalogs' <c>/AF</c> arrays unioned, more than one part's reported.
/// </summary>
public sealed class AttachmentMergeTests
{
    private static readonly PdfName AF = PdfName.Get("AF");

    [Fact]
    public void Two_parts_files_under_one_key_are_both_kept_the_later_renamed_and_reported()
    {
        using var first = Part(associated: true, ("factur-x.xml", "factur-x.xml", "first"));
        using var second = Part(associated: true, ("factur-x.xml", "factur-x.xml", "second"));

        var (result, written) = Merge(first, second);

        using (written)
        {
            var files = written.Attachments.ToArray();
            files.Select(file => (file.Key, file.FileName, Text(file))).Should().Equal(
                ("factur-x.xml", "factur-x.xml", "first"),
                ("factur-x.xml~2", "factur-x.xml", "second"));
            files.Should().OnlyContain(file => file.Level == PdfAttachmentLevel.Document && file.IsAssociated);
            files.Should().OnlyContain(file => file.Relationship == PdfAssociatedFileRelationship.Data);

            var associated = written.Catalog!.GetArray(AF)!;
            Enumerable.Range(0, associated.Count).Select(i => ((PdfReference)associated[i]).Id).Should().Equal(
                files.Select(file => file.Id!.Value),
                "a file the tree and /AF both name is one object");
        }

        var renamed = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.AttachmentKeyRenamed).Which;
        renamed.Part.Should().Be(1);
        renamed.Message.Should().Contain("factur-x.xml~2");
        var combined = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.AssociatedFilesCombined).Which;
        combined.Part.Should().BeNull();
        combined.Message.Should().StartWith("2 parts");
        result.Report.Count(PdfOperationCode.CatalogEntryDropped).Should().Be(0, "the merge owns /AF and /Names /EmbeddedFiles");
    }

    [Fact]
    public void A_renamed_key_lands_on_no_key_a_part_holds_and_the_base_keeps_its_own()
    {
        using var first = Part(associated: false, ("a", "base.txt", "base"));
        using var second = Part(associated: false, ("a", "later.txt", "later"), ("a~2", "held.txt", "held"));

        var (result, written) = Merge(first, second);

        using (written)
        {
            written.Attachments.Select(file => (file.Key, file.FileName)).Should().Equal(
                ("a", "base.txt"),
                ("a~2", "held.txt"),
                ("a~3", "later.txt"));
        }

        result.Report.Count(PdfOperationCode.AttachmentKeyRenamed).Should().Be(1);
        result.Report.Count(PdfOperationCode.AssociatedFilesCombined).Should().Be(0, "no part has document-level associated files");
    }

    [Fact]
    public void Keys_that_read_alike_in_two_encodings_are_one_key()
    {
        // Acrobat writes keys in UTF-16BE even when they are ASCII: the first part's key reads as the second's.
        using var first = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [<FEFF004D006100740068004D004C002E0078006D006C> 4 0 R] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (MathML.xml) /UF <FEFF004D006100740068004D004C002E0078006D006C> /EF << /F 5 0 R >> >>",
            Data("first"));
        using var second = Part(associated: false, ("MathML.xml", "MathML.xml", "second"));

        var (result, written) = Merge(first, second);

        using (written)
        {
            // Sorted by their text, the renamed key, in PDFDocEncoding as its part wrote it, comes after the one in UTF-16BE.
            written.Attachments.Select(file => (file.Key, Text(file))).Should().Equal(("MathML.xml", "first"), ("MathML.xml~2", "second"));
            var keys = NameTreeReader.Read(written, written.Catalog!.GetDictionary(PdfName.Names)!.GetRaw(PdfName.Get("EmbeddedFiles")), out _);
            keys[1].Key.Bytes.ToArray().Should().Equal("MathML.xml~2"u8.ToArray());
            written.Attachments.Remove(written.Attachments.ToList()[0]);
            written.Attachments.Select(file => file.Key).Should().Equal("MathML.xml~2");
        }

        result.Report.Count(PdfOperationCode.AttachmentKeyRenamed).Should().Be(1);
    }

    [Fact]
    public void A_key_twice_in_one_tree_carries_the_file_its_attachments_list_and_the_other_is_reported_with_the_part()
    {
        using var document = Part(associated: false, ("a", "one.txt", "one"), ("a", "two.txt", "two"));

        var (result, written) = Merge(document);

        using (written)
        {
            written.Attachments.Select(file => (file.Key, file.FileName)).Should().Equal(("a", "one.txt"));
        }

        result.Report.Entries.Should().BeEmpty();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentTreeEntriesIgnored);
    }

    [Theory]
    [InlineData("text#2Fxml;#20charset=utf-8", "text/xml; charset=utf-8")]
    [InlineData("xml", "xml")]
    [InlineData("Text#2FXML", "Text/XML")]
    public void A_merge_carries_the_subtype_of_a_file_as_it_is_written_whether_it_is_a_media_type_or_not(string written, string read)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AF [4 0 R] >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (a.xml) /UF (a.xml) /AFRelationship /Data /EF << /F 5 0 R >> >>",
            $"<< /Type /EmbeddedFile /Subtype /{written} /Length 4 >>\nstream\n<x/>\nendstream");

        var (_, merged) = Merge(document);

        using (merged)
        {
            merged.Attachments.Single().FileSpecification.GetDictionary(PdfName.Get("EF"))!.GetStream(PdfName.Get("F"))!.Dictionary.GetName(PdfName.Subtype)!.Value
                .Should().Be(read);
        }
    }

    [Fact]
    public void Identical_files_of_two_parts_are_written_once()
    {
        using var first = Part(associated: true, ("a", "same.txt", "same"));
        using var second = Part(associated: true, ("a", "same.txt", "same"));

        var (result, written) = Merge(first, second);

        using (written)
        {
            var files = written.Attachments.ToArray();
            files.Select(file => file.Key).Should().Equal("a", "a~2");
            files[1].Id.Should().Be(files[0].Id!.Value, "two parts' identical files are one object");
            written.Catalog!.GetArray(AF)!.Count.Should().Be(1, "/AF names the object once");
        }

        result.Report.Count(PdfOperationCode.AssociatedFilesCombined).Should().Be(1, "two parts have document-level associated files");
    }

    [Fact]
    public void One_part_with_associated_files_is_not_reported_and_a_part_without_files_adds_none()
    {
        using var first = Part(associated: true, ("a", "a.txt", "a"));
        using var second = Pages();

        var (result, written) = Merge(first, second);

        using (written)
        {
            written.Attachments.Select(file => file.Key).Should().Equal("a");
            written.Catalog!.GetArray(AF)!.Count.Should().Be(1);
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Parts_without_files_write_no_tree_and_no_associated_files()
    {
        using var first = Pages();
        using var second = Pages();

        var (_, written) = Merge(first, second);

        using (written)
        {
            written.Catalog!.ContainsKey(PdfName.Names).Should().BeFalse();
            written.Catalog.ContainsKey(AF).Should().BeFalse();
            written.Attachments.Should().BeEmpty();
        }
    }

    [Fact]
    public void A_portfolio_part_gives_its_pages_and_none_of_its_files()
    {
        using var first = Part(associated: false, ("a", "a.txt", "a"));
        using var portfolio = Part(associated: false, "/Collection << /Type /Collection >>", ("member", "member.pdf", "member"));

        var (_, written) = Merge(first, portfolio);

        using (written)
        {
            written.Pages.Count.Should().Be(2);
            written.Attachments.Select(file => file.Key).Should().Equal("a");
        }
    }

    [Fact]
    public void Associated_files_the_tree_does_not_hold_are_unioned_and_a_value_not_a_file_is_left_out()
    {
        using var first = Open(
            "<< /Type /Catalog /Pages 2 0 R /AF [4 0 R 7 0 R << /Type /Filespec /F (direct.txt) >> 6 0 R 4 0 R] >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Filespec /F (only.txt) /AFRelationship /Source /EF << /F 5 0 R >> >>",
            Data("only"),
            "(not a file)");

        var (_, written) = Merge(first);

        using (written)
        {
            written.Attachments.Select(file => (file.FileName, file.IsAssociated, file.Key)).Should().Equal(
                ("only.txt", true, (string?)null),
                ("direct.txt", true, null));
            written.Catalog!.GetArray(AF)!.Count.Should().Be(2, "an object named twice is listed once, a missing one and a string not at all");
        }
    }

    [Fact]
    public void Extracted_pages_keep_their_document_files()
    {
        using var document = Part(associated: true, ("a", "a.txt", "a"));
        using var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)0], cancellationToken: TestContext.Current.CancellationToken);

        using var written = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        written.Attachments.Should().ContainSingle().Which.Should().Match<PdfAttachment>(file => file.Key == "a" && file.IsAssociated);
    }

    [Fact]
    public void A_file_another_merge_adds_ranks_after_its_part_s_tree()
    {
        using var first = Part(associated: false, ("a", "base.txt", "base"));
        var attachments = new AttachmentsMerge(documentFiles: true);
        var adding = new AddingMerge(attachments);

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(first, [0])], output, null, default, merges: [adding, attachments]);

        using (var written = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken))
        {
            written.Attachments.Select(file => (file.Key, file.FileName)).Should().Equal(("a", "base.txt"), ("a~2", "original.pdf"));
        }

        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.AttachmentKeyRenamed);
        FluentActions.Invoking(() => attachments.Add(0, null!, default)).Should().Throw<ArgumentNullException>();
    }

    private static (PdfSaveResult Result, PdfDocument Written) Merge(params PdfDocument[] documents)
    {
        var parts = new PageAssemblyWriter.Part[documents.Length];

        for (var i = 0; i < parts.Length; i++)
        {
            parts[i] = new(documents[i], [.. Enumerable.Range(0, documents[i].Pages.Count)]);
        }

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default);
        return (result, new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken));
    }

    private static PdfDocument Part(bool associated, params (string Key, string FileName, string Data)[] files) =>
        Part(associated, string.Empty, files);

    /// <summary>A one-page document whose tree holds <paramref name="files"/>, each in its own objects, in order.</summary>
    private static PdfDocument Part(bool associated, string catalogEntries, params (string Key, string FileName, string Data)[] files)
    {
        var names = new StringBuilder();
        var references = new StringBuilder();
        var bodies = new List<string> { string.Empty, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>", "<< /Type /Page /Parent 2 0 R >>" };

        foreach (var (key, fileName, data) in files)
        {
            var number = bodies.Count + 1;
            _ = names.Append(CultureInfo.InvariantCulture, $"({key}) {number} 0 R ");
            _ = references.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
            bodies.Add($"<< /Type /Filespec /F ({fileName}) /UF ({fileName}) /AFRelationship /Data /EF << /F {number + 1} 0 R >> >>");
            bodies.Add(Data(data));
        }

        var af = associated ? $"/AF [{references}]" : string.Empty;
        bodies[0] = $"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [{names}] >> >> {af} {catalogEntries} >>";
        return Open([.. bodies]);
    }

    private static PdfDocument Pages() =>
        Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>", "<< /Type /Page /Parent 2 0 R >>");

    private static string Data(string data) => $"<< /Length {data.Length} >>\nstream\n{data}\nendstream";

    private static string Text(PdfAttachment attachment)
    {
        using var stream = attachment.OpenRead();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static PdfDocument Open(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>A merge that writes a file specification of its own and adds it to the tree under the base's key.</summary>
    private sealed class AddingMerge(AttachmentsMerge attachments) : CatalogMerge
    {
        public override bool Owns(PdfName key) => false;

        public override void Collect(in CatalogPart part, CatalogOutput output)
        {
            var id = output.Writer.Reserve();
            var specification = new PdfDictionary();
            specification.Set(PdfName.Type, PdfName.Get("Filespec"));
            specification.Set(PdfName.Get("F"), PdfString.FromText("original.pdf"));
            output.Writer.WriteObject(id, specification, BalancedPageTree.OwnNumbers.Instance);
            attachments.Add(part.Source.Index, PdfString.FromText("a"), id, part.Source.Reported);
        }
    }
}
