using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's links between the pieces of a volume (#1116, <see cref="PieceLinks"/>): one that opens a part's file leads into the
/// document written; every other stays as it is, or is removed on request. Each is reported.
/// </summary>
public class PieceLinksTests
{
    [Theory]
    [InlineData("/S /GoToR /F (b.pdf) /D [1 /XYZ 5 6 2] /NewWindow true", "4 XYZ 5 6 2")]
    [InlineData("/S /GoToR /F (b.pdf) /D [1 /Fit]", "4 Fit")]
    [InlineData("/S /GoToR /F (b.pdf) /D [1 /Bogus]", "4 XYZ null null null")]
    [InlineData("/S /GoToR /F (b.pdf) /D [91 0 R 92 0 R 93 0 R 6 93 0 R]", "4 XYZ 5 6 5")]
    [InlineData("/S /GoToR /F (b.pdf)", "3 XYZ null null null")]
    [InlineData("/S /GoToR /F (b.pdf) /D null", "3 XYZ null null null")]
    [InlineData("/S /GoToR /F (b.pdf) /D 94 0 R", "3 XYZ null null null")]
    [InlineData("/S /GoToR /F (b.pdf#page=2)", "4 XYZ null null null")]
    [InlineData("/S /GoToR /F << /F (other.pdf) /UF (C:\\\\dossier\\\\B.PDF) >> /D (chapter)", "(chapter)")]
    [InlineData("/S /GoToR /F (b.pdf) /D /chapter", "(chapter)")]
    [InlineData("/S /Launch /F (../set/b.pdf)", "3 XYZ null null null")]
    [InlineData("/S /Launch /Win << /F (b.pdf) >>", "3 XYZ null null null")]
    [InlineData("/S /URI /URI (b.pdf#page=2) /IsMap false", "4 XYZ null null null")]
    [InlineData("/S /URI /URI (file:///x/y/b.pdf#nameddest=chapter)", "(chapter)")]
    [InlineData("/S /URI /URI (./b.pdf#chapter)", "(chapter)")]
    [InlineData("/S /URI /URI (b.pdf#nameddest=cl%C3%A9)", "(cl%C3%A9)")]
    [InlineData("/S /URI /URI (b.pdf#caf%C3%A9)", "(caf\u00C3\u00A9)")]
    [InlineData("/S /URI /URI (b.pdf#page=2&zoom=150,10,20)", "4 XYZ null null 1.5")]
    [InlineData("/S /URI /URI (b.pdf#page=2#view=FitH,10)", "4 FitH null")]
    [InlineData("/S /URI /URI (b.pdf#view=Fit)", "3 Fit")]
    [InlineData("/S /URI /URI (b.pdf#viewrect=1,2,3,4)", "3 XYZ null null null")]
    [InlineData("/S /URI /URI (b.pdf#page=1&nameddest=chapter)", "(chapter)")]
    [InlineData("/S /GoToR /F 95 0 R /D 96 0 R", "4 Fit")]
    [InlineData("/S /Launch /F << /F 97 0 R >>", "3 XYZ null null null")]
    public void A_link_that_opens_a_part_leads_into_the_document_written(string action, string leads)
    {
        using var a = PdfSplitterTests.Document(3, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << {action} >>")),
            (91, "1"), (92, "/XYZ"), (93, "5"), (95, "<< /Type /Filespec /F (b.pdf) >>"), (96, "[1 /Fit]"), (97, "(b.pdf)"));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal(leads);
        var led = Actions(volume, 0)[0];
        led.Keys().Should().BeEquivalentTo("S", "D");
        report.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.LinkMadeInternal && entry.Part == 0 && entry.PageIndex == (PdfPageIndex)0 && entry.ObjectId == new PdfObjectId(90, 0));
        report[0].Message.Should().Match("A link on page 0 opened the file '?.*', part 1: it leads to it in the document written.");
    }

    [Theory]
    [InlineData("/S /GoToR /F (b.pdf) /D [7 /Fit]", "at page 7, which was not copied")]
    [InlineData("/S /GoToR /F (b.pdf) /D [-1 /Fit]", "at page -1, which was not copied")]
    [InlineData("/S /GoToR /F (b.pdf) /D [99999999999 /Fit]", "at page 99999999999, which was not copied")]
    [InlineData("/S /GoToR /F (b.pdf) /D /page3D9", "at the named destination /page3D9, which it does not hold")]
    [InlineData("/S /GoToR /F (b.pdf) /D [10 0 R /Fit]", "at a destination that names no page of another file")]
    [InlineData("/S /GoToR /F (b.pdf) /D []", "at a destination that names no page of another file")]
    [InlineData("/S /URI /URI (b.pdf#page=8)", "at page 7, which was not copied")]
    [InlineData("/S /URI /URI (b.pdf#page0)", "at the named destination (page0), which it does not hold")]
    [InlineData("/S /URI /URI (b.pdf#nameddest=lacking)", "at the named destination (lacking), which it does not hold")]
    public void A_place_the_part_lacks_leads_to_its_first_page_and_is_told(string action, string lost)
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << {action} >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal("1 XYZ null null null");
        report.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LinkDestinationMissing);
        report[0].Message.Should().Be($"A link on page 0 opened the file 'b.pdf', part 1, {lost}: it leads to that part's first page.");
    }

    [Theory]
    [InlineData("/S /GoToR /F (c.pdf) /D [1 /Fit]")]
    [InlineData("/S /Launch /F (c.pdf)")]
    [InlineData("/S /URI /URI (c.pdf#page=2)")]
    public void A_link_to_a_file_that_is_no_part_stays_or_is_removed_as_asked(string action)
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << {action} >>")));
        using var b = Piece();
        PdfAssemblyPart[] parts = [Part(a, "a.pdf"), Part(b, "b.pdf")];

        var (kept, told) = Assemble(parts);
        var (removed, lost) = Assemble(parts, new PdfAssemblyOptions { PieceLinks = PdfPieceLinks.Internal(unresolved: PdfUnresolvedPieceLinks.Remove) });

        Actions(kept, 0)[0].GetName(PdfName.Get("S"))!.Value.Should().NotBe("GoTo");
        told.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.LinkUnresolved && entry.Message == "A link on page 0 opens the file 'c.pdf', none of the parts: it was left as it is.");
        removed.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
        lost.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.LinkRemoved && entry.Message == "A link on page 0 went to the file 'c.pdf', none of the parts: it was left out.");
    }

    [Fact]
    public void A_name_two_parts_answer_to_is_nobodys_and_its_link_stays_even_where_unresolved_ones_are_removed()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /GoToR /F (b.pdf) >>")));
        using var b = Piece();
        using var other = Piece();

        var (volume, report) = Assemble(
            [Part(a, "a.pdf"), Part(b, "one/b.pdf"), Part(other, "two/B.pdf")],
            new PdfAssemblyOptions { PieceLinks = PdfPieceLinks.Internal(unresolved: PdfUnresolvedPieceLinks.Remove) });

        Actions(volume, 0)[0].GetName(PdfName.Get("S"))!.Value.Should().Be("GoToR");
        report.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkAmbiguous)
            .Which.Message.Should().Be("A link on page 0 opens the file 'b.pdf', a name that several files have, parts or members of a portfolio left attached: it was left as it is.");
    }

    [Fact]
    public void By_whole_path_files_of_one_name_in_two_folders_are_told_apart()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R 91 0 R]"), (90, Link("/A << /S /GoToR /F (two/x/../b.pdf) >>")), (91, Link("/A << /S /GoToR /F (b.pdf) >>")));
        using var b = Piece();
        using var other = Piece();

        var (volume, report) = Assemble(
            [Part(a, "a.pdf"), Part(b, "one/b.pdf"), Part(other, "two/b.pdf")],
            new PdfAssemblyOptions { PieceLinks = PdfPieceLinks.Internal(PdfPieceLinkMatching.RelativePath) });

        Led(volume, 0)[0].Should().Be("4 XYZ null null null");
        report.Where(entry => entry.Part == 0).Select(entry => entry.Code).Should().Equal(PdfOperationCode.LinkMadeInternal, PdfOperationCode.LinkUnresolved);
    }

    [Fact]
    public void Left_untouched_no_link_changes_and_none_is_reported()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /GoToR /F (b.pdf) >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")], new PdfAssemblyOptions { PieceLinks = PdfPieceLinks.Untouched });

        Actions(volume, 0)[0].GetName(PdfName.Get("S"))!.Value.Should().Be("GoToR");
        report.Should().BeEmpty();
    }

    [Fact]
    public void A_name_that_collides_is_followed_to_the_part_it_was_named_in()
    {
        using var a = PdfSplitterTests.Document(2, "/Names << /Dests << /Names [(chapter) [10 0 R /Fit]] >> >>", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /GoToR /F (b.pdf) /D (chapter) >>")));
        using var b = Piece();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        var name = Actions(volume, 0)[0].Get(PdfName.Get("D"))!;
        ((PdfString)name).ToText().Should().NotBe("chapter");
        new DestinationReader(volume).Read(name)!.Page.Should().Be((PdfPageIndex)3);
    }

    [Fact]
    public void A_name_whose_page_was_not_copied_and_a_page_left_out_lead_to_the_first_page_copied()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R 91 0 R 92 0 R]"),
            (90, Link("/A << /S /GoToR /F (b.pdf) /D (chapter) >>")), (91, Link("/A << /S /GoToR /F (b.pdf) /D [1 /Fit] >>")), (92, Link("/A << /S /GoToR /F (b.pdf) /D [2 /Fit] >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), PdfAssemblyPart.FromDocument(b, part => part.KnownAs("b.pdf").Take(PdfPageSelection.Parse("3,1")))]);

        Led(volume, 0).Should().Equal("1 XYZ null null null", "1 XYZ null null null", "1 Fit");
        report.Where(entry => entry.Part == 0).Select(entry => entry.Code).Should().Equal(
            PdfOperationCode.LinkDestinationMissing, PdfOperationCode.LinkDestinationMissing, PdfOperationCode.LinkMadeInternal);
        report.First(entry => entry.Part == 0).Message.Should().Contain("at the named destination (chapter), whose page 1 was not copied:");
    }

    [Fact]
    public void A_document_given_as_several_parts_is_one_piece_wherever_the_page_is()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R 91 0 R]"), (90, Link("/A << /S /GoToR /F (b.pdf) /D [0 /Fit] >>")), (91, Link("/A << /S /GoToR /F (b.pdf) >>")));
        using var b = Piece();

        var (volume, _) = Assemble([
            PdfAssemblyPart.FromDocument(b, part => part.KnownAs("b.pdf").Take(PdfPageSelection.Parse("3"))),
            Part(a, "a.pdf"),
            PdfAssemblyPart.FromDocument(b, part => part.KnownAs("b.pdf").Take(PdfPageSelection.Parse("1")))]);

        Led(volume, 1).Should().Equal("2 Fit", "0 XYZ null null null");
    }

    [Fact]
    public void A_button_a_bookmark_and_an_action_run_after_another_lead_into_the_document_too()
    {
        using var a = PdfSplitterTests.Document(1, "/Outlines 93 0 R", (10, "/Annots [90 0 R 91 0 R]"),
            (90, "<< /Type /Annot /Subtype /Screen /Rect [0 0 1 1] /A << /S /Launch /F (b.pdf) >> >>"),
            (91, Link("/A << /S /URI /URI (https://example.org/b.pdf) /Next [<< /S /GoToR /F (b.pdf) /D [1 /Fit] /Next << /S /GoTo /D [10 0 R /Fit] >> >>] >>")),
            (93, "<< /First 94 0 R /Last 94 0 R >>"), (94, "<< /Title (t) /Parent 93 0 R /A << /S /GoToR /F (b.pdf) /D [2 /Fit] >> >>"));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        var actions = Actions(volume, 0);
        Leads(volume, actions[0]).Should().Be("1 XYZ null null null");
        actions[1].GetName(PdfName.Get("S"))!.Value.Should().Be("URI");
        var next = ((PdfArray)actions[1].Get(PdfName.Get("Next"))!)[0].AsDictionary()!;
        Leads(volume, next).Should().Be("2 Fit");
        Leads(volume, next.GetDictionary(PdfName.Get("Next"))!).Should().Be("0 Fit", "what runs after it is rewritten as ever");
        volume.Outline.Items[0].Target.Should().BeOfType<PdfPageTarget>().Which.Destination.Page.Should().Be((PdfPageIndex)3);
        report.Select(entry => entry.Message).Should().BeEquivalentTo(
            "An annotation on page 0 opened the file 'b.pdf', part 1: it leads to it in the document written.",
            "A bookmark opened the file 'b.pdf', part 1: it leads to it in the document written.");
    }

    [Fact]
    public void A_link_whose_own_destination_a_viewer_opens_instead_is_not_reported_for_its_action()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link("/Dest [10 0 R /Fit] /A << /S /GoToR /F (c.pdf) >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")], new PdfAssemblyOptions { PieceLinks = PdfPieceLinks.Internal(unresolved: PdfUnresolvedPieceLinks.Remove) });

        Actions(volume, 0).Should().HaveCount(1);
        report.Should().BeEmpty();
    }

    [Theory]
    [InlineData("https://example.org/dossier/", false)]
    [InlineData("file:///dossier/", true)]
    [InlineData("dossier/", true)]
    public void A_relative_address_is_a_servers_where_the_document_says_its_base_is(string address, bool made)
    {
        using var a = PdfSplitterTests.Document(1, $"/URI << /Base ({address}) >>", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /URI /URI (b.pdf) >>")));
        using var b = Piece();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Actions(volume, 0)[0].GetName(PdfName.Get("S"))!.Value.Should().Be(made ? "GoTo" : "URI");
    }

    [Fact]
    public void Files_link_by_their_own_names_opened_again_for_the_copy_and_written_the_same_each_time()
    {
        var folder = Directory.CreateTempSubdirectory("pieces");

        try
        {
            var (first, second) = (Path.Combine(folder.FullName, "a.pdf"), Path.Combine(folder.FullName, "b.pdf"));
            using (var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link("/A 91 0 R")), (91, "<< /S /GoToR /F (b.pdf) /D 92 0 R >>"), (92, "(chapter)")))
            using (var b = PdfSplitterTests.Document(3, "/Dests << /chapter [12 0 R /Fit] >>", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /Launch /F (A.PDF) >>"))))
            using (var one = File.Create(first))
            using (var two = File.Create(second))
            {
                _ = a.Save(one);
                _ = b.Save(two);
            }

            var assembler = new PdfAssembler();
            var (output, again) = (new MemoryStream(), new MemoryStream());
            _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(first), PdfAssemblyPart.FromFile(second)]), output);
            _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromFile(first), PdfAssemblyPart.FromFile(second)]), again);

            again.ToArray().Should().Equal(output.ToArray());
            using var volume = new PdfReader().Open(output.ToArray());
            Led(volume, 0).Should().Equal("(chapter)");
            Led(volume, 1).Should().Equal("0 XYZ null null null");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("/S /GoToR /F (b.pdf) /D 95 0 R")]
    [InlineData("/S /GoToR /F 97 0 R /D 95 0 R")]
    [InlineData("/S /URI /URI 96 0 R")]
    [InlineData("/S /GoToR /F 96 0 R")]
    [InlineData("/S /GoToR /F << /F 96 0 R >>")]
    [InlineData("/S /Launch /Win << /F 96 0 R >>")]
    [InlineData("/S /GoToR /F 98 0 R")]
    public void What_links_share_is_written_once_however_many_name_it(string action)
    {
        const int Links = 400;
        var name = new string('n', 16_000);
        using var a = PdfSplitterTests.Document(1, "", [
            (10, $"/Annots [{string.Concat(Enumerable.Range(0, Links).Select(link => $"{100 + link} 0 R "))}]"),
            .. Enumerable.Range(0, Links).Select(link => (100 + link, Link($"/A << {action} >>"))),
            (95, $"({name})"), (96, $"(b.pdf#nameddest={name})"), (97, "<< /F (b.pdf) >>"), (98, $"<< /F (b.pdf#{name}) >>")]);
        using var b = PdfSplitterTests.Document(2, $"/Names << /Dests << /Names [({name}) [12 0 R /Fit]] >> >>");
        var output = new MemoryStream();
        var assembler = new PdfAssembler();

        _ = assembler.Write(assembler.Analyze([Part(a, "a.pdf"), Part(b, "b.pdf")]), output);

        output.Length.Should().BeLessThan(200_000);
        using var volume = new PdfReader().Open(output.ToArray());
        Led(volume, 0).Should().OnlyContain(led => led == $"({name})");
    }

    /// <summary>
    /// The files embedded: <c>key</c> is <c>b.pdf</c>, <c>&lt;3&gt;b.pdf</c> goes by its key alone, and the third annotation of the
    /// second page, <c>clip</c>, holds <c>b.pdf</c> too.
    /// </summary>
    [Theory]
    [InlineData("/T << /R /C /N (key) >> /D [1 /Fit]", "4 Fit")]
    [InlineData("/T << /R /C /N (<3>b.pdf) >>", "3 XYZ null null null")]
    [InlineData("/T << /R /C /N (b.pdf) >>", "3 XYZ null null null")]
    [InlineData("/T << /R /C /P 1 /A 0 >> /D (chapter)", "(chapter)")]
    [InlineData("/T << /R /C /P (second) /A (clip) >>", "3 XYZ null null null")]
    [InlineData("/T << /R /C /N (other.pdf) /T << /R /C /N (b.pdf) >> >>", "3 XYZ null null null")]
    [InlineData("/T << /R /P /T << /R /C /N (b.pdf) >> >>", "3 XYZ null null null")]
    [InlineData("/T << /R /C /N (key) /T << /R /C /N (x) /T << /R /P >> >> >>", "3 XYZ null null null")]
    [InlineData("/F (outer.pdf) /T << /R /C /N (b.pdf) >>", "3 XYZ null null null")]
    [InlineData("/F (b.pdf) /D [2 /Fit]", "5 Fit")]
    [InlineData("/T 95 0 R", "3 XYZ null null null")]
    public void A_link_to_an_embedded_file_that_is_a_part_leads_to_it(string action, string leads)
    {
        using var a = Embedding(Link($"/A << /S /GoToE {action} /NewWindow true >>"));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal(leads);
        Actions(volume, 0)[0].Keys().Should().BeEquivalentTo("S", "D");
        report.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LinkMadeInternal);
    }

    [Theory]
    [InlineData("/T << /R /P >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /N (key) /T << /R /P >> >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /Bogus /N (b.pdf) >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P 9 /A 0 >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P 0 /A 7 >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P 1 /A (lacking) >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P 2 /A 0 >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P 3 /A 0 >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P -1 /A 0 >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P 1 /A 2 >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /P 1 /A -1 >>", "an embedded file its action does not name")]
    [InlineData("/T << /R /P /T << /R /C /N (key) >> >>", "the file 'key'")]
    [InlineData("/T << /R /C /N (x) /T << /R /C /N (key) >> >>", "the file 'key'")]
    [InlineData("/T 96 0 R", "an embedded file its action does not name")]
    [InlineData("", "an embedded file its action does not name")]
    [InlineData("/T << /R /C /N (c.pdf) >>", "the file 'c.pdf'")]
    [InlineData("/F (outer.pdf) /T << /R /C /N (key) >>", "the file 'key'")]
    public void A_link_to_an_embedded_file_that_is_no_part_stays_even_where_unresolved_ones_are_removed(string action, string opens)
    {
        using var a = Embedding(Link($"/A << /S /GoToE {action} >>"));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")], new PdfAssemblyOptions { PieceLinks = PdfPieceLinks.Internal(unresolved: PdfUnresolvedPieceLinks.Remove) });

        Led(volume, 0).Should().Equal("GoToE");
        report.Should().ContainSingle().Which.Message.Should().Be($"A link on page 0 opens {opens}, none of the parts: it was left as it is.");
    }

    [Fact]
    public void Chains_that_share_their_end_are_read_once_each()
    {
        const int Links = 5_000;
        using var a = PdfSplitterTests.Document(1, "", [
            (10, $"/Annots [{string.Concat(Enumerable.Range(0, Links).Select(link => $"{100 + link} 0 R "))}]"),
            .. Enumerable.Range(0, Links).Select(link => (100 + link, Link($"/A << /S /GoToE /T {10_000 + link} 0 R >>"))),
            .. Enumerable.Range(0, Links).Select(link => (10_000 + link, link < Links - 1 ? $"<< /R /C /N (x) /T {10_001 + link} 0 R >>" : "<< /R /C /N (b.pdf) >>"))]);
        using var b = Piece();
        var before = GC.GetAllocatedBytesForCurrentThread();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(200 << 20, "12.5 million links are read otherwise, and weigh 600 MB");
        Led(volume, 0).Should().HaveCount(Links).And.OnlyContain(led => led == "1 XYZ null null null");
    }

    /// <summary>What thousands of actions share is decoded once: read for each, it allocates gigabytes, for a file of half a megabyte.</summary>
    [Theory]
    [InlineData("<< /S /GoToR /F 95 0 R >>")]
    [InlineData("<< /S /GoToR /F << /F 95 0 R >> >>")]
    [InlineData("<< /S /GoToR /F 96 0 R >>")]
    [InlineData("<< /S /URI /URI 95 0 R >>")]
    [InlineData("<< /S /GoToE /T << /R /C /N 95 0 R >> >>")]
    [InlineData("<< /S /GoToE /T << /R /C /N (key) >> >>")]
    [InlineData("<< /S /GoToE /T << /R /C /P 0 /A (clip) >> >>")]
    [InlineData("<< /S /GoToE /T << /R /C /P (lacking) /A 0 >> >>")]
    [InlineData("<< /S /GoToE /T 97 0 R >>")]
    [InlineData("<< /S /GoToE /T << /R /P /T << /R /C /T 97 0 R >> >> >>")]
    [InlineData("<< /S /GoToE /T << /R /C /P 95 0 R /A 0 >> >>")]
    [InlineData("<< /S /GoToE /T << /R /C /P 0 /A 95 0 R >> >>")]
    [InlineData("94 0 R")]
    public void What_links_share_is_read_once_however_many_name_it(string action)
    {
        const int Links = 4_000;
        var name = string.Concat(Enumerable.Repeat("a/", 2_000)) + "c.pdf#" + new string('n', 12_000);
        using var a = PdfSplitterTests.Document(1, $"/Names << /EmbeddedFiles << /Names [(key) 96 0 R {string.Concat(Enumerable.Repeat("95 0 R 96 0 R ", Links))}] >> /Dests << /Names [{string.Concat(Enumerable.Range(0, 2_000).Select(key => $"(z{key:D8}) [10 0 R /Fit] "))}] >> >>", [
            (10, $"/Annots [{string.Concat(Enumerable.Range(0, Links).Select(link => $"{100 + link} 0 R "))} 98 0 R]"),
            .. Enumerable.Range(0, Links).Select(link => (100 + link, Link($"/A {action}"))),
            (94, $"<< /S /URI /URI ({name}) >>"), (95, $"({name})"), (96, $"<< /F ({name}) >>"), (97, $"<< /R /C /N ({name}) >>"), (98, "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 1 1] /NM (clip) /FS 96 0 R >>")]);
        using var b = Piece();
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([Part(a, "a.pdf"), Part(b, "b.pdf")]);
        var before = GC.GetAllocatedBytesForCurrentThread();

        _ = assembler.Write(plan, new MemoryStream());

        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(64 << 20);
    }

    [Fact]
    public void Long_names_that_start_alike_are_told_apart()
    {
        var name = new string('n', 300);
        using var a = PdfSplitterTests.Document(1, $"/Names << /EmbeddedFiles << /Names [({name}1) << /Type /Filespec /UF (c.pdf) >> ({name}2) << /Type /Filespec /UF (b.pdf) >>] >> >>",
            (10, "/Annots [90 0 R]"), (90, Link($"/A << /S /GoToE /T << /R /C /N ({name}2) >> >>")));
        using var b = Piece();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal("1 XYZ null null null");
    }

    /// <summary>One string, <c>b%2Epdf</c>, is <c>b.pdf</c> as an address, and a file of another name as a path.</summary>
    [Fact]
    public void A_string_that_is_an_address_and_a_path_is_read_as_each()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R 91 0 R]"),
            (90, Link("/A << /S /URI /URI 95 0 R >>")), (91, Link("/A << /S /GoToR /F << /F 95 0 R >> >>")), (95, "(b%2Epdf)"));
        using var b = Piece();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal("1 XYZ null null null", "GoToR");
    }

    [Fact]
    public void What_runs_after_a_link_to_a_part_leads_to_its_own_too()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /GoToR /F (b.pdf) /Next << /S /GoToR /F (c.pdf) /D [0 /Fit] >> >>")));
        using var b = Piece();
        using var c = Piece();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf"), Part(c, "c.pdf")]);

        var next = Actions(volume, 0)[0].Get(PdfName.Get("Next")).AsDictionary()!;
        next.Keys().Should().BeEquivalentTo("S", "D");
        next.Get(PdfName.Get("D")).AsArray()![0].Should().BeOfType<PdfReference>().Which.Id.Should().Be(volume.Pages[(PdfPageIndex)(1 + b.Pages.Count)].Id);
    }

    [Fact]
    public void A_link_a_page_lists_twice_is_told_once()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R 90 0 R]"), (90, Link("/A << /S /GoToR /F (b.pdf) >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().HaveCount(2);
        report.Should().ContainSingle();
    }

    /// <summary>A number after sixty zeros is none a producer writes: the name is looked for alone, and not read.</summary>
    [Fact]
    public void A_name_longer_than_a_page_s_is_not_read_as_one()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << /S /GoToR /F (b.pdf) /D (page{new string('0', 60)}2) >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal("1 XYZ null null null");
        report.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LinkDestinationMissing);
    }

    /// <summary>A name in two bytes a character is that of the key in one, which is what is written.</summary>
    [Theory]
    [InlineData(DestinationMap.MaxRepeated, "/S /GoToR /F (b.pdf)", false)]
    [InlineData(DestinationMap.MaxRepeated + 1, "/S /GoToR /F (b.pdf)", true)]
    [InlineData(DestinationMap.MaxRepeated, "/S /GoTo", false)]
    [InlineData(DestinationMap.MaxRepeated + 1, "/S /GoTo", true)]
    public void A_key_is_an_object_of_its_own_past_a_length(int length, string action, bool shared)
    {
        var name = new string('n', length);
        var names = $"/Names << /Dests << /Names [({name}) [10 0 R /Fit]] >> >>";
        using var a = PdfSplitterTests.Document(1, action == "/S /GoTo" ? names : "", (10, "/Annots [90 0 R]"), (90, Link($"/A << {action} /D <FEFF{string.Concat(Enumerable.Repeat("006E", length))}> >>")));
        using var b = PdfSplitterTests.Document(1, action == "/S /GoTo" ? "" : names);

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        (Actions(volume, 0)[0].GetRaw(PdfName.Get("D")) is PdfReference).Should().Be(shared);
    }

    [Fact]
    public void A_destination_two_links_share_leads_into_the_part_of_each()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R 91 0 R]"),
            (90, Link("/A << /S /GoToR /F (b.pdf) /D 95 0 R >>")), (91, Link("/A << /S /GoToR /F (c.pdf) /D 95 0 R >>")), (95, "[1 /Fit]"));
        using var b = Piece();
        using var c = Piece();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf"), Part(c, "c.pdf")]);

        Led(volume, 0).Should().Equal("2 Fit", $"{b.Pages.Count + 2} Fit");
    }

    /// <summary>Each link of a chain and each annotation looked at is a step the caller's token may stop.</summary>
    [Theory]
    [InlineData(1_000, 0, 1_000)]
    [InlineData(1, 1_000, 1_001)]
    public void What_a_chain_and_a_page_s_annotations_cost_is_counted_as_it_is_read(int chain, int annotations, int least)
    {
        using var document = PdfSplitterTests.Document(1, "", [
            (10, $"/Chain 1000 0 R /Annots [{string.Concat(Enumerable.Range(0, annotations).Select(at => $"<< /NM (n{at}) >> "))}]"),
            .. Enumerable.Range(0, chain).Select(link => (1_000 + link, link < chain - 1 ? $"<< /R /C /N (x) /T {1_001 + link} 0 R >>" : "<< /R /C /P 0 /A (lacking) >>"))]);
        var target = new EmbeddedTarget(new DestinationMap(document.Reader, document.Pages.Listed(), new Dictionary<PdfObjectId, PdfObjectId>(), []), document);
        document.Reader.BeginOperation(new OperationMonitor(CancellationToken.None));

        // The chain as each of two actions holds it, the first link in the action itself.
        _ = target.Read(document.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("Chain")), elsewhere: false);
        _ = target.Read(document.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("Chain")), elsewhere: false);

        var looked = document.Reader.Monitor.Checks;
        document.Reader.EndOperation();
        looked.Should().BeInRange(least, least + 100, "what two chains share is read once");
    }

    [Theory]
    [InlineData("/S /GoToR /F (b.pdf) /D (x)")]
    [InlineData("/S /URI /URI (b.pdf#x)")]
    [InlineData("/S /GoTo /D (x)")]
    public void A_long_key_a_short_name_reads_as_is_written_once(string action)
    {
        const int Links = 200;
        var names = $"/Names << /Dests << /Names [<FEFF{string.Concat(Enumerable.Repeat("001B0065006E001B", 5_000))}0078> [10 0 R /Fit]] >> >>";
        using var a = PdfSplitterTests.Document(1, names, [
            (10, $"/Annots [{string.Concat(Enumerable.Range(0, Links).Select(link => $"{100 + link} 0 R "))}]"),
            .. Enumerable.Range(0, Links).Select(link => (100 + link, Link($"/A << {action} >>")))]);
        using var b = PdfSplitterTests.Document(1, names);
        var output = new MemoryStream();
        var assembler = new PdfAssembler();

        _ = assembler.Write(assembler.Analyze([Part(a, "a.pdf"), Part(b, "b.pdf")]), output);

        output.Length.Should().BeLessThan(2_000_000, "the key weighs 40,000 bytes, and 200 links name it");
    }

    /// <summary>Chrome's key of <c>id="fig:été (1)"</c>, and the address it writes for a link to it.</summary>
    [Theory]
    [InlineData("b.pdf#fig:%C3%A9t%C3%A9%20(1)")]
    [InlineData("b.pdf#nameddest=fig:%C3%A9t%C3%A9%20(1)")]
    [InlineData("b.pdf#fig%3A%C3%A9t%C3%A9%20%281%29")]
    public void A_name_is_found_as_a_browser_writes_it(string address)
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << /S /URI /URI ({address}) >>")));
        using var b = PdfSplitterTests.Document(3, "/Names << /Dests << /Names [(fig:%C3%A9t%C3%A9%20(1)) [12 0 R /Fit]] >> >>");

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);
        var (_, partial) = Assemble([Part(a, "a.pdf"), PdfAssemblyPart.FromDocument(b, part => part.KnownAs("b.pdf").Take(PdfPageSelection.Parse("1")))]);

        Led(volume, 0).Should().Equal("(fig:%C3%A9t%C3%A9%20(1))");
        report.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LinkMadeInternal);
        partial.Single(entry => entry.Code == PdfOperationCode.LinkDestinationMissing).Message.Should().Contain("whose page 1 was not copied");
    }

    /// <summary>Chromium writes a name and a link to it as the page's own href does, escaped by <c>encodeURIComponent</c> or not.</summary>
    [Theory]
    [InlineData("fig%3A1", "fig%3A1")]
    [InlineData("nameddest=a%2Fb&zoom=100", "a%2Fb")]
    [InlineData("q%26a", "q%26a")]
    [InlineData("100%25", "100%25")]
    [InlineData("caf%C3%A9%3A", "caf%C3%A9%3A")]
    [InlineData("a&b", "a&b")]
    [InlineData("\u00C3\u00A9%3A", "%C3%A9%3A")]
    public void A_name_is_found_as_the_address_writes_it(string fragment, string key)
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << /S /URI /URI (b.pdf#{fragment}) >>")));
        using var b = PdfSplitterTests.Document(3, $"/Names << /Dests << /Names [({key}) [12 0 R /Fit]] >> >>");

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal($"({key})");
    }

    /// <summary>Two names can read as one text: a destination is found by its bytes, as a viewer finds it.</summary>
    [Fact]
    public void The_page_of_an_annotation_is_found_by_the_bytes_of_its_destination_s_name()
    {
        static string Attached(string file) => $"/Annots [<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 1 1] /FS << /F ({file}) >> >>]";
        using var a = PdfSplitterTests.Document(3, "/Names << /Dests << /Names [(c) [12 0 R /Fit] <FEFF0063> [14 0 R /Fit]] >> >>",
            (10, "/Annots [90 0 R 91 0 R 92 0 R]"), (12, Attached("b.pdf")), (14, Attached("d.pdf")), (95, "(c)"), (96, "<FEFF0063>"),
            (90, Link("/A << /S /GoToE /T << /R /C /P 95 0 R /A 0 >> >>")),
            (91, Link("/A << /S /GoToE /T << /R /C /P 96 0 R /A 0 >> >>")),
            (92, Link("/A << /S /GoToE /T << /R /C /P (c) /A 0 >> >>")));
        using var b = Piece();
        using var d = Piece();

        var (_, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf"), Part(d, "d.pdf")]);

        report.Select(entry => entry.Message.Contains("'b.pdf'", StringComparison.Ordinal) ? "b" : entry.Message.Contains("'d.pdf'", StringComparison.Ordinal) ? "d" : entry.Message).Should().Equal("b", "d", "b");
    }

    /// <summary>A link no system can follow is told as any other that is none of the parts, however long what it names.</summary>
    [Fact]
    public void Of_a_link_however_long_the_report_says_what_became()
    {
        var name = new string('n', 100_000);
        using var a = PdfSplitterTests.Document(1, "/Names << /EmbeddedFiles << /Names [(" + name + ") << /F (b.pdf) >>] >> >>",
            (10, $"/Annots [90 0 R 91 0 R 92 0 R 93 0 R 94 0 R <</Type/Annot/Subtype/FileAttachment/Rect[0 0 1 1]/NM({name})/FS<</F(b.pdf)>> >>]"),
            (90, Link($"/A << /S /GoToR /F ({name}.pdf) >>")),
            (91, Link($"/A << /S /URI /URI (b.pdf#{name}) >>")),
            (92, Link($"/A << /S /GoToR /F ({string.Concat(Enumerable.Repeat("a/", 100_000))}b.pdf) >>")),
            (93, Link($"/A << /S /GoToE /T << /R /C /N ({name}) >> >>")),
            (94, Link($"/A << /S /GoToE /T << /R /C /P 0 /A ({name}) >> >>")));
        using var b = Piece();

        var (_, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        report.Where(entry => entry.Code.Value.StartsWith("link.", StringComparison.Ordinal)).Select(entry => entry.Code).Should().Equal(
            PdfOperationCode.LinkUnresolved, PdfOperationCode.LinkDestinationMissing, PdfOperationCode.LinkMadeInternal, PdfOperationCode.LinkMadeInternal, PdfOperationCode.LinkMadeInternal);
        report.Should().OnlyContain(entry => entry.Message.Length < 1_000);
    }

    [Fact]
    public void Annotations_of_pages_that_are_no_objects_are_each_page_s()
    {
        const string attachment = "<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 1 1] /NM (x) /FS << /F ({0}.pdf) >> >>";
        static string Page(string annotations) => $"<< /Type /Page /Parent 2 0 R /Annots [{annotations}] >>";
        var held = new TestPdfBuilder();
        held.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        held.WithObject(2, "<< /Type /Pages /Count 3 /MediaBox [0 0 9 9] /Kids [10 0 R "
            + Page(attachment.Replace("{0}", "one", StringComparison.Ordinal)) + " " + Page(attachment.Replace("{0}", "b", StringComparison.Ordinal)) + "] >>");
        held.WithObject(10, Page(Link("/A << /S /GoToE /T << /R /C /P 1 /A (x) >> >>") + " " + Link("/A << /S /GoToE /T << /R /C /P 2 /A (x) >> >>")));
        using var a = new PdfReader().Open(held.BuildClassic(rootNumber: 1));
        using var b = Piece();

        var (_, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        report.Where(entry => entry.Code.Value.StartsWith("link.", StringComparison.Ordinal)).Select(entry => entry.Code)
            .Should().Equal(PdfOperationCode.LinkUnresolved, PdfOperationCode.LinkMadeInternal);
    }

    private static PdfDocument Embedding(string link) => PdfSplitterTests.Document(3,
        "/Names << /EmbeddedFiles << /Names [(<3>b.pdf) << /Type /Filespec >> (key) 97 0 R <FEFF006B00650079> << /Type /Filespec /UF (c.pdf) >>] >> /Dests << /Names [(second) [12 0 R /Fit]] >> >>",
        (10, "/Annots [90 0 R]"), (12, "/Annots 98 0 R"), (90, link),
        (95, "<< /R /C /N (key) >>"), (96, "<< /R /C /N (key) /T 96 0 R >>"), (97, "<< /Type /Filespec /UF (B.pdf) >>"),
        (98, "[<< /Type /Annot /Subtype /FileAttachment /Rect [0 0 1 1] /NM (clip) /FS 97 0 R >> << /Type /Annot /Subtype /FileAttachment /Rect [0 0 1 1] /NM (clip) /FS << /Type /Filespec /UF (c.pdf) >> >>]"));

    [Theory]
    [InlineData("/S /GoToR /F (http://example.org/b.pdf)")]
    [InlineData("/S /Launch /F << /F (http://example.org/b.pdf) >>")]
    public void A_file_of_a_server_is_no_part_whatever_its_name(string action)
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << {action} >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Actions(volume, 0)[0].ContainsKey(PdfName.Get("F")).Should().BeTrue();
        report.Should().BeEmpty();
    }

    [Fact]
    public void The_address_a_link_had_stays_an_address()
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /GoToR /F (b.pdf) >> /PA << /S /URI /URI (b.pdf) >>")));
        using var b = Piece();

        var (volume, _) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal("1 XYZ null null null");
        ((PdfArray)volume.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!)[0].AsDictionary()!.GetDictionary(PdfName.Get("PA"))!
            .GetName(PdfName.Get("S"))!.Value.Should().Be("URI");
    }

    [Theory]
    [InlineData("/S /GoToR /F (b.pdf) /D /page3D2", "/page3D2")]
    [InlineData("/S /GoToR /F (b.pdf) /D (Page2)", "(Page2)")]
    [InlineData("/S /URI /URI (b.pdf#page3D2)", "(page3D2)")]
    public void A_page_told_by_a_name_no_destination_has_is_read_from_it_and_said_so(string action, string name)
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << {action} >>")));
        using var b = Piece();

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal("2 XYZ null null null");
        report.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LinkMadeInternal);
        report[0].Message.Should().Be($"A link on page 0 opened the file 'b.pdf', part 1, at page 1, read from the name {name}, which it does not hold: it leads to it in the document written.");
    }

    [Theory]
    [InlineData("/page3D3", "[10 0 R /Fit]", "(page3D3)")]
    [InlineData("/page3D3", "[9 /Fit]", null)]
    [InlineData("/page3D2x", "[10 0 R /Fit]", null)]
    [InlineData("/page+2", "[10 0 R /Fit]", null)]
    [InlineData("/pages2", "[10 0 R /Fit]", null)]
    [InlineData("(page2\\000)", "[10 0 R /Fit]", null)]
    public void A_name_the_part_holds_or_that_tells_no_page_is_not_read_as_one(string name, string held, string? leads)
    {
        using var a = PdfSplitterTests.Document(1, "", (10, "/Annots [90 0 R]"), (90, Link($"/A << /S /GoToR /F (b.pdf) /D {name} >>")));
        using var b = PdfSplitterTests.Document(3, $"/Names << /Dests << /Names [(page3D3) {held}] >> >>");

        var (volume, report) = Assemble([Part(a, "a.pdf"), Part(b, "b.pdf")]);

        Led(volume, 0).Should().Equal(leads ?? "1 XYZ null null null");
        report.Should().ContainSingle(entry => entry.Code == (leads == null ? PdfOperationCode.LinkDestinationMissing : PdfOperationCode.LinkMadeInternal));
    }

    internal static PdfDocument Piece() => PdfSplitterTests.Document(3,
        "/Names << /Dests << /Names [(caf\\303\\251) [12 0 R /Fit] (chapter) [12 0 R /Fit] (cl%C3%A9) [12 0 R /Fit]] >> >>");

    internal static PdfAssemblyPart Part(PdfDocument document, string name) => PdfAssemblyPart.FromDocument(document, part => part.KnownAs(name));

    internal static string Link(string leads) => $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] {leads} >>";

    /// <summary>The volume of <paramref name="parts"/>, and what its report says of their links and destinations.</summary>
    private static (PdfDocument Volume, List<PdfOperationEntry> Report) Assemble(PdfAssemblyPart[] parts, PdfAssemblyOptions? options = null)
    {
        var assembler = new PdfAssembler(options ?? PdfAssemblyOptions.Default);
        var output = new MemoryStream();
        var report = assembler.Write(assembler.Analyze(parts), output);
        return (new PdfReader().Open(output.ToArray()), [.. report.Entries.Where(entry => entry.Code.Value.StartsWith("link.", StringComparison.Ordinal) || entry.Code == PdfOperationCode.LinkRemoved)]);
    }

    private static List<PdfDictionary> Actions(PdfDocument volume, int page) =>
        [.. ((PdfArray)volume.Pages[(PdfPageIndex)page].Dictionary.Get(PdfName.Annots)!).Select(item => item.AsDictionary()!.GetDictionary(PdfName.Get("A"))!)];

    private static List<string> Led(PdfDocument volume, int page) => [.. Actions(volume, page).Select(action => Leads(volume, action))];

    /// <summary>Where a go-to leads: the index of its page and its view, or its name, which the volume must hold.</summary>
    private static string Leads(PdfDocument volume, PdfDictionary action)
    {
        if (action.GetName(PdfName.Get("S")) != PdfName.Get("GoTo"))
        {
            return action.GetName(PdfName.Get("S"))!.Value;
        }

        var destination = action.Get(PdfName.Get("D"))!;
        var read = new DestinationReader(volume).Read(destination);
        read.Should().NotBeNull();

        if (destination is PdfString name)
        {
            return $"({name.ToText()})";
        }

        var text = new StringBuilder().Append(CultureInfo.InvariantCulture, $"{(int)read!.Page} {read.Fit.Value}");

        foreach (var operand in ((PdfArray)destination).Skip(2))
        {
            _ = text.Append(' ').Append(operand.AsNumber() is { } number ? number.ToString(CultureInfo.InvariantCulture) : "null");
        }

        return text.ToString();
    }
}

/// <summary>What the tests of the links between pieces read of a dictionary.</summary>
file static class DictionaryKeys
{
    public static IEnumerable<string> Keys(this PdfDictionary dictionary) => dictionary.Select(entry => entry.Key.Value);
}
