using System.Collections;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's eighth slice, on one document: <see cref="PdfAttachmentCollection"/> lists, reads, adds, replaces and removes the
/// files a document carries at each level, the bytes of a file added read from the caller's stream only as a save writes them.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Security",
    "CA5351:Do Not Use Broken Cryptographic Algorithms",
    Justification = "The BCL's MD5 is the reference /CheckSum is checked against; /CheckSum is a checksum, not security.")]
public sealed class AttachmentTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";
    private const string Pages = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R >>";

    private static readonly DateTimeOffset Created = new(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(1));

    public static TheoryData<PdfSaveMode, PdfObjectStreamMode> Saves => new()
    {
        { PdfSaveMode.FullRewrite, PdfObjectStreamMode.Never },
        { PdfSaveMode.FullRewrite, PdfObjectStreamMode.Generate },
        { PdfSaveMode.Incremental, PdfObjectStreamMode.Never },
    };

    /// <summary>The five ways a file is added — tree, tree and <c>/AF</c>, page, pinned, annotation —, each removed and replaced.</summary>
    public static TheoryData<int, bool> LettingGo => new()
    {
        { 0, false }, { 1, false }, { 2, false }, { 3, false }, { 4, false },
        { 0, true }, { 1, true }, { 2, true }, { 3, true }, { 4, true },
    };

    private static Config Settings => Config.QuickThrowOnFailure.WithMaxTest(40).WithReplay(0x5EED_8887UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    [Theory]
    [MemberData(nameof(Saves))]
    public void A_file_added_to_the_document_is_written_with_its_size_checksum_and_names(PdfSaveMode mode, PdfObjectStreamMode objectStreams)
    {
        using var document = Open(Catalog, Pages, Page);
        var bytes = Encoding.UTF8.GetBytes("<invoice>déjà</invoice>");

        var added = document.Attachments.Add(new PdfAttachmentSpec("factur-x.xml", () => new MemoryStream(bytes))
        {
            MimeType = (PdfMediaType)"text/xml",
            Description = "Factur-X invoice",
            Relationship = PdfAssociatedFileRelationship.Alternative,
            CreationDate = Created,
            ModificationDate = Created.AddDays(1),
        });

        added.Level.Should().Be(PdfAttachmentLevel.Document);
        added.Key.Should().Be("factur-x.xml");
        added.IsAssociated.Should().BeTrue("a relationship lists the file in the catalog's /AF");
        Read(added).Should().Equal(bytes, "before a save, the caller's bytes are read");

        using var saved = Reopen(document, mode, objectStreams);
        var attachment = saved.Attachments.Should().ContainSingle().Subject;
        attachment.Key.Should().Be("factur-x.xml");
        attachment.FileName.Should().Be("factur-x.xml");
        attachment.Description.Should().Be("Factur-X invoice");
        attachment.MimeType.Should().Be((PdfMediaType)"text/xml");
        attachment.Relationship.Should().Be(PdfAssociatedFileRelationship.Alternative);
        attachment.IsAssociated.Should().BeTrue();
        attachment.Size.Should().Be(bytes.Length);
        attachment.CheckSum.ToArray().Should().Equal(MD5.HashData(bytes));
        attachment.CreationDate.Should().Be(Created);
        attachment.ModificationDate.Should().Be(Created.AddDays(1));
        attachment.HasContent.Should().BeTrue();
        Read(attachment).Should().Equal(bytes);

        var specification = attachment.FileSpecification;
        specification.GetName(PdfName.Type).Should().Be(PdfName.Get("Filespec"));
        var stream = specification.GetDictionary(PdfName.Get("EF"))!.GetRaw(PdfName.Get("F")).AsStream()!;
        stream.Dictionary.GetName(PdfName.Subtype)!.Value.Should().Be("text/xml");
        stream.Dictionary.GetName(PdfName.Filter).Should().Be(PdfName.FlateDecode);
        saved.Catalog!.GetRaw(PdfName.Get("AF")).AsArray().Should().ContainSingle();
    }

    [Fact]
    public void No_attachment_is_listed_of_pages_lost_as_they_are_read()
    {
        using var document = new PdfReader().Open(ImposedDocument.LostOnceRebuilt());

        document.Attachments.Should().BeEmpty();
        document.Pages.Count.Should().Be(0);
    }

    [Fact]
    public void A_file_stored_without_compression_reads_back_as_it_is()
    {
        using var document = Open(Catalog, Pages, Page);
        var bytes = Enumerable.Range(0, 200_000).Select(i => (byte)(i * 13)).ToArray();

        _ = document.Attachments.Add(new PdfAttachmentSpec("data.bin", () => new MemoryStream(bytes)) { Compress = false });

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        var attachment = saved.Attachments.Should().ContainSingle().Subject;
        attachment.IsAssociated.Should().BeFalse("no relationship keeps the file in /EmbeddedFiles alone");
        attachment.Relationship.Should().BeNull();
        attachment.FileSpecification.GetDictionary(PdfName.Get("EF"))!.GetRaw(PdfName.Get("F")).AsStream()!
            .Dictionary.ContainsKey(PdfName.Filter).Should().BeFalse();
        Read(attachment).Should().Equal(bytes);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void A_file_added_to_a_page_is_associated_with_it(PdfSaveMode mode, PdfObjectStreamMode objectStreams)
    {
        using var document = Open(Catalog, Pages, Page);

        var added = document.Attachments.Add((PdfPageIndex)0, Spec("chart.xlsx", "figures"));

        added.Level.Should().Be(PdfAttachmentLevel.Page);
        added.Page.Should().Be((PdfPageIndex)0);
        added.Relationship.Should().Be(PdfAssociatedFileRelationship.Unspecified, "a page's file is always associated");

        using var saved = Reopen(document, mode, objectStreams);
        var attachment = saved.Attachments.Should().ContainSingle().Subject;
        attachment.Level.Should().Be(PdfAttachmentLevel.Page);
        attachment.Key.Should().BeNull();
        attachment.IsAssociated.Should().BeTrue();
        Text(attachment).Should().Be("figures");
        saved.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Get("AF")).AsArray().Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void A_file_added_to_an_annotation_is_associated_with_it(PdfSaveMode mode, PdfObjectStreamMode objectStreams)
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] >>");

        var added = document.Attachments.Add(new PdfObjectId(4, 0), Spec("note.txt", "a note") with { });

        added.Level.Should().Be(PdfAttachmentLevel.Annotation);
        added.Annotation.Should().Be(new PdfObjectId(4, 0));

        using var saved = Reopen(document, mode, objectStreams);
        var attachment = saved.Attachments.Should().ContainSingle().Subject;
        attachment.Level.Should().Be(PdfAttachmentLevel.Annotation);
        attachment.Page.Should().Be((PdfPageIndex)0);
        attachment.Annotation.Should().NotBeNull();
        Text(attachment).Should().Be("a note");
    }

    [Fact]
    public void An_object_no_page_lists_is_refused_as_an_annotation()
    {
        using var document = Open(Catalog, Pages, Page, "<< /Type /Annot /Subtype /Text >>");

        FluentActions.Invoking(() => document.Attachments.Add(new PdfObjectId(4, 0), Spec("a.txt", "a")))
            .Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => document.Attachments.Add(new PdfObjectId(9, 0), Spec("a.txt", "a")))
            .Should().Throw<ArgumentException>();
        document.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void Every_level_is_listed_in_the_order_of_the_document()
    {
        using var document = Open(Listing());

        var attachments = document.Attachments.ToList();

        attachments.Select(attachment => (attachment.Level, attachment.FileName, attachment.IsAssociated)).Should().Equal(
            (PdfAttachmentLevel.Document, "tree.xml", false),
            (PdfAttachmentLevel.Document, "factur-x.xml", true),
            (PdfAttachmentLevel.Page, "page.txt", true),
            (PdfAttachmentLevel.Page, "pinned.txt", false),
            (PdfAttachmentLevel.Annotation, "annotated.txt", true),
            (PdfAttachmentLevel.Page, "direct.txt", false));
        attachments[0].Key.Should().Be("a-key");
        attachments[1].Key.Should().BeNull("the /AF entry names another file specification than the tree");
        attachments[1].Relationship.Should().Be(PdfAssociatedFileRelationship.Alternative);
        attachments[3].Annotation.Should().Be(new PdfObjectId(12, 0));
        attachments[5].Id.Should().BeNull("the file specification is written directly in its annotation");
        attachments[5].Annotation.Should().BeNull("the annotation is written directly in /Annots");
        attachments.Select(Text).Should().Equal("tree", "invoice", "page", "pinned", "annotated", "direct");
        document.Attachments.Count.Should().Be(6);
        document.Attachments.Find("a-key").Should().BeSameAs(attachments[0]);
        document.Attachments.Find("tree.xml").Should().BeNull("a key, not a file name, finds an attachment");
    }

    [Fact]
    public void Names_dates_and_sizes_are_read_as_the_file_gives_them()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R (b) 6 0 R (c) 8 0 R (d) 10 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (dos.txt) /EF << /F 5 0 R >> /AFRelationship /Custom >>",
            Data("/Params << /Size -1 /CreationDate (D:2024) /ModDate (D:20240231) >>", "a"),
            "<< /Type /Filespec /UF <FEFF00E9> /F (e) /EF << /UF 7 0 R >> >>",
            Data("/Params << /Size 99999999999 /CreationDate (D:20240102030405Z) /ModDate (not a date) >>", "b"),
            "<< /Type /Filespec /Unix (unix.txt) >>",
            "null",
            "<< /Type /Filespec >>",
            "null");

        var attachments = document.Attachments.ToList();

        attachments.Select(attachment => attachment.FileName).Should().Equal("dos.txt", "é", "unix.txt", "d");
        attachments[0].Relationship.Should().Be(PdfAssociatedFileRelationship.Create("Custom"), "a second-class name reads as itself");
        attachments[0].Size.Should().BeNull("a negative size is none");
        attachments[0].CreationDate.Should().Be(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero));
        attachments[0].ModificationDate.Should().BeNull("February has no 31st");
        attachments[1].Size.Should().Be(99999999999, "the size is what /Params declares, never used to read");
        attachments[1].CreationDate.Should().Be(new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.Zero));
        attachments[1].ModificationDate.Should().BeNull();
        Text(attachments[1]).Should().Be("b", "/UF holds the stream when /F does not");
        attachments[2].HasContent.Should().BeFalse();
        attachments[2].MimeType.Should().BeNull();
        attachments[2].CheckSum.IsEmpty.Should().BeTrue();
        FluentActions.Invoking(attachments[2].OpenRead).Should().Throw<InvalidOperationException>();
        attachments[2].ToString().Should().Contain("unix.txt");
    }

    [Fact]
    public void Related_files_are_read_as_absent_and_reported_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> /AF [4 0 R] >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (mac.txt) /RF << /F [(fork) 5 0 R] >> /EF << /F 5 0 R >> >>",
            Data(string.Empty, "data"));

        _ = document.Attachments.Count;
        _ = document.Attachments.Add(Spec("other.txt", "x"));
        _ = document.Attachments.Count;

        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentRelatedFilesIgnored)
            .Should().ContainSingle().Which.Message.Should().Contain("mac.txt");
    }

    [Theory]
    [InlineData("/Subtype /text#2Fxml", "text/xml", null)]
    [InlineData("/Subtype /Text#2FXML", "Text/XML", null)]
    [InlineData("", null, null)]
    [InlineData("/Subtype null", null, null)]
    [InlineData("/Subtype 99 0 R", null, null)]
    [InlineData("/Subtype /xml", null, "The file a.xml has the /Subtype /xml, which is no media type*")]
    [InlineData("/Subtype /text#2Fxml;#20charset=utf-8", null, "The file a.xml has the /Subtype /text#2Fxml;#20charset=utf-8, which is no media type*")]
    [InlineData("/Subtype /", null, "The file a.xml has the /Subtype /, which is no media type*")]
    [InlineData("/Subtype (text/xml)", null, "The file a.xml has a /Subtype that is no name, which is no media type*")]
    public void A_media_type_is_read_as_the_file_writes_it_and_one_that_is_none_is_read_as_absent_and_reported_once(string subtype, string? read, string? message)
    {
        // Two file specifications name one file, and the document lists them again once it is edited.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R (b) 6 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (a.xml) /EF << /F 5 0 R >> >>",
            Data($"/Type /EmbeddedFile {subtype}", "data"),
            "<< /Type /Filespec /F (b.xml) /EF << /F 5 0 R >> >>");

        document.Attachments.Select(attachment => attachment.MimeType?.Value).Should().Equal(read, read);
        _ = document.Attachments.Add(Spec("other.txt", "x"));
        document.Attachments.Should().HaveCount(3);

        var reports = document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentMediaTypeIgnored).ToList();
        reports.Should().HaveCount(message is null ? 0 : 1);
        reports.Should().OnlyContain(report => report.Severity == PdfDiagnosticSeverity.Warning);
        reports.Select(report => report.Message).Should().AllSatisfy(text => text.Should().Match(message));
    }

    [Fact]
    public void A_media_type_that_is_none_is_reported_for_each_file_and_what_it_quotes_is_bounded()
    {
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /AF [<< /Type /Filespec /EF << /F 4 0 R >> >> << /Type /Filespec /F ({new string('b', 100_000)}) /EF << /F 5 0 R >> >>] >>",
            Pages,
            Page,
            Data($"/Subtype /{new string('x', 100_000)}", "data"),
            Data("/Subtype /y", "other"));

        document.Attachments.Should().HaveCount(2).And.OnlyContain(attachment => attachment.MimeType == null);

        var reports = document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentMediaTypeIgnored).Select(report => report.Message).ToList();
        reports.Should().HaveCount(2);
        reports[0].Should().StartWith("The file without a name has the /Subtype /xxx").And.Contain("of 100000 bytes");
        reports[0].Length.Should().BeLessThan(400);
        reports[1].Should().StartWith("The file bbb").And.Contain("b… has the /Subtype /y");
        reports[1].Length.Should().BeLessThan(400);
    }

    [Fact]
    public void A_media_type_is_written_as_it_was_given()
    {
        using var document = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add(Spec("a.xml", "a") with { MimeType = (PdfMediaType)"Text/XML" });
        using var output = new MemoryStream();
        _ = document.Save(output);

        using var written = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);

        written.Attachments.Single().MimeType!.Value.Value.Should().Be("Text/XML");
    }

    [Fact]
    public void Related_files_of_a_specification_written_directly_are_reported_once_however_its_holder_is_edited()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AF [<< /Type /Filespec /F (a.txt) /RF << >> /EF << /F 4 0 R >> >> << /Type /Filespec /F (b.txt) /EF << /F 4 0 R >> >> "
            + "<< /Type /Filespec /F (c.txt) /RF << >> /EF << /F 4 0 R >> >> << /Type /Filespec /RF << >> /EF << /F 5 0 R >> >>] >>",
            Pages,
            Page,
            Data(string.Empty, "data"),
            Data(string.Empty, "other"));

        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.FileName == "b.txt"));
        document.Attachments.Count.Should().Be(3);

        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentRelatedFilesIgnored)
            .Select(diagnostic => diagnostic.Message.Split(" gives ")[0])
            .Should().Equal(
                ["The file specification of a.txt", "The file specification of c.txt", "The file specification of an attachment"],
                "each file is told from the others by its name and its embedded file, and none is reported again");
    }

    [Fact]
    public void Related_files_are_reported_for_each_specification_that_differs_in_its_object_its_holder_or_its_embedded_file()
    {
        const string Direct = "<< /Type /Filespec /F (a.txt) /RF << >> /EF << /F 4 0 R >> >>";
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /AF [{Direct} << /Type /Filespec /F (a.txt) /RF << >> /EF << /F 5 0 R >> >> 6 0 R 7 0 R] >>",
            Pages,
            $"<< /Type /Page /Parent 2 0 R /AF [{Direct}] >>",
            Data(string.Empty, "data"),
            Data(string.Empty, "other"),
            Direct,
            Direct);

        document.Attachments.Count.Should().Be(5);

        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentRelatedFilesIgnored).Should().Be(5);
    }

    [Fact]
    public void A_name_tree_tens_of_thousands_of_nodes_deep_with_a_loop_is_listed_without_recursion()
    {
        // Objects 4 to 20,003 each name the next as their one kid, and the last names the first again; the leaf at the end
        // of the chain is never reached, and a key at every node names one file.
        const int Depth = 20_000;
        var builder = Builder(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 4 0 R >> >>",
            Pages,
            Page);

        for (var number = 4; number < 4 + Depth; number++)
        {
            var next = number + 1 < 4 + Depth ? number + 1 : 4;
            builder.WithObject(number, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"<< /Kids [{next} 0 R] /Names [(k{number:D6}) {4 + Depth} 0 R] >>"));
        }

        builder.WithObject(4 + Depth, "<< /Type /Filespec /F (deep.txt) >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var started = ThreadCpuTime.Used;
        var attachments = document.Attachments.ToList();
        var used = ThreadCpuTime.Used - started;

        attachments.Should().HaveCount(Depth, "each node's key names the file specification");
        attachments[0].Key.Should().Be("k020003", "a node's kids come before its own pairs");
        used.Should().BeLessThan(TimeSpan.FromSeconds(10));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(Depth * 2_000L, "a node costs what reading it costs");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentTreeEntriesIgnored)
            .Which.Message.Should().Contain("1 node(s) met again");
    }

    [Fact]
    public void A_key_met_again_lists_the_file_first_met_and_what_the_tree_leaves_out_is_reported_once()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R (a) 5 0 R /b 5 0 R (c)] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (one.txt) /UF (one.txt) >>",
            "<< /Type /Filespec /F (two.txt) /UF (two.txt) >>");

        document.Attachments.Select(attachment => (attachment.Key, attachment.FileName)).Should().Equal(("a", "one.txt"));
        document.Attachments.Find("a")!.FileName.Should().Be("one.txt", "a search through the tree finds the first");
        _ = document.Attachments.Add(Spec("d.txt", "d"));

        var reported = document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentTreeEntriesIgnored).Which;
        reported.Severity.Should().Be(PdfDiagnosticSeverity.Warning);
        reported.Message.Should().Contain("1 key(s) met again, 2 pair(s) whose key is no string and 0 node(s)");
        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Attachments.Select(attachment => attachment.Key).Should().Equal("a", "d.txt");
        saved.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentTreeEntriesIgnored, "the tree was written anew");
    }

    [Fact]
    public void A_key_held_already_is_refused_or_renamed_as_the_caller_chooses()
    {
        using var document = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add(Spec("a.txt", "first"));
        _ = document.Attachments.Add(Spec("b.txt", "second") with { Key = "a.txt~2" });

        FluentActions.Invoking(() => document.Attachments.Add(Spec("a.txt", "again")))
            .Should().Throw<ArgumentException>().WithMessage("*a.txt*");

        var renamed = document.Attachments.Add(Spec("a.txt", "again") with { Collision = PdfAttachmentCollision.Rename });

        renamed.Key.Should().Be("a.txt~3", "the first free suffix");
        renamed.FileName.Should().Be("a.txt", "the file keeps its name");
        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Attachments.Select(attachment => attachment.Key).Should().Equal("a.txt", "a.txt~2", "a.txt~3");
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Files_added_together_are_written_as_files_added_one_at_a_time_and_given_in_their_order(PdfSaveMode mode)
    {
        PdfAttachmentSpec[] specs =
        [
            .. Enumerable.Range(0, 99).Select(i => Spec(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"file{98 - i:D2}.txt"), $"{98 - i}")),
            Spec("data.xml", "xml") with { Relationship = PdfAssociatedFileRelationship.Data },
        ];
        using var document = Open(Catalog, Pages, Page);
        using var one = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add(Spec("held.txt", "held"));
        _ = one.Attachments.Add(Spec("held.txt", "held"));

        var added = document.Attachments.AddRange(specs);

        foreach (var spec in specs)
        {
            _ = one.Attachments.Add(spec);
        }

        added.Select(attachment => attachment.Key).Should().Equal(specs.Select(spec => spec.FileName));
        added.Should().OnlyContain(attachment => document.Attachments.Contains(attachment));
        added.Select(attachment => attachment.IsAssociated).Should().Equal(specs.Select(spec => spec.Relationship is not null));
        using var saved = Reopen(document, mode);
        using var expected = Reopen(one, mode);
        saved.Attachments.Select(attachment => (attachment.Key, attachment.IsAssociated, Text(attachment)))
            .Should().Equal(expected.Attachments.Select(attachment => (attachment.Key, attachment.IsAssociated, Text(attachment)))).And.HaveCount(101);
    }

    [Fact]
    public void Files_added_together_under_one_key_take_the_suffixes_files_added_one_at_a_time_take()
    {
        using var document = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add(Spec("held.txt", "held") with { Key = "a.txt~3" });
        var spec = Spec("a.txt", "x") with { Collision = PdfAttachmentCollision.Rename };

        document.Attachments.AddRange([spec, spec, Spec("b.txt", "y"), spec, spec with { Key = "b.txt" }])
            .Select(attachment => attachment.Key).Should().Equal("a.txt", "a.txt~2", "b.txt", "a.txt~4", "b.txt~2");
        document.Attachments.Invoking(list => list.AddRange([spec, Spec("c.txt", "z") with { Key = "a.txt~5" }]))
            .Should().Throw<ArgumentException>("the file before it took that suffix").WithMessage("*a.txt~5*");
    }

    [Fact]
    public void Files_added_together_under_keys_that_read_alike_are_told_apart_as_files_added_one_at_a_time()
    {
        // A language escape is no text: the two keys read "a.txt".
        using var document = Open(Catalog, Pages, Page);
        var escaped = Spec("one", "1") with { Key = "\u001Bfr\u001Ba.txt", Collision = PdfAttachmentCollision.Rename };
        var plain = Spec("two", "2") with { Key = "a.txt" };

        document.Attachments.Invoking(list => list.AddRange([escaped, plain])).Should().Throw<ArgumentException>();
        document.Attachments.AddRange([escaped, plain with { Collision = PdfAttachmentCollision.Rename }, escaped])
            .Select(attachment => attachment.Key).Should().Equal("a.txt", "a.txt~2", "a.txt~3");
    }

    [Fact]
    public void A_file_refused_among_files_added_together_leaves_the_document_as_it_was()
    {
        using var document = Claiming("pdfaid:part=\"3\" pdfaid:conformance=\"B\"");
        var typed = Spec("a.xml", "a") with { MimeType = (PdfMediaType)"text/xml", Relationship = PdfAssociatedFileRelationship.Data };
        var attachments = document.Attachments;

        attachments.Invoking(list => list.AddRange([typed, typed])).Should().Throw<ArgumentException>()
            .WithMessage("*under the key a.xml already*").WithParameterName("specs");
        attachments.Invoking(list => list.AddRange([typed, Spec("b.txt", "b")])).Should().Throw<PdfConformanceException>();
        attachments.Invoking(list => list.AddRange([typed, null!])).Should().Throw<ArgumentException>().WithParameterName("specs");
        attachments.Invoking(list => list.AddRange([typed, typed with { Key = "b", Description = "\uD800" }])).Should().Throw<ArgumentException>();
        attachments.Invoking(list => list.AddRange(null!)).Should().Throw<ArgumentNullException>();

        attachments.AddRange([]).Should().BeEmpty();
        attachments.Should().BeEmpty();
        (document.Changes?.IsEmpty ?? true).Should().BeTrue("nothing is recorded");
    }

    [Fact]
    public void Files_added_together_are_refused_once_the_document_is_disposed_of()
    {
        var document = Open(Catalog, Pages, Page);
        var attachments = document.Attachments;
        document.Dispose();

        attachments.Invoking(list => list.AddRange([])).Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void A_file_added_to_a_document_whose_page_lists_the_catalog_as_an_annotation_is_given_at_the_document_s_level()
    {
        using var document = Open(Catalog, Pages, "<< /Type /Page /Parent 2 0 R /Annots [1 0 R] >>");

        var added = document.Attachments.AddRange([Spec("a.txt", "a") with { Relationship = PdfAssociatedFileRelationship.Data }])[0];

        document.Attachments.Count.Should().Be(2, "the catalog is walked as the document and as an annotation");
        added.Level.Should().Be(PdfAttachmentLevel.Document);
        added.Key.Should().Be("a.txt");
    }

    [Fact]
    public void A_file_added_where_the_caller_s_catalog_keeps_the_names_out_of_reach_is_refused_and_undone()
    {
        // A reference made from a number alone reads as null: the names are written, and no listing finds them.
        using var document = Open(Catalog, Pages, Page);
        var names = document.AddObject(new PdfDictionary(0));
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Names, new PdfReference(names.Id));
        document.SetObject(new PdfObjectId(1, 0), catalog);
        var recorded = document.Changes!.Count;

        document.Attachments.Invoking(list => list.AddRange([Spec("a.txt", "a")])).Should().Throw<InvalidOperationException>().WithMessage("*not listed*");

        document.Changes!.Count.Should().Be(recorded);
        ((PdfDictionary)document.GetObject(names.Id)).Count.Should().Be(0);
    }

    [Fact]
    public void Files_added_together_that_no_relationship_associates_leave_the_associated_files_as_they_are()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AF 4 0 R >>", Pages, Page, "[5 0 R]", "<< /Type /Filespec /F (held.txt) /EF << /F 6 0 R >> >>", Data(string.Empty, "held"));

        _ = document.Attachments.AddRange([Spec("a.txt", "a")]);

        document.Changes!.TryGet(4, out _).Should().BeFalse("nothing was added to the array");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Files_added_together_cost_their_number_once(bool renamed)
    {
        // One edit whatever the number: added one at a time, a thousand files allocate over a gigabyte (#1005).
        long Allocated(int count)
        {
            using var document = Open(Catalog, Pages, Page);
            var specs = Enumerable.Range(0, count).Select(i => renamed
                ? Spec("a.txt", "x") with { Collision = PdfAttachmentCollision.Rename }
                : Spec(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{i:D5}.txt"), "x")).ToArray();
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = document.Attachments.AddRange(specs);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

        _ = Allocated(10);

        ((double)Allocated(4000) / Allocated(1000)).Should().BeLessThan(6, "four times the files allocate four times the memory, not sixteen");
    }

    [Fact]
    public void Keys_stay_sorted_in_a_tree_of_many_nodes()
    {
        using var document = Open(Catalog, Pages, Page);

        for (var i = 99; i >= 0; i--)
        {
            _ = document.Attachments.Add(Spec(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"file{i:D3}.txt"), "x"));
        }

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Attachments.Select(attachment => attachment.Key).Should().BeInAscendingOrder(StringComparer.Ordinal).And.HaveCount(100);
        var root = saved.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("EmbeddedFiles"))!;
        root.ContainsKey(PdfName.Get("Kids")).Should().BeTrue("a hundred keys take more than one leaf");
    }

    [Theory]
    [InlineData("(b.txt) 4 0 R <FEFF0061002E007400780074> 5 0 R <FEFF0063002E007400780074> 6 0 R", "a.txt", "b.txt")]
    [InlineData("(z) 4 0 R <80> 5 0 R <E9> 6 0 R", "z", "\u00E9")]
    public void A_tree_sorted_by_its_keys_bytes_is_edited_and_written_sorted_by_their_text(string names, string first, string second)
    {
        // Sorted by bytes, as ISO 32000 asks: an Acrobat key in UTF-16BE after an ASCII one, or the bullet (80) before é.
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [{names}] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (one.txt) >>",
            "<< /Type /Filespec /F (two.txt) >>",
            "<< /Type /Filespec /F (three.txt) >>");

        _ = document.Attachments.Replace(document.Attachments.First(), Spec("four.txt", "4"));
        document.Attachments.Remove(document.Attachments.Last());

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Attachments.Select(file => file.Key).Should().Equal(first, second);
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void A_file_replaced_keeps_its_place_and_takes_the_new_bytes(PdfSaveMode mode, PdfObjectStreamMode objectStreams)
    {
        using var document = Open(Listing());
        var listed = document.Attachments.ToList();

        _ = document.Attachments.Replace(listed[0], Spec("tree-2.xml", "tree 2"));
        _ = document.Attachments.Replace(listed[1], Spec("factur-x.xml", "invoice 2"));
        _ = document.Attachments.Replace(listed[2], Spec("page-2.txt", "page 2"));
        _ = document.Attachments.Replace(listed[3], Spec("pinned-2.txt", "pinned 2"));
        _ = document.Attachments.Replace(listed[4], Spec("annotated-2.txt", "annotated 2"));
        var direct = document.Attachments.Replace(listed[5], Spec("direct-2.txt", "direct 2"));

        direct.Level.Should().Be(PdfAttachmentLevel.Page);
        using var saved = Reopen(document, mode, objectStreams);
        var attachments = saved.Attachments.ToList();
        attachments.Select(attachment => (attachment.Level, attachment.FileName, attachment.IsAssociated)).Should().Equal(
            (PdfAttachmentLevel.Document, "tree-2.xml", false),
            (PdfAttachmentLevel.Document, "factur-x.xml", true),
            (PdfAttachmentLevel.Page, "page-2.txt", true),
            (PdfAttachmentLevel.Page, "pinned-2.txt", false),
            (PdfAttachmentLevel.Annotation, "annotated-2.txt", true),
            (PdfAttachmentLevel.Page, "direct-2.txt", false));
        attachments[0].Key.Should().Be("a-key", "a replaced file keeps its key");
        attachments[1].Relationship.Should().Be(PdfAssociatedFileRelationship.Alternative, "a replaced file keeps its relationship");
        attachments.Select(Text).Should().Equal("tree 2", "invoice 2", "page 2", "pinned 2", "annotated 2", "direct 2");
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void A_file_removed_leaves_the_others(PdfSaveMode mode, PdfObjectStreamMode objectStreams)
    {
        using var document = Open(Listing());

        foreach (var index in (int[])[5, 4, 3, 1])
        {
            document.Attachments.Remove(document.Attachments.ToList()[index]);
        }

        using var saved = Reopen(document, mode, objectStreams);
        saved.Attachments.Select(attachment => attachment.FileName).Should().Equal("tree.xml", "page.txt");
        saved.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Annots).AsArray().Should().ContainSingle("the file annotations are gone");
    }

    [Fact]
    public void The_last_file_removed_takes_the_tree_with_it()
    {
        using var document = Open(Catalog, Pages, Page);
        var added = document.Attachments.Add(Spec("a.txt", "a"));
        var other = document.Attachments.Add(Spec("b.txt", "b"));
        var page = document.Attachments.Add((PdfPageIndex)0, Spec("p.txt", "p"));

        document.Attachments.Remove(added);
        document.Attachments.Remove(other);
        document.Attachments.Remove(page);

        document.Attachments.Should().BeEmpty();
        document.Catalog!.ContainsKey(PdfName.Names).Should().BeFalse();
        document.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Get("AF")).Should().BeFalse("an array emptied goes with its key");
    }

    [Fact]
    public void A_tree_in_an_object_of_its_own_is_edited_there()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names 4 0 R /AF 5 0 R >>",
            Pages,
            Page,
            "<< /Dests << /Names [] >> >>",
            "[]");

        _ = document.Attachments.Add(Spec("a.txt", "a") with { Relationship = PdfAssociatedFileRelationship.Data });

        ((PdfDictionary)document.GetObject(4)).ContainsKey(PdfName.Get("Dests")).Should().BeTrue("the other trees stay");
        ((PdfArray)document.GetObject(5)).Should().ContainSingle();
        document.Attachments.Remove(document.Attachments.Single());
        ((PdfDictionary)document.GetObject(4)).ContainsKey(PdfName.Get("EmbeddedFiles")).Should().BeFalse();
    }

    [Fact]
    public void An_attachment_of_an_earlier_listing_is_found_again_and_one_removed_is_refused()
    {
        using var document = Open(Listing());
        var stale = document.Attachments.First();
        _ = document.Attachments.Add(Spec("new.txt", "new"));

        document.Attachments.Remove(stale);

        FluentActions.Invoking(() => document.Attachments.Remove(stale)).Should().Throw<ArgumentException>();
        using var other = Open(Listing());
        FluentActions.Invoking(() => document.Attachments.Replace(other.Attachments.ElementAt(5), Spec("x", "x")))
            .Should().Throw<ArgumentException>().WithMessage("*another document*");
    }

    [Fact]
    public void The_bytes_are_read_from_the_callers_stream_only_as_a_save_writes_them()
    {
        using var document = Open(Catalog, Pages, Page);
        var opened = 0;
        var source = new byte[300_000];
        Random.Shared.NextBytes(source);

        _ = document.Attachments.Add(new PdfAttachmentSpec("once.bin", () =>
        {
            opened++;
            return new ForwardOnlyStream(source);
        }));

        opened.Should().Be(0, "adding reads nothing");
        using var first = Reopen(document, PdfSaveMode.FullRewrite);
        opened.Should().Be(1, "a save reads the stream once");
        using var second = Reopen(document, PdfSaveMode.Incremental);
        opened.Should().Be(2, "each save reads it again");
        Read(first.Attachments.Single()).Should().Equal(source);
        Read(second.Attachments.Single()).Should().Equal(source);
    }

    [Fact]
    public async Task An_asynchronous_save_into_a_stream_that_does_not_seek_reads_the_bytes_as_it_writes()
    {
        using var document = Open(Catalog, Pages, Page);
        var source = new byte[400_000];
        Random.Shared.NextBytes(source);
        _ = document.Attachments.Add(new PdfAttachmentSpec("async.bin", () => new ForwardOnlyStream(source)));

        using var output = new MemoryStream();
        await using (var forward = new WriteOnlyStream(output))
        {
            _ = await document.SaveAsync(forward, cancellationToken: TestContext.Current.CancellationToken);
        }

        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        Read(saved.Attachments.Single()).Should().Equal(source);
        saved.Attachments.Single().CheckSum.ToArray().Should().Equal(MD5.HashData(source));
    }

    [Fact]
    public void A_large_file_is_written_and_read_without_being_held()
    {
        const int Length = 48 * 1024 * 1024;
        var path = Path.Combine(Path.GetTempPath(), $"attachment-{Guid.NewGuid():N}.pdf");

        try
        {
            using (var document = Open(Catalog, Pages, Page))
            {
                _ = document.Attachments.Add(new PdfAttachmentSpec("large.bin", () => new PatternStream(Length)) { Compress = false });
                var before = GC.GetAllocatedBytesForCurrentThread();
                _ = document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
                (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(Length / 8, "the save holds a buffer, not the file");
            }

            using var saved = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken);
            var attachment = saved.Attachments.Single();
            attachment.Size.Should().Be(Length);
            var start = GC.GetAllocatedBytesForCurrentThread();
            using var read = attachment.OpenRead();
            using var expected = new PatternStream(Length);
            Same(read, expected).Should().BeTrue();
            (GC.GetAllocatedBytesForCurrentThread() - start).Should().BeLessThan(Length / 8, "the read holds a buffer, not the file");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_large_file_is_written_by_an_incremental_update_without_being_held()
    {
        const int Length = 48 * 1024 * 1024;
        using var directory = new TempDirectory();
        var input = Path.Combine(directory.Path, "input.pdf");
        var path = Path.Combine(directory.Path, "updated.pdf");
        File.WriteAllBytes(input, Builder(Catalog, Pages, Page).BuildClassic(rootNumber: 1));

        using (var document = new PdfReader().Open(input, cancellationToken: TestContext.Current.CancellationToken))
        {
            _ = document.Attachments.Add(new PdfAttachmentSpec("large.bin", () => new PatternStream(Length)) { Compress = false });
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
            // The buffer grows by doubling to the 4 MB limit, allocating about twice it; 127 MB were held before (#932).
            (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(3 * 4 * 1024 * 1024, "the revision past its limit is held beside the target, not in memory");
        }

        Directory.GetFiles(directory.Path).Select(Path.GetFileName).Should().BeEquivalentTo(["input.pdf", "updated.pdf"], "the temporary files are gone");
        using var saved = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken);
        var attachment = saved.Attachments.Single();
        attachment.Size.Should().Be(Length);
        using var read = attachment.OpenRead();
        using var expected = new PatternStream(Length);
        Same(read, expected).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_incremental_update_held_in_a_temporary_file_writes_the_bytes_one_held_in_memory_writes(bool async)
    {
        using var directory = new TempDirectory();
        var data = new byte[300_000];
        new Random(5).NextBytes(data);
        var file = Builder(Catalog, Pages, Page).BuildClassic(rootNumber: 1);
        var spilled = new PdfSaveOptions { Mode = PdfSaveMode.Incremental, IncrementalMemoryLimit = 0, TemporaryDirectory = directory.Path };

        async Task<byte[]> Saved(PdfSaveOptions options, bool viaAsync)
        {
            using var document = new PdfReader().Open(file, cancellationToken: TestContext.Current.CancellationToken);
            _ = document.Attachments.Add(new PdfAttachmentSpec("data.bin", () => new MemoryStream(data)) { Compress = false });
            using var output = new MemoryStream();
            _ = viaAsync
                ? await document.SaveAsync(output, options, cancellationToken: TestContext.Current.CancellationToken)
                : document.Save(output, options, cancellationToken: TestContext.Current.CancellationToken);
            return output.ToArray();
        }

        var held = await Saved(spilled with { IncrementalMemoryLimit = null }, viaAsync: false);

        (await Saved(spilled, async)).Should().Equal(held);
        Directory.GetFiles(directory.Path).Should().BeEmpty("the temporary file is deleted once the save ends");
        (await Saved(spilled with { TemporaryDirectory = null }, viaAsync: false)).Should().Equal(held, "a save to a stream given no directory holds the revision in memory");
    }

    [Fact]
    public void An_incremental_update_whose_temporary_file_cannot_be_made_fails_and_writes_nothing()
    {
        using var document = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add(new PdfAttachmentSpec("data.bin", () => new MemoryStream(new byte[200_000])) { Compress = false });
        using var output = new MemoryStream();
        var options = new PdfSaveOptions
        {
            Mode = PdfSaveMode.Incremental,
            IncrementalMemoryLimit = 0,
            TemporaryDirectory = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}"),
        };

        FluentActions.Invoking(() => document.Save(output, options)).Should().Throw<IOException>();
        output.Length.Should().Be(0, "the output is untouched");
    }

    [Fact]
    public void A_save_to_a_path_holds_its_revision_in_the_directory_the_caller_names()
    {
        using var directory = new TempDirectory();
        using var document = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add(new PdfAttachmentSpec("data.bin", () => new MemoryStream(new byte[200_000])) { Compress = false });
        var options = new PdfSaveOptions { Mode = PdfSaveMode.Incremental, IncrementalMemoryLimit = 0, TemporaryDirectory = Path.Combine(directory.Path, "missing") };

        FluentActions.Invoking(() => document.Save(Path.Combine(directory.Path, "saved.pdf"), options))
            .Should().Throw<IOException>("the directory named, not the target's, holds the revision");
    }

    [Fact]
    public void The_options_of_a_temporary_file_refuse_what_names_none()
    {
        PdfSaveOptions.Default.IncrementalMemoryLimit.Should().Be(4 * 1024 * 1024);
        PdfSaveOptions.Default.TemporaryDirectory.Should().BeNull();
        FluentActions.Invoking(() => new PdfSaveOptions { IncrementalMemoryLimit = -1 }).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => new PdfSaveOptions { TemporaryDirectory = " " }).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfSaveOptions { TemporaryDirectory = "tmp\0x" }).Should().Throw<ArgumentException>().WithMessage("*NUL*");
        new PdfSaveOptions { IncrementalMemoryLimit = 0 }.IncrementalMemoryLimit.Should().Be(0);
    }

    [Fact]
    public void Any_bytes_added_read_back_as_they_were_written()
    {
        var cases = Gen.Zip(ArbMap.Default.ArbFor<byte[]>().Generator, ArbMap.Default.ArbFor<bool>().Generator);

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), pair =>
        {
            var (bytes, compress) = pair;
            using var document = Open(Catalog, Pages, Page);
            _ = document.Attachments.Add(new PdfAttachmentSpec("any.bin", () => new MemoryStream(bytes)) { Compress = compress });

            using var saved = Reopen(document, PdfSaveMode.FullRewrite);
            var attachment = saved.Attachments.Single();
            return Read(attachment).AsSpan().SequenceEqual(bytes) && attachment.Size == bytes.Length
                && attachment.CheckSum.Span.SequenceEqual(MD5.HashData(bytes));
        }));
    }

    [Fact]
    public void Files_added_and_copied_out_before_a_save_keep_their_own_sizes_and_checksums()
    {
        using var document = Open(Catalog, Pages, Page);
        var opened = 0;
        _ = document.Attachments.Add(Counted("a.txt", "four"));
        _ = document.Attachments.Add(Counted("b.txt", "twelve bytes"));
        _ = document.Attachments.Add((PdfPageIndex)0, Counted("c.txt", "seven b"));

        using var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0], cancellationToken: TestContext.Current.CancellationToken);
        opened.Should().Be(3, "the copy reads each file once, as it writes it");

        using var extracted = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        var files = extracted.Attachments.ToList();
        files.Select(file => (file.FileName, file.Size, Text(file))).Should().Equal(
            ("a.txt", 4L, "four"), ("b.txt", 12L, "twelve bytes"), ("c.txt", 7L, "seven b"));
        foreach (var file in files)
        {
            file.CheckSum.ToArray().Should().Equal(MD5.HashData(Read(file)), "each file's parameters are its own");
        }

        PdfAttachmentSpec Counted(string name, string text) => new(name, () =>
        {
            opened++;
            return new MemoryStream(Encoding.UTF8.GetBytes(text));
        });
    }

    [Fact]
    public void A_copy_reads_each_file_added_once_though_its_parameters_were_taken_out()
    {
        using var document = Open(Catalog, Pages, Page);
        var opened = 0;
        var added = new List<PdfAttachment>();

        foreach (var name in (ReadOnlySpan<string>)["a.txt", "b.txt"])
        {
            added.Add(document.Attachments.Add(new PdfAttachmentSpec(name, () =>
            {
                opened++;
                return new MemoryStream("same"u8.ToArray());
            })));
        }

        // Without its parameters, nothing keeps a file's stream from being keyed but its being added.
        foreach (var file in added)
        {
            var data = (PdfReference)file.FileSpecification.GetDictionary(PdfName.Get("EF"))!.GetRaw(PdfName.Get("F"))!;
            _ = ((PdfStream)document.GetObject(data.Id)).Dictionary.Remove(PdfName.Get("Params"));
        }

        using var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0], cancellationToken: TestContext.Current.CancellationToken);

        opened.Should().Be(2, "the copy reads each file once, as it writes it, and keys none");
        using var extracted = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        extracted.Attachments.Select(Text).Should().Equal("same", "same");
    }

    [Fact]
    public void An_array_of_annotations_or_files_many_pages_share_is_listed_once()
    {
        // 500 pages each name object 4 as their /Annots and object 6 as their /AF; object 4 names one file annotation 500 times.
        const int Count = 500;
        var kids = string.Join(' ', Enumerable.Range(10, Count).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var builder = Builder(
            Catalog,
            $"<< /Type /Pages /Kids [{kids}] /Count {Count} /MediaBox [0 0 200 200] >>",
            "null",
            "[" + string.Join(' ', Enumerable.Repeat("5 0 R", Count)) + "]",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS << /Type /Filespec /F (note.txt) >> >>",
            "[7 0 R 7 0 R]",
            "<< /Type /Filespec /F (page.txt) >>");

        for (var number = 10; number < 10 + Count; number++)
        {
            builder.WithObject(number, "<< /Type /Page /Parent 2 0 R /Annots 4 0 R /AF 6 0 R >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var files = document.Attachments.ToList();

        files.Select(file => (file.FileName, file.Page)).Should().Equal(("page.txt", (PdfPageIndex)0), ("note.txt", (PdfPageIndex)0));
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(Count * 2_000L, "each array is walked once, not once a page");
        FluentActions.Invoking(() => document.Attachments.Add(new PdfObjectId(5, 0), Spec("more.txt", "m"))).Should().NotThrow();
    }

    [Fact]
    public void A_page_the_page_tree_names_many_times_is_walked_once()
    {
        // The page tree names page 3 Count times; its /AF and /Annots, written in it, hold Count files and file annotations.
        const int Count = 1_000;
        var files = string.Concat(Enumerable.Repeat("<< /Type /Filespec /F (page.txt) >>", Count));
        var notes = string.Concat(Enumerable.Repeat(
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS << /Type /Filespec /F (note.txt) >> >>", Count));
        var builder = Builder(
            Catalog,
            $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Repeat("3 0 R ", Count))}] /Count {Count} /MediaBox [0 0 200 200] >>",
            $"<< /Type /Page /Parent 2 0 R /AF [{files}] /Annots [{notes} 5 0 R] >>",
            "null",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] >>");

        // Objects enough for the page tree to give each repeat a page.
        for (var number = 10; number < 10 + Count; number++)
        {
            builder.WithObject(number, "null");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        document.Pages.Count.Should().Be(Count);
        var before = GC.GetAllocatedBytesForCurrentThread();

        var listed = document.Attachments.ToList();

        listed.Should().HaveCount(2 * Count).And.OnlyContain(file => file.Page == (PdfPageIndex)0);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(Count * 4_000L, "the page is walked once, not once a time the tree names it");
        document.Attachments.Add(new PdfObjectId(5, 0), Spec("more.txt", "m")).Level.Should().Be(PdfAttachmentLevel.Annotation);
    }

    [Fact]
    public void A_file_added_to_an_array_another_holder_names_first_is_given_as_listed_there()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AF 5 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /AF 5 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AF 5 0 R >>",
            "[6 0 R]",
            "<< /Type /Filespec /F (shared.txt) >>");

        document.Attachments.Add(new PdfObjectId(4, 0), Spec("annotated.txt", "a")).Level.Should().Be(PdfAttachmentLevel.Document);
        document.Attachments.Add((PdfPageIndex)0, Spec("paged.txt", "p")).Level.Should().Be(PdfAttachmentLevel.Document);

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Attachments.Select(file => (file.Level, file.FileName)).Should().Equal(
            (PdfAttachmentLevel.Document, "shared.txt"),
            (PdfAttachmentLevel.Document, "annotated.txt"),
            (PdfAttachmentLevel.Document, "paged.txt"));
    }

    [Fact]
    public void Of_two_files_written_directly_under_one_name_only_the_one_edited_changes()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AF [<< /Type /Filespec /F (a.xml) /EF << /F 4 0 R >> >> << /Type /Filespec /F (a.xml) /EF << /F 5 0 R >> >> << /Type /Filespec /F (a.xml) /EF << /F 6 0 R >> >>] >>",
            Pages,
            Page,
            Data("/Type /EmbeddedFile", "one"),
            Data("/Type /EmbeddedFile", "two"),
            Data("/Type /EmbeddedFile", "six"));
        var listed = document.Attachments.ToList();

        document.Attachments.Remove(listed[1]);
        document.Attachments.Select(Text).Should().Equal("one", "six");

        // A file of the listing made before the edit is found again though its index moved.
        _ = document.Attachments.Replace(listed[2], Spec("b.xml", "new"));
        document.Attachments.Select(Text).Should().Equal("one", "new");
    }

    [Fact]
    public void Every_file_annotation_of_one_listing_is_found_as_the_ones_before_it_go()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 5 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS << /Type /Filespec /F (one.txt) >> >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS << /Type /Filespec /F (two.txt) >> >>");

        foreach (var file in document.Attachments.ToList())
        {
            document.Attachments.Remove(file);
        }

        document.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void Of_two_annotations_written_directly_that_name_one_file_only_the_one_edited_goes()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Subtype /FileAttachment /T (first) /Rect [0 0 10 10] /FS 4 0 R >> << /Subtype /FileAttachment /T (second) /Rect [0 0 10 10] /FS 4 0 R >>] >>",
            "<< /Type /Filespec /F (shared.txt) >>");
        var listed = document.Attachments.ToList();
        _ = document.Attachments.Add(Spec("other.txt", "o"));

        document.Attachments.Remove(listed[1]);

        var annotations = document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!;
        annotations.Should().ContainSingle();
        ((PdfDictionary)annotations.Resolved(0)).GetRaw(PdfName.Get("T")).AsString()!.ToText().Should().Be("first");
    }

    [Fact]
    public void A_file_written_in_an_array_a_page_names_as_its_annotations_is_refused_and_undone()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots 5 0 R >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AF 5 0 R >>",
            "[4 0 R]");

        FluentActions.Invoking(() => document.Attachments.Add(new PdfObjectId(4, 0), Spec("lost.txt", "l")))
            .Should().Throw<InvalidOperationException>();

        document.GetObject(new PdfObjectId(5, 0)).Should().BeOfType<PdfArray>().Which.Should().ContainSingle();
        document.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void Of_two_files_written_directly_under_keys_that_read_alike_only_the_one_edited_changes()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) << /Type /Filespec /F (x.txt) /EF << /F 4 0 R >> >> <FEFF0061> << /Type /Filespec /F (x.txt) /EF << /F 5 0 R >> >>] >> >> >>",
            Pages,
            Page,
            Data("/Type /EmbeddedFile", "one"),
            Data("/Type /EmbeddedFile", "two"));
        var listed = document.Attachments.ToList();

        _ = document.Attachments.Replace(listed[1], Spec("y.txt", "new"));
        document.Attachments.Select(Text).Should().Equal("one", "new");

        document.Attachments.Remove(listed[0]);
        document.Attachments.Select(Text).Should().Equal("new");
    }

    [Fact]
    public void Arrays_and_annotations_reached_through_chains_of_references_are_edited_where_they_are()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots 4 0 R /AF 8 0 R >>",
            "5 0 R",
            "[6 0 R << /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AF [<< /Type /Filespec /F (direct.txt) >>] >>]",
            "7 0 R",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS << /Type /Filespec /F (note.txt) >> /AF [10 0 R] >>",
            "9 0 R",
            "[<< /Type /Filespec /F (page.txt) >>]",
            "<< /Type /Filespec /F (annotated.txt) >>");

        document.Attachments.Select(file => (file.Level, file.FileName, file.Annotation)).Should().Equal(
            (PdfAttachmentLevel.Page, "page.txt", (PdfObjectId?)null),
            (PdfAttachmentLevel.Page, "note.txt", new PdfObjectId(7, 0)),
            (PdfAttachmentLevel.Annotation, "annotated.txt", new PdfObjectId(7, 0)),
            (PdfAttachmentLevel.Annotation, "direct.txt", null));

        _ = document.Attachments.Replace(document.Attachments.ToList()[2], Spec("annotated2.txt", "a"));
        _ = document.Attachments.Replace(document.Attachments.ToList()[3], Spec("direct2.txt", "d"));
        document.Attachments.Remove(document.Attachments.ToList()[1]);
        _ = document.Attachments.Add((PdfPageIndex)0, Spec("added.txt", "x"));

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Attachments.Select(file => file.FileName).Should().Equal("page.txt", "added.txt", "direct2.txt");
    }

    [Theory]
    [InlineData("<< /Type /Catalog /Pages 2 0 R /AF [<< /Type /Filespec /F (direct.txt) >> 4 0 R] >>", PdfAttachmentLevel.Document)]
    [InlineData("<< /Type /Catalog /Pages 2 0 R >>", PdfAttachmentLevel.Page)]
    public void A_file_written_directly_in_an_af_array_is_replaced_and_removed(string catalog, PdfAttachmentLevel level)
    {
        using var document = Open(
            catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /AF [<< /Type /Filespec /F (direct.txt) >> 4 0 R] >>",
            "<< /Type /Filespec /F (other.txt) >>");

        var direct = document.Attachments.First(file => file.Level == level && file.FileName == "direct.txt");
        var replaced = document.Attachments.Replace(direct, Spec("new.txt", "n"));
        replaced.Level.Should().Be(level);
        document.Attachments.Where(file => file.Level == level).Select(file => file.FileName).Should().Equal("new.txt", "other.txt");

        document.Attachments.Remove(document.Attachments.First(file => file.Level == level && file.FileName == "other.txt"));
        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Attachments.Where(file => file.Level == level).Select(file => file.FileName).Should().Equal("new.txt");
    }

    [Fact]
    public void Of_two_keys_that_read_alike_only_the_one_edited_changes()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a.txt) 4 0 R <FEFF0061002E007400780074> 5 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (one.txt) >>",
            "<< /Type /Filespec /F (two.txt) >>");

        document.Attachments.Select(file => (file.Key, file.FileName)).Should().Equal(("a.txt", "one.txt"), ("a.txt", "two.txt"));
        document.Attachments.Remove(document.Attachments.ToList()[1]);
        _ = document.Attachments.Replace(document.Attachments.Single(), Spec("three.txt", "3"));

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Attachments.Select(file => (file.Key, file.FileName)).Should().Equal(("a.txt", "three.txt"));
    }

    [Fact]
    public void A_callback_that_gives_no_readable_stream_fails_the_save()
    {
        using var nothing = Open(Catalog, Pages, Page);
        _ = nothing.Attachments.Add(new PdfAttachmentSpec("none.bin", () => null!));
        using var unreadable = Open(Catalog, Pages, Page);
        _ = unreadable.Attachments.Add(new PdfAttachmentSpec("closed.bin", () => new WriteOnlyStream(new MemoryStream())));

        FluentActions.Invoking(() => nothing.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken))
            .Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => unreadable.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken))
            .Should().Throw<InvalidOperationException>();
        FluentActions.Invoking(() => unreadable.Attachments.Single().OpenRead()).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_page_copied_out_takes_its_files_along()
    {
        using var document = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add((PdfPageIndex)0, Spec("page.txt", "carried"));

        using var output = new MemoryStream();
        _ = document.Pages.Extract(output, [(PdfPageIndex)0], cancellationToken: TestContext.Current.CancellationToken);

        using var extracted = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        var attachment = extracted.Attachments.Single();
        Text(attachment).Should().Be("carried");
        attachment.Size.Should().Be(7);
    }

    [Fact]
    public void Flate_data_is_inflated_as_it_is_read_and_its_faults_reported()
    {
        var bytes = Enumerable.Range(0, 100_000).Select(i => (byte)(i % 251)).ToArray();
        var compressed = Compress(bytes);
        var wrongChecksum = (byte[])compressed.Clone();
        wrongChecksum[^1] ^= 0xFF;
        var truncated = compressed.AsSpan(0, compressed.Length / 2).ToArray();
        var corrupt = (byte[])compressed.Clone();
        corrupt[2] = 0xFF;

        Inflated(compressed, out var whole).Should().Equal(bytes);
        whole.Should().BeEmpty();
        Inflated(wrongChecksum, out var mismatch).Should().Equal(bytes, "every byte decoded is given");
        mismatch.Should().ContainSingle().Which.Should().Be(PdfDiagnosticCode.FilterChecksumMismatch);
        Inflated(compressed.AsSpan(0, compressed.Length - 2).ToArray(), out var cut).Should().Equal(bytes, "the checksum's first bytes agree");
        cut.Should().BeEmpty();
        Inflated([.. compressed, (byte)'\r', (byte)'\n'], out var trailing).Should().Equal(bytes, "what follows the checksum is no data");
        trailing.Should().BeEmpty();
        Inflated(truncated, out var lost).Length.Should().BeLessThan(bytes.Length);
        lost.Should().ContainSingle().Which.Should().Be(PdfDiagnosticCode.FilterFailed);
        Inflated(corrupt, out var failed).Length.Should().BeLessThan(bytes.Length);
        failed.Should().ContainSingle().Which.Should().Be(PdfDiagnosticCode.FilterFailed);
    }

    [Theory]
    [InlineData("/Filter /ASCIIHexDecode", "68656C6C6F>")]
    [InlineData("/Filter [/FlateDecode] /DecodeParms << /Predictor 1 >>", null)]
    [InlineData("/Filter [/FlateDecode /FlateDecode]", null)]
    [InlineData("/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 5 >>", null)]
    public void Data_of_other_filters_is_decoded_whole(string filter, string? data)
    {
        var content = data is null ? Compress("hello"u8.ToArray()) : Encoding.ASCII.GetBytes(data);

        if (filter.Contains("/Predictor 12", StringComparison.Ordinal))
        {
            // One row of five bytes, its PNG filter None.
            content = Compress([0, .. "hello"u8]);
        }

        if (filter.EndsWith("/FlateDecode /FlateDecode]", StringComparison.Ordinal))
        {
            content = Compress(Compress("hello"u8.ToArray()));
        }

        var builder = Builder(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (a) /EF << /F 5 0 R >> >>");
        builder.Stream(5, filter, content);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);

        Text(document.Attachments.Single()).Should().Be("hello");
    }

    [Fact]
    public void Flate_data_without_a_plain_header_is_decoded_whole()
    {
        var raw = Compress("hello"u8.ToArray())[2..];
        var builder = Builder(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (a) /EF << /F 5 0 R >> >>");
        builder.Stream(5, "/Filter /FlateDecode", raw);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);

        Text(document.Attachments.Single()).Should().Be("hello", "the pipeline reads raw deflate as other readers do");
    }

    [Fact]
    public void An_encrypted_document_is_refused()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf("documents/secured/qpdf-invoice-aes256.pdf"));

        FluentActions.Invoking(() => document.Attachments.Count).Should().Throw<PdfEncryptedException>();
        FluentActions.Invoking(() => document.Attachments.Add(Spec("a", "a"))).Should().Throw<PdfEncryptedException>();
    }

    [Fact]
    public void A_disposed_document_is_refused()
    {
        var document = Open(Listing());
        var attachments = document.Attachments;
        var first = attachments.First();
        document.Dispose();

        FluentActions.Invoking(() => document.Attachments).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => attachments.Count).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(first.OpenRead).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void A_stream_given_is_read_by_the_save_from_where_it_stands_and_left_open(PdfSaveMode mode, PdfObjectStreamMode objectStreams)
    {
        using var document = Open(Catalog, Pages, Page);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("skipped:<invoice/>"));
        content.Position = "skipped:".Length;

        _ = document.Attachments.Add(new PdfAttachmentSpec("invoice.xml", content));

        using var saved = Reopen(document, mode, objectStreams);
        Text(saved.Attachments.Single()).Should().Be("<invoice/>");
        content.CanRead.Should().BeTrue("the stream is the caller's, to dispose of");
        content.Position.Should().Be(content.Length, "the save read it to its end");
    }

    [Fact]
    public void A_stream_that_seeks_is_read_again_from_its_first_position_by_each_read_after_the_first()
    {
        using var document = Open(Catalog, Pages, Page);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("--terms"));
        content.Position = 2;

        var added = document.Attachments.Add(new PdfAttachmentSpec("terms.txt", content));

        Text(added).Should().Be("terms", "a read before a save reads the caller's bytes");
        using var first = Reopen(document, PdfSaveMode.FullRewrite);
        using var second = Reopen(document, PdfSaveMode.Incremental);
        Text(first.Attachments.Single()).Should().Be("terms");
        Text(second.Attachments.Single()).Should().Be("terms");
    }

    [Fact]
    public void A_stream_that_does_not_seek_is_read_once_and_a_second_read_is_refused()
    {
        using var document = Open(Catalog, Pages, Page);
        _ = document.Attachments.Add(new PdfAttachmentSpec("once.txt", new ForwardOnlyStream(Encoding.UTF8.GetBytes("once"))));

        using (var saved = Reopen(document, PdfSaveMode.FullRewrite))
        {
            Text(saved.Attachments.Single()).Should().Be("once");
        }

        FluentActions.Invoking(() => Reopen(document, PdfSaveMode.FullRewrite)).Should().Throw<InvalidOperationException>()
            .WithMessage("The attachment's stream was read already*Func<Stream>*");
    }

    [Fact]
    public async Task The_stream_a_given_stream_is_read_through_reads_forward_and_leaves_it_open()
    {
        var token = TestContext.Current.CancellationToken;
        using var content = new MemoryStream([1, 2, 3, 4, 5, 6]);
        var spec = new PdfAttachmentSpec("data.bin", content);
        var buffer = new byte[2];

        using (var view = spec.Content())
        {
            view.CanRead.Should().BeTrue();
            view.CanSeek.Should().BeFalse();
            view.CanWrite.Should().BeFalse();
            view.Read(buffer, 0, 1).Should().Be(1);
            view.Read(buffer.AsSpan(1)).Should().Be(1);
            buffer.Should().Equal(1, 2);
            (await view.ReadAsync(buffer.AsMemory(0, 1), token)).Should().Be(1);
#pragma warning disable CA1835 // The view's array overload is reached on purpose: a caller of Content may use it.
            (await view.ReadAsync(buffer, 1, 1, token)).Should().Be(1);
#pragma warning restore CA1835
            buffer.Should().Equal(3, 4);
            view.Flush();
            FluentActions.Invoking(() => view.Length).Should().Throw<NotSupportedException>();
            FluentActions.Invoking(() => view.Position).Should().Throw<NotSupportedException>();
            FluentActions.Invoking(() => view.Position = 0).Should().Throw<NotSupportedException>();
            FluentActions.Invoking(() => view.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
            FluentActions.Invoking(() => view.SetLength(0)).Should().Throw<NotSupportedException>();
            FluentActions.Invoking(() => view.Write(buffer, 0, 1)).Should().Throw<NotSupportedException>();
        }

        content.CanRead.Should().BeTrue("disposing of the view leaves the caller's stream open");
        using var again = spec.Content();
        again.Read(buffer).Should().Be(2);
        buffer.Should().Equal(1, 2);
    }

    [Fact]
    public void A_stream_given_is_read_from_where_it_stood_when_given_however_the_caller_moved_it_since()
    {
        using var document = Open(Catalog, Pages, Page);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("<a/><b/>"));
        content.Position = 4;
        var spec = new PdfAttachmentSpec("b.xml", content);
        content.Position = content.Length;

        _ = document.Attachments.Add(spec);
        _ = document.Attachments.Add((PdfPageIndex)0, spec);

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Attachments.Select(Text).Should().Equal("<b/>", "<b/>");
    }

    [Fact]
    public async Task A_stream_given_is_read_by_an_asynchronous_save_and_again_by_one_after_a_failed_save()
    {
        var token = TestContext.Current.CancellationToken;
        using var document = Open(Catalog, Pages, Page);
        using var content = new MemoryStream(Encoding.UTF8.GetBytes("retried"));
        _ = document.Attachments.Add(new PdfAttachmentSpec("retried.txt", content));

        await FluentActions.Awaiting(async () => await document.SaveAsync(new FailingStream(), cancellationToken: token))
            .Should().ThrowAsync<IOException>();

        using var output = new MemoryStream();
        _ = await document.SaveAsync(output, cancellationToken: token);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: token);
        Text(saved.Attachments.Single()).Should().Be("retried");
    }

    [Fact]
    public void A_stream_disposed_of_before_the_save_is_refused_as_such()
    {
        using var document = Open(Catalog, Pages, Page);
        var content = new MemoryStream(Encoding.UTF8.GetBytes("gone"));
        _ = document.Attachments.Add(new PdfAttachmentSpec("gone.txt", content));
        content.Dispose();

        FluentActions.Invoking(() => Reopen(document, PdfSaveMode.FullRewrite)).Should().Throw<InvalidOperationException>()
            .WithMessage("The attachment's stream no longer reads*");
    }

    [Theory]
    [MemberData(nameof(Saves))]
    public void A_file_pinned_on_a_page_is_a_file_attachment_annotation_over_its_area(PdfSaveMode mode, PdfObjectStreamMode objectStreams)
    {
        using var document = Open(Catalog, Pages, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>", "<< /Type /Annot /Subtype /Text /Rect [0 0 5 5] >>");
        var bytes = Encoding.UTF8.GetBytes("1;2;3");

        var pinned = document.Attachments.Add(
            (PdfPageIndex)0,
            new PdfRectangle(30.5, 40, 10, 20),
            new PdfAttachmentSpec("figures.csv", () => new MemoryStream(bytes)) { Description = "The figures", MimeType = (PdfMediaType)"text/csv" });

        pinned.Level.Should().Be(PdfAttachmentLevel.Page);
        pinned.Page.Should().Be((PdfPageIndex)0);
        pinned.IsAssociated.Should().BeFalse("an annotation's file is not an associated file");

        using var saved = Reopen(document, mode, objectStreams);
        var attachment = saved.Attachments.Single();
        attachment.Level.Should().Be(PdfAttachmentLevel.Page);
        attachment.FileName.Should().Be("figures.csv");
        attachment.MimeType.Should().Be((PdfMediaType)"text/csv");
        Read(attachment).Should().Equal(bytes);
        var annotations = saved.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!;
        annotations.Count.Should().Be(2, "the page's own annotation stays");
        var annotation = (PdfDictionary)annotations.Resolved(1);
        annotation.GetName(PdfName.Subtype).Should().Be(PdfName.Get("FileAttachment"));
        annotation.GetName(PdfName.Type).Should().Be(PdfName.Get("Annot"));
        var rect = annotation.GetArray(PdfName.Get("Rect"))!;
        Enumerable.Range(0, 4).Select(i => rect[i].ToString()).Should().Equal("10", "20", "30.5", "40");
        annotation.Get(PdfName.Get("Contents")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("The figures");
        annotation.GetName(PdfName.Get("Name"))!.Value.Should().Be("PushPin");
        annotation.GetInteger(PdfName.Get("F"), 0).Should().Be(4, "it is printed as it is shown");
        annotation.ContainsKey(PdfName.Get("AF")).Should().BeFalse();
        PdfPage.Box(annotation.GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!.Dictionary.Get(PdfName.Get("BBox"))).Should().Be(new PdfRectangle(10, 20, 30.5, 40));
        ((PdfReference)annotation.GetRaw(PdfName.Get("FS"))!).Id.Should().Be(attachment.Id!.Value);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_file_pinned_without_a_description_is_described_by_its_name_and_relates_only_in_its_specification(string? description)
    {
        using var document = Open(Catalog, Pages, "<< /Type /Page /Parent 2 0 R /Annots 4 0 R >>", "[]");

        _ = document.Attachments.Add(
            (PdfPageIndex)0, new PdfRectangle(0, 0, 20, 20), Spec("source.txt", "s") with { Relationship = PdfAssociatedFileRelationship.Source, Description = description });

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        var page = saved.Pages[(PdfPageIndex)0].Dictionary;
        page.ContainsKey(PdfName.Get("AF")).Should().BeFalse();
        var annotation = (PdfDictionary)page.GetArray(PdfName.Annots)!.Resolved(0);
        annotation.Get(PdfName.Get("Contents")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("source.txt");
        var attachment = saved.Attachments.Single();
        attachment.Relationship.Should().Be(PdfAssociatedFileRelationship.Source);
        attachment.IsAssociated.Should().BeFalse();
    }

    [Fact]
    public void A_file_pinned_on_a_page_whose_annotations_another_page_shares_is_pinned_on_that_page_alone()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots 5 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots 5 0 R >>",
            "[]");

        var pinned = document.Attachments.Add((PdfPageIndex)1, new PdfRectangle(0, 0, 20, 20), Spec("second.txt", "2"));

        pinned.Page.Should().Be((PdfPageIndex)1);
        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Count.Should().Be(0);
        saved.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)!.Count.Should().Be(1);
        saved.Attachments.Single().Page.Should().Be((PdfPageIndex)1);
    }

    [Fact]
    public void A_pinned_file_replaced_gives_its_annotation_the_new_file_s_description()
    {
        using var document = Open(Catalog, Pages, Page);
        var pinned = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(0, 0, 20, 20), Spec("x.txt", "x"));

        _ = document.Attachments.Replace(pinned, Spec("y.txt", "y"));

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        var annotation = (PdfDictionary)saved.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
        annotation.Get(PdfName.Get("Contents")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("y.txt");
        Text(saved.Attachments.Single()).Should().Be("y");
    }

    [Theory]
    [InlineData("/Contents (Reviewer: see the signed copy) /RC (<p>Reviewer: see the signed copy</p>)", null, "Reviewer: see the signed copy", true)]
    [InlineData("/Contents (Reviewer: see the signed copy) /RC (<p>Reviewer: see the signed copy</p>)", "The signed copy", "The signed copy", false)]
    [InlineData("/Contents (note.txt)", null, "y.txt", false)]
    [InlineData("/Contents (The old notes)", null, "y.txt", false)]
    [InlineData("", null, "y.txt", false)]
    [InlineData("/Contents (Reviewer: see the signed copy) /RC (<p>Reviewer: see the signed copy</p>)", "", "Reviewer: see the signed copy", true)]
    [InlineData("/Contents (note.txt)", "", "y.txt", false)]
    [InlineData("/Contents ()", null, "y.txt", false)]
    [InlineData("/Contents 5", null, "5", false)]
    public void A_file_annotation_replaced_keeps_the_text_an_author_wrote_unless_a_description_replaces_it(
        string text, string? description, string contents, bool richTextKept)
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            $"<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] {text} /FS << /Type /Filespec /F (note.txt) /Desc (The old notes) >> >>");

        _ = document.Attachments.Replace(document.Attachments.Single(), Spec("y.txt", "y") with { Description = description });

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        var annotation = (PdfDictionary)saved.GetObject(4);
        var written = annotation.Get(PdfName.Get("Contents")) switch
        {
            PdfString held => held.ToText(),
            PdfInteger held => held.Value.ToString(CultureInfo.InvariantCulture),
            _ => null,
        };
        written.Should().Be(contents);
        annotation.ContainsKey(PdfName.Get("RC")).Should().Be(richTextKept);
        Text(saved.Attachments.Single()).Should().Be("y");
    }

    [Theory]
    [InlineData(20, 20, true)]
    [InlineData(0, 20, true)]
    [InlineData(20, 0, true)]
    [InlineData(0, 0, false)]
    public void A_pin_over_an_area_has_an_appearance_whatever_the_version_and_one_on_a_point_has_none(double width, double height, bool drawn)
    {
        foreach (var version in new[] { "", "/Version /2.0" })
        {
            using var document = Open($"<< /Type /Catalog /Pages 2 0 R {version} >>", Pages, Page);
            _ = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(10, 10, 10 + width, 10 + height), Spec("a.txt", "a"));

            Pinned(document).GetDictionary(PdfName.Get("AP")).GetStream(PdfName.Get("N")).Should().Match<PdfStream?>(form => (form != null) == drawn);
        }
    }

    [Fact]
    public void Each_icon_of_a_pin_is_a_drawing_of_its_own_as_large_as_the_area_holds_in_its_middle()
    {
        var drawings = new HashSet<string>();

        foreach (var icon in PdfAttachmentIcon.KnownValues)
        {
            var (name, drawing) = Drawn(icon);
            name.Should().Be(icon.Value);
            drawing.Should().StartWith("0.5 0 0 0.5 25 10 cm\n0.8 g\n");
            _ = drawings.Add(drawing);
        }

        drawings.Should().HaveCount(4);
        Drawn(PdfAttachmentIcon.Create("Star")).Should().Be(("Star", Drawn(PdfAttachmentIcon.PushPin).Drawing));

        static (string Name, string Drawing) Drawn(PdfAttachmentIcon icon)
        {
            using var document = Open(Catalog, Pages, Page);
            _ = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(10, 10, 50, 20), Spec("a.txt", "a"), icon);
            return (Pinned(document).GetName(PdfName.Get("Name"))!.Value, DrawingOf(document));
        }
    }

    [Theory]
    [InlineData(90, "0 0.5 -0.5 0 35 10 cm\n")]
    [InlineData(180, "-0.5 0 0 -0.5 35 20 cm\n")]
    [InlineData(270, "0 -0.5 0.5 0 25 20 cm\n")]
    public void A_pin_is_upright_on_a_page_shown_turned(int rotation, string matrix)
    {
        using var document = Open(Catalog, Pages, $"<< /Type /Page /Parent 2 0 R /Rotate {rotation} >>");

        _ = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(10, 10, 50, 20), Spec("a.txt", "a"));

        DrawingOf(document).Should().StartWith(matrix);
    }

    [Fact]
    public void A_pin_whose_icon_has_no_name_is_refused()
    {
        using var document = Open(Catalog, Pages, Page);

#pragma warning disable VO0010 // The default no factory gives is what is refused.
        FluentActions.Invoking(() => document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(10, 10, 50, 20), Spec("a.txt", "a"), default(PdfAttachmentIcon)))
#pragma warning restore VO0010
            .Should().Throw<ArgumentException>().WithParameterName("icon");
    }

    [Fact]
    public void A_pin_removed_takes_its_drawing_with_it()
    {
        using var document = Open(Catalog, Pages, Page);
        var pinned = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(10, 10, 50, 20), Spec("a.txt", "a"));
        var form = ((PdfReference)Pinned(document).GetDictionary(PdfName.Get("AP"))!.GetRaw(PdfName.Get("N"))!).Id;

        document.Attachments.Remove(pinned);

        document.GetObject(form).Should().Be(PdfNull.Instance);
    }

    [Theory]
    [InlineData("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", false)]
    [InlineData("pdfaid:part=\"3\" pdfaid:conformance=\"B\"", true)]
    [InlineData("pdfaid:part=\"4\" pdfaid:conformance=\"F\"", false)]
    public void A_document_that_claims_pdf_a_takes_a_pin_that_keeps_the_claim(string claim, bool associated)
    {
        using var document = Claiming(claim, fifth: "<< /N 3 /Length 1 >>\nstream\nx\nendstream", catalog: Intent);
        var spec = Spec("a.pdf", "a") with { MimeType = (PdfMediaType)"application/pdf", Relationship = PdfAssociatedFileRelationship.Supplement, IsPdfA = true };

        var pinned = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(10, 10, 50, 20), spec);

        pinned.Level.Should().Be(PdfAttachmentLevel.Page);
        document.Attachments.Select(static attachment => attachment.Level).Should().Equal(
            associated ? [PdfAttachmentLevel.Page, PdfAttachmentLevel.Annotation] : [PdfAttachmentLevel.Page]);
        document.Attachments.Remove(pinned);
        document.Attachments.Should().BeEmpty("the annotation leaves with all it holds");
    }

    [Theory]
    [InlineData("pdfaid:part=\"1\" pdfaid:conformance=\"B\"", Intent, "*PDF/A-1*forbids embedded files*")]
    [InlineData("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", Intent, "*PDF/A-2*only where it is itself*")]
    [InlineData("pdfaid:part=\"3\" pdfaid:conformance=\"B\"", Intent, "*PDF/A-3*media type*")]
    [InlineData("pdfaid:part=\"4\"", Intent, "The document claims PDF/A-4*level F alone*Add(page, spec)*")]
    [InlineData("pdfaid:part=\"4\" pdfaid:conformance=\"E\"", Intent, "The document claims PDF/A-4*level F alone*Add(page, spec)*")]
    [InlineData("pdfaid:part=\"3\" pdfaid:conformance=\"B\"", "", "The document claims PDF/A-3*output intent*Add(page, spec)*")]
    [InlineData("pdfuaid:part=\"1\"", "", "The document claims PDF/UA-1*logical structure*Add(page, spec)*")]
    public void A_pin_that_breaks_a_claim_is_refused_before_anything_changes(string claim, string catalog, string message)
    {
        using var document = Claiming(claim, fifth: "<< /N 3 /Length 1 >>\nstream\nx\nendstream", catalog: catalog);
        var version = document.ChangeVersion;

        FluentActions.Invoking(() => document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(10, 10, 50, 20), Spec("a.txt", "a")))
            .Should().Throw<PdfConformanceException>().WithMessage(message);

        document.ChangeVersion.Should().Be(version);
    }

    [Theory]
    [MemberData(nameof(LettingGo))]
    public void A_file_added_then_removed_or_replaced_leaves_none_of_its_bytes_in_an_incremental_update(int level, bool replaced)
    {
        using var document = Open(Catalog, Pages, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>", "<< /Type /Annot /Subtype /Text /Rect [0 0 5 5] >>");
        var content = new MemoryStream("do-not-ship-0b5e"u8.ToArray());
        var spec = new PdfAttachmentSpec("secret-6c1d.txt", content) { Compress = false, Description = "secret-desc-77f2", Key = "key" };
        var added = level switch
        {
            0 => document.Attachments.Add(spec),
            1 => document.Attachments.Add(spec with { Relationship = PdfAssociatedFileRelationship.Data }),
            2 => document.Attachments.Add((PdfPageIndex)0, spec),
            3 => document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(0, 0, 20, 20), spec),
            _ => document.Attachments.Add(new PdfObjectId(4, 0), spec),
        };
        // A pinned file replaced keeps its annotation, which takes the new file, and its icon.
        int?[] kept = replaced && level == 3
            ? [added.Annotation?.Number, ((PdfReference)Pinned(document).GetDictionary(PdfName.Get("AP"))!.GetRaw(PdfName.Get("N"))!).Id.Number]
            : [];
        var numbers = Added(document).Where(number => !kept.Contains(number)).ToArray();

        if (replaced)
        {
            _ = document.Attachments.Replace(added, Spec("kept.txt", "kept"));
        }
        else
        {
            document.Attachments.Remove(added);
        }

        // The caller disposes of the stream once the document no longer holds the file: no save reads it again.
        content.Dispose();
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        var bytes = output.ToArray();

        foreach (var text in (string[])["do-not-ship-0b5e", "secret-6c1d", "secret-desc-77f2"])
        {
            bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)).Should().Be(-1, $"nothing of the file let go is written: {text}");
        }

        using var saved = new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken);
        saved.Attachments.Select(attachment => attachment.FileName).Should().Equal(replaced ? ["kept.txt"] : []);
        numbers.Should().NotBeEmpty();
        numbers.Select(number => saved.GetObject(number)).Should().AllBeOfType<PdfNull>("every object the file's addition made is withdrawn");
        Added(document).Should().NotIntersectWith(numbers);
    }

    [Fact]
    public void A_tree_written_anew_leaves_no_earlier_tree_of_the_session_in_an_incremental_update()
    {
        using var document = Open(Catalog, Pages, Page);
        var secret = document.Attachments.Add(new PdfAttachmentSpec("secret-6c1d.txt", () => new MemoryStream("s"u8.ToArray())));
        _ = document.Attachments.Add(Spec("b.txt", "b"));
        _ = document.Attachments.Add(Spec("c.txt", "c"));

        document.Attachments.Remove(secret);

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("secret-6c1d"u8).Should().Be(-1, "no tree an earlier edit wrote is written, and with them the key");
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        saved.Attachments.Select(attachment => attachment.FileName).Should().Equal("b.txt", "c.txt");
        Added(document).Should().HaveCount(7, "the two files left, three objects each, and the one root their tree needs");
    }

    [Fact]
    public void An_object_added_that_another_value_reaches_stays_with_what_it_reaches()
    {
        using var document = Open(Catalog, Pages, Page);
        var file = document.Attachments.Add((PdfPageIndex)0, new PdfAttachmentSpec("kept-4e2a.txt", () => new MemoryStream("kept-bytes-9d1c"u8.ToArray())) { Compress = false });
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Kept"), document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("AF"))![0]);
        document.SetObject(new PdfObjectId(1, 0), catalog);

        document.Attachments.Remove(file);

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("kept-bytes-9d1c"u8).Should().BeGreaterThan(0, "the file's stream is reached through its specification, which the catalog reaches");
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        saved.Attachments.Should().BeEmpty();
        saved.Catalog!.Get(PdfName.Get("Kept")).Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public void An_object_added_that_the_trailers_information_reaches_stays()
    {
        using var document = Open(Catalog, Pages, Page);
        var file = document.Attachments.Add((PdfPageIndex)0, Spec("a.txt", "a"));
        var title = new PdfDictionary(1);
        title.Set(PdfName.Get("Title"), PdfString.FromText("t"));
        document.SetInfo(title);
        var specification = file.FileSpecification.Clone();
        specification.Set(PdfName.Get("Info"), document.Trailer.GetRaw(PdfName.Info)!);
        document.SetObject(file.Id!.Value, specification);

        document.Attachments.Remove(document.Attachments.Single());

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Info!.Get(PdfName.Get("Title")).Should().BeOfType<PdfString>().Which.ToText().Should().Be("t");
        saved.GetObject(file.Id!.Value).Should().BeOfType<PdfNull>("the file's specification is let go, though it reached the information dictionary");
    }

    [Fact]
    public void An_object_of_the_file_let_go_is_never_withdrawn()
    {
        using var document = Open(Listing());

        while (document.Attachments.Count > 0)
        {
            document.Attachments.Remove(document.Attachments.First());
        }

        Added(document).Should().BeEmpty("the edits added nothing that stays: every tree they wrote is let go");
        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Enumerable.Range(4, 13).Select(number => saved.GetObject(number)).Count(value => value is PdfNull).Should().Be(1, "of the file's objects, an update frees the annotation alone");
    }

    [Fact]
    public void A_file_pinned_and_removed_takes_its_annotation_with_it()
    {
        using var document = Open(Catalog, Pages, Page);
        var pinned = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(0, 0, 20, 20), Spec("gone.txt", "g"));

        document.Attachments.Remove(pinned);

        document.Attachments.Should().BeEmpty();
        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
    }

    /// <summary>What answers a pin, its states and the windows of both leave with it, and nothing keeps the bytes (#1451).</summary>
    [Theory]
    [InlineData(PdfSaveMode.Incremental)]
    [InlineData(PdfSaveMode.FullRewrite)]
    public void A_pin_answered_leaves_with_its_answers_and_its_file(PdfSaveMode mode)
    {
        using var document = Open(Catalog, Pages, Page);
        var pinned = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(0, 0, 20, 20), Spec("gone.txt", "do-not-ship-77c3") with { Compress = false });
        var annotator = new PdfAnnotator();
        var answer = annotator.Reply(document, document.Annotations.Single(), new PdfReply { Contents = "Where is it?" });
        _ = annotator.Reply(document, answer, new PdfReply { Contents = "Here." });
        _ = annotator.Review(document, document.Annotations.First(), PdfReviewState.Accepted);
        _ = document.Attachments.Add(answer.Id!.Value, Spec("answer.txt", "do-not-ship-77c3") with { Compress = false, Relationship = PdfAssociatedFileRelationship.Source });

        document.Attachments.Remove(pinned);

        document.Annotations.Should().BeEmpty();
        document.PendingReport.Entries.Select(entry => entry.Code).Should().BeEquivalentTo([PdfOperationCode.AnnotateRepliesRemoved, PdfOperationCode.AnnotateAttachmentRemoved], "the file asked for is not reported");
        document.PendingReport.Entries.Should().Contain(entry => entry.Message.Contains("answer.txt"));
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("do-not-ship-77c3"u8).Should().Be(-1);
        output.ToArray().AsSpan().IndexOf("/IRT"u8).Should().Be(-1);
    }

    /// <summary>A pin of the file whose answer pins another file, which goes unasked, and whose third pins the one asked for.</summary>
    [Fact]
    public void A_file_that_leaves_with_the_one_asked_for_is_reported()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [6 0 R 4 0 R 7 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R >>",
            "<< /Type /Filespec /F (asked.txt) >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /IRT 4 0 R >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS << /Type /Filespec /F (other.txt) >> /IRT 4 0 R >>");

        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.Annotation == new PdfObjectId(4, 0)));

        document.Attachments.Should().BeEmpty();
        document.PendingReport.Entries.Where(entry => entry.Code == PdfOperationCode.AnnotateAttachmentRemoved).Should().ContainSingle().Which.Message.Should().Contain("other.txt");
    }

    /// <summary>PDF/A-3 asks every embedded file to be associated, which the annotation taken out alone did.</summary>
    [Fact]
    public void An_annotation_that_alone_associates_an_embedded_file_stays_in_a_PDF_A_3_document()
    {
        using var document = Claiming(
            "pdfaid:part=\"3\" pdfaid:conformance=\"B\"",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Highlight /Rect [0 0 10 10] /AF [5 0 R] >>] >>",
            "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 6 0 R >> >>",
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R] >> >>");

        FluentActions.Invoking(() => new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default)).Should().Throw<PdfConformanceException>();

        document.Annotations.Should().ContainSingle();
    }

    /// <summary>The file asked for is written in the annotation, which another file is associated with.</summary>
    [Fact]
    public void A_file_associated_with_the_pin_of_the_one_asked_for_is_reported()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS << /Type /Filespec /F (asked.txt) >> /AF [5 0 R] >>",
            "<< /Type /Filespec /F (other.txt) >>");

        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.FileName == "asked.txt"));

        document.PendingReport.Entries.Should().ContainSingle().Which.Message.Should().Contain("other.txt");
    }

    /// <summary>
    /// The ways the session changes a file annotation of the file's own before it is removed: its file replaced, a file
    /// associated with it in an <c>/AF</c> it holds directly, one in an <c>/AF</c> array that is an object of its own, and one
    /// in such an array named through a chain of references.
    /// </summary>
    public static TheoryData<int> AnnotationEdits => new() { 0, 1, 2, 3 };

    [Theory]
    [MemberData(nameof(AnnotationEdits))]
    public void A_file_annotation_of_the_file_edited_then_removed_leaves_none_of_the_session_s_bytes_in_an_incremental_update(int edit)
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            $"<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R {edit switch { 2 => "/AF 7 0 R", 3 => "/AF 8 0 R", _ => string.Empty }} >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
            "[]",
            "7 0 R");
        var content = new MemoryStream("do-not-ship-0b5e"u8.ToArray());
        var spec = new PdfAttachmentSpec("secret-6c1d.txt", content) { Compress = false };
        var annotation = document.Attachments.Single();

        if (edit == 0)
        {
            annotation = document.Attachments.Replace(annotation, spec);
        }
        else
        {
            _ = document.Attachments.Add(new PdfObjectId(4, 0), spec);
        }

        document.Attachments.Remove(annotation);

        document.Attachments.Should().BeEmpty("the annotation is off its page, and the file associated with it with it");
        Added(document).Should().BeEmpty("what the session gave the annotation goes with it");
        content.Dispose();
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("do-not-ship-0b5e"u8).Should().Be(-1);
        output.ToArray().AsSpan().IndexOf("secret-6c1d"u8).Should().Be(-1);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        saved.Attachments.Should().BeEmpty();
        saved.GetObject(4).Should().BeOfType<PdfNull>("the annotation is an object no more");
    }

    /// <summary>
    /// What still holds a file annotation removed, or the <c>/AF</c> array it holds: another page of the file that lists the
    /// annotation, an object the session changed that refers to the file, another annotation of the file that names the array, one
    /// written directly in another page, a file annotation so written, and another page that lists the annotation and
    /// associates a file of its own.
    /// </summary>
    public static TheoryData<int> Holding => new() { 0, 1, 2, 3, 4, 5 };

    [Theory]
    [MemberData(nameof(Holding))]
    public void A_file_annotation_removed_keeps_what_the_session_gave_it_where_the_document_still_holds_it(int holding)
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 7 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots [4 0 R {(holding == 2 ? "9 0 R" : string.Empty)}] >>",
            $"<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R {(holding is >= 2 and <= 4 ? "/AF 8 0 R" : string.Empty)} >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
            $$"""
            << /Type /Page /Parent 2 0 R {{holding switch
            {
                0 => "/Annots [4 0 R]",
                3 => "/Annots [<< /Type /Annot /Subtype /Square /Rect [0 0 10 10] /AF 8 0 R >>]",
                4 => "/Annots [<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /AF 8 0 R >>]",
                5 => "/AF [10 0 R] /Annots [4 0 R]",
                _ => string.Empty,
            }}} >>
            """,
            "[]",
            "<< /Type /Annot /Subtype /Square /Rect [0 0 10 10] /AF 8 0 R >>",
            "<< /Type /Filespec /F (page.txt) /EF << /F 6 0 R >> >>");
        var spec = new PdfAttachmentSpec("kept-4e2a.txt", () => new MemoryStream("kept-bytes-9d1c"u8.ToArray())) { Compress = false };
        var annotation = document.Attachments.First(attachment => attachment.Page == (PdfPageIndex)0 && !attachment.IsAssociated);
        var kept = holding is >= 2 and <= 4 ? document.Attachments.Add(new PdfObjectId(4, 0), spec) : document.Attachments.Replace(annotation, spec);

        if (holding == 1)
        {
            var catalog = document.Catalog!.Clone();
            catalog.Set(PdfName.Get("Kept"), new PdfReference(kept.Id!.Value));
            document.SetObject(new PdfObjectId(1, 0), catalog);
        }

        document.Attachments.Remove(document.Attachments.First(attachment => attachment.Page == (PdfPageIndex)0 && !attachment.IsAssociated));

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("kept-bytes-9d1c"u8).Should().BeGreaterThan(0, "what holds the file is still held");
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        saved.GetObject(kept.Id!.Value).Should().BeOfType<PdfDictionary>();

        if (holding != 1)
        {
            var still = saved.Attachments.Should().ContainSingle(attachment => attachment.FileName == "kept-4e2a.txt").Subject;
            Text(still).Should().Be("kept-bytes-9d1c");
            (still.Page, still.Annotation).Should().Be(holding switch
            {
                0 or 5 => ((PdfPageIndex)1, new PdfObjectId(4, 0)),
                2 => ((PdfPageIndex)0, new PdfObjectId(9, 0)),
                _ => ((PdfPageIndex)1, (PdfObjectId?)null),
            });
        }
    }

    [Theory]
    [InlineData("pdfaid:part=\"4\" pdfaid:conformance=\"F\"", 1, true)]
    [InlineData("pdfaid:part=\"4\" pdfaid:conformance=\"F\"", 2, false)]
    [InlineData("pdfaid:part=\"4\" pdfaid:conformance=\"E\"", 1, false)]
    [InlineData("pdfaid:part=\"4\"", 1, false)]
    public void The_last_embedded_file_of_a_pdf_a_4f_document_is_not_removed(string claim, int files, bool refused)
    {
        var file = "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 6 0 R >> >>";
        using var document = Claiming(
            claim,
            Page,
            file,
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: files == 1 ? "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R] >> >>" : "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R (b.txt) 7 0 R] >> >>",
            more: [file.Replace("a.txt", "b.txt", StringComparison.Ordinal)]);
        var version = document.ChangeVersion;
        var remove = () => document.Attachments.Remove(document.Attachments.Find("a.txt")!);

        if (!refused)
        {
            remove();
            document.Attachments.Should().HaveCount(files - 1);
            return;
        }

        remove.Should().Throw<PdfConformanceException>().WithMessage(
            "The document claims PDF/A-4f, which asks its name dictionary for embedded files (ISO 19005-4, 6.9): removing the last one would leave the document's metadata claiming a conformance it no longer has.");
        document.ChangeVersion.Should().Be(version, "nothing changed");
        document.Attachments.Should().ContainSingle();
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("/AF [5 0 R]", false)]
    public void The_association_of_a_file_a_pdf_a_3_document_s_name_tree_keeps_is_not_removed_unless_another_lists_it(string catalog, bool refused)
    {
        using var document = Claiming(
            "pdfaid:part=\"3\" pdfaid:conformance=\"B\"",
            "<< /Type /Page /Parent 2 0 R /AF [5 0 R] >>",
            "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 6 0 R >> >>",
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: $"/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R] >> >> {catalog}");
        var version = document.ChangeVersion;
        var remove = () => document.Attachments.Remove(document.Attachments.Single(attachment => attachment.Level == PdfAttachmentLevel.Page));

        if (!refused)
        {
            remove();
            document.Attachments.Should().ContainSingle().Which.Level.Should().Be(PdfAttachmentLevel.Document);
            return;
        }

        remove.Should().Throw<PdfConformanceException>().WithMessage(
            "The document claims PDF/A-3, which asks every embedded file to be associated through /AF (ISO 19005-3, 6.8): the document would still embed a file this edit leaves associated nowhere. Remove the file where it is still listed too, or associate it elsewhere first.");
        document.ChangeVersion.Should().Be(version, "nothing changed");

        // The key removed first, the association goes: the file is embedded no more.
        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.Level == PdfAttachmentLevel.Document));
        remove();
        document.Attachments.Should().BeEmpty();
    }

    /// <summary>
    /// Edits that leave a file of a PDF/A-3 document listed and associated nowhere: a file annotation removed whose own
    /// <c>/AF</c> associated the file the tree keeps; a page's association replaced while the tree keeps the file; a page's
    /// association removed while a file annotation holds the file; and the first by an annotator, which removes or flattens the annotation.
    /// </summary>
    public static TheoryData<int> Unassociating => new() { 0, 1, 2, 3, 4 };

    [Theory]
    [MemberData(nameof(Unassociating))]
    public void An_edit_that_leaves_a_pdf_a_3_document_embedding_a_file_associated_nowhere_is_refused(int edit)
    {
        var file = "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 6 0 R >> >>";
        var tree = "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R] >> >>";
        using var document = Claiming(
            "pdfaid:part=\"3\" pdfaid:conformance=\"B\"",
            edit switch
            {
                0 or 3 or 4 => "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>",
                1 => "<< /Type /Page /Parent 2 0 R /AF [5 0 R] >>",
                _ => "<< /Type /Page /Parent 2 0 R /AF [5 0 R] /Annots [7 0 R] >>",
            },
            file,
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: edit == 2 ? string.Empty : tree,
            more: [$"<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /AP << /N 6 0 R >> {(edit is 0 or 3 or 4 ? "/AF [5 0 R]" : string.Empty)} >>"]);
        var version = document.ChangeVersion;
        var page = document.Attachments.First(attachment => attachment.Level == PdfAttachmentLevel.Page && attachment.IsAssociated == (edit is 1 or 2));
        Action act = edit switch
        {
            1 => () => document.Attachments.Replace(page, Spec("b.txt", "b") with { MimeType = (PdfMediaType)"text/plain" }),
            3 => () => new PdfAnnotator().Remove(document, PdfAnnotationFilter.Default),
            4 => () => new PdfAnnotator().Flatten(document),
            _ => () => document.Attachments.Remove(page),
        };

        act.Should().Throw<PdfConformanceException>().WithMessage("The document claims PDF/A-3, which asks every embedded file to be associated*");
        document.ChangeVersion.Should().Be(version, "nothing changed");
    }

    [Fact]
    public void A_pdf_a_4_document_may_keep_a_file_associated_nowhere()
    {
        using var document = Claiming(
            "pdfaid:part=\"4\" pdfaid:conformance=\"F\"",
            "<< /Type /Page /Parent 2 0 R /AF [5 0 R] >>",
            "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 6 0 R >> >>",
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R] >> >>");
        var page = document.Attachments.First(attachment => attachment.Level == PdfAttachmentLevel.Page);

        _ = document.Attachments.Replace(page, Spec("b.txt", "b") with { MimeType = (PdfMediaType)"text/plain" });

        document.Attachments.Should().Contain(attachment => attachment.FileName == "a.txt" && !attachment.IsAssociated, "ISO 19005-4 asks no embedded file to be associated");
    }

    [Fact]
    public void An_object_the_caller_adds_after_a_refused_edit_is_never_taken_for_the_session_s()
    {
        using var document = Claiming(
            "pdfaid:part=\"3\" pdfaid:conformance=\"B\"",
            "<< /Type /Page /Parent 2 0 R /AF [5 0 R] >>",
            "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 6 0 R >> >>",
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R] >> >>");
        var page = document.Attachments.First(attachment => attachment.Level == PdfAttachmentLevel.Page);
        FluentActions.Invoking(() => document.Attachments.Replace(page, Spec("b.txt", "b") with { MimeType = (PdfMediaType)"text/plain" }))
            .Should().Throw<PdfConformanceException>();
        var mine = document.AddObject(((PdfDictionary)document.GetObject(5)).Clone());
        var held = ((PdfDictionary)document.GetObject(3)).Clone();
        held.Set(PdfName.Get("AF"), new PdfArray([held.GetArray(PdfName.Get("AF"))![0], mine]));
        document.SetObject(new PdfObjectId(3, 0), held);

        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.Id == mine.Id));

        Added(document).Should().Contain(mine.Id.Number, "the number the refused edit gave is the caller's now, and so is the object");
    }

    [Fact]
    public void A_file_annotation_the_caller_changed_leaves_with_the_change_and_the_session_s_bytes_and_not_with_the_caller_s_object()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"));
        var given = document.Attachments.Replace(document.Attachments.Single(), Spec("new.txt", "new"));
        var popup = document.AddObject(new PdfDictionary(0));
        var annotation = ((PdfDictionary)document.GetObject(4)).Clone();
        annotation.Set(PdfName.Get("Popup"), popup);
        document.SetObject(new PdfObjectId(4, 0), annotation);

        document.Attachments.Remove(document.Attachments.Single());

        document.GetObject(popup.Id).Should().BeOfType<PdfDictionary>("the caller's object stays the caller's");
        document.GetObject(4).Should().BeOfType<PdfNull>();
        Added(document).Should().Equal([popup.Id.Number], "nothing holds the file {0} the session gave", given.Id);
    }

    /// <summary>
    /// The session's edits of a file annotation around the caller's own change of it: two files associated, a file replaced
    /// twice, a file associated and removed, and a file associated in an array of its own then the annotation's file replaced.
    /// </summary>
    public static TheoryData<int> CallerEdits => new() { 0, 1, 2, 3 };

    [Theory]
    [MemberData(nameof(CallerEdits))]
    public void A_file_annotation_the_caller_changed_leaves_without_the_files_the_session_gave_it(int edits)
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            $"<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R {(edits == 3 ? "/AF 7 0 R" : string.Empty)} >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
            "[]");
        var made = new List<PdfAttachment>();
        var annotation = new PdfObjectId(4, 0);
        PdfAttachment File() => document.Attachments.Single(attachment => !attachment.IsAssociated);
        PdfAttachmentSpec Given(int number) => Spec($"given-{number}.txt", $"session-bytes-{number}") with { Compress = false };

        switch (edits)
        {
            case 0:
                made.Add(document.Attachments.Add(annotation, Given(0)));
                Name(document);
                made.Add(document.Attachments.Add(annotation, Given(1)));
                break;
            case 1:
                made.Add(document.Attachments.Replace(File(), Given(0)));
                Name(document);
                made.Add(document.Attachments.Replace(File(), Given(1)));
                break;
            case 2:
                made.Add(document.Attachments.Add(annotation, Given(0)));
                Name(document);
                document.Attachments.Remove(made[0]);
                break;
            default:
                Name(document);
                made.Add(document.Attachments.Add(annotation, Given(0)));
                made.Add(document.Attachments.Replace(File(), Given(1)));
                break;
        }

        document.Attachments.Remove(File());

        document.Attachments.Should().BeEmpty();
        Added(document).Should().NotContain(made.Select(file => file.Id!.Value.Number), "nothing the document holds names the files the session gave");
        document.GetObject(4).Should().BeOfType<PdfNull>();

        if (edits == 3)
        {
            ((PdfArray)document.GetObject(7)).Should().BeEmpty("the files associated leave the array of its own");
        }

        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("session-bytes"u8).Should().Be(-1);

        static void Name(PdfDocument document)
        {
            var named = ((PdfDictionary)document.GetObject(4)).Clone();
            named.Set(PdfName.Get("NM"), PdfString.FromText("named"));
            document.SetObject(new PdfObjectId(4, 0), named);
        }
    }

    [Fact]
    public void A_file_annotation_removed_leaves_the_caller_the_bytes_an_object_of_theirs_names()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"));
        var given = document.Attachments.Replace(document.Attachments.Single(), Spec("new.txt", "new"));
        var bytes = (PdfReference)given.FileSpecification.GetDictionary(PdfName.Get("EF"))!.GetRaw(PdfName.Get("F"))!;
        var holder = new PdfDictionary(1);
        holder.Set(PdfName.Get("Kept"), bytes);
        _ = document.AddObject(holder);

        document.Attachments.Remove(document.Attachments.Single());

        Added(document).Should().Contain(bytes.Id.Number, "the caller's object holds the bytes").And.NotContain(given.Id!.Value.Number);
    }

    [Fact]
    public void A_file_annotation_the_caller_added_and_removed_leaves_none_of_the_session_s_bytes()
    {
        using var document = Open(Catalog, Pages, Page, "<< /Type /Filespec /F (old.txt) /EF << /F 5 0 R >> >>", Data(string.Empty, "old"));
        var annotation = document.AddObject(new PdfDictionary(0));
        var added = new PdfDictionary(4);
        added.Set(PdfName.Type, PdfName.Get("Annot"));
        added.Set(PdfName.Get("Subtype"), PdfName.Get("FileAttachment"));
        added.Set(PdfName.Get("Rect"), new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), PdfInteger.Create(10), PdfInteger.Create(10)]));
        added.Set(PdfName.Get("FS"), new PdfReference(new PdfObjectId(4, 0), annotation.Source));
        document.SetObject(annotation.Id, added);
        var page = ((PdfDictionary)document.GetObject(3)).Clone();
        page.Set(PdfName.Get("Annots"), new PdfArray([annotation]));
        document.SetObject(new PdfObjectId(3, 0), page);
        var given = document.Attachments.Replace(document.Attachments.Single(), Spec("new.txt", "session-bytes") with { Compress = false });

        document.Attachments.Remove(document.Attachments.Single());

        Added(document).Should().BeEmpty("the caller's annotation leaves as any does, and the file {0} with it", given.Id);
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("session-bytes"u8).Should().Be(-1, "an update writes nothing of it");
    }

    [Fact]
    public void A_file_annotation_removed_keeps_the_file_the_caller_holds_while_the_files_associated_with_it_go()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"));
        var given = document.Attachments.Replace(document.Attachments.Single(), Spec("new.txt", "new"));
        var holder = new PdfDictionary(1);
        holder.Set(PdfName.Get("Kept"), new PdfReference(given.Id!.Value));
        _ = document.AddObject(holder);
        var associated = document.Attachments.Add(new PdfObjectId(4, 0), Spec("associated.txt", "a"));

        document.Attachments.Remove(document.Attachments.Single(attachment => !attachment.IsAssociated));

        Added(document).Should().Contain(given.Id!.Value.Number, "the caller's object holds it").And.NotContain(associated.Id!.Value.Number);
    }

    [Fact]
    public void A_file_annotation_another_page_still_lists_keeps_what_the_session_gave_it()
    {
        using var document = Open(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 6 0 R >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 7 0 R >> >>",
            Data(string.Empty, "old"));
        var associated = document.Attachments.Add(new PdfObjectId(5, 0), Spec("a.txt", "a"));
        document.SetObject(associated.Id!.Value, PdfInteger.Create(0));

        document.Attachments.Remove(document.Attachments.Single(attachment => !attachment.IsAssociated));

        document.Attachments.Single().Page.Should().Be((PdfPageIndex)1, "the other page lists the annotation still");
        document.GetObject(associated.Id!.Value).Should().BeOfType<PdfInteger>("what an annotation the document lists names stays");
        ((PdfDictionary)document.GetObject(5)).GetArray(PdfName.Get("AF")).Should().ContainSingle()
            .Which.Should().BeOfType<PdfReference>().Which.Id.Should().Be(associated.Id!.Value);
    }

    [Fact]
    public void A_file_annotation_removed_leaves_what_the_session_gave_an_array_the_catalog_still_names()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AF 7 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /AF 7 0 R >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
            "[]");
        var associated = document.Attachments.Add(new PdfObjectId(4, 0), Spec("a.txt", "a"));
        document.SetObject(associated.Id!.Value, PdfInteger.Create(0));

        document.Attachments.Remove(document.Attachments.Single(attachment => !attachment.IsAssociated));

        document.GetObject(associated.Id!.Value).Should().BeOfType<PdfInteger>("what an array the document lists names stays");
        document.GetObject(7).Should().BeOfType<PdfArray>().Which.Should().ContainSingle()
            .Which.Should().BeOfType<PdfReference>().Which.Id.Should().Be(associated.Id!.Value);
    }

    [Fact]
    public void A_file_annotation_the_name_tree_lists_as_a_file_leaves_with_the_file_the_session_gave_it()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(x) 5 0 R] >> >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 4 0 R >>",
            Data(string.Empty, "old"));
        var given = document.Attachments.Replace(document.Attachments.Single(attachment => attachment.Id == new PdfObjectId(4, 0)), Spec("new.txt", "new"));

        document.Attachments.Remove(given);

        Added(document).Should().NotContain(given.Id!.Value.Number);
        document.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void A_removal_from_a_pdf_a_3_document_that_associates_no_file_of_its_own_lists_the_attachments_no_more()
    {
        using var document = Claiming(
            "pdfaid:part=\"3\" pdfaid:conformance=\"B\"",
            fifth: Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: "/AF [<< /Type /Filespec /F (a.txt) /RF << >> /EF << /F 5 0 R >> >> << /Type /Filespec /F (b.txt) /EF << /F 5 0 R >> >>]");
        document.Attachments.Should().HaveCount(2);
        int Reports() => document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.AttachmentRelatedFilesIgnored);
        Reports().Should().Be(1);

        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.FileName == "b.txt"));

        Reports().Should().Be(1, "no file of its own is associated: the removal lists the attachments no more (a later listing reports again, #1020)");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_the_caller_made_refer_to_itself_and_to_an_object_of_its_own_goes_alone_unless_the_caller_reaches_it(bool reached)
    {
        using var document = Open(Catalog, Pages, Page);
        var file = document.Attachments.Add((PdfPageIndex)0, Spec("a.txt", "a"));
        var reference = new PdfReference(file.Id!.Value);
        var holder = new PdfDictionary(1);

        if (reached)
        {
            holder.Set(PdfName.Get("File"), reference);
        }

        var mine = document.AddObject(holder);
        var specification = file.FileSpecification.Clone();
        specification.Set(PdfName.Get("Self"), reference);
        specification.Set(PdfName.Get("Mine"), mine);
        document.SetObject(file.Id!.Value, specification);

        document.Attachments.Remove(document.Attachments.Single());

        Added(document).Should().Contain(mine.Id.Number, "the session takes only the objects it added");
        Added(document).Contains(file.Id!.Value.Number).Should().Be(reached, "the caller's object keeps what it reaches");
    }

    [Fact]
    public void A_file_annotation_written_in_its_page_and_removed_takes_the_session_s_file_out_of_the_array_it_names()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /AF 8 0 R >>] >>",
            "<< /Type /Filespec /F (x.txt) /EF << /F 7 0 R >> >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
            Data(string.Empty, "x"),
            "[4 0 R]");
        _ = document.Attachments.Replace(
            document.Attachments.Single(attachment => attachment.IsAssociated),
            Spec("b.txt", "session-bytes-b") with { Compress = false });

        document.Attachments.Remove(document.Attachments.Single(attachment => !attachment.IsAssociated));

        Added(document).Should().BeEmpty();
        ((PdfArray)document.GetObject(8)).Should().BeEmpty("the file the session gave leaves the array once nothing listed names it");
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("session-bytes-b"u8).Should().Be(-1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_taken_out_of_a_file_annotation_stays_out_once_the_annotation_is_removed_whatever_still_refers_to_it(bool shared)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 10 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            $"<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /AF {(shared ? "8 0 R" : "[5 0 R 7 0 R]")} >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
            "<< /Type /Filespec /F (x.txt) /EF << /F 11 0 R >> >>",
            "[7 0 R]",
            $"<< /Type /StructElem /S /Annot /P 10 0 R {(shared ? "/AF 8 0 R" : string.Empty)} /K << /Type /OBJR /Obj 4 0 R >> >>",
            "<< /Type /StructTreeRoot /K 9 0 R >>",
            Data(string.Empty, "x-bytes-5e1f"));
        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.FileName == "x.txt"));

        document.Attachments.Remove(document.Attachments.Single(attachment => !attachment.IsAssociated));

        document.Attachments.Should().BeEmpty();
        using var rewritten = new MemoryStream();
        _ = document.Save(rewritten, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite }, cancellationToken: TestContext.Current.CancellationToken);
        rewritten.ToArray().AsSpan().IndexOf("x-bytes-5e1f"u8).Should().Be(-1, "the structure element reaches the array as the removal left it");
        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.GetObject(4).Should().BeOfType<PdfNull>();

        if (shared)
        {
            ((PdfArray)saved.GetObject(8)).Should().BeEmpty("the element finds the array as the removal left it");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_file_annotation_removed_leaves_removed_a_file_taken_out_of_the_associated_files_another_holder_shares_with_it(bool catalog)
    {
        using var document = Open(
            catalog ? "<< /Type /Catalog /Pages 2 0 R /AF 8 0 R >>" : Catalog,
            "<< /Type /Pages /Kids [3 0 R 10 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            $"<< /Type /Page /Parent 2 0 R {(catalog ? string.Empty : "/AF 8 0 R")} >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /AF 8 0 R >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
            "<< /Type /Filespec /F (x.txt) /EF << /F 9 0 R >> >>",
            "[7 0 R]",
            Data(string.Empty, "x"),
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>");
        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.FileName == "x.txt"));

        document.Attachments.Remove(document.Attachments.Single());

        document.Attachments.Should().BeEmpty("the array the annotation names is still the holder's, as the removal left it");
        using var saved = Reopen(document, PdfSaveMode.Incremental);
        saved.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void A_file_annotation_removed_after_a_refused_edit_of_it_leaves_none_of_the_session_s_bytes()
    {
        using var document = Claiming(
            "pdfaid:part=\"3\" pdfaid:conformance=\"B\"",
            "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>",
            "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Data /EF << /F 6 0 R >> >>",
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            more: ["<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R /AF [5 0 R] >>"]);
        var content = new MemoryStream("do-not-ship-71aa"u8.ToArray());
        _ = document.Attachments.Add(new PdfObjectId(7, 0), new PdfAttachmentSpec("added-3f0e.txt", content) { Compress = false, MimeType = (PdfMediaType)"text/plain" });
        var association = document.Attachments.Single(attachment => attachment.Level == PdfAttachmentLevel.Annotation && attachment.FileName == "a.txt");
        FluentActions.Invoking(() => document.Attachments.Remove(association)).Should().Throw<PdfConformanceException>();

        document.Attachments.Remove(document.Attachments.Single(attachment => attachment.Level == PdfAttachmentLevel.Page));

        Added(document).Should().BeEmpty("the refused edit left the annotation's change the collection's");
        content.Dispose();
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
        output.ToArray().AsSpan().IndexOf("do-not-ship-71aa"u8).Should().Be(-1);
    }

    [Fact]
    public void Removing_a_file_annotation_whose_holders_list_many_files_costs_their_count_once()
    {
        const int Files = 3000;
        var references = string.Join(' ', Enumerable.Range(7, Files).Select(number => $"{number} 0 R"));
        var bodies = new List<string>
        {
            $"<< /Type /Catalog /Pages 2 0 R /AF [{references}] >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 5 0 R >>",
            "<< /Type /Filespec /F (old.txt) /EF << /F 6 0 R >> >>",
            Data(string.Empty, "old"),
        };
        bodies.AddRange(Enumerable.Range(0, Files).Select(index => $"<< /Type /Filespec /F (f{index}) >>"));
        using var document = Open([.. bodies]);
        _ = document.Attachments.Replace(document.Attachments.Single(attachment => attachment.Level == PdfAttachmentLevel.Page), Spec("new.txt", "new"));
        var annotation = document.Attachments.Single(attachment => attachment.Level == PdfAttachmentLevel.Page);
        _ = document.Attachments.Count;

        var before = GC.GetAllocatedBytesForCurrentThread();
        document.Attachments.Remove(annotation);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        allocated.Should().BeLessThan(16 * 1024 * 1024, "the catalog's /AF, which every file it lists names, is walked once");
        document.Attachments.Should().HaveCount(Files);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_guard_the_claim_s_packet_reaches_is_the_caller_s(bool throwOnLimit)
    {
        var packet = Encoding.UTF8.GetBytes($"""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/>
            </rdf:RDF></x:xmpmeta>{new string(' ', 4096)}
            <?xpacket end="w"?>
            """);
        var builder = Builder("<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>", Pages, Page);
        builder.Stream(4, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", Compress(packet));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 2048 }, ThrowOnLimit = throwOnLimit };
        using var document = new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        var version = document.ChangeVersion;
        var add = () => document.Attachments.Add(Spec("a.txt", "a"));

        if (throwOnLimit)
        {
            add.Should().Throw<PdfLimitExceededException>("the caller asked to throw at a guard, and nothing changed yet");
        }
        else
        {
            add.Should().Throw<PdfConformanceException>("the claim is in what the guard let decode").WithMessage("The document claims PDF/A-1, *");
            document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitDecodedStream).Should().Be(1);
        }

        document.ChangeVersion.Should().Be(version, "nothing changed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Reading_the_claim_reports_only_the_guards_its_packet_reaches_each_once(bool cut)
    {
        var packet = Encoding.UTF8.GetBytes($"""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="3"/>
            </rdf:RDF></x:xmpmeta>{new string(' ', 4096)}
            <?xpacket end="w"?>
            """);
        var builder = Builder("<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>", Pages, Page);
        var compressed = Compress(packet);
        _ = cut
            ? builder.Stream(4, "/Type /Metadata /Subtype /XML", packet)
            : builder.Stream(4, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", compressed.AsSpan(0, compressed.Length - 8).ToArray());
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxStreamLength = cut ? 2048 : PdfReaderLimits.Default.MaxStreamLength } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);

        _ = document.Attachments.Add(Spec("a.txt", "a") with { MimeType = (PdfMediaType)"text/plain", Relationship = PdfAssociatedFileRelationship.Data });

        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Equal(
            cut ? [PdfDiagnosticCode.LimitStreamLength] : [],
            cut ? "the cut the reader made is reported once, as it read the stream" : "a packet that does not decode whole is read so, unreported");
    }

    [Fact]
    public void A_pdf_a_4_claim_whose_packet_the_reader_cut_is_read_without_its_level()
    {
        var packet = Encoding.UTF8.GetBytes($"""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="4" pdfaid:conformance="F"/>
            </rdf:RDF></x:xmpmeta>{new string(' ', 4096)}
            <?xpacket end="w"?>
            """);
        var builder = Builder("<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>", Pages, Page);
        builder.Stream(4, "/Type /Metadata /Subtype /XML", packet);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxStreamLength = 2048 } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);

        FluentActions.Invoking(() => document.Attachments.Add(Spec("a.txt", "a") with { MimeType = (PdfMediaType)"text/plain", Relationship = PdfAssociatedFileRelationship.Data }))
            .Should().Throw<PdfConformanceException>("what is past the cut may give another level: the claim is read as PDF/A-4's, the strictest")
            .WithMessage("The document claims PDF/A-4, which admits an embedded file only where it is itself PDF/A*");
    }

    [Fact]
    public void The_claim_is_read_again_once_the_catalog_names_another_metadata_stream_of_the_file()
    {
        var builder = Builder("<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>", Pages, Page);
        builder.Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes("<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>"));
        builder.Stream(5, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(
            "<rdf:Description rdf:about=\"\" xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\" pdfaid:part=\"1\"/>"));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        _ = document.Attachments.Add(Spec("a.txt", "a"));
        var catalog = ((PdfDictionary)document.GetObject(1)).Clone();
        catalog.Set(PdfName.Metadata, new PdfReference(new PdfObjectId(5, 0), ((PdfReference)catalog.GetRaw(PdfName.Metadata)!).Source));
        document.SetObject(new PdfObjectId(1, 0), catalog);

        FluentActions.Invoking(() => document.Attachments.Add(Spec("b.txt", "b"))).Should().Throw<PdfConformanceException>()
            .WithMessage("The document claims PDF/A-1, *");
    }

    [Fact]
    public void The_claim_is_read_once_for_a_metadata_stream_however_the_reader_s_cache_turns_until_the_session_changes_it()
    {
        // The guard counts each read of the packet, which the document reports once.
        var packet = Encoding.UTF8.GetBytes($"""
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1"/></rdf:RDF></x:xmpmeta>{new string(' ', 4096)}
            """);
        var kids = string.Join(' ', Enumerable.Range(5, 80).Select(number => $"{number} 0 R"));
        var builder = Builder("<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>", $"<< /Type /Pages /Kids [{kids}] /Count 80 /MediaBox [0 0 200 200] >>", "null");
        builder.Stream(4, "/Type /Metadata /Subtype /XML /Filter /FlateDecode", Compress(packet));

        for (var number = 5; number < 85; number++)
        {
            _ = builder.WithObject(number, "<< /Type /Page /Parent 2 0 R /Annots [] >>");
        }

        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 2048 } };
        using var document = new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        int Reads() => document.Diagnostics.LimitsReached;

        FluentActions.Invoking(() => document.Attachments.Add(Spec("a.txt", "a"))).Should().Throw<PdfConformanceException>();
        _ = document.Attachments.Count;
        FluentActions.Invoking(() => document.Attachments.Add(Spec("a.txt", "a"))).Should().Throw<PdfConformanceException>();
        Reads().Should().Be(1, "the pages listed between the two edits turned the reader's cache, which gave the stream again");

        document.SetObject(new PdfObjectId(4, 0), document.GetObject(4));
        FluentActions.Invoking(() => document.Attachments.Add(Spec("a.txt", "a"))).Should().Throw<PdfConformanceException>();
        Reads().Should().Be(2, "the session changed the stream");
        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitDecodedStream).Should().Be(1, "a decoding of the stream reports what it meets once");
    }

    /// <summary>
    /// The claims a document makes, each with an <c>Add</c> at the document's level and what it gives: null where the file is
    /// attached, otherwise the start of the reason the refusal names.
    /// </summary>
    public static TheoryData<string, string, bool, bool, bool, string?> Claims => new()
    {
        { string.Empty, "-", false, false, false, null },
        { "pdfuaid:part=\"1\"", "-", false, false, false, null },
        { "pdfaid:part=\"1\" pdfaid:conformance=\"B\"", "PDF/A-1", true, true, true, "forbids embedded files" },
        { "/><!-- pdfaid:part=\"1\" --><rdf:Description rdf:about=\"\"", "PDF/A-1", true, true, true, "forbids embedded files" },
        { "pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "PDF/A-2", true, true, false, "admits an embedded file only where it is itself PDF/A-1 or PDF/A-2" },
        { "pdfaid:part=\"2\" pdfaid:conformance=\"U\"", "PDF/A-2", false, false, true, null },
        { "pdfaid:part=\"3\" pdfaid:conformance=\"B\"", "PDF/A-3", false, true, false, "asks an embedded file for its media type" },
        { "pdfaid:part=\"3\" pdfaid:conformance=\"A\"", "PDF/A-3", true, false, true, "asks an embedded file for its relationship" },
        { "pdfaid:part=\"3\" pdfaid:conformance=\"U\"", "PDF/A-3", true, true, false, null },
        { "pdfaid:part=\"4\"", "PDF/A-4", true, true, false, "admits an embedded file only where it is itself PDF/A-1, PDF/A-2 or PDF/A-4" },
        { "pdfaid:part=\"4\"", "PDF/A-4", true, true, true, null },
        { "pdfaid:part=\"4\" pdfaid:conformance=\"E\"", "PDF/A-4e", true, true, false, null },
        { "pdfaid:part=\"4\" pdfaid:conformance=\"F\"", "PDF/A-4f", true, true, false, null },
        { "pdfaid:part=\"4\" pdfaid:conformance=\"F\"", "PDF/A-4f", false, true, false, "asks an embedded file for its media type" },
        { "pdfaid:part=\"4\" pdfaid:conformance=\"F\"", "PDF/A-4f", true, false, false, "asks an embedded file for its relationship" },
        { "pdfaid:part=\"4\" pdfaid:conformance=\"B\"", "PDF/A-4", true, true, false, "admits an embedded file only where it is itself PDF/A-1, PDF/A-2 or PDF/A-4" },
        { "pdfaid:part=\"4\" pdfaid:conformance=\"F&#x9B;31m\"", "PDF/A-4", true, true, false, "admits an embedded file only where it is itself PDF/A-1, PDF/A-2 or PDF/A-4" },
    };

    [Theory]
    [MemberData(nameof(Claims))]
    public void A_file_the_documents_pdf_a_claim_does_not_admit_is_refused_before_anything_changes(
        string claim, string named, bool mime, bool related, bool pdfA, string? reason)
    {
        using var document = Claiming(claim);
        var version = document.ChangeVersion;
        var spec = Spec("a.txt", "a") with
        {
            MimeType = mime ? (PdfMediaType)"text/plain" : null,
            Relationship = related ? PdfAssociatedFileRelationship.Data : null,
            IsPdfA = pdfA,
        };

        var add = () => document.Attachments.Add(spec);

        if (reason is null)
        {
            _ = add.Should().NotThrow().Which.Level.Should().Be(PdfAttachmentLevel.Document);
            return;
        }

        add.Should().Throw<PdfConformanceException>().WithMessage(
            $"The document claims {named}, which {reason}*. Attached as it is, the file would leave the document's metadata claiming a conformance it no longer has.");
        document.ChangeVersion.Should().Be(version, "nothing changed");
        document.Attachments.Should().BeEmpty();
    }

    [Theory]
    [InlineData("pdfaid:part=\"1\"", "PDF/A-1", "forbids embedded files")]
    [InlineData("pdfaid:part=\"2\"", "PDF/A-2", "admits an embedded file only where it is itself PDF/A-1 or PDF/A-2")]
    [InlineData("pdfaid:part=\"3\"", "PDF/A-3", "asks an embedded file for its media type")]
    public void A_file_associated_with_a_page_or_an_annotation_is_judged_alike(string claim, string named, string reason)
    {
        using var document = Claiming(claim, "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>", "<< /Type /Annot /Subtype /Square /Rect [0 0 10 10] >>");
        var version = document.ChangeVersion;

        FluentActions.Invoking(() => document.Attachments.Add((PdfPageIndex)0, Spec("a.txt", "a")))
            .Should().Throw<PdfConformanceException>().WithMessage($"The document claims {named}, which {reason}*");
        FluentActions.Invoking(() => document.Attachments.Add(new PdfObjectId(5, 0), Spec("a.txt", "a")))
            .Should().Throw<PdfConformanceException>().WithMessage($"The document claims {named}, which {reason}*");

        document.ChangeVersion.Should().Be(version, "nothing changed");
    }

    [Fact]
    public void A_file_associated_with_a_page_or_an_annotation_takes_the_unspecified_relationship_pdf_a_3_asks_for()
    {
        using var document = Claiming("pdfaid:part=\"3\" pdfaid:conformance=\"B\"", "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>", "<< /Type /Annot /Subtype /Square /Rect [0 0 10 10] >>");
        var spec = Spec("a.txt", "a") with { MimeType = (PdfMediaType)"text/plain" };

        document.Attachments.Add((PdfPageIndex)0, spec).Relationship.Should().Be(PdfAssociatedFileRelationship.Unspecified);
        document.Attachments.Add(new PdfObjectId(5, 0), spec).Relationship.Should().Be(PdfAssociatedFileRelationship.Unspecified);
    }

    [Fact]
    public void A_packet_that_does_not_parse_holds_pdf_a_4_to_its_base_level()
    {
        using var document = Claiming("pdfaid:part=\"4\" pdfaid:conformance=\"F\"", parses: false);
        var spec = Spec("a.txt", "a") with { MimeType = (PdfMediaType)"text/plain", Relationship = PdfAssociatedFileRelationship.Data };

        FluentActions.Invoking(() => document.Attachments.Add(spec)).Should().Throw<PdfConformanceException>()
            .WithMessage("The document claims PDF/A-4, which admits an embedded file only where it is itself PDF/A-1, PDF/A-2 or PDF/A-4*");
        document.Attachments.Add(spec with { IsPdfA = true }).Level.Should().Be(PdfAttachmentLevel.Document);
    }

    [Fact]
    public void A_file_put_in_another_files_place_is_judged_as_it_would_be_written()
    {
        var file = "<< /Type /Filespec /F (a.txt) /UF (a.txt) /AFRelationship /Source /EF << /F 6 0 R >> >>";
        using var document = Claiming(
            "pdfaid:part=\"3\" pdfaid:conformance=\"B\"",
            Page,
            file,
            Data("/Type /EmbeddedFile /Subtype /text#2Fplain", "a"),
            catalog: "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R (b.txt) 7 0 R] >> >> /AF [5 0 R]",
            more: ["<< /Type /Filespec /F (b.txt) /UF (b.txt) /EF << /F 6 0 R >> >>"]);
        var associated = document.Attachments.Find("a.txt")!;
        var held = document.Attachments.Find("b.txt")!;
        var version = document.ChangeVersion;

        FluentActions.Invoking(() => document.Attachments.Replace(associated, Spec("c.txt", "c")))
            .Should().Throw<PdfConformanceException>().WithMessage("The document claims PDF/A-3, which asks an embedded file for its media type*");
        FluentActions.Invoking(() => document.Attachments.Replace(held, Spec("c.txt", "c") with { MimeType = (PdfMediaType)"text/plain" }))
            .Should().Throw<PdfConformanceException>().WithMessage("The document claims PDF/A-3, which asks an embedded file for its relationship*");
        FluentActions.Invoking(() => document.Attachments.Replace(held, Spec("c.txt", "c") with { MimeType = (PdfMediaType)"text/plain", Relationship = PdfAssociatedFileRelationship.Data }))
            .Should().Throw<PdfConformanceException>().WithMessage("The document claims PDF/A-3, which asks an embedded file to be associated*remove it, and add the file with a relationship*");
        document.ChangeVersion.Should().Be(version, "nothing changed");

        document.Attachments.Replace(associated, Spec("c.txt", "c") with { MimeType = (PdfMediaType)"text/plain" }).Relationship
            .Should().Be(PdfAssociatedFileRelationship.Source, "the file takes the relationship of the one it replaces");
    }

    [Fact]
    public void The_claim_is_read_again_once_the_catalog_names_other_metadata()
    {
        using var document = Claiming("pdfaid:part=\"1\"");
        FluentActions.Invoking(() => document.Attachments.Add(Spec("a.txt", "a"))).Should().Throw<PdfConformanceException>();
        var catalog = document.Catalog!.Clone();
        _ = catalog.Remove(PdfName.Metadata);
        document.SetObject(new PdfObjectId(1, 0), catalog);

        document.Attachments.Add(Spec("a.txt", "a")).Level.Should().Be(PdfAttachmentLevel.Document, "the document claims nothing now");
    }

    [Fact]
    public void A_file_held_already_is_not_judged_nor_a_removal_that_keeps_the_claim()
    {
        using var document = Claiming(
            "pdfaid:part=\"1\" pdfaid:conformance=\"B\"",
            Page,
            "<< /Type /Filespec /F (a.txt) /EF << /F 6 0 R >> >>",
            Data("/Type /EmbeddedFile", "a"),
            catalog: "/Names << /EmbeddedFiles << /Names [(a.txt) 5 0 R] >> >>");

        document.Attachments.Remove(document.Attachments.Single());

        document.Attachments.Should().BeEmpty();
    }

    [Fact]
    public void A_specification_refuses_what_a_file_cannot_hold()
    {
        FluentActions.Invoking(() => new PdfAttachmentSpec(string.Empty, () => Stream.Null)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfAttachmentSpec("\ud800", () => Stream.Null)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfAttachmentSpec("a", (Func<Stream>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfAttachmentSpec("a", (Stream)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => new PdfAttachmentSpec("a", new WriteOnlyStream(Stream.Null))).Should().Throw<ArgumentException>()
            .WithParameterName("content");
        FluentActions.Invoking(() => Spec("a", "a") with { Key = string.Empty }).Should().Throw<ArgumentException>();

#pragma warning disable VO0010 // What a caller without the analyzer may write is what is tested.
        FluentActions.Invoking(() => Spec("a", "a") with { MimeType = default(PdfMediaType) }).Should().Throw<ArgumentException>().WithParameterName("MimeType");
#pragma warning restore VO0010
        PdfAssociatedFileRelationship.TryCreate(string.Empty, out _).Should().BeFalse();
        PdfAssociatedFileRelationship.TryCreate("A\0", out _).Should().BeFalse();
        PdfAssociatedFileRelationship.SchemaFile.Value.Should().Be("Schema");
    }

    [Fact]
    public void A_page_that_is_no_object_of_its_own_is_refused()
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [<< /Type /Page >>] /Count 1 >>");

        FluentActions.Invoking(() => document.Attachments.Add((PdfPageIndex)0, Spec("a", "a"))).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_catalog_the_trailer_holds_directly_is_refused()
    {
        var builder = Builder("null", Pages, Page, "<< /Type /Filespec /F (a.txt) >>");
        using var document = new PdfReader().Open(
            builder.BuildClassic(rootNumber: 1, trailerEntries: "/Root << /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>"),
            cancellationToken: TestContext.Current.CancellationToken);

        document.Attachments.Should().BeEmpty("no edit reaches a catalog the trailer holds directly, so none of its files is listed");
        FluentActions.Invoking(() => document.Attachments.Add(Spec("a", "a"))).Should().Throw<InvalidOperationException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_stream_a_file_is_read_through_reads_forward_only(bool flate)
    {
        var builder = Builder(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (a) /EF << /F 5 0 R >> >>");
        builder.Stream(5, flate ? "/Filter /FlateDecode" : string.Empty, flate ? Compress("hello"u8.ToArray()) : "hello"u8.ToArray());
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        using var stream = document.Attachments.Single().OpenRead();

        (stream.CanRead, stream.CanSeek, stream.CanWrite).Should().Be((true, false, false));
        stream.Read([]).Should().Be(0);
        var buffer = new byte[8];
        stream.Read(buffer, 1, 7).Should().Be(5);
        buffer.AsSpan(1, 5).ToArray().Should().Equal("hello"u8.ToArray());
        stream.Flush();
        FluentActions.Invoking(() => stream.Length).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Position).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Position = 0).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Seek(0, SeekOrigin.Begin)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.SetLength(0)).Should().Throw<NotSupportedException>();
        FluentActions.Invoking(() => stream.Write([1], 0, 1)).Should().Throw<NotSupportedException>();
    }

    [Fact]
    public void Flate_data_cut_short_is_reported_once_however_many_times_it_is_read()
    {
        var truncated = Compress(Enumerable.Range(0, 100_000).Select(i => (byte)(i % 251)).ToArray()).AsSpan(0, 400).ToArray();
        var builder = Builder(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (a) /EF << /F 5 0 R >> >>");
        builder.Stream(5, "/Filter /FlateDecode", truncated);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);

        var first = Read(document.Attachments.Single());
        var second = Read(document.Attachments.Single());

        second.Should().Equal(first);
        document.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.FilterFailed).Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_data_of_a_file_added_read_whole_before_a_save_is_its_encoded_bytes_and_fills_its_parameters(bool compress)
    {
        using var document = Open(Catalog, Pages, Page);
        var added = document.Attachments.Add(new PdfAttachmentSpec("a.txt", () => new MemoryStream("hello"u8.ToArray())) { Compress = compress });
        var data = (PdfReference)added.FileSpecification.GetDictionary(PdfName.Get("EF"))!.GetRaw(PdfName.Get("F"))!;
        var stream = (PdfStream)document.GetObject(data.Id);

        var bytes = stream.Data.GetBytes().ToArray();

        stream.Data.Length.Should().Be(bytes.Length);
        (compress ? Inflate(bytes) : bytes).Should().Equal("hello"u8.ToArray());
        var parameters = stream.Dictionary.GetDictionary(PdfName.Get("Params"))!;
        parameters.GetRaw(PdfName.Size).AsInteger().Should().Be(5);
        parameters.GetRaw(PdfName.Get("CheckSum")).AsString()!.Bytes.ToArray().Should().Equal(MD5.HashData("hello"u8.ToArray()));

        static byte[] Inflate(byte[] encoded)
        {
            using var inflated = new MemoryStream();
            using (var zlib = new ZLibStream(new MemoryStream(encoded), CompressionMode.Decompress))
            {
                zlib.CopyTo(inflated);
            }

            return inflated.ToArray();
        }
    }

    [Fact]
    public void The_collection_enumerates_as_any_sequence_and_through_the_documents_interface()
    {
        using var document = Open(Listing());

        ((IEnumerable)document.Attachments).Cast<PdfAttachment>().Should().Equal(document.Attachments);
        ((IPdfDocument)document).Attachments.Should().BeSameAs(document.Attachments);
    }

    [Fact]
    public void A_relationship_the_caller_gives_is_written_at_every_level()
    {
        using var document = Open(
            Catalog,
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] >>");
        var data = PdfAssociatedFileRelationship.Data;

        var paged = document.Attachments.Add((PdfPageIndex)0, Spec("p.txt", "p") with { Relationship = data });
        var annotated = document.Attachments.Add(new PdfObjectId(4, 0), Spec("a.txt", "a") with { Relationship = data });
        var replaced = document.Attachments.Replace(paged, Spec("r.txt", "r") with { Relationship = PdfAssociatedFileRelationship.Source });

        (paged.Relationship, annotated.Relationship, replaced.Relationship).Should().Be((data, data, PdfAssociatedFileRelationship.Source));
    }

    /// <summary>
    /// A document whose files are held at every level: a tree key and a different <c>/AF</c> entry, a page's <c>/AF</c>, a
    /// file annotation, an annotation's <c>/AF</c>, and a file annotation written directly with its file.
    /// </summary>
    private static string[] Listing() =>
    [
        "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a-key) 4 0 R] >> >> /AF [6 0 R 6 0 R] >>",
        Pages,
        "<< /Type /Page /Parent 2 0 R /AF [8 0 R] /Annots [12 0 R 13 0 R << /Type /Annot /Subtype /FileAttachment /FS << /Type /Filespec /F (direct.txt) /EF << /F 16 0 R >> >> >>] >>",
        "<< /Type /Filespec /F (tree.xml) /EF << /F 5 0 R >> >>",
        Data(string.Empty, "tree"),
        "<< /Type /Filespec /UF (factur-x.xml) /F (factur-x.xml) /AFRelationship /Alternative /EF << /F 7 0 R >> >>",
        Data(string.Empty, "invoice"),
        "<< /Type /Filespec /F (page.txt) /EF << /F 9 0 R >> >>",
        Data(string.Empty, "page"),
        "<< /Type /Filespec /F (pinned.txt) /EF << /F 11 0 R >> >>",
        Data(string.Empty, "pinned"),
        "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 10 10] /FS 10 0 R >>",
        "<< /Type /Annot /Subtype /Text /Rect [0 0 10 10] /AF [14 0 R] >>",
        "<< /Type /Filespec /F (annotated.txt) /EF << /F 15 0 R >> >>",
        Data(string.Empty, "annotated"),
        Data(string.Empty, "direct"),
    ];

    private static PdfAttachmentSpec Spec(string name, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new PdfAttachmentSpec(name, () => new MemoryStream(bytes));
    }

    /// <summary>The numbers the document's change set records as added.</summary>
    private static int[] Added(PdfDocument document) =>
        [.. document.Changes!.Recorded.Where(change => change.Kind == PdfChangeKind.Added).Select(change => change.Id.Number)];

    private static string Data(string entries, string data) => $"<< {entries} /Length {data.Length} >>\nstream\n{data}\nendstream";

    private static byte[] Read(PdfAttachment attachment)
    {
        using var stream = attachment.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Text(PdfAttachment attachment) => Encoding.UTF8.GetString(Read(attachment));

    private static byte[] Compress(byte[] bytes)
    {
        using var output = new MemoryStream();

        using (var compressor = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            compressor.Write(bytes);
        }

        return output.ToArray();
    }

    private static byte[] Inflated(byte[] data, out List<PdfDiagnosticCode> reported)
    {
        var builder = Builder(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R] >> >> >>",
            Pages,
            Page,
            "<< /Type /Filespec /F (a) /EF << /F 5 0 R >> >>");
        builder.Stream(5, "/Filter /FlateDecode", data);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        var bytes = Read(document.Attachments.Single());
        reported = [.. document.Diagnostics.Where(diagnostic => diagnostic.Code.Value.StartsWith("filter.", StringComparison.Ordinal)).Select(diagnostic => diagnostic.Code)];
        return bytes;
    }

    private static bool Same(Stream left, Stream right)
    {
        var a = new byte[65536];
        var b = new byte[65536];

        while (true)
        {
            var read = left.ReadAtLeast(a, a.Length, throwOnEndOfStream: false);

            if (right.ReadAtLeast(b, read, throwOnEndOfStream: false) != read || !a.AsSpan(0, read).SequenceEqual(b.AsSpan(0, read)))
            {
                return false;
            }

            if (read < a.Length)
            {
                return right.Read(b) == 0;
            }
        }
    }

    private static PdfDocument Reopen(PdfDocument document, PdfSaveMode mode, PdfObjectStreamMode objectStreams = PdfObjectStreamMode.Never)
    {
        using var output = new MemoryStream();
        var options = new PdfSaveOptions
        {
            Mode = mode,
            ObjectStreams = objectStreams,
            CrossReference = objectStreams == PdfObjectStreamMode.Generate ? PdfCrossReferenceFormat.Stream : PdfCrossReferenceFormat.Auto,
        };
        _ = document.Save(output, options, cancellationToken: TestContext.Current.CancellationToken);
        return new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
    }

    private static TestPdfBuilder Builder(params string[] bodies)
    {
        var builder = new TestPdfBuilder();

        for (var index = 0; index < bodies.Length; index++)
        {
            builder.WithObject(index + 1, bodies[index]);
        }

        return builder;
    }

    /// <summary>
    /// Opens a document whose catalog's metadata makes <paramref name="claim"/>, written as attributes of its description, in a
    /// packet that parses or not: objects 1 to 3 its catalog, page tree and <paramref name="page"/>, 4 the packet, then
    /// <paramref name="more"/> from 5 on; <paramref name="catalog"/> adds entries to the catalog.
    /// </summary>
    private const string Intent = "/OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]";

    /// <summary>The last annotation of the first page.</summary>
    private static PdfDictionary Pinned(PdfDocument document) => (PdfDictionary)document.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)![^1].Resolve();

    private static string DrawingOf(PdfDocument document) =>
        Encoding.Latin1.GetString(Pinned(document).GetDictionary(PdfName.Get("AP"))!.GetStream(PdfName.Get("N"))!.Decode().Span);

    private static PdfDocument Claiming(string claim, string page = Page, string? fifth = null, string? sixth = null, string catalog = "", bool parses = true, string[]? more = null)
    {
        var packet = $"""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" {claim}/>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """;
        var builder = Builder($"<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R {catalog} >>", Pages, page);
        builder.Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(parses ? packet : packet.Replace("</rdf:RDF>", string.Empty, StringComparison.Ordinal)));
        var number = 5;

        foreach (var body in (string?[])[fifth, sixth, .. more ?? []])
        {
            if (body is not null)
            {
                _ = builder.WithObject(number, body);
            }

            number++;
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
    }

    private static PdfDocument Open(params string[] bodies) =>
        new PdfReader().Open(Builder(bodies).BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>The caller's bytes, read forward only: it does not seek, and refuses to be read once it has ended.</summary>
    private sealed class ForwardOnlyStream(byte[] bytes) : Stream
    {
        private int _position;
        private bool _ended;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            if (_ended)
            {
                throw new InvalidOperationException("The source was read to its end once already.");
            }

            var length = Math.Min(buffer.Length, bytes.Length - _position);
            bytes.AsSpan(_position, length).CopyTo(buffer);
            _position += length;
            _ended = length == 0 && buffer.Length > 0;
            return length;
        }

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary><paramref name="length"/> bytes made as they are read, never held.</summary>
    private sealed class PatternStream(long length) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, length - _position);

            for (var i = 0; i < count; i++)
            {
                var at = _position + i;
                buffer[i] = (byte)((at * 31) ^ (at >> 11));
            }

            _position += count;
            return count;
        }

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>A stream that refuses every write, as a full disk would.</summary>
    private sealed class FailingStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("The disk is full.");

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException(new IOException("The disk is full."));
    }

    /// <summary>A stream that writes into another and neither reads nor seeks.</summary>
    private sealed class WriteOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override void Flush() => inner.Flush();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.WriteAsync(buffer, cancellationToken);
    }
}
