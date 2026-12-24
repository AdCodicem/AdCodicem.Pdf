using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's links across the parts of a split (#1113, <see cref="CrossPartTargets"/>): each opens the file of the part that holds
/// its page at a named destination that part has, or is removed; either is reported.
/// </summary>
public class CrossPartLinksTests
{
    [Fact]
    public void An_explicit_destination_is_given_a_name_the_other_part_holds_with_its_view()
    {
        using var document = PdfSplitterTests.Document(3, "", (10, "/Annots [90 0 R 91 0 R]"), (90, Link("/Dest [14 0 R /XYZ 1 2 0]")), (91, Link("/Dest [10 0 R /Fit]")));

        var (parts, result) = Split(document);

        Led(parts[0], 0).Should().Equal("3-Page 3.pdf#page-3", "here");
        Named(parts[2], "page-3").Should().Be(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.XYZ, Left = 1, Top = 2, Zoom = 0 });
        parts[1].Catalog!.ContainsKey(PdfName.Names).Should().BeFalse("no link leads to it");
        result.Parts[0].Report.Entries.Should().ContainSingle().Which.Should().Match<PdfOperationEntry>(entry =>
            entry.Code == PdfOperationCode.LinkMadeRemote && entry.PageIndex == (PdfPageIndex)0 && entry.ObjectId == new PdfObjectId(90, 0)
            && entry.Message == "A link on page 0 went to page 2 of its document, which was not copied: it opens that page in the part '3-Page 3.pdf'.");
        result.Parts[2].Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Links_to_one_place_share_a_name_and_those_to_others_of_the_page_take_the_next()
    {
        using var document = PdfSplitterTests.Document(3, "/Names << /Dests << /Names [(page-3-2) [10 0 R /Fit]] >> >>",
            (10, "/Annots [90 0 R 91 0 R]"), (12, "/Annots [92 0 R]"),
            (90, Link("/Dest [14 0 R /Fit]")), (91, Link("/A << /S /GoTo /D [14 0 R /FitH 5] >>")), (92, Link("/Dest [2 /Fit]")));

        var (parts, _) = Split(document);

        Led(parts[0], 0).Should().Equal(["3-Page 3.pdf#page-3", "3-Page 3.pdf#page-3-3"], "the document has page-3-2 already");
        Led(parts[1], 0).Should().Equal("3-Page 3.pdf#page-3");
        Named(parts[2], "page-3-3")!.Fit.Should().Be(PdfDestinationFit.FitH);
    }

    [Theory]
    [InlineData("/Names << /Dests << /Names [(chapter) [12 0 R /Fit]] >> >>", "(chapter)")]
    [InlineData("/Names << /Dests << /Names [(chapter) << /D [12 0 R /Fit] >>] >> >>", "<FEFF0063006800610070007400650072>")]
    [InlineData("/Dests << /chapter [12 0 R /Fit] >>", "/chapter")]
    public void A_name_of_the_document_stays_the_one_the_other_part_keeps(string catalog, string name)
    {
        using var document = PdfSplitterTests.Document(2, catalog, (10, "/Annots [90 0 R]"), (90, Link($"/Dest {name}")));

        var (parts, _) = Split(document);

        Led(parts[0], 0).Should().Equal("2-Page 2.pdf#chapter");
        Named(parts[1], "chapter")!.Page.Should().Be((PdfPageIndex)0);
    }

    [Theory]
    [InlineData("/Dests << /chapter [12 0 R /FitB] >> /Names << /Dests << /Names [(chapter) [12 0 R /Fit]] >> >>", "/chapter")]
    [InlineData("/Names << /Dests << /Names [(chapter) [12 0 R /FitB] <FEFF0063006800610070007400650072> [12 0 R /Fit]] >> >>", "(chapter)")]
    public void A_name_two_keys_read_as_is_not_trusted_to_the_other_part(string catalog, string name)
    {
        using var document = PdfSplitterTests.Document(2, catalog, (10, "/Annots [90 0 R]"), (90, Link($"/Dest {name}")));

        var (parts, _) = Split(document);

        Led(parts[0], 0).Should().Equal("2-Page 2.pdf#page-2");
        Named(parts[1], "page-2")!.Fit.Should().Be(PdfDestinationFit.FitB);
    }

    [Fact]
    public void A_broken_link_of_the_other_part_does_not_land_on_the_name_the_split_makes_there()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"), (12, "/Annots [91 0 R]"),
            (90, Link("/Dest [12 0 R /Fit]")), (91, Link("/Dest (page-2)")));

        var (parts, _) = Split(document);

        Led(parts[0], 0).Should().Equal("2-Page 2.pdf#page-2");
        Named(parts[1], "page-2").Should().NotBeNull();
        parts[1].Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse("the document has no page-2: its link led nowhere before the split");
    }

    [Fact]
    public void A_link_that_leads_nowhere_or_to_a_page_in_no_part_is_removed_as_before()
    {
        using var document = PdfSplitterTests.Document(3, "", (10, "/Annots [90 0 R 91 0 R 92 0 R]"),
            (90, Link("/Dest [14 0 R /Fit]")), (91, Link("/Dest (lacking)")), (92, Link("/Dest [12 0 R /Bogus]")));

        var (parts, result) = Split(document, split => split.SplitByRanges("1", "2"));

        parts[0].Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
        result.Parts[0].Report.Entries.Select(entry => entry.Code).Should().Equal(Enumerable.Repeat(PdfOperationCode.LinkRemoved, 3));
    }

    [Fact]
    public void Dropped_the_links_across_parts_are_removed_and_no_destination_is_created()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"), (90, Link("/Dest [12 0 R /Fit]")));

        var (parts, result) = Split(document, split => split.DropCrossPartLinks());

        parts[0].Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
        parts[1].Catalog!.ContainsKey(PdfName.Names).Should().BeFalse();
        result.Parts[0].Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.LinkRemoved);
    }

    [Fact]
    public void A_page_several_parts_hold_is_opened_in_the_link_s_own_part_or_else_in_the_first()
    {
        using var document = PdfSplitterTests.Document(3, "", (10, "/Annots [90 0 R]"), (90, Link("/Dest [14 0 R /Fit]")));

        var (parts, _) = Split(document, split => split.SplitByRanges("1,3", "3", "1", "3,2"));

        Led(parts[0], 0).Should().Equal("here");
        Led(parts[2], 0).Should().Equal("1-Pages 1,3.pdf#page-3");
        Named(parts[0], "page-3")!.Page.Should().Be((PdfPageIndex)1);
        Named(parts[1], "page-3").Should().BeNull();
        Named(parts[3], "page-3").Should().BeNull();
    }

    [Fact]
    public void A_go_to_action_of_another_annotation_keeps_what_runs_after_it_and_loses_its_structure_destination()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"),
            (90, "<< /Type /Annot /Subtype /Widget /FT /Btn /T (next) /Rect [0 0 1 1] /A 91 0 R >>"),
            (91, "<< /S /GoTo /D [12 0 R /Fit] /SD [93 0 R /Fit] /Next << /S /Named /N /Print >> >>"), (93, "<< /Type /StructElem /S /P >>"));

        var (parts, result) = Split(document);

        result.Parts[0].Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkMadeRemote)
            .Which.Message.Should().StartWith("An annotation on page 0 went to page 1 ");
        var action = ((PdfArray)parts[0].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!)[0].AsDictionary()!.GetDictionary(PdfName.Get("A"))!;
        Led(action).Should().Be("2-Page 2.pdf#page-2");
        action.ContainsKey(PdfName.Get("SD")).Should().BeFalse();
        action.GetDictionary(PdfName.Get("Next"))!.GetName(PdfName.Get("N"))!.Value.Should().Be("Print");
    }

    [Fact]
    public void An_action_no_annotation_runs_first_goes_nowhere_as_in_any_copy()
    {
        using var document = PdfSplitterTests.Document(2, "/Names << /Dests << /Names [(b) [12 0 R /Fit]] >> >>",
            (10, "/AA << /O << /S /GoTo /D [12 0 R /FitB] >> /C << /S /GoTo /D (b) >> >> /Annots [90 0 R 91 0 R]"),
            (90, Link("/Dest [12 0 R /FitB]")), (91, Link("/A << /S /URI /URI (http://a.example/) /Next [<< /S /GoTo /D (b) >> << /S /GoTo /D [12 0 R /FitB] >>] >>")));

        var (parts, result) = Split(document);

        var annotations = (PdfArray)parts[0].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!;
        Led(annotations[0].AsDictionary()!.GetDictionary(PdfName.Get("A"))!).Should().Be("2-Page 2.pdf#page-2");
        var next = (PdfArray)annotations[1].AsDictionary()!.GetDictionary(PdfName.Get("A"))!.Get(PdfName.Get("Next"))!;
        next.Select(action => action.AsDictionary()!.GetName(PdfName.Get("S"))!.Value).Should().Equal("GoTo", "GoTo");
        next[0].AsDictionary()!.Get(PdfName.Get("D")).Should().BeOneOf(null, PdfNull.Instance);
        result.Parts[0].Report.Count(PdfOperationCode.LinkMadeRemote).Should().Be(1);
        result.Parts[0].Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ActionDestinationRemoved).Which.Message.Should().StartWith("2 go-to actions");
        result.Parts[0].Report.Count(PdfOperationCode.PageReferenceDropped).Should().Be(1);

        var actions = parts[0].Pages[(PdfPageIndex)0].Dictionary.GetDictionary(PdfName.Get("AA"))!;
        actions.GetDictionary(PdfName.Get("O"))!.GetName(PdfName.Get("S"))!.Value.Should().Be("GoTo", "the other part has no destination for it");
        actions.GetDictionary(PdfName.Get("C"))!.GetName(PdfName.Get("S"))!.Value.Should().Be("GoTo");
    }

    [Fact]
    public void Where_the_document_opens_never_opens_another_part()
    {
        using var document = PdfSplitterTests.Document(2, "/OpenAction 91 0 R", (12, "/Annots [90 0 R]"), (90, Link("/Dest [10 0 R /Fit]")), (91, "[10 0 R /Fit]"));

        var (parts, result) = Split(document);

        parts[1].OpenAction.Should().BeNull();
        result.Parts[1].Report.Count(PdfOperationCode.OpenActionRemoved).Should().Be(1);
    }

    [Fact]
    public void What_runs_after_the_action_the_document_opens_with_never_opens_another_part()
    {
        using var document = PdfSplitterTests.Document(2, "/Names << /Dests << /Names [(a) [10 0 R /Fit]] >> >> /OpenAction << /S /Named /N /Print /Next << /S /GoTo /D (a) >> >>");

        var (parts, result) = Split(document);

        parts[1].Catalog!.GetDictionary(PdfName.Get("OpenAction"))!.GetDictionary(PdfName.Get("Next"))!.GetName(PdfName.Get("S"))!.Value.Should().Be("GoTo");
        result.Parts[1].Report.Count(PdfOperationCode.ActionDestinationRemoved).Should().Be(1);
    }

    [Fact]
    public void An_action_buttons_share_is_written_once()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R 91 0 R 93 0 R]"),
            (90, "<< /Type /Annot /Subtype /Screen /Rect [0 0 1 1] /A 92 0 R >>"), (91, "<< /Type /Annot /Subtype /Screen /Rect [0 0 1 1] /A 92 0 R >>"),
            (92, "<< /S /GoTo /D [12 0 R /Fit] >>"), (93, Link("/Dest [12 0 R /Fit] /A 92 0 R")));

        var (parts, _) = Split(document);

        var annotations = (PdfArray)parts[0].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!;
        ((PdfReference)annotations[1].AsDictionary()!.GetRaw(PdfName.Get("A"))!).Id.Should().Be(((PdfReference)annotations[0].AsDictionary()!.GetRaw(PdfName.Get("A"))!).Id);
        Led(parts[0], 0).Should().OnlyContain(led => led == "2-Page 2.pdf#page-2");
    }

    [Theory]
    [InlineData("/Dest 99 0 R")]
    [InlineData("/A << /S /GoTo /D 99 0 R >>")]
    [InlineData("/A 98 0 R")]
    public void A_long_name_links_share_is_neither_written_nor_read_with_each(string leads)
    {
        const int Length = 100_000;
        const int Links = 1_000;
        var name = new string('n', Length);
        using var document = PdfSplitterTests.Document(2, "/Names << /Dests << /Names [99 0 R [12 0 R /Fit]] >> >>",
            [(10, $"/Annots [{string.Concat(Enumerable.Range(100, Links).Select(number => $"{number} 0 R "))}]"), (98, $"<< /S /GoTo /D ({name}) >>"), (99, $"({name})"),
                .. Enumerable.Range(100, Links).Select(number => (number, Link(leads)))]);
        var splitter = new PdfSplitter(split => split.SplitByPageCount(1));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var plan = splitter.Analyze(document);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        var files = new List<MemoryStream>();
        _ = splitter.Write(plan, PdfSplitOutput.To(_ =>
        {
            files.Add(new MemoryStream());
            return files[^1];
        }));

        allocated.Should().BeLessThan(100L * Length, "the name is looked up once: once a link would take four times its length each, 400 MB");
        files.Sum(file => file.ToArray().Length).Should().BeLessThan(10 * Length);
        using var part = new PdfReader().Open(files[0].ToArray());
        Led(part, 0).Should().HaveCount(Links).And.OnlyContain(led => led == "2-Page 2.pdf#page-2");
    }

    [Theory]
    [InlineData(255, "nnn")]
    [InlineData(256, "page-2")]
    public void A_name_is_kept_up_to_a_length(int length, string starts)
    {
        var name = new string('n', length);
        using var document = PdfSplitterTests.Document(2, $"/Names << /Dests << /Names [({name}) [12 0 R /Fit]] >> >>", (10, "/Annots [90 0 R]"), (90, Link($"/Dest ({name})")));

        var (parts, _) = Split(document);

        Led(parts[0], 0).Should().ContainSingle().Which.Should().StartWith("2-Page 2.pdf#" + starts);
    }

    [Fact]
    public void An_action_that_is_a_stream_leads_as_its_dictionary_says()
    {
        using var document = PdfSplitterTests.Document(
            2,
            "/Outlines 92 0 R /Names << /Dests << /Names [(there) [12 0 R /Fit]] >> >>",
            (10, "/Annots [90 0 R]"),
            (90, Link("/A 91 0 R")),
            (91, "<< /S /GoTo /D (there) /Length 0 >>\nstream\n\nendstream"),
            (92, "<< /First 93 0 R >>"),
            (93, "<< /Title (A) /Dest [10 0 R /Fit] /First 94 0 R /Next 95 0 R >>"),
            (94, "<< /Title (Below) /A 91 0 R >>"),
            (95, "<< /Title (B) /Dest [12 0 R /Fit] >>"));

        var (parts, _) = Split(document, split => split.SplitByOutline());

        Led(parts[0], 0).Should().Equal("2-B.pdf#there");
        parts[0].Outline.Items[0].Children.Should().ContainSingle().Which.Target.Should().BeOfType<PdfRemoteTarget>().Which.File.Should().Be("2-B.pdf");
    }

    [Theory]
    [InlineData(100)]
    [InlineData(127)]
    [InlineData(255)]
    [InlineData(5, 200)]
    public void A_bookmark_s_name_is_kept_whatever_encodes_it(int length, int languages = 0)
    {
        var name = new string('n', length);
        var wide = $"<FEFF{string.Concat(Enumerable.Repeat("001B0065006E001B", languages))}{string.Concat(Enumerable.Repeat("006E", length))}>";
        using var document = PdfSplitterTests.Document(
            2,
            $"/Outlines 92 0 R /Names << /Dests << /Names [({name}) [12 0 R /Fit]] >> >>",
            (92, "<< /First 93 0 R >>"),
            (93, "<< /Title (A) /Dest [10 0 R /Fit] /First 94 0 R /Next 95 0 R >>"),
            (94, $"<< /Title (Below) /Dest {wide} >>"),
            (95, "<< /Title (B) /Dest [12 0 R /Fit] >>"));
        var splitter = new PdfSplitter(split => split.SplitByOutline());
        var files = new List<MemoryStream>();
        _ = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ =>
        {
            files.Add(new MemoryStream());
            return files[^1];
        }));

        using var part = new PdfReader().Open(files[0].ToArray());
        part.Outline.Items[0].Children.Should().ContainSingle().Which.Target.Should().BeOfType<PdfRemoteTarget>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Annotations_pages_share_are_read_once(bool array)
    {
        const int Count = 200;
        var links = string.Concat(Enumerable.Range(1000, Count).Select(number => $"{number} 0 R "));
        using var document = PdfSplitterTests.Document(
            Count + 1,
            "",
            [.. Enumerable.Range(0, Count).Select(page => (10 + (2 * page), $"/Annots {(array ? "9990 0 R" : $"[{links}]")}")),
                (9990, $"[{links}]"),
                .. Enumerable.Range(1000, Count).Select(number => (number, Link("/Dest [10 0 R /Fit]")))]);
        var targets = new CrossPartTargets(document, [SplitPages.Numbered(0, Count), SplitPages.Numbered(Count, Count + 1)]);
        _ = document.Pages.Sum(page => page.Dictionary.Count);
        var reads = new DocumentReads();
        reads.Start(document);
        document.Reader.BeginOperation(new OperationMonitor(null, CancellationToken.None));

        targets.Collect(0, SplitPages.Numbered(0, Count));

        var looked = document.Reader.Monitor.Checks;
        document.Reader.EndOperation();
        reads.End(document);
        reads.Entries.Should().BeInRange(1, array ? 300 : 1100, "each annotation is read once, and the list they share");
        looked.Should().BeLessThan(array ? 10 * Count : 2 * Count * Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_links_are_read_under_the_caller_s_token(bool outline)
    {
        using var document = PdfSplitterTests.Document(2, "/Outlines 92 0 R", (10, $"/Annots [{Link("/Dest [12 0 R /Fit]")}]"), (92, "<< /First 93 0 R >>"), (93, "<< /Title (A) /Dest [12 0 R /Fit] >>"));
        var pages = outline ? new SplitPages([1], "B") { Outline = document.Outline.Items } : SplitPages.Numbered(0, 1);
        var targets = new CrossPartTargets(document, [SplitPages.Numbered(0, 1), SplitPages.Numbered(1, 2)]);
        _ = document.Pages.Sum(page => page.Dictionary.Count);
        using var source = new CancellationTokenSource();
        document.Reader.BeginOperation(new OperationMonitor(null, source.Token));
        source.Cancel();

        FluentActions.Invoking(() => targets.Collect(0, pages)).Should().Throw<OperationCanceledException>();

        document.Reader.EndOperation();
    }

    [Fact]
    public void Links_that_cannot_all_be_read_refuse_the_split()
    {
        // The actions take turns between two object streams of 17 MB, each decoded again whenever the other was.
        var file = new HandWrittenFile(version: "1.5");
        var at = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>"),
            [3] = file.Object(3, $"<< /Type /Page /Parent 2 0 R /Annots [{string.Concat(Enumerable.Range(20, 28).Select(number => Link($"/A {number} 0 R")))}] >>"),
            [4] = file.Object(4, "<< /Type /Page /Parent 2 0 R >>"),
            [10] = file.PaddedObjectStream(10, [.. Enumerable.Range(0, 14).Select(member => (20 + (2 * member), "<< /S /GoTo /D [4 0 R /Fit] >>"))], 17 * 1024 * 1024),
            [11] = file.PaddedObjectStream(11, [.. Enumerable.Range(0, 14).Select(member => (21 + (2 * member), "<< /S /GoTo /D [4 0 R /Fit] >>"))], 17 * 1024 * 1024),
        };
        file.CompressedCrossReferenceStream(12, 48, number => at.TryGetValue(number, out var offset) ? (1, (int)offset, 0) : number is >= 20 ? (2, 10 + (number % 2), (number - 20) / 2) : (0, 0, 0), "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        FluentActions.Invoking(() => new PdfSplitter(split => split.SplitByPageCount(1)).Analyze(document)).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void A_destination_is_created_only_where_no_other_name_serves()
    {
        using var document = PdfSplitterTests.Document(
            2,
            "/Names << /Dests << /Names [(there) [12 0 R /Fit]] >> >>",
            (10, "/Annots [90 0 R 91 0 R]"),
            (90, Link("/Dest [10 0 R /Fit]")),
            (91, Link("/Dest (there)")));

        var (parts, _) = Split(document);

        Named(parts[0], "page-1").Should().BeNull("the link stays in its part");
        Named(parts[1], "there").Should().NotBeNull();
        Named(parts[1], "page-2").Should().BeNull("the document's own name leads there");
    }

    [Fact]
    public void A_name_of_a_page_in_no_part_leads_nowhere()
    {
        using var document = PdfSplitterTests.Document(3, "/Names << /Dests << /Names [(there) [14 0 R /Fit]] >> >>", (10, "/Annots [90 0 R]"), (90, Link("/Dest (there)")));

        var (parts, result) = Split(document, split => split.SplitByRanges("1", "2"));

        parts[0].Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse();
        result.Parts[0].Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.LinkRemoved);
    }

    [Fact]
    public void A_page_that_is_no_object_is_given_no_destination()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R << /Type /Page /Parent 2 0 R >>] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [{Link("/Dest [1 /Fit]")}] >>")
            .BuildClassic(rootNumber: 1));

        var (parts, _) = Split(document);

        parts.Should().HaveCount(2);
        parts[0].Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse("no name leads to it");
        Named(parts[1], "page-2").Should().BeNull();
    }

    [Fact]
    public void A_part_whose_page_is_no_object_reports_no_destination_the_document_never_had()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R << /Type /Page /Parent 2 0 R >> 4 0 R] /Count 3 /MediaBox [0 0 10 10] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [{Link("/Dest [1 /Fit]")}] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));

        var (_, result) = Split(document, split => split.SplitByPageCount(1));

        result.Parts[0].Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.LinkRemoved);
        result.Parts[1].Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Dropped_the_links_across_parts_leave_an_annotation_s_action_unread()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"), (90, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /A 91 0 R >>"), (91, "92 0 R"), (92, "91 0 R"));

        _ = Split(document, split => split.SplitByPageCount(1).DropCrossPartLinks());

        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_split_of_one_part_is_analyzed_without_its_links()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"), (90, Link("/Dest 91 0 R")), (91, "92 0 R"), (92, "91 0 R"));

        new PdfSplitter(split => split.SplitByPageCount(2)).Analyze(document).Parts.Should().ContainSingle();

        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_link_with_a_destination_of_its_own_part_is_not_led_by_the_action_beside_it()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R 91 0 R]"), (90, Link("/Dest [10 0 R /Fit] /A << /S /GoTo /D [12 0 R /Fit] >>")), (91, Link("/Dest [12 0 R /Fit]")));

        var (parts, _) = Split(document);

        var link = ((PdfArray)parts[0].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!)[0].AsDictionary()!;
        link.ContainsKey(PdfName.Get("Dest")).Should().BeTrue();
        link.GetDictionary(PdfName.Get("A"))!.GetName(PdfName.Get("S"))!.Value.Should().Be("GoTo");
    }

    [Fact]
    public void A_link_that_is_a_go_to_too_leads_by_its_own_destination()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"), (90, Link("/Dest [12 0 R /Fit] /S /GoTo /D [12 0 R /Fit]")));

        var (parts, _) = Split(document);

        Led(parts[0], 0).Should().Equal("2-Page 2.pdf#page-2");
        ((PdfArray)parts[0].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!)[0].AsDictionary()!.ContainsKey(PdfName.Get("Dest")).Should().BeFalse();
    }

    [Fact]
    public void An_action_led_to_another_part_keeps_no_file_the_document_gave_it()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"), (90, Link("/A << /S /GoTo /D [12 0 R /Fit] /F (other.exe) /UF (other) /Win << /F (cmd) >> /NewWindow true >>")));

        var (parts, _) = Split(document);

        Led(parts[0], 0).Should().Equal("2-Page 2.pdf#page-2");
        var action = ((PdfArray)parts[0].Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Annots)!)[0].AsDictionary()!.GetDictionary(PdfName.Get("A"))!;
        action.Select(entry => entry.Key.Value).Should().BeSubsetOf(["Type", "S", "F", "D"]);
    }

    [Fact]
    public void A_destination_whose_operands_are_objects_leads_to_no_other_part()
    {
        using var document = PdfSplitterTests.Document(2, "", (10, "/Annots [90 0 R]"), (90, Link("/Dest [12 0 R 96 0 R 95 0 R 5 0]")), (95, "7"), (96, "/XYZ"));

        var (parts, result) = Split(document);

        parts[0].Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Annots).Should().BeFalse("no reader of the library opens it, nor pdf.js");
        result.Parts[0].Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.LinkRemoved);
    }

    [Fact]
    public void A_page_object_listed_twice_is_found_in_the_part_that_holds_either()
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [10 0 R 12 0 R 14 0 R 12 0 R] /Count 4 /MediaBox [0 0 10 10] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Annots [90 0 R] >>")
            .WithObject(12, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(14, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(90, Link("/Dest [12 0 R /Fit]"));
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var (parts, _) = Split(document, split => split.SplitByRanges("1", "3-4"));

        Led(parts[0], 0).Should().ContainSingle().Which.Should().EndWith("#page-2");
        Named(parts[1], "page-2")!.Page.Should().Be((PdfPageIndex)1);
    }

    [Fact]
    public void Annotations_pages_share_lead_alike_and_are_told_on_the_first_page()
    {
        using var document = PdfSplitterTests.Document(4, "", (10, "/Annots 90 0 R"), (12, "/Annots 90 0 R"), (14, "/Annots 90 0 R"),
            (90, "[91 0 R 91 0 R 92 0 R]"), (91, Link("/Dest [16 0 R /Fit]")), (92, "93 0 R"), (93, "92 0 R"));

        var (parts, result) = Split(document, split => split.SplitByRanges("1-2", "3", "4"));

        Led(parts[0], 0)[..2].Should().Equal("3-Page 4.pdf#page-4", "3-Page 4.pdf#page-4");
        result.Parts[0].Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkMadeRemote).Which.PageIndex.Should().Be((PdfPageIndex)0);
        result.Parts[1].Report.Count(PdfOperationCode.LinkMadeRemote).Should().Be(1);
    }

    [Fact]
    public void A_bookmark_below_the_one_that_opens_a_part_opens_the_page_it_led_to_in_another()
    {
        using var document = PdfSplitterTests.Document(3, "/Outlines 90 0 R /Names << /Dests << /Names [(c) [14 0 R /Fit]] >> >>",
            (90, "<< /First 91 0 R >>"), (91, "<< /Title (A) /Dest [10 0 R /Fit] /Next 92 0 R /First 94 0 R >>"), (92, "<< /Title (B) /Dest [12 0 R /Fit] /Next 93 0 R >>"), (93, "<< /Title (C) /Dest (c) >>"),
            (94, "<< /Title (A.1) /Dest [12 0 R /FitH 3] /Next 95 0 R >>"), (95, "<< /Title (A.2) /A << /S /GoTo /D (c) >> /Next 96 0 R >>"), (96, "<< /Title (A.3) /Dest (c) >>"));

        var (parts, result) = Split(document, split => split.SplitByOutline());

        SplitByOutlineTests.Shown(parts[0].Outline.Items).Should().Be("A>0 {A.1>2-B.pdf#page-2 A.2>3-C.pdf#c A.3>3-C.pdf#c}");
        Named(parts[1], "page-2")!.Top.Should().Be(3);
        result.Parts[0].Report.Entries.Should().HaveCount(4).And.OnlyContain(entry => entry.PageIndex == null);
        result.Parts[0].Report.Count(PdfOperationCode.LinkMadeRemote).Should().Be(3);
        result.Parts[0].Report.Entries[1].Message.Should().Be("An outline item went to page 1 of its document, which was not copied: it opens that page in the part '2-B.pdf'.");
    }

    [Fact]
    public void Dropped_a_bookmark_to_another_part_is_left_out_or_loses_its_destination()
    {
        using var document = SplitByOutlineTests.Outlined(2, "A>0 {A.1>1 A.2>1 {A.2.1>0}} B>1");

        var (parts, result) = Split(document, split => split.SplitByOutline().DropCrossPartLinks());

        SplitByOutlineTests.Shown(parts[0].Outline.Items).Should().Be("A>0 {A.2 {A.2.1>0}}");
        result.Parts[0].Report.Entries.Select(entry => entry.Code).Should().Equal(PdfOperationCode.OutlineItemDropped, PdfOperationCode.OutlineDestinationRemoved);
    }

    [Fact]
    public void Split_otherwise_a_part_leaves_out_the_bookmarks_of_the_others()
    {
        using var document = SplitByOutlineTests.Outlined(2, "A>0 B>1");

        var (parts, _) = Split(document);

        parts.Select(part => SplitByOutlineTests.Shown(part.Outline.Items)).Should().Equal("A>0", "B>0");
    }

    private static string Link(string leads) => $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] {leads} >>";

    private static (List<PdfDocument> Parts, PdfSplitResult Result) Split(PdfDocument document, Action<PdfSplitOptionsBuilder>? configure = null)
    {
        var splitter = new PdfSplitter(configure ?? (static split => split.SplitByPageCount(1)));
        var files = new List<MemoryStream>();
        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ =>
        {
            files.Add(new MemoryStream());
            return files[^1];
        }));
        return ([.. files.Select(file => new PdfReader().Open(file.ToArray()))], result);
    }

    /// <summary>Where each annotation of a page leads: another file, <c>#</c> and a name; <c>here</c> for its own document.</summary>
    private static List<string> Led(PdfDocument part, int page) =>
        [.. ((PdfArray)part.Pages[(PdfPageIndex)page].Dictionary.Get(PdfName.Annots)!).Select(item =>
            item.AsDictionary() is not { } link ? "none" : link.GetDictionary(PdfName.Get("A")) is { } action ? Led(action) : "here")];

    private static string Led(PdfDictionary action)
    {
        action.GetName(PdfName.Get("S"))!.Value.Should().Be("GoToR");
        var file = action.GetDictionary(PdfName.Get("F"))!;
        var name = ((PdfString)file.Get(PdfName.Get("UF"))!).ToText();
        ((PdfString)file.Get(PdfName.Get("F"))!).ToText().Should().Be(name);
        return string.Create(CultureInfo.InvariantCulture, $"{name}#{((PdfString)action.Get(PdfName.Get("D"))!).ToText()}");
    }

    /// <summary>Where the name <paramref name="name"/> leads in <paramref name="part"/>, as its outline would read it.</summary>
    private static PdfDestination? Named(PdfDocument part, string name) => new DestinationReader(part).Read(PdfString.FromText(name));
}
