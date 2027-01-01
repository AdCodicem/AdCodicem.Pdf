using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Images;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M07's twelfth slice (#1121): <see cref="PdfUnpacker"/> makes one volume of a portfolio.</summary>
public sealed class UnpackerTests
{
    private static readonly byte[] One = PortfolioFile.Pages(101);
    private static readonly byte[] Two = PortfolioFile.Pages(201, 202);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // ---- The members ----

    [Fact]
    public void Each_pdf_member_is_its_pages_under_a_bookmark_and_the_cover_is_left_out()
    {
        using var document = Open(new PortfolioFile().Stored("one.pdf", One, "/F (one.pdf) /Desc (The first)").Deflated("two.pdf", Two));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(101, 201, 202);
        Shown(written).Should().Equal("0 The first @1", "0 two.pdf @2");
        plan.PageCount.Should().Be(3);
        plan.Members.Select(member => member.Outcome).Should().Equal(new PdfUnpackedPages(1, 0), new PdfUnpackedPages(2, 1));
        plan.Members[0].Member.Should().BeSameAs(document.Portfolio!.Members[0]);
        written.Portfolio.Should().BeNull();
        written.Attachments.Should().BeEmpty();
        Codes(report).Should().Equal(PdfOperationCode.PortfolioCoverDropped);
        report.Entries[0].Message.Should().Contain("1 page of its own");
    }

    [Fact]
    public void Folders_are_bookmarks_that_hold_their_members_and_one_without_a_page_has_none()
    {
        using var document = Open(new PortfolioFile { Collection = "/Folders << /ID 0 /Child 300 0 R >>" }
            .WithObject(300, "<< /ID 1 /Name (Alpha) /Child 301 0 R /Next 302 0 R >>")
            .WithObject(301, "<< /ID 2 /Name (Inner) >>")
            .WithObject(302, "<< /ID 3 /Name (Beta) /Next 303 0 R >>")
            .WithObject(303, "<< /ID 4 /Child 304 0 R >>")
            .WithObject(304, "<< /ID 5 /Name (Below) >>")
            .Stored("<1>one.pdf", One)
            .Stored("<2>two.pdf", Two)
            .Stored("<3>note.txt", "note"u8.ToArray())
            .Stored("<4>unnamed.pdf", PortfolioFile.Pages(401))
            .Stored("<5>below.pdf", PortfolioFile.Pages(501))
            .Stored("<8>lost.pdf", PortfolioFile.Pages(801))
            .Stored("top.pdf", PortfolioFile.Pages(1)));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Shown(written).Should().Equal(
            "0 lost.pdf @1", "0 top.pdf @2", "0 unnamed.pdf @3", "0 Below @4", "1 below.pdf @4", "0 Alpha @5", "1 one.pdf @5", "1 Inner @6", "2 two.pdf @6");
        Codes(report).Should().Contain(PdfOperationCode.PortfolioFolderUnresolved);
        written.Attachments.Should().ContainSingle().Which.Key.Should().Be("note.txt");
    }

    /// <summary>A member is found by its file's name, and by its folders where whole paths are compared; the pages of a nested portfolio among its own members too.</summary>
    [Theory]
    [InlineData(PdfPieceLinkMatching.FileName, "twin.pdf", null)]
    [InlineData(PdfPieceLinkMatching.FileName, "../Beta/two.pdf", 401)]
    [InlineData(PdfPieceLinkMatching.FileName, "sub.pdf", 601)]
    [InlineData(PdfPieceLinkMatching.RelativePath, "twin.pdf", 201)]
    [InlineData(PdfPieceLinkMatching.RelativePath, "../Beta/twin.pdf", 301)]
    [InlineData(PdfPieceLinkMatching.RelativePath, "../Beta/two.pdf", 401)]
    [InlineData(PdfPieceLinkMatching.RelativePath, "two.pdf", null)]
    [InlineData(PdfPieceLinkMatching.RelativePath, "../sub.pdf", 601)]
    [InlineData(PdfPieceLinkMatching.RelativePath, "../sub.pdf/inner.pdf", 701)]
    public void The_links_between_the_members_lead_into_the_volume(PdfPieceLinkMatching matching, string link, int? leads)
    {
        static string Links(string file) => $"/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /GoToR /F ({file}) /D [0 /Fit] >> >>]";
        var nested = new PortfolioFile { Covers = [601], PageEntries = Links("inner.pdf") }.Stored("inner.pdf", PortfolioFile.Pages(701)).Build();
        using var document = Open(new PortfolioFile { Collection = "/Folders << /ID 0 /Child 300 0 R >>", PageEntries = Links("sub.pdf") }
            .WithObject(300, "<< /ID 1 /Name (Alpha) /Next 301 0 R >>")
            .WithObject(301, "<< /ID 2 /Name (Beta) >>")
            .Stored("<1>one.pdf", new PortfolioFile { Covers = [101], Collection = null!, PageEntries = Links(link) }.Build())
            .Stored("<1>twin.pdf", PortfolioFile.Pages(201))
            .Stored("<2>twin.pdf", PortfolioFile.Pages(301))
            .Stored("<2>two.pdf", PortfolioFile.Pages(401))
            .Stored("sub.pdf", nested));

        var (volume, _, plan) = Unpack(document, options => options.KeepCoverPages().AssembleWith(assembly => assembly.LinkPieces(matching)));
        using var _ = plan;
        using var written = volume;

        int? Leads(int width)
        {
            var annotation = written.Pages.Single(page => page.MediaBox.Width == width).Dictionary.Get(PdfName.Get("Annots")).AsArray()![0].AsDictionary()!;
            var action = annotation.Get(PdfName.Get("A")).AsDictionary()!;
            return action.Get(PdfName.Get("D")) is PdfArray { Count: > 0 } array && array[0] is PdfReference page
                ? (int)written.Pages.Single(candidate => candidate.Id == page.Id).MediaBox.Width
                : null;
        }

        Leads(101).Should().Be(leads);
        Leads(900).Should().Be(601);
        Leads(601).Should().Be(701);
    }

    /// <summary>A key names one member, by a folder's number a link's name does not keep: where two have the name, none is chosen.</summary>
    [Theory]
    [InlineData("/T << /R /C /N (<2>b.pdf) >>", "/T << /R /P /T << /R /C /N (<2>b.pdf) >> >>", "link.ambiguous")]
    [InlineData("/T << /R /C /N (<2>only.pdf) >>", "/T << /R /P /T << /R /C /N (<2>only.pdf) >> >>", "link.made-internal")]
    public void A_link_through_the_portfolio_never_leads_to_another_member_of_the_name(string cover, string sibling, string code)
    {
        static string Link(string target) => $"/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /GoToE {target} >> >>]";
        using var document = Open(new PortfolioFile { Collection = "/Folders << /ID 0 /Child 300 0 R >>", PageEntries = Link(cover) }
            .WithObject(300, "<< /ID 1 /Name (Alpha) /Next 301 0 R >>")
            .WithObject(301, "<< /ID 2 /Name (Beta) >>")
            .Stored("<1>one.pdf", new PortfolioFile { Covers = [101], Collection = null!, PageEntries = Link(sibling) }.Build())
            .Stored("<1>b.pdf", PortfolioFile.Pages(201))
            .Stored("b.pdf", PortfolioFile.Pages(301))
            .Stored("<2>b.pdf", PortfolioFile.Pages(401))
            .Stored("<2>only.pdf", PortfolioFile.Pages(501)));

        var (volume, report, plan) = Unpack(document, options => options.KeepCoverPages().AssembleWith(assembly => assembly.LinkPieces(PdfPieceLinkMatching.RelativePath)));
        using var _ = plan;
        using var written = volume;

        LinkCodes(report).Should().Equal(code, code);
    }

    /// <summary>A member no page is made of is still the file a link means: its name leads to no other member that has it.</summary>
    [Theory]
    [InlineData("/S /GoToE /T << /R /P /T << /R /C /N (<2>b.pdf) >> >>", "link.ambiguous")]
    [InlineData("/S /GoToE /T << /R /P /T << /R /C /N (<2>only.pdf) >> >>", "link.unresolved")]
    [InlineData("/S /GoToE /T << /R /P /T << /R /C /N (<2>sub.pdf) >> >>", "link.ambiguous")]
    [InlineData("/S /GoToR /F (../Beta/b.pdf)", "link.unresolved", "link.ambiguous")]
    [InlineData("/S /GoToR /F (../Beta/sub.pdf)", "link.unresolved", "link.ambiguous")]
    [InlineData("/S /GoToR /F (b.pdf)", "link.made-internal", "link.ambiguous")]
    public void A_link_to_a_member_left_out_of_the_pages_never_leads_to_another_of_its_name(string action, string byPath, string? byName = null)
    {
        foreach (var (matching, code) in new[] { (PdfPieceLinkMatching.RelativePath, byPath), (PdfPieceLinkMatching.FileName, byName ?? byPath) })
        {
            var annotation = $"/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << {action} >> >>]";
            using var document = Open(new PortfolioFile { Collection = "/Folders << /ID 0 /Child 300 0 R >>" }
                .WithObject(300, "<< /ID 1 /Name (Alpha) /Next 301 0 R >>")
                .WithObject(301, "<< /ID 2 /Name (Beta) >>")
                .Stored("<1>one.pdf", new PortfolioFile { Covers = [101], Collection = null!, PageEntries = annotation }.Build())
                .Stored("<1>b.pdf", PortfolioFile.Pages(201))
                .Stored("<1>sub.pdf", PortfolioFile.Pages(301))
                .Stored("<2>b.pdf", "%PDF-1.7 cut"u8.ToArray())
                .Stored("<2>only.pdf", "no PDF"u8.ToArray())
                .Stored("<2>sub.pdf", new PortfolioFile().Stored("inner.pdf", PortfolioFile.Pages(401)).Build()));

            var (volume, report, plan) = Unpack(document, options => options.AssembleWith(assembly => assembly.LinkPieces(matching)));
            using var _ = plan;
            using var written = volume;

            LinkCodes(report).Should().Equal([code], matching.ToString());
        }
    }

    /// <summary>A folder is one, whatever its name, a nested portfolio's members are in its file, whatever its title, and a path no system extracts a file under names nothing.</summary>
    [Theory]
    [InlineData("Annexes 12/2026", 1, "link.made-internal")]
    [InlineData("a\\\\b", 1, "link.made-internal")]
    [InlineData("..", 1, "link.made-internal")]
    [InlineData("x", 2_030, "link.made-internal")]
    [InlineData("x", 2_060, "link.unresolved")]
    [InlineData("x", 1, "link.made-internal", 255)]
    [InlineData("x", 1, "link.unresolved", 256)]
    public void A_member_is_found_from_one_nested_deeper_whatever_the_folders_and_the_title(string name, int depth, string code, int width = 0)
    {
        const string annotation = "/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /GoToR /F (../out.pdf) >> >>]";
        var nested = new PortfolioFile().Stored("inner.pdf", new PortfolioFile { Covers = [101], Collection = null!, PageEntries = annotation }.Build()).Build();
        var file = new PortfolioFile { Collection = "/Folders << /ID 0 /Child 3000 0 R >>" };

        for (var i = 1; i <= depth; i++)
        {
            file.WithObject(2999 + i, $"<< /ID {i} /Name ({name.PadRight(width, 'x')}) {(i < depth ? $"/Child {3000 + i} 0 R" : "")} >>");
        }

        using var document = Open(file
            .Stored($"<{depth}>out.pdf", PortfolioFile.Pages(201))
            .Stored($"<{depth}>sub.pdf", nested, "/Desc (Annexes 12/2026)"));

        var (volume, report, plan) = Unpack(document, options => options.AssembleWith(assembly => assembly.LinkPieces(PdfPieceLinkMatching.RelativePath)));
        using var _ = plan;
        using var written = volume;

        LinkCodes(report).Should().Equal(code);
    }

    /// <summary>1,363 folders of two letters and a name of seven are a path of 4,096 characters, the longest a system opens a file by.</summary>
    [Theory]
    [InlineData("two.pdf", "link.made-internal")]
    [InlineData("two2.pdf", "link.unresolved")]
    public void A_member_is_found_by_the_longest_path_a_system_opens(string target, string code)
    {
        const int Depth = 1_363;
        var file = new PortfolioFile { Collection = "/Folders << /ID 0 /Child 3000 0 R >>" };

        for (var i = 1; i <= Depth; i++)
        {
            file.WithObject(2999 + i, $"<< /ID {i} /Name (xx) {(i < Depth ? $"/Child {3000 + i} 0 R" : "")} >>");
        }

        using var document = Open(file
            .Stored($"<{Depth}>one.pdf", new PortfolioFile { Covers = [101], Collection = null!, PageEntries = $"/Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 9 9] /A << /S /GoToR /F ({target}) >> >>]" }.Build())
            .Stored($"<{Depth}>{target}", PortfolioFile.Pages(201)));

        var (volume, report, plan) = Unpack(document, options => options.AssembleWith(assembly => assembly.LinkPieces(PdfPieceLinkMatching.RelativePath)));
        using var _ = plan;
        using var written = volume;

        LinkCodes(report).Should().Equal(code);
    }

    private static IEnumerable<string> LinkCodes(PdfOperationReport report) => Codes(report).Select(code => code.Value).Where(code => code.StartsWith("link.", StringComparison.Ordinal));

    [Fact]
    public void A_member_that_is_no_pdf_stays_attached_with_its_bytes_and_without_its_values()
    {
        var picture = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3 };
        using var document = Open(new PortfolioFile { Collection = "/Schema << /T << /Subtype /S >> >>" }
            .Stored("one.pdf", One)
            .Deflated("note.txt", "a note"u8.ToArray(), "/F (note.txt) /CI << /T (secret) >>")
            .Stored("picture.jpg", picture, "/AFRelationship /Source"));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        written.Attachments.Select(attachment => (attachment.Key, attachment.Relationship, attachment.IsAssociated)).Should().BeEquivalentTo(
            [("note.txt", PdfAssociatedFileRelationship.Unspecified, true), ("picture.jpg", PdfAssociatedFileRelationship.Source, true)]);
        Bytes(written, "note.txt").Should().Equal("a note"u8.ToArray());
        Bytes(written, "picture.jpg").Should().Equal(picture);
        written.Attachments.Should().OnlyContain(attachment => !attachment.FileSpecification.ContainsKey(Objects.PdfName.Get("CI")));
        plan.Members.Select(member => member.Outcome).Should().BeEquivalentTo<PdfUnpackOutcome>(
            [new PdfUnpackedPages(1, 0), new PdfKeptAttachment(PdfKeptAttachmentReason.NotPdf), new PdfKeptAttachment(PdfKeptAttachmentReason.Image)],
            options => options.PreferringRuntimeMemberTypes());
        Codes(report).Count(code => code == PdfOperationCode.PortfolioMemberAttached).Should().Be(2);
    }

    [Fact]
    public void Two_files_of_one_name_kept_from_two_portfolios_are_both_attached()
    {
        var nested = new PortfolioFile().Stored("note.txt", "inner"u8.ToArray()).Stored("one.pdf", One).Build();
        using var document = Open(new PortfolioFile().Stored("note.txt", "outer"u8.ToArray()).Stored("z.pdf", nested));

        var (volume, _, plan) = Unpack(document);
        using var _1 = plan;
        using var written = volume;

        written.Attachments.Should().HaveCount(2);
        written.Attachments.Select(attachment => Encoding.ASCII.GetString(Read(attachment))).Should().BeEquivalentTo("outer", "inner");
        written.Attachments.Select(attachment => attachment.Key).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData("not a pdf at all", "broken.pdf", "")]
    [InlineData("not a pdf at all", "broken", "/Subtype /application#2Fpdf")]
    [InlineData("%PDF-1.7 with nothing in it", "broken", "")]
    [InlineData("", "empty.pdf", "")]
    public void A_pdf_that_cannot_be_read_stays_attached_and_is_reported(string data, string key, string stream)
    {
        using var document = Open(new PortfolioFile().Stored(key, Encoding.ASCII.GetBytes(data), stream: stream).Stored("zone.pdf", One));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(101);
        plan.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Unreadable));
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PortfolioMemberUnreadable).Which.Message.Should().Contain($"\"{key}\"");
        Bytes(written, key).Should().Equal(Encoding.ASCII.GetBytes(data));
    }

    [Theory]
    [InlineData("MIAGCSqGSIb3DQEHAqCAMIACAQExADCABgkqhkiG9w0BBwGg", "contract.pdf.p7m")]
    [InlineData("MIIQAAYJKoZIhvcNAQcCoIIP8TCCD+0CAQExDTALBglghkgB", "contract.pdf")]
    [InlineData("UEsDBAoAAAAAAAAAIQAAAAAAAAAAAAAAAAAFAAAAYS5wZGY=", "pieces.zip")]
    [InlineData("UEsDBAoAAAAAAAAAIQAAAAAAAAAAAAAAAAAFAAAAYS5wZGY=", "pieces.pdf")]
    [InlineData("0M8R4KGxGuEAAAAAAAAAAAAAAAAAAAAA", "mail.pdf")]
    [InlineData("RnJvbTogYQpUbzogYgoK", "mail.eml")]
    public void A_file_that_holds_a_pdf_is_not_taken_for_it(string start, string key)
    {
        byte[] holder = [.. Convert.FromBase64String(start), .. Two, .. "the rest"u8];
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Stored(key, holder));

        var (volume, _, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(101);
        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.NotPdf));
        Bytes(written, key).Should().Equal(holder);
    }

    [Theory]
    [InlineData("\r\n ", "a.bin", true)]
    [InlineData("\u00EF\u00BB\u00BF", "a.bin", true)]
    [InlineData("junk\n", "a.pdf", true)]
    [InlineData("junk\n", "a.bin", false)]
    public void A_pdf_behind_other_bytes_is_one_where_they_are_white_space_or_its_name_says_so(string before, string key, bool isPdf)
    {
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Stored(key, [.. Encoding.Latin1.GetBytes(before), .. Two]));
        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);

        plan.PageCount.Should().Be(isPdf ? 3 : 1);
    }

    [Fact]
    public void A_member_without_an_embedded_file_is_reported_and_kept_as_the_portfolio_has_it()
    {
        using var document = Open(new PortfolioFile { Collection = "/Schema << >>" }
            .Stored("one.pdf", One)
            .WithObject(22, "<< /Type /Filespec /F (gone.pdf) /Desc (Gone) >>")
            .Same("gone.pdf", 5));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        plan.Members.Select(member => member.Outcome).Should().Contain(new PdfKeptAttachment(PdfKeptAttachmentReason.Unreadable));
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PortfolioMemberUnreadable).Which.Message.Should().Contain("no embedded file");
        written.Attachments.Should().ContainSingle().Which.HasContent.Should().BeFalse();
    }

    [Fact]
    public void An_encrypted_member_stays_attached_and_is_reported()
    {
        var encrypted = Encrypted();
        using var document = Open(new PortfolioFile().Deflated("closed.pdf", encrypted).Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        plan.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Encrypted));
        Codes(report).Should().Contain(PdfOperationCode.PortfolioMemberEncrypted);
        Bytes(written, "closed.pdf").Should().Equal(encrypted);
    }

    [Theory]
    [InlineData("/Filter /FlateDecode", 20, false)]
    [InlineData("/Filter [/FlateDecode] /DecodeParms [null]", 20, false)]
    [InlineData("/Filter [/ASCIIHexDecode /FlateDecode]", 20, false)]
    [InlineData("/Filter [/ASCIIHexDecode /FlateDecode]", 0, true)]
    [InlineData("/Filter /Unknown", 0, false)]
    public void A_compressed_member_that_does_not_decode_whole_stays_attached(string filter, int cut, bool whole)
    {
        var deflated = PortfolioFile.Deflate(Two)[..^cut];
        var data = filter.Contains("Hex", StringComparison.Ordinal) ? Encoding.ASCII.GetBytes(Convert.ToHexString(deflated) + ">") : filter.Contains("Unknown", StringComparison.Ordinal) ? Two : deflated;
        using var document = Open(new PortfolioFile().Stored("cut.pdf", data, stream: filter).Stored("one.pdf", One));

        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);

        plan.Members[0].Outcome.Should().Be(whole ? new PdfUnpackedPages(2, 0) : new PdfKeptAttachment(PdfKeptAttachmentReason.Unreadable));
        plan.PageCount.Should().Be(whole ? 3 : 1);
        var report = new PdfUnpacker().Write(plan, Stream.Null, cancellationToken: Token);
        report.Entries.Where(entry => entry.Code == PdfOperationCode.PortfolioMemberUnreadable).Select(entry => entry.Message)
            .Should().Equal(whole ? [] : ["The member \"cut.pdf\" does not decode whole: it stays attached to the volume."]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_empty_file_stays_attached_as_what_it_is_however_it_is_stored(bool deflated)
    {
        var file = new PortfolioFile().Stored("one.pdf", One);
        using var document = Open(deflated ? file.Deflated("empty.txt", []) : file.Stored("empty.txt", []));
        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);

        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.NotPdf));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_portfolio_without_a_page_of_its_own_is_unpacked_whether_or_not_its_pages_are_asked_for(bool cover)
    {
        using var document = Open(new PortfolioFile { Covers = [] }.Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document, options => { if (cover) { options.KeepCoverPages(); } });
        plan.Dispose();
        using var written = volume;

        Widths(written).Should().Equal(101);
        report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("FFD8FFE0")]
    [InlineData("89504E470D0A1A0A")]
    [InlineData("49492A0008000000")]
    [InlineData("4D4D002A00000008")]
    [InlineData("0000000C6A5020200D0A870A")]
    [InlineData("FF4FFF51")]
    public void An_image_is_told_by_its_first_bytes_and_stays_attached(string start)
    {
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Stored("scan.pdf", Convert.FromHexString(start)));
        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);

        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Image));
    }

    [Fact]
    public void A_member_without_a_name_is_titled_by_its_place_and_a_long_name_is_cut_in_a_message()
    {
        using var document = Open(new PortfolioFile().Stored("", One).Stored("n", "text"u8.ToArray(), $"/F (n) /UF <FEFF{string.Concat(Enumerable.Repeat("0061", 199))}D83DDE00>"));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        plan.Members[0].Title.Should().Be("1");
        Shown(written).Should().Equal("0 1 @1");
        report.Entries.Single(entry => entry.Code == PdfOperationCode.PortfolioMemberAttached).Message
            .Should().Be($"The member \"{new string('a', 199)}…\" is no PDF: it stays attached to the volume.");
    }

    [Fact]
    public void Two_members_that_share_a_file_no_page_can_be_copied_from_are_each_reported()
    {
        using var document = Open(new PortfolioFile().Stored("a.pdf", "%PDF-1.7 nothing"u8.ToArray()).Same("b.pdf", 0).Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        using var written = volume;

        report.Entries.Count(entry => entry.Code == PdfOperationCode.PortfolioMemberUnreadable).Should().Be(2);
        written.Attachments.Select(attachment => attachment.Key).Should().Equal("a.pdf", "b.pdf");
    }

    [Theory]
    [InlineData("/Count 1 /Kids [1000 0 R ]", "/Count 0 /Kids []", "gives no page: its document has none: it stays attached")]
    [InlineData("/Count 1 /Kids [1000 0 R ]", "/Count 2 /Kids [1000 0 R 1000 0 R]", "gives no page: its page tree lists one page twice: it stays attached")]
    public void A_member_no_page_can_be_copied_from_is_reported_in_words_of_its_own(string pages, string others, string said)
    {
        var member = Encoding.Latin1.GetString(One);
        member.Should().Contain(pages);
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Stored("bad.pdf", Encoding.Latin1.GetBytes(member.Replace(pages, others, StringComparison.Ordinal))));

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        volume.Dispose();

        report.Entries.Single(entry => entry.Code == PdfOperationCode.PortfolioMemberUnreadable).Message.Should().Contain($"\"bad.pdf\" {said}").And.NotContain("Part ").And.NotContain("(Parameter");
    }

    [Theory]
    [InlineData(true, true, "801,802,101")]
    [InlineData(false, true, "101")]
    [InlineData(true, false, "801,802")]
    [InlineData(false, false, "801,802")]
    public void A_portfolio_whose_tree_lists_one_of_its_own_pages_again_keeps_it_once(bool keep, bool gives, string widths)
    {
        var file = Repeating();
        using var document = Open(gives ? file.Stored("one.pdf", One) : file);

        var (volume, report, plan) = Unpack(document, options => _ = keep ? options.KeepCoverPages() : options);
        plan.Dispose();
        using var written = volume;

        string.Join(',', Widths(written)).Should().Be(widths);
        report.Entries.Where(entry => entry.Code == PdfOperationCode.PageRepeated).Select(entry => entry.Message)
            .Should().Equal(widths == "101" ? [] : ["The page tree of the portfolio lists again 2 pages of its own: each is kept once, where it comes first."]);
        report.Contains(PdfOperationCode.PortfolioCoverDropped).Should().Be(widths == "101");
        report.Contains(PdfOperationCode.PortfolioCoverKept).Should().Be(!keep && !gives);
    }

    [Fact]
    public void A_nested_portfolio_whose_tree_lists_one_of_its_own_pages_again_keeps_it_once_and_its_files()
    {
        using var document = Open(new PortfolioFile().Stored("nested.pdf", Repeating().Stored("note.txt", "note"u8.ToArray()).Build()).Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        using var written = volume;

        Widths(written).Should().Equal(801, 802, 101);
        Bytes(written, "note.txt").Should().Equal("note"u8.ToArray());
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PageRepeated)
            .Which.Message.Should().Be("The page tree of the portfolio \"nested.pdf\" lists again 2 pages of its own: each is kept once, where it comes first.");
    }

    [Fact]
    public void A_portfolio_s_own_pages_written_in_the_tree_itself_repeat_none()
    {
        using var document = Open(new PortfolioFile { Catalog = "/Pages 3 0 R" }.WithObject(3, "<< /Type /Pages /Count 2 /Kids [<< /Type /Page /Parent 3 0 R /MediaBox [0 0 801 100] >> << /Type /Page /Parent 3 0 R /MediaBox [0 0 802 100] >>] >>"));

        var (volume, report, plan) = Unpack(document, options => options.KeepCoverPages());
        plan.Dispose();
        using var written = volume;

        Widths(written).Should().Equal(801, 802);
        report.Contains(PdfOperationCode.PageRepeated).Should().BeFalse();
    }

    /// <summary>A portfolio whose tree lists its two pages, then each again.</summary>
    private static PortfolioFile Repeating() => new PortfolioFile { Covers = [801, 802], Catalog = "/Pages 3 0 R" }
        .WithObject(3, "<< /Type /Pages /Count 4 /Kids [1000 0 R 1001 0 R 1000 0 R 1001 0 R] >>");

    [Fact]
    public void A_nested_portfolio_whose_own_pages_a_limit_cuts_leaves_them_out_and_keeps_its_files()
    {
        // The save's walk may decode an object stream again as much as its own first decodings weighed. The search for the
        // signatures decodes the three first; reading the member's filter then holds the largest, which the cover's search has
        // not to decode first, so that it may decode less again than it needs.
        const int large = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var at = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [(note.txt) 4 0 R] >> >> /AcroForm << /Fields [11 0 R 12 0 R 13 0 R 14 0 R 15 0 R 16 0 R] >> >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>"),
            [3] = file.Object(3, $"<< /Type /Page /Parent 2 0 R /Annots [{string.Join(' ', Enumerable.Range(100, 100).Select(static number => $"{number} 0 R"))}] >>"),
            [4] = file.Object(4, "<< /Type /Filespec /F (note.txt) /EF << /F 5 0 R >> >>"),
            [5] = file.Object(5, "<< /Type /EmbeddedFile /Length 9 /Filter 17 0 R >>\nstream\n6E6F7465>\nendstream"),
        };

        // Enough annotations to let go of what the reader's cache holds.
        for (var number = 100; number < 200; number++)
        {
            at[number] = file.Object(number, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
        }

        at[21] = file.PaddedObjectStream(21, [(11, "<< /FT /Tx /T (a) >>"), (17, "/ASCIIHexDecode")], 30 * 1024 * 1024);
        at[22] = file.PaddedObjectStream(22, [(12, "<< /FT /Tx /T (b) >>"), (14, "<< /FT /Tx /T (d) >>"), (16, "<< /FT /Tx /T (f) >>")], large);
        at[23] = file.PaddedObjectStream(23, [(13, "<< /FT /Tx /T (c) >>"), (15, "<< /FT /Tx /T (e) >>")], large);
        file.CompressedCrossReferenceStream(
            200,
            201,
            number => number switch
            {
                11 => (2, 21, 0),
                17 => (2, 21, 1),
                12 or 14 or 16 => (2, 22, (number - 12) / 2),
                13 or 15 => (2, 23, (number - 13) / 2),
                _ => at.TryGetValue(number, out var offset) ? (1, (int)offset, 0) : (0, 0, 0),
            },
            "/Root 1 0 R");
        using var document = Open(new PortfolioFile().Stored("nested.pdf", file.Bytes.ToArray()).Stored("one.pdf", One));

        using var plan = new PdfUnpacker(options => options.AssembleWith(assembly => assembly.ReadWith(reader =>
            reader.CacheObjects(0).Limit(limits => limits.CapObjectStreamDecodePasses(1))))).Analyze(document, cancellationToken: Token);

        plan.PageCount.Should().Be(1, "the other member gives its page");
        (plan.Members[0].Outcome is PdfUnpackedPortfolio).Should().BeTrue("its member is unpacked, whatever becomes of its own pages");
        ((PdfUnpackPlan)plan).Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PortfolioCoverDropped
            && entry.Message.StartsWith("The pages of the portfolio \"nested.pdf\" cannot be copied, and are left out: ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_member_whose_end_a_guard_hides_stays_attached()
    {
        var large = new byte[100_000];
        new Random(1).NextBytes(large);
        byte[] data = [.. "%PDF-1.7\nendstream "u8, .. large];
        var file = Encoding.Latin1.GetString(new PortfolioFile().Stored("one.pdf", One).Stored("large.pdf", data).WithObject(70, new string(' ', 1000) + data.Length).Build())
            .Replace($"/Length {data.Length}", "/Length 70 0 R", StringComparison.Ordinal);
        using var document = new PdfReader(options => options.Limit(limits => limits.CapObjectLength(500))).Open(Encoding.Latin1.GetBytes(file));
        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);

        new PdfUnpacker().Write(plan, Stream.Null, cancellationToken: Token).Entries.Select(entry => entry.Message).Should().Contain("The member \"large.pdf\" ends past a guard the portfolio was opened under, which its diagnostics name: it stays attached to the volume.");
        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
    }

    [Fact]
    public void A_file_associated_with_a_portfolio_whose_pages_are_kept_is_attached_once()
    {
        var file = new PortfolioFile { Covers = [901], Catalog = "/AF [700 0 R]" }
            .Stored("one.pdf", One)
            .WithObject(700, "<< /Type /Filespec /F (note.txt) /EF << /F 701 0 R >> >>")
            .WithObject(701, "<< /Type /EmbeddedFile /Length 4 >>\nstream\nnote\nendstream");
        using var document = Open(file);

        var (volume, _, plan) = Unpack(document, options => options.KeepCoverPages());
        plan.Dispose();
        using var written = volume;

        written.Attachments.Should().ContainSingle().Which.FileName.Should().Be("note.txt");
    }

    [Fact]
    public void A_limit_the_unpacker_s_reader_throws_on_ends_the_analysis()
    {
        var nested = new PortfolioFile { Collection = "/Schema << /T << /Subtype /S /N (Title) >> >>" }.Stored("one.pdf", One).Build();
        using var document = Open(new PortfolioFile().Stored("nested.pdf", nested));

        new PdfUnpacker(options => options.AssembleWith(assembly => assembly.ReadWith(reader => reader.ThrowOnLimit().Limit(limits => limits.CapPortfolioLength(10)))))
            .Invoking(unpacker => unpacker.Analyze(document, cancellationToken: Token))
            .Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxPortfolioLength));
    }

    [Fact]
    public void The_files_nested_portfolios_list_are_bounded_over_all_of_them()
    {
        // Three members name one portfolio, which lists four files: what each lists is held, and once the index, whose 1,002 entries count for one.
        var nested = new PortfolioFile().Stored("a.pdf", One).Stored("b.txt", "text"u8.ToArray()).Same("c.txt", 1).Same("d.txt", 1).Build();
        using var document = Open(new PortfolioFile().Deflated("n1.pdf", nested).Same("n2.pdf", 0).Same("n3.pdf", 0).Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document, options => options.CapMembers(9));
        using var _ = plan;
        using var written = volume;

        plan.Members.Select(member => member.Outcome is PdfUnpackedPortfolio).Should().Equal(true, true, false, false);
        plan.Members[2].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
        Bytes(written, "n3.pdf").Should().Equal(nested);
        report.Entries.Single(entry => entry.Code == PdfOperationCode.LimitPortfolioMembers).Message.Should().Contain("MaxMembers");
    }

    [Fact]
    public void A_portfolio_that_lists_more_than_the_bound_is_kept_and_leaves_nothing_in_the_scratch_storage()
    {
        var nested = new PortfolioFile().Stored("a.txt", "text"u8.ToArray()).Same("b.txt", 0).Same("c.txt", 0).Build();
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Deflated("n1.pdf", nested).Same("n2.pdf", 1));
        var scratch = new Scratch();

        using var plan = new PdfUnpacker(options => options.CapMembers(2).SpillInto(scratch.Open)).Analyze(document, cancellationToken: Token);

        plan.Members.Skip(1).Select(member => member.Outcome).Should().AllBeEquivalentTo(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
        scratch.Streams.Single().Length.Should().Be(0);
    }

    [Theory]
    [InlineData(PdfCoverPagePolicy.Drop, false)]
    [InlineData(PdfCoverPagePolicy.Keep, true)]
    public void The_own_pages_of_a_nested_portfolio_named_again_count_each_time(PdfCoverPagePolicy covers, bool withMember)
    {
        var nested = new PortfolioFile { Covers = [1, 2, 3, 4, 5] };
        var file = withMember ? nested.Stored("a.pdf", One) : nested;
        using var document = Open(new PortfolioFile().Deflated("n1.pdf", file.Build()).Same("n2.pdf", 0).Same("n3.pdf", 0));

        using var plan = new PdfUnpacker(options => (covers == PdfCoverPagePolicy.Keep ? options.KeepCoverPages() : options.DropCoverPages()).CapMembers(8))
            .Analyze(document, cancellationToken: Token);

        plan.Members.Select(member => member.Outcome is PdfUnpackedPortfolio).Should().Equal(true, true, false);
        plan.Members[2].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
    }

    [Fact]
    public void A_portfolio_two_members_name_is_opened_once_and_gives_its_pages_and_its_diagnostics_as_one()
    {
        // Its own pages are kept each time, and one of its members is damaged: read twice, it would be reported twice.
        var nested = new PortfolioFile { Covers = [7] }.Stored("bad.pdf", "%PDF-1.7"u8.ToArray(), stream: "/Filter /FlateDecode").Build();
        using var document = Open(new PortfolioFile().Deflated("n1.pdf", nested).Same("n2.pdf", 0));
        using var alone = Open(new PortfolioFile().Deflated("n1.pdf", nested));

        var (volume, report, plan) = Unpack(document);
        var (single, one, other) = Unpack(alone);
        using var _ = plan;
        using var __ = other;
        using var written = volume;
        using var writtenAlone = single;

        written.Pages.Select(page => page.MediaBox.Width).Should().Equal(7, 7);
        report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Code).Should().Equal(one.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Code));
    }

    [Fact]
    public void What_the_catalog_of_a_file_two_members_name_lists_is_carried_once()
    {
        var member = new PortfolioFile
        {
            Collection = null!,
            Catalog = "/Names << /EmbeddedFiles << /Names [(own.txt) 700 0 R] >> /JavaScript << /Names [(s) << /S /JavaScript /JS (1) >>] >> >> /AF [700 0 R] /OutputIntents [<< /S /GTS_PDFX /OutputConditionIdentifier (A) >>]",
        }.WithObject(700, "<< /Type /Filespec /F (own.txt) >>").Build();
        using var document = Open(new PortfolioFile().Deflated("a.pdf", member).Same("b.pdf", 0));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        written.Pages.Count.Should().Be(2);
        written.Attachments.Select(attachment => attachment.Key).Should().Equal("own.txt");
        written.Catalog.GetArray(PdfName.Get("AF"))!.Count.Should().Be(1);
        written.Catalog.GetArray(PdfName.Get("OutputIntents"))!.Count.Should().Be(1);
        written.Catalog.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Get("JavaScript"))!.GetArray(PdfName.Names)!.Count.Should().Be(2);
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ActiveContentCarried);
        report.Entries.Should().NotContain(entry => entry.Message.Contains("associated files", StringComparison.Ordinal), "one file has them");
    }

    [Fact]
    public void An_output_intent_left_out_is_reported_once_where_its_file_is_named_twice()
    {
        static byte[] With(string identifier) =>
            new PortfolioFile { Collection = null!, Catalog = $"/OutputIntents [<< /S /GTS_PDFX /OutputConditionIdentifier ({identifier}) >>]" }.Build();

        using var document = Open(new PortfolioFile().Stored("1.pdf", With("X")).Stored("2.pdf", With("A")).Same("3.pdf", 1));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutputIntentConflict);
    }

    [Fact]
    public void A_nested_portfolio_past_the_bound_is_kept_for_that_reason_each_time_it_is_named()
    {
        var nested = new PortfolioFile().Stored("a.txt", "text"u8.ToArray()).Same("b.txt", 0).Same("c.txt", 0).Same("d.txt", 0).Same("e.txt", 0).Build();
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Deflated("a.pdf", nested).Same("b.pdf", 1).Same("c.pdf", 1));

        var (volume, report, plan) = Unpack(document, options => options.CapMembers(5));
        using var _ = plan;
        using var written = volume;

        plan.Members.Skip(1).Select(member => member.Outcome).Should().HaveCount(3).And.AllBeEquivalentTo(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LimitPortfolioMembers);
    }

    [Fact]
    public void A_file_named_again_is_weighed_without_the_limits_the_caller_asked_to_throw_on()
    {
        // Nothing of the pages leads to the object nested past the limit, which the weighing alone reads.
        var deep = new string('[', 40) + new string(']', 40);
        var member = new PortfolioFile { Collection = null!, Covers = [101], Catalog = "/Unknown << /Deep 700 0 R >>" }.WithObject(700, deep).Build();
        var options = new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxNestingDepth = 20 } };
        using var document = new PdfReader(options).Open(new PortfolioFile().Stored("a.pdf", member).Same("b.pdf", 0).Build());

        using var plan = new PdfUnpacker(unpacking => unpacking.AssembleWith(assembly => assembly.ReadWith(reader => reader.ThrowOnLimit().Limit(limits => limits.CapNestingDepth(20))))).Analyze(document, cancellationToken: Token);

        plan.PageCount.Should().Be(2);
    }

    [Theory]
    [InlineData("<< /A 1 /B 2 /C 3 >>", 3)]
    [InlineData("[1 2 3 4]", 4)]
    [InlineData("<< /A 1 /B [1 2] >>", 4)]
    [InlineData("<< /A 701 0 R /B 701 0 R >>", 4)]
    public void What_a_file_holds_is_counted_by_the_entries_of_its_dictionaries_and_arrays(string value, int expected)
    {
        Held(value).Should().Be(Held("null") + expected);

        static long Held(string value)
        {
            using var document = new PdfReader().Open(new PortfolioFile { Collection = null!, Catalog = "/Unknown 700 0 R" }.WithObject(700, value).WithObject(701, "[1 2]").Build());
            var monitor = new OperationMonitor(null, Token);
            return HeldEntries.Count(document, long.MaxValue, ref monitor);
        }
    }

    [Fact]
    public void The_dictionary_of_a_stream_is_counted_and_the_count_stops_past_its_bound_and_where_it_is_canceled()
    {
        var file = new PortfolioFile { Collection = null!, Catalog = "/Unknown 700 0 R" }
            .WithObject(700, $"<< /Length 0 /A [{string.Concat(Enumerable.Repeat("1 ", 1000))}] /B [{string.Concat(Enumerable.Repeat("1 ", 1000))}] >>\nstream\n\nendstream");
        using var document = new PdfReader().Open(file.Build());
        var monitor = new OperationMonitor(null, Token);

        HeldEntries.Count(document, long.MaxValue, ref monitor).Should().BeInRange(2003, 2050);
        HeldEntries.Count(document, 500, ref monitor).Should().Be(501);

        var canceled = new OperationMonitor(null, new CancellationToken(canceled: true));
        var count = () => HeldEntries.Count(document, long.MaxValue, ref canceled);
        count.Should().Throw<OperationCanceledException>();
    }

    // ---- Images ----

    [Fact]
    public void An_image_is_made_a_page_under_its_bookmark_where_it_is_asked_for()
    {
        var jpeg = ImageFiles.Jpeg(300, 150, 3, ImageFiles.Jfif(1, 72, 72));
        var jp2 = ImageFiles.Jp2([ImageFiles.Box("ihdr", 0, 0, 0, 80, 0, 0, 0, 160, 0, 3, 7, 7, 0, 0), ImageFiles.Colors(16)], ImageFiles.Box("jp2c", ImageFiles.Codestream(160, 80, 3)));
        using var document = Open(new PortfolioFile { Covers = [], Collection = "/Folders << /ID 1 /Name (Root) /Child << /ID 2 /Name (Scans) >> >>" }
            .Stored("one.pdf", One).Stored("a.jpg", jpeg, "/Desc (The scan)").Deflated("<2>b.jp2", jp2));

        var (volume, report, plan) = Unpack(document, options => options.MakeImagePages());
        using var _ = plan;
        using var written = volume;

        written.Pages.Count.Should().Be(3);
        written.Pages.ElementAt(1).MediaBox.Width.Should().BeApproximately(300, 0.01);
        Shown(written).Should().Equal("0 one.pdf @1", "0 The scan @2", "0 Scans @3", "1 b.jp2 @3");
        plan.Members.Select(member => member.Outcome).Should().OnlyContain(outcome => outcome is PdfUnpackedPages);
        written.Attachments.Should().BeEmpty();
        report.Entries.Should().OnlyContain(entry => entry.Code.Value.StartsWith("image.", StringComparison.Ordinal));
        report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.ImageResolutionAssumed, "the second states none");
        var data = ((PdfStream)written.Pages.ElementAt(1).Resources!.GetDictionary(PdfName.Get("XObject"))!.Select(entry => entry.Value).Single().Resolved()!).Data;
        data.Length.Should().Be(jpeg.Length, "the page has the image's own data");
    }

    [Theory]
    [InlineData("89504E470D0D0A1A", false, PdfKeptAttachmentReason.Image, "of a format no page is made of")]
    [InlineData("89504E470D0D0A1A", true, PdfKeptAttachmentReason.Image, "of a format no page is made of")]
    [InlineData("49492B0008000000", false, PdfKeptAttachmentReason.Image, "BigTIFF")]
    [InlineData("4D4D002B00080000", true, PdfKeptAttachmentReason.Image, "BigTIFF")]
    [InlineData("4D4D002A00000000", true, PdfKeptAttachmentReason.Unreadable, "cannot become a page")]
    [InlineData("89504E470D0A1A0A", true, PdfKeptAttachmentReason.Unreadable, "cannot become a page")]
    [InlineData("FFD8FFE0", false, PdfKeptAttachmentReason.Unreadable, "cannot become a page")]
    [InlineData("FFD8FFE0", true, PdfKeptAttachmentReason.Unreadable, "cannot become a page")]
    public void An_image_no_page_is_made_of_stays_attached_and_is_reported_for_each_member_that_names_it(string start, bool compressed, PdfKeptAttachmentReason reason, string said)
    {
        var data = Convert.FromHexString(start);
        var file = new PortfolioFile().Stored("one.pdf", One);
        using var document = Open((compressed ? file.Deflated("a.img", data) : file.Stored("a.img", data)).Same("b.img", 1));
        var scratch = new Scratch();

        var (volume, report, plan) = Unpack(document, options => options.MakeImagePages().SpillInto(scratch.Open));
        using var written = volume;

        plan.Members.Skip(1).Select(member => member.Outcome).Should().HaveCount(2).And.AllBeEquivalentTo(new PdfKeptAttachment(reason));
        var expected = reason == PdfKeptAttachmentReason.Image ? PdfOperationCode.PortfolioMemberAttached : PdfOperationCode.PortfolioMemberUnreadable;
        report.Entries.Where(entry => entry.Message.Contains(said, StringComparison.Ordinal)).Should().HaveCount(2).And.OnlyContain(entry => entry.Code == expected);
        Bytes(written, "a.img").Should().Equal(data);
        scratch.Streams.Sum(stream => stream.Length).Should().Be(0, "what gives no page leaves nothing in the storage");
        plan.Dispose();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_frames_of_an_image_are_pages_under_its_one_bookmark_and_one_that_does_not_read_is_reported(bool compressed)
    {
        // Two pages of a fax at 72 dots an inch, and a frame that does not say where its data is.
        var tiff = new TiffFile();
        var data = tiff.Put(new byte[2500]);
        tiff.Directory(Frame(100, data)).Directory(Frame(200, data)).Directory(TiffFile.Shorts(256, 10), TiffFile.Shorts(257, 10), TiffFile.Shorts(262, 0));
        var file = new PortfolioFile { Covers = [] }.Stored("one.pdf", One);
        using var document = Open((compressed ? file.Deflated("fax.tif", tiff.ToArray()) : file.Stored("fax.tif", tiff.ToArray())).Stored("two.pdf", Two));

        var (volume, report, plan) = Unpack(document, options => options.MakeImagePages());
        using var _ = plan;
        using var written = volume;

        plan.PageCount.Should().Be(written.Pages.Count);
        plan.Members[1].Outcome.Should().Be(new PdfUnpackedPages(2, 1));
        written.Pages.Skip(1).Take(2).Select(page => Math.Round(page.MediaBox.Width)).Should().Equal(100, 200);
        Shown(written).Should().Equal("0 one.pdf @1", "0 fax.tif @2", "0 two.pdf @4");
        report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.ImageDataTruncated && entry.Part == 1 && entry.PageIndex == (PdfPageIndex)1);

        static (int, int, long[])[] Frame(int width, int data) =>
        [
            TiffFile.Shorts(256, width), TiffFile.Shorts(257, 100), TiffFile.Shorts(262, 0), TiffFile.Longs(273, data),
            TiffFile.Longs(279, (width + 7) / 8 * 100), TiffFile.Fraction(282, 72), TiffFile.Fraction(283, 72),
        ];
    }

    [Fact]
    public void An_image_cut_in_many_strips_counts_for_what_draws_them_each_time_it_is_named()
    {
        // Rows of one image, each a strip that names the same few bytes: a file of a page that writes hundreds of kilobytes.
        const int Rows = 8000;
        var tiff = new TiffFile();
        var strip = tiff.Put(0, 0, 0, 0);

        // A megabyte that no page has, which takes nothing off.
        _ = tiff.Put(new byte[1 << 20]);
        var image = tiff.Directory(
            TiffFile.Shorts(256, 8), TiffFile.Shorts(257, Rows), TiffFile.Shorts(259, 4), TiffFile.Shorts(262, 0),
            TiffFile.Longs(273, [.. Enumerable.Repeat((long)strip, Rows)]), TiffFile.Shorts(278, 1), TiffFile.Longs(279, [.. Enumerable.Repeat(4L, Rows)])).ToArray();
        var read = ImageDocument.Open(PdfImageSource.FromStream(() => new MemoryStream(image)), PdfImagePageOptions.Default, PdfReaderLimits.Default, Token);
        using var opened = read.Document;
        var weight = (int)(read.Around / 65_536);

        weight.Should().BeGreaterThan(2);
        // Named again, the file counts for its length too.
        var again = weight + (image.Length / 65_536);
        (Pages(weight), Pages(weight + 1), Pages(weight + again), Pages(weight + again + 1)).Should().Be((0, 1, 1, 2));

        int Pages(int members)
        {
            using var document = Open(new PortfolioFile().Stored("a.tif", image).Same("b.tif", 0));
            using var plan = new PdfUnpacker(options => options.MakeImagePages().CapMembers(members)).Analyze(document, cancellationToken: Token);
            return plan.Members.Count(member => member.Outcome is PdfUnpackedPages);
        }
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(5, 2)]
    [InlineData(1, 1)]
    public void An_image_whose_strips_lie_over_one_another_counts_for_what_its_pages_hold(int compression, int order)
    {
        // 65 strips of 64 KiB, each two bytes further in the same data: 4 MiB of pages, of a file of 64 KiB.
        var image = Overlapping(compression, order);

        Reasons(image, 60).Should().Equal(PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.PastLimit);
        Reasons(image, 100).Should().AllSatisfy(reason => reason.Should().BeNull());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void Data_written_again_for_another_palette_counts_for_what_the_pages_hold(int compression)
    {
        // One strip of 64 KiB, whose samples are made anew or copied as they are, named by 65 frames of a palette each.
        var tiff = new TiffFile();
        var data = tiff.Put([0x80, .. new byte[65_535]]);

        for (var i = 0; i < 65; i++)
        {
            _ = tiff.Directory(
                TiffFile.Shorts(256, 256), TiffFile.Shorts(257, 256), TiffFile.Shorts(258, 8), TiffFile.Shorts(259, compression), TiffFile.Shorts(262, 3),
                TiffFile.Longs(273, data), TiffFile.Longs(279, 65_536), TiffFile.Shorts(320, [.. Enumerable.Repeat((i + 1) * 257, 768)]));
        }

        var image = tiff.ToArray();

        Reasons(image, 60).Should().Equal(PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.PastLimit);
        Reasons(image, 80).Should().AllSatisfy(reason => reason.Should().BeNull());
    }

    [Fact]
    public void A_fax_whose_bytes_have_their_bits_in_the_other_order_counts_for_itself_alone()
    {
        var tiff = new TiffFile();
        var data = new byte[3 << 20];
        var image = tiff.Directory(
            TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 8), TiffFile.Shorts(259, 4), TiffFile.Shorts(262, 0), TiffFile.Shorts(266, 2),
            TiffFile.Longs(273, tiff.Put(data)), TiffFile.Longs(279, data.Length)).ToArray();

        Reasons(image, 2).Should().AllSatisfy(reason => reason.Should().BeNull());
    }

    [Fact]
    public void The_frames_of_an_image_count_with_what_is_reported_of_them_from_the_first_time()
    {
        // 320 frames count for ten members, and as many findings for ten more: each frame has two, no resolution and a page
        // too small, and a third for a strip past its size. What draws them counts for one.
        (Least(1), Least(2)).Should().Be((32, 42));

        static int Least(int strips)
        {
            var tiff = new TiffFile();
            var strip = tiff.Put(0, 0, 0, 0);

            for (var i = 0; i < 320; i++)
            {
                _ = tiff.Directory(
                    TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 1), TiffFile.Shorts(259, 4), TiffFile.Shorts(262, 0),
                    TiffFile.Longs(273, [.. Enumerable.Repeat((long)strip, strips)]), TiffFile.Longs(279, [.. Enumerable.Repeat(4L, strips)]));
            }

            var image = tiff.ToArray();
            return Enumerable.Range(1, 50).First(members => Reasons(image, members).First() is null);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_was_read_again_of_an_image_counts_where_no_page_comes_of_it(bool alone)
    {
        // The same strips, 4 MiB of them, of a frame that gives no page: they are no JPEG, or another frame has the file refused.
        var image = alone ? Overlapping(5, 1, TiffFile.Shorts(259, 99)) : Overlapping(7, 1, TiffFile.Shorts(259, 1), TiffFile.Longs(273, 8), TiffFile.Longs(279, 8));

        // Refused, what was read of it counts; a page, what the file's data takes past its length.
        var members = alone ? 6 : 80;

        Reasons(image, 4).Should().Equal(alone ? PdfKeptAttachmentReason.Image : PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.PastLimit);
        Reasons(image, members).Should().Equal(alone ? PdfKeptAttachmentReason.Image : null, null);
    }

    [Fact]
    public void What_was_decoded_of_an_image_refused_for_another_frame_counts()
    {
        // Four MiB of samples decoded to be checked, then a frame PDF cannot hold.
        var tiff = new TiffFile(little: true);
        var samples = PortfolioFile.Deflate(new byte[4 << 20]);
        var image = tiff.Directory(
            TiffFile.Shorts(256, 1024), TiffFile.Shorts(257, 2048), TiffFile.Shorts(258, 16), TiffFile.Shorts(259, 8), TiffFile.Shorts(262, 1),
            TiffFile.Longs(273, tiff.Put(samples)), TiffFile.Longs(279, samples.Length)).Directory(TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 1), TiffFile.Shorts(259, 99)).ToArray();

        Reasons(image, 5).Should().Equal(PdfKeptAttachmentReason.Image, PdfKeptAttachmentReason.PastLimit);
        Reasons(image, 6).Should().Equal(PdfKeptAttachmentReason.Image, null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Samples_that_are_not_compressed_count_for_what_the_save_reads_of_them_and_not_where_it_reads_none(bool refused)
    {
        // Four MiB, the length of the file: none of it is copied as it is.
        var tiff = new TiffFile();
        _ = tiff.Directory(
            TiffFile.Shorts(256, 1024), TiffFile.Shorts(257, 4096), TiffFile.Shorts(258, 8), TiffFile.Shorts(259, 1), TiffFile.Shorts(262, 1),
            TiffFile.Longs(273, tiff.Put(new byte[4 << 20])), TiffFile.Longs(279, 4 << 20));
        var image = (refused ? tiff.Directory(TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 1), TiffFile.Shorts(259, 99)) : tiff).ToArray();

        Reasons(image, 4).Should().Equal(refused ? PdfKeptAttachmentReason.Image : PdfKeptAttachmentReason.PastLimit, refused ? null : PdfKeptAttachmentReason.PastLimit);
        Reasons(image, 6).Should().Equal(refused ? PdfKeptAttachmentReason.Image : null, null);
    }

    [Fact]
    public void The_strips_of_an_image_refused_count_by_their_number()
    {
        // 8,000 strips that name the same bytes: 2 MB, at 256 bytes each.
        var tiff = new TiffFile();
        var strip = tiff.Put(0, 0, 0, 0);
        var image = tiff.Directory(
            TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 8200), TiffFile.Shorts(259, 4), TiffFile.Shorts(262, 0), TiffFile.Longs(273, [.. Enumerable.Repeat((long)strip, 8200)]),
            TiffFile.Shorts(278, 1), TiffFile.Longs(279, [.. Enumerable.Repeat(4L, 8200)])).Directory(TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 1), TiffFile.Shorts(259, 99)).ToArray();

        Reasons(image, 3).Should().Equal(PdfKeptAttachmentReason.Image, PdfKeptAttachmentReason.PastLimit);
        Reasons(image, 4).Should().Equal(PdfKeptAttachmentReason.Image, null);
    }

    [Fact]
    public void The_strips_of_a_frame_that_gives_no_page_count_where_another_gives_one()
    {
        // 16,400 strips that lie nowhere: 4 MB, at 256 bytes each.
        var tiff = new TiffFile();
        var strip = tiff.Put(0, 0, 0, 0);
        var image = tiff.Directory(
            TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 1), TiffFile.Shorts(259, 4), TiffFile.Shorts(262, 0), TiffFile.Longs(273, strip), TiffFile.Longs(279, 4)).Directory(
            TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 16_400), TiffFile.Shorts(259, 4), TiffFile.Shorts(262, 0), TiffFile.Longs(273, new long[16_400]),
            TiffFile.Shorts(278, 1), TiffFile.Longs(279, [.. Enumerable.Repeat(4L, 16_400)])).ToArray();

        Reasons(image, 5).Should().Equal(null, PdfKeptAttachmentReason.PastLimit);
        Reasons(image, 6).Should().AllSatisfy(reason => reason.Should().BeNull());
    }

    /// <summary>A TIFF of a frame of 65 strips of 64 KiB that lie over one another, and of one more of <paramref name="second"/> where given.</summary>
    private static byte[] Overlapping(int compression, int order, params (int Tag, int Type, long[] Values)[] second)
    {
        var tiff = new TiffFile();
        var data = tiff.Put([0x80, .. new byte[65_535]]);
        _ = tiff.Directory(
            TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 65), TiffFile.Shorts(258, 8), TiffFile.Shorts(259, compression), TiffFile.Shorts(262, 1), TiffFile.Shorts(266, order),
            TiffFile.Longs(273, [.. Enumerable.Range(0, 65).Select(i => (long)data + (i * 2))]), TiffFile.Shorts(278, 1),
            TiffFile.Longs(279, [.. Enumerable.Range(0, 65).Select(i => 65_536L - (i * 2))]));

        return second.Length == 0 ? tiff.ToArray()
            : tiff.Directory([TiffFile.Shorts(256, 8), TiffFile.Shorts(257, 1), TiffFile.Shorts(258, 8), TiffFile.Shorts(262, 1), .. second]).ToArray();
    }

    private static IEnumerable<PdfKeptAttachmentReason?> Reasons(byte[] image, int members)
    {
        using var document = Open(new PortfolioFile().Stored("a.tif", image).Stored("b.pdf", One));
        using var plan = new PdfUnpacker(options => options.MakeImagePages().CapMembers(members)).Analyze(document, cancellationToken: Token);
        return [.. plan.Members.Select(member => (member.Outcome as PdfKeptAttachment)?.Reason)];
    }

    [Fact]
    public void An_image_that_uses_what_PDF_cannot_hold_stays_attached_as_an_image()
    {
        var twelve = ImageFiles.JpegOf(ImageFiles.Frame(10, 10, 3, marker: 0xC1, bits: 12));
        using var document = Open(new PortfolioFile { Covers = [] }.Stored("one.pdf", One).Stored("a.jpg", twelve));

        var (volume, report, plan) = Unpack(document, options => options.MakeImagePages());
        using var _ = plan;
        using var written = volume;

        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Image));
        report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.PortfolioMemberAttached);
        Bytes(written, "a.jpg").Should().Equal(twelve);
    }

    [Fact]
    public void An_image_whose_samples_or_profile_are_decoded_counts_for_them_each_time_it_is_named()
    {
        // Four MiB of colors and opacities, which a few kilobytes of data hold; and a profile of two.
        var blended = PngFiles.File(1024, 1024, 8, 6, new byte[4 << 20]);
        var profile = ImageFiles.Icc("RGB", length: 2 << 20);
        var profiled = PngFiles.File(2, 2, 8, 2, new byte[12], false, PngFiles.Chunk("iCCP", [.. "p\0\0"u8, .. PortfolioFile.Deflate(profile)]));

        // Four MiB of samples of 16 bits, their least significant byte first, which the save decodes.
        var tiff = new TiffFile(little: true);
        var samples = PortfolioFile.Deflate(new byte[4 << 20]);
        var wide = tiff.Directory(
            TiffFile.Shorts(256, 1024), TiffFile.Shorts(257, 2048), TiffFile.Shorts(258, 16), TiffFile.Shorts(259, 8), TiffFile.Shorts(262, 1),
            TiffFile.Longs(273, tiff.Put(samples)), TiffFile.Longs(279, samples.Length)).ToArray();

        Unpacked(blended, 4).Should().Be((0, 2), "it is refused once it is open, and at once from then on");
        Unpacked(blended, 5).Should().Be((1, 1));
        Unpacked(blended, 9).Should().Be((1, 1));
        Unpacked(blended, 10).Should().Be((2, 0));
        Unpacked(wide, 4).Should().Be((0, 2));
        Unpacked(wide, 5).Should().Be((1, 1));
        Unpacked(wide, 9).Should().Be((1, 1));
        Unpacked(wide, 10).Should().Be((2, 0));
        Unpacked(profiled, 2).Should().Be((0, 2));
        Unpacked(profiled, 3).Should().Be((1, 1));

        static (int Pages, int PastLimit) Unpacked(byte[] image, int members)
        {
            var scratch = new Scratch();
            using var document = Open(new PortfolioFile().Deflated("a.png", image).Same("b.png", 0));
            using var plan = new PdfUnpacker(options => options.MakeImagePages().CapMembers(members).SpillInto(scratch.Open)).Analyze(document, cancellationToken: Token);
            var past = plan.Members.Count(member => member.Outcome is PdfKeptAttachment { Reason: PdfKeptAttachmentReason.PastLimit });
            (scratch.Streams.Single().Length == 0).Should().Be(past == 2, "what gives no page leaves nothing in the storage");
            return (plan.Members.Count(member => member.Outcome is PdfUnpackedPages), past);
        }
    }

    [Fact]
    public void An_image_refused_for_what_it_decodes_to_counts_for_it_all_the_same()
    {
        var blended = PngFiles.File(1024, 1024, 8, 6, new byte[4 << 20]);
        var profiled = PngFiles.File(2, 2, 8, 2, new byte[12], false, PngFiles.Chunk("iCCP", [.. "p\0\0"u8, .. PortfolioFile.Deflate(ImageFiles.Icc("RGB", length: 5 << 20))]));

        // Refused from its header, before anything of it is decoded.
        var large = PngFiles.Of(PngFiles.Header(1025, 1024, 8, 6), PngFiles.Chunk("IDAT", PortfolioFile.Deflate(new byte[4])));
        Outcomes(large, 2, 4).Should().Equal(PdfKeptAttachmentReason.PastLimit, null);

        // Four more than itself, each: the bound of four, then the guard of four MiB the profile was decoded up to.
        Outcomes(blended, 4, 8).Should().Equal(PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.PastLimit);
        Outcomes(profiled, 5, 4).Should().Equal(PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.PastLimit);
        Outcomes(profiled, 6, 4).Should().Equal(PdfKeptAttachmentReason.PastLimit, null);

        // Refused for its profile, read last: the samples count beside it where they were decoded, and not where they are kept as they are.
        var heavy = PngFiles.Chunk("iCCP", [.. "p\0\0"u8, .. PortfolioFile.Deflate(ImageFiles.Icc("RGB", length: 9 << 20))]);
        Outcomes(PngFiles.File(1024, 1024, 8, 6, new byte[4 << 20], false, heavy), 12, 8).Should().Equal(PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.PastLimit);
        Outcomes(PngFiles.File(1024, 1400, 8, 2, new byte[1024 * 1400 * 3], false, heavy), 12, 8).Should().Equal(PdfKeptAttachmentReason.PastLimit, null);

        static IEnumerable<PdfKeptAttachmentReason?> Outcomes(byte[] image, int members, int guard)
        {
            using var document = Open(new PortfolioFile().Stored("a.png", image).Stored("b.pdf", One));
            using var plan = new PdfUnpacker(options => options.MakeImagePages().CapMembers(members)
                .AssembleWith(assembly => assembly.ReadWith(reader => reader.Limit(limits => limits.CapDecodedStreamLength(guard << 20))))).Analyze(document, cancellationToken: Token);
            return [.. plan.Members.Select(member => (member.Outcome as PdfKeptAttachment)?.Reason)];
        }
    }

    [Fact]
    public void An_image_named_again_counts_for_the_length_of_its_file()
    {
        // Three comments of 65,535 bytes: three times 64 KiB, and the image's own.
        var image = ImageFiles.Jpeg(10, 10, 3, [.. Enumerable.Repeat(ImageFiles.Segment(0xFE, new byte[65_533]), 3)]);
        using var document = Open(new PortfolioFile().Stored("a.jpg", image).Same("b.jpg", 0).Same("c.jpg", 0));

        int Pages(int members)
        {
            using var plan = new PdfUnpacker(options => options.MakeImagePages().CapMembers(members)).Analyze(document, cancellationToken: Token);
            return plan.PageCount;
        }

        (Pages(3), Pages(4), Pages(6), Pages(7)).Should().Be((1, 2, 2, 3));
    }

    [Theory]
    [InlineData("/OCProperties << /D << /Order 700 0 R >> >>", "[ENTRIES]", "[] ")]
    [InlineData("/Unknown 700 0 R", "<< /Kids 701 0 R /Held [ENTRIES] >>", "700 0 R ")]
    [InlineData("/Unknown 700 0 R", "(ENTRIES)", "0123456789012345678901234567890123456789012345678901234567890123")]
    public void A_file_named_again_counts_for_what_its_objects_hold(string catalog, string value, string entry)
    {
        // 1,280 entries count for ten members, however few pages the file has; what refers to itself is entered once.
        var member = new PortfolioFile { Collection = null!, Catalog = catalog }
            .WithObject(700, value.Replace("ENTRIES", string.Concat(Enumerable.Repeat(entry, 1280)), StringComparison.Ordinal))
            .WithObject(701, "[700 0 R]").Build();
        using var document = Open(new PortfolioFile().Deflated("a.pdf", member).Same("b.pdf", 0).Same("c.pdf", 0));

        int Pages(int members)
        {
            using var plan = new PdfUnpacker(options => options.CapMembers(members)).Analyze(document, cancellationToken: Token);
            return plan.PageCount;
        }

        Pages(10).Should().Be(1);
        Pages(11).Should().Be(2);
        Pages(20).Should().Be(2);
        Pages(21).Should().Be(3);
    }

    [Theory]
    [InlineData(3, 8)]
    [InlineData(100, 8)]
    [InlineData(100, 0)]
    public void A_portfolio_without_a_page_is_opened_no_more_often_for_the_members_that_name_it(int maxMembers, int maxDepth)
    {
        // It counts for nothing of its own: that it was counted, or refused, is remembered all the same, past the bound too.
        var nested = new PortfolioFile { Covers = [] }.Stored("a.txt", "text"u8.ToArray()).Build();

        int Reads(int names)
        {
            var file = new PortfolioFile().Stored("one.pdf", One).Deflated("0.pdf", nested);

            for (var i = 1; i < names; i++)
            {
                _ = file.Same(string.Create(CultureInfo.InvariantCulture, $"{i}.pdf"), 1);
            }

            using var document = Open(file);
            var scratch = new Scratch();
            using var plan = new PdfUnpacker(options => options.CapMembers(maxMembers).CapNestingDepth(maxDepth).SpillInto(scratch.Open)).Analyze(document, cancellationToken: Token);
            return scratch.Reads;
        }

        Reads(2).Should().BePositive();
        Reads(40).Should().Be(Reads(2));
    }

    [Fact]
    public void A_portfolio_nested_too_deep_is_reported_alike_for_each_member_that_names_it_and_leaves_nothing_in_the_scratch_storage()
    {
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Deflated("a.pdf", new PortfolioFile().Stored("two.pdf", Two).Build()).Same("b.pdf", 1));
        var scratch = new Scratch();
        var unpacker = new PdfUnpacker(options => options.CapNestingDepth(0).SpillInto(scratch.Open));
        using var plan = unpacker.Analyze(document, cancellationToken: Token);
        var report = unpacker.Write(plan, Stream.Null, cancellationToken: Token);

        plan.Members.Skip(1).Select(member => member.Outcome).Should().AllBeEquivalentTo(new PdfKeptAttachment(PdfKeptAttachmentReason.TooDeep));
        report.Entries.Where(entry => entry.Code == PdfOperationCode.LimitPortfolioDepth).Select(entry => entry.Message)
            .Should().HaveCount(2).And.OnlyContain(message => message.Contains("MaxNestingDepth"));
        scratch.Streams.Single().Length.Should().Be(0);
    }

    [Fact]
    public void A_file_named_again_counts_for_the_index_it_is_opened_with()
    {
        // Nothing refers to its objects: its 5,121 entries of the index count for ten members.
        var member = new PortfolioFile { Collection = null! }.WithObject(5120, "0").Build();
        using var document = Open(new PortfolioFile().Deflated("a.pdf", member).Same("b.pdf", 0));

        using var kept = new PdfUnpacker(options => options.CapMembers(10)).Analyze(document, cancellationToken: Token);
        using var unpacked = new PdfUnpacker(options => options.CapMembers(11)).Analyze(document, cancellationToken: Token);

        (kept.PageCount, unpacked.PageCount).Should().Be((1, 2));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void The_output_intent_of_the_base_is_kept_where_its_file_is_named_twice(int basePart)
    {
        static byte[] With(string identifier) =>
            new PortfolioFile { Collection = null!, Catalog = $"/OutputIntents [<< /S /GTS_PDFX /OutputConditionIdentifier ({identifier}) >>]" }.Build();

        using var document = Open(new PortfolioFile().Stored("1.pdf", With("X")).Stored("2.pdf", With("A")).Same("3.pdf", 1));

        var (volume, report, plan) = Unpack(document, options => options.AssembleWith(assembly => assembly.BaseOn(basePart)));
        using var _ = plan;
        using var written = volume;

        var intent = (PdfDictionary)written.Catalog.GetArray(PdfName.Get("OutputIntents"))!.Resolved(0)!;
        intent.Get(PdfName.Get("OutputConditionIdentifier")).AsString()!.ToText().Should().Be("A");
        report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.OutputIntentConflict);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(5)]
    public void A_signed_portfolio_past_the_bound_stays_attached_where_signed_members_are_refused(int members)
    {
        // It lists four files and its index counts for one; its signature field would pass a bound of five.
        var nested = new PortfolioFile { Catalog = "/AcroForm << /SigFlags 3 /Fields [600 0 R] >>", PageEntries = "/Annots [600 0 R]" }
            .Stored("a.txt", "text"u8.ToArray()).Same("b.txt", 0).Same("c.txt", 0).Same("d.txt", 0)
            .WithObject(600, "<< /FT /Sig /T (S) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /V 601 0 R >>")
            .WithObject(601, "<< /Type /Sig /Filter /Adobe.PPKLite /ByteRange [0 10 20 30] /Contents <00> >>").Build();
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Deflated("signed.pdf", nested));

        Signed(members == 4 ? options => options.RefuseSignedMembers().CapMembers(4) : options => options.AttachSignedOriginals().CapMembers(5))
            .Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));

        PdfUnpackOutcome Signed(Action<PdfUnpackOptionsBuilder> configure)
        {
            using var plan = new PdfUnpacker(configure).Analyze(document, cancellationToken: Token);
            return plan.Members[1].Outcome;
        }
    }

    [Fact]
    public void The_objects_of_a_nested_portfolio_count_as_members_do()
    {
        var nested = new PortfolioFile().Stored("one.pdf", One);

        for (var i = 0; i < 1024; i++)
        {
            _ = nested.WithObject(2000 + i, "0");
        }

        using var document = Open(new PortfolioFile().Deflated("n.pdf", nested.Build()));

        PdfUnpackOutcome Outcome(int members)
        {
            using var plan = new PdfUnpacker(options => options.CapMembers(members)).Analyze(document, cancellationToken: Token);
            return plan.Members[0].Outcome;
        }

        Outcome(5).Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
        Outcome(6).Should().BeOfType<PdfUnpackedPortfolio>();
    }

    [Fact]
    public void What_a_nested_portfolio_s_values_hold_counts_as_members_do()
    {
        var nested = new PortfolioFile { Collection = "/Schema << /T << /Subtype /S /N (Title) >> >>" }
            .Stored("one.pdf", One, $"/CI << /T ({new string('x', 9000)}) >>").Build();
        using var document = Open(new PortfolioFile().Stored("nested.pdf", nested).Stored("one.pdf", One));

        PdfUnpackOutcome Outcome(int members)
        {
            using var plan = new PdfUnpacker(options => options.CapMembers(members)).Analyze(document, cancellationToken: Token);
            return plan.Members[0].Outcome;
        }

        Outcome(5).Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
        Outcome(6).Should().BeOfType<PdfUnpackedPortfolio>();
    }

    [Fact]
    public void A_file_named_again_counts_for_its_pages_and_a_long_title_for_its_length()
    {
        using var shared = Open(new PortfolioFile().Stored("a.pdf", PortfolioFile.Pages(1, 2, 3)).Same("b.pdf", 0).Same("c.pdf", 0));
        using var titled = Open(new PortfolioFile().Stored("a.pdf", One).Stored("b.pdf", One, $"/Desc ({new string('x', 4096)})"));

        using var first = new PdfUnpacker(options => options.CapMembers(6)).Analyze(shared, cancellationToken: Token);
        using var second = new PdfUnpacker(options => options.CapMembers(2)).Analyze(titled, cancellationToken: Token);
        using var third = new PdfUnpacker(options => options.CapMembers(3)).Analyze(titled, cancellationToken: Token);

        first.PageCount.Should().Be(6, "one for the first, three for the second, and three more would pass six");
        second.PageCount.Should().Be(1);
        third.PageCount.Should().Be(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5000)]
    public void A_refused_member_stored_in_a_decoded_portfolio_leaves_the_portfolio_s_bytes(int overlong)
    {
        // The nested portfolio is cut within a member refused before anything else is decoded: its bytes end what the scratch
        // storage holds.
        var broken = Encoding.ASCII.GetBytes("%PDF-1.7 broken " + string.Concat(Enumerable.Repeat("garbage ", 12_500)));
        var nested = CutInItsLastMember(broken, broken.Length + overlong);
        var big = PortfolioFile.Pages([.. Enumerable.Range(1, 50)]);
        using var document = Open(new PortfolioFile().Deflated("p.pdf", nested).Deflated("q.pdf", big).Stored("z.pdf", One));

        var (volume, _, plan) = Unpack(document);
        plan.Dispose();
        using var written = volume;

        written.Pages.Count.Should().Be(52);
        Bytes(written, "last.pdf").Should().Equal(broken);
    }

    /// <summary>A portfolio whose first objects are its catalog and pages, cut within the stream of its last member.</summary>
    private static byte[] CutInItsLastMember(byte[] last, int length)
    {
        var file = new MemoryStream();
        file.Write("%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R /Collection << >> /Names << /EmbeddedFiles << /Names [(last.pdf) 6 0 R (next.pdf) 4 0 R] >> >> >>\nendobj\n"u8);
        file.Write("2 0 obj\n<< /Type /Pages /Count 1 /Kids [3 0 R] >>\nendobj\n3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 700 100] >>\nendobj\n"u8);
        file.Write("4 0 obj\n<< /Type /Filespec /EF << /F 5 0 R >> >>\nendobj\n6 0 obj\n<< /Type /Filespec /EF << /F 7 0 R >> >>\nendobj\n"u8);
        var first = PortfolioFile.Deflate(One);
        file.Write(Encoding.ASCII.GetBytes($"5 0 obj\n<< /Filter /FlateDecode /Length {first.Length} >>\nstream\n"));
        file.Write(first);
        file.Write(Encoding.ASCII.GetBytes($"\nendstream\nendobj\n7 0 obj\n<< /Length {length} >>\nstream\n"));
        file.Write(last);
        return file.ToArray();
    }

    [Fact]
    public void Members_that_share_one_embedded_file_each_give_its_pages_and_it_is_decoded_once()
    {
        var scratch = new Scratch();
        using var document = Open(new PortfolioFile().Deflated("a.pdf", Two).Same("b.pdf", 0));

        var (volume, _, plan) = Unpack(document, options => options.SpillInto(scratch.Open));
        using var written = volume;

        Widths(written).Should().Equal(201, 202, 201, 202);
        Shown(written).Should().Equal("0 a.pdf @1", "0 b.pdf @3");
        scratch.Streams.Should().ContainSingle().Which.Length.Should().Be(Two.Length);
        plan.Dispose();
        scratch.Streams[0].CanRead.Should().BeFalse("the plan closes its storage");
    }

    // ---- Titles ----

    [Fact]
    public void A_bookmark_takes_the_field_asked_for_and_one_without_it_is_reported()
    {
        using var document = Open(new PortfolioFile { Collection = "/Schema << /T << /Subtype /S >> >>" }
            .Stored("a.pdf", One, "/CI << /T << /D (Contract) /P (1. ) >> >>")
            .Stored("b.pdf", One, "/CI << /T 12.50 >>")
            .Stored("c.pdf", One, "/CI << /T ( ) >> /Desc (Described)")
            .Stored("d.pdf", One));

        var (volume, report, plan) = Unpack(document, options => options.TitleFrom("T"));
        using var _ = plan;
        using var written = volume;

        written.Outline.Items.Select(item => item.Title).Should().Equal("1. Contract", "12.5", "Described", "d.pdf");
        report.Entries.Where(entry => entry.Code == PdfOperationCode.PortfolioTitleMissing).Select(entry => entry.Message).Should().SatisfyRespectively(
            first => first.Should().Contain("\"c.pdf\"").And.Contain("\"T\""),
            second => second.Should().Contain("\"d.pdf\""));
    }

    [Fact]
    public void A_date_titles_a_bookmark_as_ISO_8601_writes_it()
    {
        using var document = Open(new PortfolioFile { Collection = "/Schema << /T << /Subtype /D >> >>" }.Stored("a.pdf", One, "/CI << /T (D:20260417) >>"));

        using var plan = new PdfUnpacker(options => options.TitleFrom("T")).Analyze(document, cancellationToken: Token);

        plan.Members[0].Title.Should().Be("2026-04-17");
    }

    // ---- The cover ----

    [Fact]
    public void The_cover_is_kept_first_where_it_is_asked_for()
    {
        using var document = Open(new PortfolioFile { Covers = [901, 902] }.Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document, options => options.KeepCoverPages());
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(901, 902, 101);
        plan.PageCount.Should().Be(3);
        plan.Members[0].Outcome.Should().Be(new PdfUnpackedPages(1, 1), "the cover is the first part");
        report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_portfolio_no_member_of_which_gives_a_page_keeps_its_own()
    {
        using var document = Open(new PortfolioFile().Stored("note.txt", "note"u8.ToArray()));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(900);
        Codes(report).Should().Equal(PdfOperationCode.PortfolioMemberAttached, PdfOperationCode.PortfolioCoverKept);
        written.Attachments.Should().ContainSingle();
    }

    [Fact]
    public void A_document_that_is_no_portfolio_is_refused_with_where_its_files_are()
    {
        using var document = new PdfReader().Open(One);

        var refusal = new PdfUnpacker().Invoking(unpacker => unpacker.Analyze(document)).Should().Throw<ArgumentException>().Which;

        refusal.ParamName.Should().Be("document");
        refusal.Message.Should().Contain("IPdfDocument.Attachments");
    }

    [Fact]
    public void A_portfolio_without_any_page_is_refused()
    {
        using var document = Open(new PortfolioFile { Covers = [] }.Stored("note.txt", "note"u8.ToArray()));

        new PdfUnpacker().Invoking(unpacker => unpacker.Analyze(document)).Should().Throw<ArgumentException>().WithMessage("The portfolio has no page*");
    }

    [Fact]
    public void A_navigator_is_reported_and_left_out()
    {
        using var document = Open(new PortfolioFile { Collection = "/View /C /Navigator << >>" }.Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        volume.Dispose();

        Codes(report).Should().Contain(PdfOperationCode.PortfolioNavigatorIgnored);
    }

    [Fact]
    public void A_file_associated_with_the_portfolio_that_is_no_member_stays_with_the_volume()
    {
        using var document = Open(new PortfolioFile { Catalog = "/AF [500 0 R]" }
            .WithObject(500, "<< /Type /Filespec /F (data.xml) /AFRelationship /Data /EF << /F 21 0 R >> >>")
            .Stored("note.xml", "<a/>"u8.ToArray())
            .Stored("one.pdf", One));

        var (volume, _, plan) = Unpack(document);
        using var _1 = plan;
        using var written = volume;

        written.Attachments.Select(attachment => attachment.FileName).Should().Contain("data.xml");
        written.Attachments.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_member_whose_content_only_a_rebuilt_index_finds_is_read_from_it_and_the_others_are_unpacked(bool inStream, bool unread)
    {
        using var document = new PdfReader().Open(PortfolioFile.FoundOnceRebuilt(inStream, unread));
        document.Portfolio!.Members[0].Attachment.HasContent.Should().BeFalse("the index lists no object for it yet");
        document.Attachments.First().HasContent.Should().Be(!unread, "reading the portfolio had the index rebuilt, but where what it misplaces is not read");

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        using var written = volume;

        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefRebuilt);
        document.Attachments.First().HasContent.Should().BeTrue("the attachments are listed again from the index rebuilt");
        plan.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.NotPdf));
        plan.Members[1].Outcome.Should().Be(new PdfUnpackedPages(1, 0));
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.PortfolioMemberAttached).Which.Message.Should().Contain("\"a.txt\"");
        Bytes(written, "a").Should().Equal("text"u8.ToArray());
    }

    [Fact]
    public void A_canceled_unpacking_does_not_rebuild_the_index()
    {
        using var document = new PdfReader().Open(PortfolioFile.FoundOnceRebuilt(inStream: false, unread: true));

        new PdfUnpacker().Invoking(unpacker => unpacker.Analyze(document, cancellationToken: new CancellationToken(canceled: true))).Should().Throw<OperationCanceledException>();
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.XRefRebuilt);

        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);
        plan.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.NotPdf), "the document is not left busy");
    }

    [Fact]
    public void An_unpacking_canceled_as_a_nested_portfolio_s_index_is_settled_gives_no_plan()
    {
        // Objects nothing refers to, far apart: only the settling reads their headers.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Collection << >> >>")
            .WithObject(2, "<< /Type /Pages /Count 0 /Kids [] >>");

        for (var number = 3; number < 100; number++)
        {
            _ = builder.WithObject(number, $"({new string('x', 5_000)})");
        }

        var nested = builder.BuildClassic(1);
        using var source = new CancellationTokenSource();
        long reads;
        var alone = new CancelingSource(nested, source, 0);

        using (var document = new PdfReader().Open(alone, ownsSource: false, cancellationToken: Token))
        {
            var opened = alone.Reads;
            document.Reader.SettleIndex();
            var settled = alone.Reads;
            (settled - opened).Should().BeGreaterThan(10);
            _ = document.Portfolio;
            reads = alone.Reads - ((opened + settled) / 2);
        }

        // The portfolio, too deep, is the last thing read, and past its settling nothing asks for the token again: it is
        // canceled half-way through, as many reads before the last as when it is read alone.
        var file = new PortfolioFile().Stored("nested.pdf", nested).Build();
        var whole = new CancelingSource(file, source, 0);
        Analyze(whole, source.Token);
        var canceled = new CancelingSource(file, source, whole.Reads - reads);

        FluentActions.Invoking(() => Analyze(canceled, source.Token)).Should().Throw<OperationCanceledException>();

        static void Analyze(CancelingSource file, CancellationToken token)
        {
            using var document = new PdfReader().Open(file, ownsSource: false, cancellationToken: Token);
            using var plan = new PdfUnpacker(options => options.KeepCoverPages().CapNestingDepth(0)).Analyze(document, cancellationToken: token);
            plan.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.TooDeep));
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_nested_portfolio_is_listed_from_its_index_rebuilt(bool inStream, bool unread)
    {
        using var document = Open(new PortfolioFile().Stored("nested.pdf", PortfolioFile.FoundOnceRebuilt(inStream, unread)));

        var (volume, _, plan) = Unpack(document);
        plan.Dispose();
        using var written = volume;

        plan.Members[0].Outcome.Should().BeOfType<PdfUnpackedPortfolio>().Which.Members.Select(member => member.Outcome).Should().Equal(
            new PdfKeptAttachment(PdfKeptAttachmentReason.NotPdf), new PdfUnpackedPages(1, 0));
        Bytes(written, "a").Should().Equal("text"u8.ToArray());
    }

    // ---- Nested portfolios ----

    [Theory]
    [InlineData(false, 2000)]
    [InlineData(true, 600)]
    public void Portfolios_nested_to_any_depth_the_caller_allows_are_walked_without_the_stack(bool deflated, int depth)
    {
        // A stack of 256 KB, which a call or two a level would overflow: that cannot be caught.
        Exception? failure = null;
        var file = PortfolioFile.Pages(100);

        for (var level = 0; level < depth; level++)
        {
            var portfolio = new PortfolioFile { Covers = [] };
            file = (deflated ? portfolio.Deflated("a.pdf", file) : portfolio.Stored("a.pdf", file)).Build();
        }

        var thread = new Thread(
            () =>
            {
                try
                {
                    using var document = Open(new PortfolioFile { Covers = [] }.Stored("a.pdf", file));
                    var (volume, _, plan) = Unpack(document, options => options.CapNestingDepth(depth));
                    plan.Dispose();
                    using var written = volume;
                    Widths(written).Should().Equal(100);
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            },
            256 * 1024);
        thread.Start();
        thread.Join();

        failure.Should().BeNull();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_nested_portfolio_is_unpacked_under_its_own_bookmark(bool deflated)
    {
        var inner = new PortfolioFile { Collection = "/Folders << /ID 0 /Child 300 0 R >>", Covers = [777] }
            .WithObject(300, "<< /ID 1 /Name (Folder) >>")
            .Deflated("two.pdf", Two)
            .Stored("<1>one.pdf", One)
            .Stored("note.txt", "note"u8.ToArray())
            .Build();
        var outer = new PortfolioFile();
        outer = deflated ? outer.Deflated("inner.pdf", inner) : outer.Stored("inner.pdf", inner);
        using var document = Open(outer.Stored("last.pdf", PortfolioFile.Pages(301)));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(201, 202, 101, 301);
        Shown(written).Should().Equal("0 inner.pdf @1", "1 two.pdf @1", "1 Folder @3", "2 one.pdf @3", "0 last.pdf @4");
        plan.Members[0].Outcome.Should().BeOfType<PdfUnpackedPortfolio>().Which.Members.Should().HaveCount(3);
        Codes(report).Count(code => code == PdfOperationCode.PortfolioCoverDropped).Should().Be(2);
        Bytes(written, "note.txt").Should().Equal("note"u8.ToArray());
    }

    [Fact]
    public void A_nested_portfolio_without_a_page_giving_member_keeps_its_own_pages_under_its_bookmark()
    {
        var inner = new PortfolioFile { Covers = [777] }.Stored("note.txt", "note"u8.ToArray()).Build();
        using var document = Open(new PortfolioFile().Stored("inner.pdf", inner).Stored("one.pdf", One));

        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(777, 101);
        Shown(written).Should().Equal("0 inner.pdf @1", "0 one.pdf @2");
        Codes(report).Should().Contain([PdfOperationCode.PortfolioCoverKept, PdfOperationCode.PortfolioCoverDropped]);
    }

    [Fact]
    public void Past_the_nesting_depth_a_portfolio_stays_attached_and_is_reported()
    {
        var file = Nested(3);
        using var document = new PdfReader().Open(file);

        var (volume, report, plan) = Unpack(document, options => options.CapNestingDepth(1));
        using var _ = plan;
        using var written = volume;

        var first = plan.Members[0].Outcome.Should().BeOfType<PdfUnpackedPortfolio>().Which;
        first.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.TooDeep));
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LimitPortfolioDepth).Which.Message.Should().Contain("PdfUnpackOptions.MaxNestingDepth");

        using var none = new PdfUnpacker(options => options.CapNestingDepth(0)).Analyze(document, cancellationToken: Token);
        none.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.TooDeep));

        using var whole = new PdfUnpacker(options => options.CapNestingDepth(3)).Analyze(document, cancellationToken: Token);
        whole.PageCount.Should().Be(5);
    }

    [Fact]
    public void A_portfolio_that_holds_itself_over_and_over_is_unpacked_to_the_nesting_depth_and_no_further()
    {
        var file = PortfolioFile.Pages(1);

        for (var i = 0; i < 12; i++)
        {
            file = new PortfolioFile().Stored("self.pdf", file).Build();
        }

        using var document = new PdfReader().Open(file);
        var (volume, report, plan) = Unpack(document);
        using var _ = plan;
        using var written = volume;

        Depth(plan.Members).Should().Be(PdfUnpackOptions.Default.MaxNestingDepth + 1);
        Codes(report).Count(code => code == PdfOperationCode.LimitPortfolioDepth).Should().Be(1);
        Widths(written).Should().Equal(900);
        written.Attachments.Should().ContainSingle("the portfolio past the depth");

        static int Depth(IReadOnlyList<PdfUnpackedMember> members) =>
            members.Count == 0 ? 0 : 1 + members.Max(member => member.Outcome is PdfUnpackedPortfolio nested ? Depth(nested.Members) : 0);
    }

    // ---- The guards ----

    [Fact]
    public void Past_the_most_members_the_rest_stays_attached_and_one_entry_counts_them()
    {
        using var document = Open(new PortfolioFile().Stored("a.pdf", One).Stored("b.pdf", One).Stored("c.pdf", One).Stored("d.txt", "d"u8.ToArray()));

        var (volume, report, plan) = Unpack(document, options => options.CapMembers(1));
        using var _ = plan;
        using var written = volume;

        plan.PageCount.Should().Be(1);
        plan.Members.Select(member => member.Outcome).OfType<PdfKeptAttachment>().Select(kept => kept.Reason).Should().Equal(
            PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.PastLimit, PdfKeptAttachmentReason.NotPdf);
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LimitPortfolioMembers)
            .Which.Message.Should().Contain("2 members stay").And.Contain("PdfUnpackOptions.MaxMembers");
        written.Attachments.Should().HaveCount(3);

        using var enough = new PdfUnpacker(options => options.CapMembers(3)).Analyze(document, cancellationToken: Token);
        enough.PageCount.Should().Be(3);
    }

    [Fact]
    public void The_scratch_storage_is_bounded_by_what_is_written_whatever_length_the_file_declares()
    {
        var scratch = new Scratch();
        var large = Padded(300_000);
        using var document = Open(new PortfolioFile()
            .Deflated("a.pdf", One)
            .Stored("b.pdf", PortfolioFile.Deflate(large), stream: "/Filter /FlateDecode /DL 10 /Params << /Size 10 >>")
            .Deflated("c.pdf", Two));

        var (volume, report, plan) = Unpack(document, options => options.SpillInto(scratch.Open).CapScratchLength(200_000));
        using var written = volume;

        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LimitPortfolioScratch && entry.Message.Contains("\"b.pdf\""))
            .Which.Message.Should().Contain("PdfUnpackOptions.MaxScratchLength");
        scratch.Highest.Should().BeLessThanOrEqualTo(200_000);
        plan.Members[0].Outcome.Should().Be(new PdfUnpackedPages(1, 0));
        plan.Dispose();
    }

    [Fact]
    public void A_member_stopped_halfway_leaves_nothing_in_the_scratch_storage()
    {
        var scratch = new Scratch();
        using var document = Open(new PortfolioFile().Deflated("a.pdf", One).Deflated("b.pdf", Padded(300_000)));

        using var plan = new PdfUnpacker(options => options.SpillInto(scratch.Open).CapScratchLength(200_000)).Analyze(document, cancellationToken: Token);

        scratch.Highest.Should().BeGreaterThan(One.Length, "some of it was written");
        scratch.Streams.Should().ContainSingle().Which.Length.Should().Be(One.Length);
    }

    [Fact]
    public void A_member_that_cannot_be_opened_leaves_nothing_in_the_scratch_storage()
    {
        var scratch = new Scratch();
        using var document = Open(new PortfolioFile().Deflated("a.pdf", One).Deflated("b.pdf", "%PDF-1.7 nothing"u8.ToArray()));

        using var plan = new PdfUnpacker(options => options.SpillInto(scratch.Open)).Analyze(document, cancellationToken: Token);

        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Unreadable));
        scratch.Streams.Should().ContainSingle().Which.Length.Should().Be(One.Length);
    }

    [Fact]
    public void A_member_that_decodes_past_the_reader_s_bound_stays_attached_under_its_own_limit()
    {
        var file = new PortfolioFile().Deflated("a.pdf", Padded(300_000)).Stored("b.pdf", One).Build();
        var limited = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100_000 } };
        using var document = new PdfReader(limited).Open(file);

        using var plan = new PdfUnpacker().Analyze(document, cancellationToken: Token);

        plan.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit));
        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitDecodedStream);

        using var strict = new PdfReader(limited with { ThrowOnLimit = true }).Open(file);
        new PdfUnpacker().Invoking(unpacker => unpacker.Analyze(strict)).Should().Throw<PdfLimitExceededException>();
    }

    // ---- The storage ----

    [Fact]
    public void A_directory_named_holds_the_members_and_nothing_once_the_plan_is_disposed()
    {
        var directory = Directory.CreateTempSubdirectory("unpack-");

        try
        {
            using var document = Open(new PortfolioFile().Deflated("a.pdf", Two));

            var (volume, _, plan) = Unpack(document, options => options.SpillInto(directory.FullName));
            using var written = volume;

            Widths(written).Should().Equal(201, 202);
            plan.Dispose();
            plan.Dispose();
            directory.GetFiles().Should().BeEmpty();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_member_stored_as_it_is_is_read_in_place()
    {
        using var document = Open(new PortfolioFile().Stored("a.pdf", Two));

        var (volume, _, plan) = Unpack(document, options => options.SpillInto(() => throw new InvalidOperationException("Not needed.")));
        using var _1 = plan;
        using var written = volume;

        Widths(written).Should().Equal(201, 202);
    }

    [Fact]
    public void A_storage_that_opens_no_stream_or_one_that_does_not_seek_is_refused()
    {
        using var document = Open(new PortfolioFile().Deflated("a.pdf", Two));
        var forward = new System.IO.Compression.DeflateStream(new MemoryStream(), System.IO.Compression.CompressionMode.Compress);

        new PdfUnpacker(options => options.SpillInto(() => null!)).Invoking(unpacker => unpacker.Analyze(document)).Should().Throw<InvalidOperationException>();
        new PdfUnpacker(options => options.SpillInto(() => forward)).Invoking(unpacker => unpacker.Analyze(document)).Should().Throw<InvalidOperationException>();
        forward.CanWrite.Should().BeFalse("the stream refused is closed");
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void A_storage_whose_stream_lacks_reading_writing_or_seeking_is_refused(bool reads, bool writes, bool seeks)
    {
        using var document = Open(new PortfolioFile().Deflated("a.pdf", Two));

        new PdfUnpacker(options => options.SpillInto(() => new Partial(reads, writes, seeks))).Invoking(unpacker => unpacker.Analyze(document))
            .Should().Throw<InvalidOperationException>().WithMessage("*does not write, read and seek*");
    }

    [Fact]
    public void A_member_refused_after_another_was_decoded_leaves_the_bytes_of_that_one()
    {
        // Its title counts the first time for more than the bound leaves, and it is decoded by then.
        using var document = Open(new PortfolioFile().Deflated("a.pdf", Encrypted(), $"/Desc ({new string('t', 8192)})").Deflated("b.pdf", One).Same("c.pdf", 0));

        var (volume, _, plan) = Unpack(document, options => options.CapMembers(2));
        plan.Dispose();
        using var written = volume;

        plan.Members.Select(member => member.Outcome).Should().BeEquivalentTo<PdfUnpackOutcome>(
            [new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit), new PdfUnpackedPages(1, 0), new PdfKeptAttachment(PdfKeptAttachmentReason.Encrypted)],
            options => options.PreferringRuntimeMemberTypes().WithStrictOrdering());
        Widths(written).Should().Equal(101);
    }

    [Fact]
    public void An_encrypted_member_stays_attached_before_anything_else_of_it_is_read()
    {
        var member = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Collection 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>")
            .WithObject(4, "<< /Filter /Standard /V 1 /R 2 /P -4 /O (0123456789abcdef0123456789abcdef) /U (0123456789abcdef0123456789abcdef) >>")
            .WithObject(5, new string('[', 600) + new string(']', 600))
            .BuildClassic(1, trailerEntries: "/Encrypt 4 0 R /ID [(a) (b)]");
        using var document = Open(new PortfolioFile().Stored("a.pdf", member).Stored("b.pdf", One));

        using var plan = new PdfUnpacker(options => options.AssembleWith(assembly => assembly.ReadWith(reader => reader.AcceptEncrypted().ThrowOnLimit())))
            .Analyze(document, cancellationToken: Token);

        plan.Members[0].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Encrypted));
    }

    [Fact]
    public void A_member_that_decodes_in_part_leaves_nothing_in_the_scratch_storage()
    {
        var scratch = new Scratch();
        var cut = PortfolioFile.Deflate(Padded(300_000))[..^20];
        using var document = Open(new PortfolioFile().Stored("a.pdf", One).Stored("b.pdf", cut, stream: "/Filter /FlateDecode"));

        using var plan = new PdfUnpacker(options => options.SpillInto(scratch.Open)).Analyze(document, cancellationToken: Token);

        plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Unreadable));
        scratch.Highest.Should().BePositive();
        scratch.Streams.Should().ContainSingle().Which.Length.Should().Be(0);
    }

    [Fact]
    public void A_member_is_unpacked_up_to_the_very_bounds_of_the_reader_and_of_the_storage()
    {
        PdfUnpackOutcome Outcome(string filter, byte[] data, int decoded, long scratch)
        {
            var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = decoded } };
            using var document = new PdfReader(options).Open(new PortfolioFile().Stored("a.pdf", data, stream: $"/Filter {filter}").Build());
            using var plan = new PdfUnpacker(unpacking => unpacking.CapScratchLength(scratch)).Analyze(document, cancellationToken: Token);
            return plan.Members[0].Outcome;
        }

        var past = new PdfKeptAttachment(PdfKeptAttachmentReason.PastLimit);
        var pages = new PdfUnpackedPages(2, 0);
        var deflated = PortfolioFile.Deflate(Two);
        var hex = Encoding.ASCII.GetBytes(Convert.ToHexString(Two) + ">");

        Outcome("/FlateDecode", deflated, Two.Length, Two.Length).Should().Be(pages);
        Outcome("/FlateDecode", deflated, Two.Length - 1, Two.Length).Should().Be(past);
        Outcome("/FlateDecode", deflated, Two.Length, Two.Length - 1).Should().Be(past);
        Outcome("/ASCIIHexDecode", hex, Two.Length + 1, Two.Length).Should().Be(pages);
        Outcome("/ASCIIHexDecode", hex, Two.Length - 1, Two.Length).Should().Be(past, "a filter that decodes whole stops at its bound");
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 4)]
    [InlineData(3, 1)]
    [InlineData(4, 0)]
    [InlineData(9, 0)]
    public void A_window_reads_its_own_bytes_alone(long offset, int expected)
    {
        var bytes = "0123456789"u8.ToArray();
        using var source = PdfFileSource.FromMemory(bytes);
        var window = new SourceWindow(new SourceWindow(source, 1, 8), 2, 4);
        var buffer = new byte[8];

        window.Read(offset, buffer).Should().Be(expected);

        buffer[..expected].Should().Equal(bytes.Skip(3 + (int)offset).Take(expected));
        (window.EndsAt(source, 7), window.EndsAt(source, 8), window.EndsAt(window, 7)).Should().Be((true, false, false));
    }

    // ---- The plan ----

    [Fact]
    public async Task Written_twice_and_asynchronously_a_plan_gives_the_same_bytes()
    {
        using var document = Open(new PortfolioFile().Deflated("a.pdf", Two).Stored("note.txt", "note"u8.ToArray()).Stored("b.pdf", One));
        var unpacker = new PdfUnpacker();
        using var plan = unpacker.Analyze(document, cancellationToken: Token);
        using var first = new MemoryStream();
        using var second = new MemoryStream();

        var written = unpacker.Write(plan, first, cancellationToken: Token);
        var again = await unpacker.WriteAsync(plan, second, cancellationToken: Token);

        second.ToArray().Should().Equal(first.ToArray());
        again.Entries.Should().Equal(written.Entries);
    }

    [Fact]
    public void A_plan_disposed_or_of_a_document_edited_since_is_refused()
    {
        using var document = Open(new PortfolioFile().Stored("a.pdf", Two));
        var unpacker = new PdfUnpacker();
        var plan = unpacker.Analyze(document, cancellationToken: Token);
        using var output = new MemoryStream();

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        unpacker.Invoking(service => service.Write(plan, output)).Should().Throw<ArgumentException>().Which.ParamName.Should().Be("plan");
        plan.Dispose();
        unpacker.Invoking(service => service.Write(plan, output)).Should().Throw<ObjectDisposedException>();
        unpacker.Invoking(service => service.Write(NSubstitute.Substitute.For<IPdfUnpackPlan>(), output)).Should().Throw<ArgumentException>();
        unpacker.Invoking(service => service.Write(null!, output)).Should().Throw<ArgumentNullException>();
        unpacker.Invoking(service => service.Write(plan, null!)).Should().Throw<ArgumentNullException>();
        output.Length.Should().Be(0);
    }

    [Fact]
    public void The_report_gives_what_reading_a_nested_portfolio_raised()
    {
        var inner = new PortfolioFile().Stored("one.pdf", One).Build();
        using var document = Open(new PortfolioFile().Stored("inner.pdf", Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(inner).Replace("startxref\n", "startxref\n9", StringComparison.Ordinal))));

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        volume.Dispose();

        report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Code).Should().Contain(PdfDiagnosticCode.XRefRebuilt);
    }

    [Fact]
    public void What_the_pages_of_a_portfolio_kept_twice_raised_is_reported_once()
    {
        // Its member is decoded after its own pages are taken the first time, and before they are the second.
        var inner = new PortfolioFile().Stored("one.pdf", PortfolioFile.Deflate(Two)[..^20], stream: "/Filter /FlateDecode").Build();
        using var document = Open(new PortfolioFile().Stored("a.pdf", inner).Same("b.pdf", 0));

        var (volume, report, plan) = Unpack(document, options => options.KeepCoverPages());
        plan.Dispose();
        volume.Dispose();

        report.Diagnostics.Should().NotBeEmpty();
        report.Diagnostics.Select(diagnostic => (diagnostic.Diagnostic.Code, diagnostic.Diagnostic.Position, diagnostic.Diagnostic.Message)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Canceled_an_analysis_closes_what_it_opened()
    {
        using var canceled = new CancellationTokenSource();
        var scratch = new Scratch();
        using var document = Open(new PortfolioFile().Deflated("a.pdf", Two).Deflated("b.pdf", Two));

        new PdfUnpacker(options => options.SpillInto(() =>
        {
            canceled.Cancel();
            return scratch.Open();
        })).Invoking(unpacker => unpacker.Analyze(document, cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();

        scratch.Streams.Should().ContainSingle().Which.CanRead.Should().BeFalse();
        scratch.Highest.Should().Be(0, "nothing is decoded once it is canceled");
    }

    [Fact]
    public void Canceled_an_analysis_stops_before_the_next_member()
    {
        using var canceled = new CancellationTokenSource();
        using var document = Open(new PortfolioFile { Covers = [] }.Stored("a.pdf", One).Deflated("b.pdf", "%PDF-1.7 nothing"u8.ToArray()).Stored("c.txt", "text"u8.ToArray()));

        // Canceled as what the second member decoded to is removed: the third reads nothing that would notice.
        new PdfUnpacker(options => options.KeepCoverPages().SpillInto(() => new Partial(true, true, true, canceled.Cancel)))
            .Invoking(unpacker => unpacker.Analyze(document, cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();
    }

    // ---- Conformance and signatures ----

    [Theory]
    [InlineData(3, "B", "", "", true)]
    [InlineData(3, "B", "/F (note.txt)", "/Subtype /text#2Fplain", true)]
    [InlineData(3, "B", "/F (note.txt) /UF (note.txt)", "/Subtype /text#2Fplain", false)]
    [InlineData(3, "B", "/F (note.txt) /UF (note.txt)", "", true)]
    [InlineData(1, "B", "/F (note.txt) /UF (note.txt)", "/Subtype /text#2Fplain", true)]
    [InlineData(3, "B", "/F (note.txt) /UF (note.txt)", "/Subtype /txt", true)]
    [InlineData(4, "", "/F (note.txt) /UF (note.txt)", "/Subtype /text#2Fplain", true)]
    [InlineData(4, "F", "/F (note.txt) /UF (note.txt)", "/Subtype /text#2Fplain", false)]
    [InlineData(2, "B", "/F (note.txt) /UF (note.txt)", "/Subtype /text#2Fplain", true)]
    public void A_claim_the_files_kept_break_is_removed_and_reported(int part, string level, string specification, string stream, bool breaks)
    {
        var file = new PortfolioFile { Covers = [901] }.Stored("a.pdf", Claiming(part, level)).Stored("note.txt", "note"u8.ToArray(), specification, stream);
        using var document = Open(file);

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        volume.Dispose();

        report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message.Contains("note.txt", StringComparison.Ordinal))
            .Should().Equal(breaks ? [true] : []);
    }

    [Theory]
    [InlineData(1, "B", "PDF/A-1b", "PDF/A-1 forbids embedded files")]
    [InlineData(2, "B", "PDF/A-2b", "PDF/A-2 admits an embedded file only where it is itself PDF/A, which is not known of it")]
    [InlineData(3, "B", "PDF/A-3b", null)]
    [InlineData(4, "", "PDF/A-4", "PDF/A-4 admits an embedded file only where it is itself PDF/A, which is not known of it")]
    public void A_PDF_A_claim_goes_with_the_original_of_a_signed_member_only_where_it_admits_no_such_file(int part, string level, string claim, string? reason)
    {
        using var document = Open(new PortfolioFile().Stored("a.pdf", Claiming(part, level)).Deflated("b.pdf", Claiming(part, level, signed: true)));

        var (volume, report, plan) = Unpack(document);
        plan.Dispose();
        using var written = volume;

        written.Attachments.Should().Contain(attachment => attachment.Key == "b.pdf");
        report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => (entry.Message, entry.Part)).Should().Equal(
            reason is null ? [] : [($"The {claim} claim was removed: b.pdf, the original file of a signed part, is attached to the output, and {reason}.", 1)]);
        Encoding.Latin1.GetString(written.Catalog!.GetStream(PdfName.Metadata)!.GetRawBytes().Span).Contains("pdfaid:part", StringComparison.Ordinal).Should().Be(reason is null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_signed_member_is_carried_unsigned_with_its_original_attached_to_its_first_page(bool certified)
    {
        var signed = Signed(certified);
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Deflated("signed.pdf", signed));

        // The assembly's own policies give way to the members'.
        var (volume, report, plan) = Unpack(document, options => options.AssembleWith(assembly => assembly.RefuseSignedParts().RefuseCertifiedParts()));
        using var _ = plan;
        using var written = volume;

        Widths(written).Should().Equal(101, 301);
        written.Attachments.Should().HaveCount(2).And.OnlyContain(attachment => attachment.FileName == "signed.pdf", "one file, listed by the document and by the page");
        var original = written.Attachments.Single(attachment => attachment.Level == PdfAttachmentLevel.Page);
        original.Page.Should().Be((PdfPageIndex)1);
        Read(original).Should().Equal(signed);
        Codes(report).Should().Contain(PdfOperationCode.SignatureNotCarried);
        Codes(report).Contains(PdfOperationCode.CertificationVoided).Should().Be(certified);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(true, false)]
    public void A_signed_member_is_refused_by_its_name_where_the_policy_asks(bool certified, bool named)
    {
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Stored("signed.pdf", Signed(certified, named)));
        var unpacker = new PdfUnpacker(options => options.RefuseSignedMembers());

        var thrown = unpacker.Invoking(unpacker => unpacker.Analyze(document, cancellationToken: Token)).Should().Throw<PdfSignatureInvalidationException>().Which;

        thrown.Message.Should().Contain("signed.pdf").And.Contain(certified ? "is certified" : "is signed").And.Contain("PdfSignedMemberPolicy.Refuse").And.NotContain("PdfSignedPartPolicy");
        thrown.FieldName.Should().Be(named ? "Signature1" : null);
        thrown.Permission.Should().Be(certified ? PdfSignaturePermissionKind.DocMdp : null);
    }

    [Fact]
    public void The_policy_of_the_save_does_not_decide_for_a_signed_member()
    {
        var signed = Signed(certified: false);
        using var document = Open(new PortfolioFile().Stored("one.pdf", One).Stored("signed.pdf", signed));

        var (volume, _, plan) = Unpack(document, options => options.AssembleWith(assembly => assembly.SaveWith(save => save.RefuseSignedDocuments())));
        plan.Dispose();
        using var written = volume;

        Bytes(written, "signed.pdf").Should().Equal(signed);
    }

    [Fact]
    public void The_signatures_of_a_portfolio_s_own_pages_attach_no_original_and_are_refused_only_where_the_pages_are_kept()
    {
        using var document = new PdfReader().Open(Signed(certified: false, portfolio: new PortfolioFile().Stored("one.pdf", One)));

        var (volume, report, plan) = Unpack(document, options => options.KeepCoverPages());
        plan.Dispose();
        using var written = volume;

        Widths(written).Should().Equal(301, 101);
        written.Attachments.Should().BeEmpty("the portfolio is no original of its volume: its members are pages of it");
        Codes(report).Should().Contain(PdfOperationCode.SignatureNotCarried);
        using (new PdfUnpacker(options => options.RefuseSignedMembers()).Analyze(document, cancellationToken: Token))
        {
        }

        new PdfUnpacker(options => options.RefuseSignedMembers().KeepCoverPages()).Invoking(unpacker => unpacker.Analyze(document, cancellationToken: Token))
            .Should().Throw<PdfSignatureInvalidationException>().WithMessage("The pages of the portfolio are signed*");
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_signed_portfolio_nested_in_another_is_unpacked_with_its_original_attached(bool certified, bool cover)
    {
        var nested = Signed(certified, portfolio: new PortfolioFile().Stored("one.pdf", One));
        using var document = Open(new PortfolioFile { Covers = [901] }.Stored("nested.pdf", nested).Stored("two.pdf", Two));

        var (volume, report, plan) = Unpack(document, options => { if (cover) { options.KeepCoverPages(); } });
        plan.Dispose();
        using var written = volume;

        Widths(written).Should().Equal(cover ? [901, 301, 101, 201, 202] : [101, 201, 202]);
        Bytes(written, "nested.pdf").Should().Equal(nested);
        written.Attachments.Should().ContainSingle();
        Codes(report).Should().ContainSingle(code => code == PdfOperationCode.SignatureNotCarried);
        Codes(report).Contains(PdfOperationCode.CertificationVoided).Should().Be(certified);
        new PdfUnpacker(options => options.RefuseSignedMembers()).Invoking(unpacker => unpacker.Analyze(document, cancellationToken: Token))
            .Should().Throw<PdfSignatureInvalidationException>().WithMessage($"The member \"nested.pdf\" is {(certified ? "certified" : "signed")}*");
    }

    [Fact]
    public void A_signature_left_out_with_a_portfolio_s_own_pages_is_reported_and_none_is_told_of_where_there_is_none()
    {
        using var signed = new PdfReader().Open(Signed(certified: true, portfolio: new PortfolioFile().Stored("one.pdf", One)));
        using var unsigned = Open(new PortfolioFile().Stored("one.pdf", One));

        var (first, report, plan) = Unpack(signed);
        plan.Dispose();
        first.Attachments.Should().BeEmpty("the caller holds the portfolio itself");
        first.Dispose();
        var (second, none, other) = Unpack(unsigned);
        other.Dispose();
        second.Dispose();

        Codes(report).Should().Equal(PdfOperationCode.PortfolioCoverDropped, PdfOperationCode.CertificationVoided, PdfOperationCode.SignatureNotCarried);
        report.Entries[2].Message.Should().Be("The portfolio was signed, by the signature field 600 0 R (Signature1): the volume does not carry the signature.");
        none.Entries.Should().ContainSingle().Which.Message.Should().NotContain("signature");
    }

    [Fact]
    public void A_file_attached_to_a_page_left_out_is_attached_to_the_volume_once()
    {
        var file = new PortfolioFile { PageEntries = "/AF [700 0 R] /Annots [<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 1 1] /FS 700 0 R >>]" }
            .Stored("one.pdf", One)
            .WithObject(700, "<< /Type /Filespec /F (note.txt) /UF (note.txt) /EF << /F 701 0 R >> >>")
            .WithObject(701, "<< /Type /EmbeddedFile /Length 4 >>\nstream\nnote\nendstream");
        using var document = Open(file);

        var (volume, _, plan) = Unpack(document);
        plan.Dispose();
        using var written = volume;

        Bytes(written, "note.txt").Should().Equal("note"u8.ToArray());
        written.Attachments.Should().ContainSingle();
    }

    [Fact]
    public void An_encrypted_portfolio_is_refused_and_one_nested_in_another_stays_attached()
    {
        var encrypted = Encrypted("/Collection << >>");
        using var document = new PdfReader(options => options.AcceptEncrypted()).Open(encrypted);
        using var holder = Open(new PortfolioFile().Stored("one.pdf", One).Stored("nested.pdf", encrypted));

        new PdfUnpacker().Invoking(unpacker => unpacker.Analyze(document, cancellationToken: Token)).Should().Throw<PdfEncryptedException>();

        // Whether it is a portfolio is not for a caller who cannot read it.
        using var plain = new PdfReader(options => options.AcceptEncrypted()).Open(Encrypted());
        new PdfUnpacker().Invoking(unpacker => unpacker.Analyze(plain, cancellationToken: Token)).Should().Throw<PdfEncryptedException>();

        foreach (var unpacker in new[] { new PdfUnpacker(), new PdfUnpacker(options => options.AssembleWith(assembly => assembly.ReadWith(reader => reader.AcceptEncrypted()))) })
        {
            using var plan = unpacker.Analyze(holder, cancellationToken: Token);
            plan.Members[1].Outcome.Should().Be(new PdfKeptAttachment(PdfKeptAttachmentReason.Encrypted));
        }
    }

    /// <summary>A document of one page, 301 wide, that holds a signature field, signed; certified where asked.</summary>
    private static byte[] Signed(bool certified, bool named = true, PortfolioFile? portfolio = null)
    {
        var reference = certified ? " /Reference [<< /TransformMethod /DocMDP /TransformParams << /P 1 >> >>]" : string.Empty;
        var file = portfolio ?? new PortfolioFile { Collection = null! };
        file.Covers = [301];
        file.Catalog = $"/AcroForm << /SigFlags 3 /Fields [600 0 R] >>{(certified ? " /Perms << /DocMDP 601 0 R >>" : string.Empty)}";
        return file
            .WithObject(600, $"<< /FT /Sig{(named ? " /T (Signature1)" : string.Empty)} /V 601 0 R >>")
            .WithObject(601, $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00>{reference} >>")
            .Build();
    }

    private static byte[] Claiming(int part, string level, bool signed = false)
    {
        var packet = $"<?xpacket begin='' id='W5M0MpCehiHzreSzNTczkc9d'?><x:xmpmeta xmlns:x='adobe:ns:meta/'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><rdf:Description rdf:about='' xmlns:pdfaid='http://www.aiim.org/pdfa/ns/id/' pdfaid:part='{part}' {(level.Length > 0 ? $"pdfaid:conformance='{level}'" : "pdfaid:rev='2020'")}/></rdf:RDF></x:xmpmeta><?xpacket end='w'?>";
        return new PortfolioFile { Collection = null!, Covers = [101], Catalog = $"/Metadata 500 0 R{(signed ? " /AcroForm << /SigFlags 3 /Fields [600 0 R] >>" : string.Empty)}" }
            .WithObject(600, "<< /FT /Sig /T (Signature1) /V 601 0 R >>")
            .WithObject(601, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> >>")
            .WithObject(500, $"<< /Type /Metadata /Subtype /XML /Length {packet.Length} >>\nstream\n{packet}\nendstream")
            .Build();
    }

    private static byte[] Encrypted(string catalog = "") => new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>")
        .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] >>")
        .WithObject(4, "<< /Filter /Standard /V 1 /R 2 /P -4 /O (0123456789abcdef0123456789abcdef) /U (0123456789abcdef0123456789abcdef) >>")
        .BuildClassic(1, trailerEntries: "/Encrypt 4 0 R /ID [(a) (b)]");

    /// <summary>A document of one page with a stream that takes <paramref name="length"/> bytes, which compress to little.</summary>
    private static byte[] Padded(int length) => new PortfolioFile { Collection = null!, Covers = [101] }
        .WithObject(500, $"<< /Length {length} >>\nstream\n{new string(' ', length)}\nendstream")
        .Build();

    private static byte[] Nested(int depth)
    {
        var file = PortfolioFile.Pages(100);

        for (var level = depth; level >= 0; level--)
        {
            file = new PortfolioFile { Covers = [900 + level] }.Stored("a.pdf", file).Stored("b.pdf", PortfolioFile.Pages(level + 1)).Build();
        }

        return file;
    }

    private static (PdfDocument Volume, PdfOperationReport Report, IPdfUnpackPlan Plan) Unpack(PdfDocument document, Action<PdfUnpackOptionsBuilder>? configure = null)
    {
        var unpacker = new PdfUnpacker(configure ?? (_ => { }));
        var plan = unpacker.Analyze(document, cancellationToken: Token);
        using var output = new MemoryStream();
        var report = unpacker.Write(plan, output, cancellationToken: Token);
        output.Length.Should().BePositive();
        var volume = new PdfReader().Open(output.ToArray());
        volume.Pages.Count.Should().Be(plan.PageCount);
        volume.Diagnostics.Should().BeEmpty();
        return (volume, report, plan);
    }

    private static List<int> Widths(PdfDocument document) => [.. document.Pages.Select(page => (int)page.MediaBox.Width)];

    private static List<string> Shown(PdfDocument document)
    {
        var shown = new List<string>();
        Add(document.Outline.Items, 0);
        return shown;

        void Add(IReadOnlyList<PdfOutlineItem> items, int depth)
        {
            foreach (var item in items)
            {
                var page = item.Target is PdfPageTarget target ? (int)target.Destination.Page + 1 : -1;
                shown.Add(string.Create(CultureInfo.InvariantCulture, $"{depth} {item.Title} @{page}"));
                Add(item.Children, depth + 1);
            }
        }
    }

    private static List<PdfOperationCode> Codes(PdfOperationReport report) => [.. report.Entries.Select(entry => entry.Code)];

    private static byte[] Bytes(PdfDocument document, string key) => Read(document.Attachments.Single(attachment => attachment.Key == key));

    private static byte[] Read(PdfAttachment attachment)
    {
        using var stream = attachment.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static PdfDocument Open(PortfolioFile file) => new PdfReader().Open(file.Build());

    /// <summary>A stream that says what it can do, and when it is cut.</summary>
    private sealed class Partial(bool reads, bool writes, bool seeks, Action? cut = null) : MemoryStream
    {
        public override void SetLength(long value)
        {
            base.SetLength(value);
            cut?.Invoke();
        }

        public override bool CanRead => reads;

        public override bool CanWrite => writes;

        public override bool CanSeek => seeks;
    }

    /// <summary>A storage of the caller's, which keeps the streams it opened and the longest one was.</summary>
    private sealed class Scratch
    {
        public List<MemoryStream> Streams { get; } = [];

        public int Reads => Streams.Sum(stream => ((Watched)stream).Reads);

        public long Highest => Streams.Max(stream => ((Watched)stream).Highest);

        public Stream Open()
        {
            Streams.Add(new Watched());
            return Streams[^1];
        }

        private sealed class Watched : MemoryStream
        {
            public long Highest { get; private set; }

            public int Reads { get; private set; }

            public override int Read(byte[] buffer, int offset, int count)
            {
                Reads++;
                return base.Read(buffer, offset, count);
            }

            public override void Write(byte[] buffer, int offset, int count)
            {
                base.Write(buffer, offset, count);
                Highest = Math.Max(Highest, Length);
            }
        }
    }
}
