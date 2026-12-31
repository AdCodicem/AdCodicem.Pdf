using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M07's outline as a value (#1115): read from a document (<see cref="PdfDocument.Outline"/>, <c>OutlineReader</c>), each
/// item with where it leads and how it is shown, and made by a caller.
/// </summary>
public class OutlineTests
{
    // ---- Read: the tree ----

    [Theory]
    [InlineData("")]
    [InlineData("/Outlines null")]
    [InlineData("/Outlines 99 0 R")]
    [InlineData("/Outlines [6 0 R]")]
    [InlineData("/Outlines << /Type /Outlines /Count 0 >>")]
    [InlineData("/Outlines << /First 99 0 R >>")]
    [InlineData("/Outlines << /First 7 >>")]
    public void A_document_without_a_bookmark_has_an_empty_outline(string entries)
    {
        using var document = Document(entries, "<< /Title (Not reached) >>");

        document.Outline.Should().Be(PdfOutline.Empty);
        document.Outline.Items.Should().BeEmpty();
        (document.Outline.Count, document.Outline.Depth).Should().Be((0, 0));
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Items_are_read_in_order_with_those_below_each()
    {
        using var document = Document(
            "/Outlines << /First 6 0 R /Last 9 0 R /Count 4 >>",
            "<< /Title (One) /First 7 0 R /Last 8 0 R /Count 2 /Next 9 0 R /Dest [3 0 R /Fit] >>",
            "<< /Title (One.One) /Parent 6 0 R /Next 8 0 R >>",
            "<< /Title <FEFF00C900740065> /Parent 6 0 R /First 10 0 R /Count -1 >>",
            "<< /Title (Two) >>",
            "<< /Title (One.Two.One) >>");

        var outline = document.Outline;

        Shown(outline).Should().Equal("0 One", "1 One.One", "1 Éte", "2 One.Two.One", "0 Two");
        (outline.Count, outline.Depth).Should().Be((5, 3));
        outline.Items[0].IsOpen.Should().BeTrue("its count is positive");
        outline.Items[0].Children[1].IsOpen.Should().BeFalse("its count is negative");
        outline.Items[1].IsOpen.Should().BeFalse("it gives no count");
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_item_met_again_is_kept_where_it_is_met_first_and_reported()
    {
        using var document = Document(
            "/Outlines << /First 6 0 R >>",
            "<< /Title (One) /First 7 0 R /Next 8 0 R >>",
            "<< /Title (Below) /First 6 0 R /Next 7 0 R >>",
            "<< /Title (Two) /Next 6 0 R >>");

        Shown(document.Outline).Should().Equal("0 One", "1 Below", "0 Two");
        Reported(document).Should().Contain("3 item(s) met again, 0 that are no dictionary and 0 written inside another item");
    }

    [Fact]
    public void What_is_no_item_is_left_out_with_what_only_it_leads_to_and_reported()
    {
        using var document = Document(
            "/Outlines << /First 6 0 R >>",
            "<< /Title (One) /First 7 0 R /Next 8 0 R >>",
            "(No dictionary)",
            "<< /Title (Two) /First << /Title (Written inside) >> /Next << /Title (Inside too) /Next 6 0 R >> >>");

        Shown(document.Outline).Should().Equal("0 One", "0 Two");
        Reported(document).Should().Contain("0 item(s) met again, 1 that are no dictionary and 2 written inside another item");
    }

    [Fact]
    public void An_item_two_references_lead_to_is_one_item()
    {
        using var document = Document(
            "/Outlines << /First 6 0 R >>",
            "7 0 R",
            "<< /Title (One) /Next 6 0 R >>");

        Shown(document.Outline).Should().Equal("0 One");
        Reported(document).Should().Contain("1 item(s) met again");
    }

    [Fact]
    public void References_that_loop_end_the_list_and_are_reported()
    {
        using var document = Document("/Outlines << /First 6 0 R >>", "<< /Title (One) /Next 7 0 R >>", "8 0 R", "7 0 R");

        Shown(document.Outline).Should().Equal("0 One");
        document.Diagnostics.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("/Title /Name", "")]
    [InlineData("/Title 9 0 R", "Apart")]
    [InlineData("/Title ()", "")]
    public void A_title_is_the_text_the_item_gives(string entry, string title)
    {
        using var document = Document("/Outlines << /First 6 0 R >>", $"<< {entry} >>", "null", "null", "(Apart)");

        document.Outline.Items.Should().ContainSingle().Which.Title.Should().Be(title);
    }

    [Fact]
    public void An_outline_a_hundred_thousand_levels_deep_is_read_compared_and_hashed()
    {
        const int levels = 100_000;
        var objects = new string[levels];

        for (var i = 0; i < levels; i++)
        {
            objects[i] = string.Create(CultureInfo.InvariantCulture, $"<< /Title (L) {(i + 1 < levels ? $"/First {7 + i} 0 R" : string.Empty)} >>");
        }

        using var document = Document("/Outlines << /First 6 0 R >>", objects);
        using var again = Document("/Outlines << /First 6 0 R >>", objects);

        var outline = document.Outline;

        (outline.Count, outline.Depth).Should().Be((levels, levels));
        outline.Equals(again.Outline).Should().BeTrue();
        outline.GetHashCode().Should().Be(again.Outline.GetHashCode());
        outline.ToString().Length.Should().BeLessThan(1000);
    }

    // ---- Read: how an item is shown ----

    [Theory]
    [InlineData("/F 0", false, false)]
    [InlineData("/F 1", true, false)]
    [InlineData("/F 2", false, true)]
    [InlineData("/F 7", true, true)]
    [InlineData("/F 9 0 R", true, true)]
    [InlineData("/F (3)", false, false)]
    public void The_style_is_the_two_low_bits_of_its_flags(string entry, bool italic, bool bold)
    {
        using var document = Document("/Outlines << /First 6 0 R >>", $"<< /Title (T) {entry} >>", "null", "null", "3");

        var item = document.Outline.Items[0];

        (item.IsItalic, item.IsBold).Should().Be((italic, bold));
    }

    [Theory]
    [InlineData("[1 0 0.5]", 1d, 0d, 0.5d)]
    [InlineData("[2 -1 0]", 1d, 0d, 0d)]
    [InlineData("9 0 R", 0.25d, 1d, 0d)]
    public void The_color_is_its_three_amounts_brought_into_zero_to_one(string color, double red, double green, double blue)
    {
        using var document = Document("/Outlines << /First 6 0 R >>", $"<< /Title (T) /C {color} >>", "null", "null", "[10 0 R 1 0]", "0.25");

        document.Outline.Items[0].Color.Should().Be(new PdfRgbColor(red, green, blue));
    }

    [Theory]
    [InlineData("[1 0]")]
    [InlineData("[1 0 0 0]")]
    [InlineData("[1 0 /Red]")]
    [InlineData("[1 (0) 0]")]
    [InlineData("[null 0 0]")]
    [InlineData("0.5")]
    public void A_color_that_is_not_three_numbers_is_none(string color)
    {
        using var document = Document("/Outlines << /First 6 0 R >>", $"<< /Title (T) /C {color} >>");

        document.Outline.Items[0].Color.Should().BeNull();
    }

    [Fact]
    public void A_color_a_caller_wrote_with_no_number_is_none()
    {
        using var document = Document("/Outlines << /First 6 0 R >>", "<< /Title (T) /C 7 0 R >>", "[0 0 0]");
        document.SetObject(new PdfObjectId(7, 0), new PdfArray(3) { new PdfReal(double.NaN), PdfInteger.Create(0), PdfInteger.Create(0) });

        document.Outline.Items[0].Color.Should().BeNull();
    }

    // ---- Read: where an item leads ----

    [Fact]
    public void An_explicit_destination_is_a_page_of_the_document()
    {
        var target = TargetOf("/Dest [4 0 R /XYZ 10 700 1.5]");

        target.Should().Be(PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.Create("XYZ"), Left = 10, Top = 700, Zoom = (PdfMagnification)1.5 }));
    }

    [Fact]
    public void A_page_the_page_tree_lists_twice_is_the_first()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines << /First 5 0 R >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 3 0 R] /Count 3 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Title (T) /Dest [3 0 R /Fit] >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)0));
    }

    [Fact]
    public void A_go_to_action_is_the_page_its_destination_opens() =>
        TargetOf("/A << /S /GoTo /D [5 0 R /Fit] >>").Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)2));

    [Theory]
    [InlineData("/Dest (chapter)")]
    [InlineData("/Dest /chapter")]
    [InlineData("/Dest <FEFF0063006800610070007400650072>")]
    [InlineData("/Dest 9 0 R")]
    [InlineData("/A << /S /GoTo /D (chapter) >>")]
    public void A_named_destination_is_its_name_and_the_page_it_leads_to(string entry)
    {
        var target = TargetOf(entry, "/Names << /Dests << /Names [(chapter) [4 0 R /Fit]] >> >>").Should().BeOfType<PdfNamedDestinationTarget>().Subject;

        (target.Name, target.Destination).Should().Be(("chapter", new PdfDestination((PdfPageIndex)1)));
    }

    [Theory]
    [InlineData("/Dest (nowhere)")]
    [InlineData("/A << /S /GoTo /D (nowhere) >>")]
    public void A_named_destination_the_document_does_not_give_keeps_its_name(string entry) =>
        TargetOf(entry).Should().Be(PdfOutlineTarget.ToNamedDestination("nowhere"));

    [Theory]
    [InlineData("", "it gives neither a destination nor an action")]
    [InlineData("/Dest [99 0 R /Fit]", "its page is not of the document")]
    [InlineData("/Dest [4 0 R /Zoomed]", "its fit is none ISO 32000 defines")]
    [InlineData("/Dest 12", "its destination is no array and no name")]
    [InlineData("/A (Run)", "its action is no dictionary")]
    [InlineData("/Dest [99 0 R /Fit] /A << /S /GoTo /D [4 0 R /Fit] >>", "its destination, which leads nowhere, is taken before its action")]
    public void An_item_that_leads_nowhere_has_no_target(string entry, string because) => TargetOf(entry).Should().BeNull(because);

    [Theory]
    [InlineData("/XYZ 7 0 R 8 0 R null", "XYZ", 10.5, 700d, null)]
    [InlineData("9 0 R 7 0 R 10 0 R 8 0 R", "XYZ", 10.5, null, 700d)]
    [InlineData("9 0 R 7 0 R 99 0 R", "XYZ", 10.5, null, null)]
    [InlineData("11 0 R", "Fit", null, null, null)]
    [InlineData("/FitH 8 0 R", "FitH", null, 700d, null)]
    [InlineData("12 0 R 13 0 R 13 0 R 13 0 R", "XYZ", 700d, 700d, 700d)]
    public void What_a_destination_holds_may_be_objects_of_their_own(string view, string fit, double? left, double? top, double? zoom)
    {
        using var document = Viewing($"[4 0 R {view}]");

        document.Outline.Items[0].Target.Should().Be(
            PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.Create(fit), Left = left, Top = top, Zoom = (PdfMagnification?)zoom }));
        document.OpenAction!.Destination.Should().Be(((PdfPageTarget)document.Outline.Items[0].Target!).Destination);
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("14 0 R")]
    [InlineData("15 0 R 7 0 R 8 0 R")]
    [InlineData("99 0 R")]
    [InlineData("/XYZ 14 0 R 8 0 R")]
    [InlineData("/XYZ 7 0 R 9 0 R")]
    [InlineData("/FitR 7 0 R 7 0 R 7 0 R 10 0 R")]
    [InlineData("/FitR 7 0 R 7 0 R 7 0 R 99 0 R")]
    public void An_object_that_is_no_operand_makes_a_destination_none(string view)
    {
        using var document = Viewing($"[4 0 R {view}]");

        document.Outline.Items[0].Target.Should().BeNull();
        document.OpenAction.Should().BeNull();
    }

    [Fact]
    public void An_operand_whose_reference_loops_reads_as_null_and_is_reported()
    {
        using var document = Document("/Outlines << /First 6 0 R >>", "<< /Title (T) /Dest [4 0 R /XYZ 7 0 R 5] >>", "8 0 R", "7 0 R");

        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.XYZ, Top = 5 }));
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.ObjectReferenceChainCut);
    }

    /// <summary>A document whose only bookmark and whose opening lead to <paramref name="destination"/>, whose operands are the objects from 7.</summary>
    private static PdfDocument Viewing(string destination) => Document(
        $"/Outlines << /First 6 0 R >> /OpenAction {destination}", $"<< /Title (T) /Dest {destination} >>",
        "10.5", "700", "/XYZ", "null", "/Fit", "9 0 R", "8 0 R", "[1]", "(XYZ)");

    [Fact]
    public void A_destination_is_taken_before_an_action()
    {
        var target = TargetOf("/Dest [4 0 R /Fit] /A << /S /URI /URI (https://example.com/) >>");

        target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)1));
        TargetOf("/Dest null /A << /S /URI /URI (https://example.com/) >>").Should().Be(PdfOutlineTarget.ToUri("https://example.com/"), "a null destination is none");
    }

    [Theory]
    [InlineData("/F (other.pdf) /D [7 /Fit]", "other.pdf", 7, null)]
    [InlineData("/F (other.pdf) /D (chapter)", "other.pdf", null, "chapter")]
    [InlineData("/F (other.pdf) /D /chapter", "other.pdf", null, "chapter")]
    [InlineData("/F (other.pdf)", "other.pdf", null, null)]
    [InlineData("/F (other.pdf) /D [3 0 R /Fit]", "other.pdf", null, null)]
    [InlineData("/F << /Type /Filespec /F (plain.pdf) /UF (unicode.pdf) >>", "unicode.pdf", null, null)]
    [InlineData("/F << /Type /Filespec /F (plain.pdf) >>", "plain.pdf", null, null)]
    [InlineData("/F << /UF () /F (plain.pdf) >>", "plain.pdf", null, null)]
    [InlineData("/F << /Unix (unix.pdf) >>", "unix.pdf", null, null)]
    [InlineData("/F << /Mac (mac.pdf) /Unix (unix.pdf) >>", "mac.pdf", null, null)]
    [InlineData("/F << /DOS (dos.pdf) /Mac (mac.pdf) >>", "dos.pdf", null, null)]
    public void A_go_to_remote_action_is_a_file_and_where_it_opens(string entries, string file, int? page, string? name)
    {
        var target = TargetOf($"/A << /S /GoToR {entries} >>").Should().BeOfType<PdfRemoteTarget>().Subject;

        target.Should().Be(PdfOutlineTarget.ToRemote(file, Opening(page, name)));
        Opened(target.Destination).Should().Be((page, name));
    }

    [Theory]
    [InlineData("/T << /R /C /N (exhibit.pdf) >> /D [0 /Fit]", 0, null)]
    [InlineData("/T << /R /C /N (exhibit.pdf) >> /D (chapter)", null, "chapter")]
    [InlineData("/T << /R /C /N (exhibit.pdf) >>", null, null)]
    [InlineData("/F null /T << /R /C /N (exhibit.pdf) >>", null, null)]
    public void A_go_to_embedded_action_is_an_attachment_and_where_it_opens(string entries, int? page, string? name)
    {
        var target = TargetOf($"/A << /S /GoToE {entries} >>").Should().BeOfType<PdfEmbeddedTarget>().Subject;

        target.Should().Be(PdfOutlineTarget.ToEmbedded("exhibit.pdf", Opening(page, name)));
        Opened(target.Destination).Should().Be((page, name));
    }

    private static PdfRemoteDestination Opening(int? page, string? name) =>
        page is { } index ? new PdfDestination((PdfPageIndex)index) : name is not null ? name : default(PdfRemoteDestination);

    private static (int? Page, string? Name) Opened(PdfRemoteDestination destination) => destination switch
    {
        PdfDestination page => (page.Page.Value, null),
        string name => (null, name),
        null => (null, null),
    };

    [Fact]
    public void A_URI_action_is_its_URI() =>
        TargetOf("/A << /S /URI /URI (https://example.com/a) >>").Should().BeOfType<PdfUriTarget>().Which.Uri.Should().Be("https://example.com/a");

    [Theory]
    [InlineData("<68747470733A2F2F782E66722FC3A02F41>", "https://x.fr/%C3%A0/A")]
    [InlineData("<782E66722FE9>", "x.fr/%E9")]
    [InlineData("<613A7F80>", "a:\u007F%80")]
    [InlineData("<FEFF0061003A00E9>", "a:%C3%A9")]
    [InlineData("<EFBBBF613AC3A9>", "a:%C3%A9")]
    [InlineData("<FFFE61003A00E900>", "a:%C3%A9")]
    [InlineData("9 0 R", "chapter")]
    public void A_URI_past_ASCII_is_percent_encoded(string uri, string read) =>
        TargetOf($"/A << /S /URI /URI {uri} >>").Should().Be(PdfOutlineTarget.ToUri(read), "a caller can give it back");

    [Theory]
    [InlineData("<< /S /JavaScript /JS (app.alert\\(1\\)) >>", "JavaScript")]
    [InlineData("<< /S /Launch /F (tool.exe) >>", "Launch")]
    [InlineData("<< /S /URI >>", "URI")]
    [InlineData("<< /S /GoToR /D [0 /Fit] >>", "GoToR")]
    [InlineData("<< /S /GoToR /F 12 >>", "GoToR")]
    [InlineData("<< /S /GoTo >>", "GoTo")]
    [InlineData("<< /S /GoTo /D [99 0 R /Fit] >>", "GoTo")]
    [InlineData("<< /S /GoToE /F (other.pdf) /T << /R /C /N (exhibit.pdf) >> >>", "GoToE")]
    [InlineData("<< /S /GoToE /T << /R /C /N (exhibit.pdf) /T << /R /C /N (inner.pdf) >> >> >>", "GoToE")]
    [InlineData("<< /S /GoToE /T << /R /P >> >>", "GoToE")]
    [InlineData("<< /S /GoToE /T << /R /C /P 0 /A 0 >> >>", "GoToE")]
    [InlineData("<< /S /GoToE /T (exhibit.pdf) >>", "GoToE")]
    [InlineData("<< /S /GoToE >>", "GoToE")]
    [InlineData("<< /D [3 0 R /Fit] >>", null)]
    [InlineData("<< /S (GoTo) /D [3 0 R /Fit] >>", null)]
    public void Any_other_action_is_given_as_the_document_holds_it(string action, string? type)
    {
        var target = TargetOf($"/A {action}").Should().BeOfType<PdfOtherTarget>().Subject;

        ((target.Action.GetRaw(PdfName.Get("S")) as PdfName)?.Value).Should().Be(type);
    }

    [Fact]
    public void Items_that_share_an_object_share_what_it_reads_as()
    {
        using var document = Document(
            "/Outlines << /First 6 0 R >>",
            "<< /Title 8 0 R /A 9 0 R /Next 7 0 R >>",
            "<< /Title 8 0 R /A 9 0 R >>",
            "(Shared)",
            "<< /S /URI /URI 10 0 R >>",
            "(https://example.com/)");

        var items = document.Outline.Items;

        items[1].Title.Should().BeSameAs(items[0].Title);
        items[1].Target.Should().BeSameAs(items[0].Target);
        items[0].Target.Should().Be(PdfOutlineTarget.ToUri("https://example.com/"));
    }

    // ---- Read: again, and when it cannot be ----

    [Fact]
    public void The_outline_is_read_once_until_the_document_changes()
    {
        using var document = Document("/Outlines << /First 6 0 R >>", "<< /Title (One) /Dest [5 0 R /Fit] /Next 6 0 R >>");

        var read = document.Outline;

        document.Outline.Should().BeSameAs(read);
        _ = Reported(document);

        document.Pages.RemoveAt((PdfPageIndex)0);

        document.Outline.Should().NotBeSameAs(read);
        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)1), "the page moved up by one");
        read.Items[0].Target.Should().Be(PdfOutlineTarget.ToPage((PdfPageIndex)2), "a value read does not change");
    }

    [Fact]
    public void The_outline_of_a_disposed_document_is_refused()
    {
        var document = Document("/Outlines << /First 6 0 R >>", "<< /Title (One) >>");
        _ = document.Outline;
        document.Dispose();

        var read = () => document.Outline;

        read.Should().Throw<ObjectDisposedException>();
    }

    [Fact]
    public void An_outline_cut_within_a_walk_is_read_again_once_it_is_over()
    {
        // The item, object 21, lies in object stream 11, which the reader cannot keep beside stream 10: read both, let go of
        // both, and decoded again once each within a walk of one pass, they leave the item to read as null (PageTests holds
        // a page to the same file).
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines << /First 21 0 R >> >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var fillers = Enumerable.Range(30, 70).ToDictionary(number => number, number => file.Object(number, "(f)"));
        var ten = file.PaddedObjectStream(10, [(23, "(x)"), (25, "(x)")], Decoded);
        var eleven = file.PaddedObjectStream(11, [(21, "<< /Title (Kept) >>"), (22, "(x)"), (24, "(x)")], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            100,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, pages, 0),
                3 => (1, page, 0),
                >= 30 => (1, fillers[number], 0),
                10 => (1, ten, 0),
                11 => (1, eleven, 0),
                21 or 22 or 24 => (2, 11, number == 21 ? 0 : number / 2 - 10),
                23 or 25 => (2, 10, (number - 23) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);
        _ = document.GetObject(21);
        _ = document.GetObject(23);

        foreach (var number in fillers.Keys)
        {
            _ = document.GetObject(number);
        }

        PdfOutline within;
        int cuts;
        document.Reader.BeginWalk("test");

        try
        {
            for (var number = 22; number < 26; number++)
            {
                document.GetObject(number).Should().BeOfType<PdfString>();
            }

            cuts = document.Reader.WalkCuts;
            within = document.Outline;
        }
        finally
        {
            document.Reader.EndWalk();
        }

        document.Reader.WalkCuts.Should().BeGreaterThan(cuts, "the guard cut the item's read");
        within.Count.Should().Be(0);
        document.Outline.Items.Should().ContainSingle().Which.Title.Should().Be("Kept");
    }

    [Fact]
    public void The_object_streams_an_outline_goes_back_to_are_decoded_again_within_the_walks_guard()
    {
        // The items take turns between two object streams the reader cannot keep together: past one more decoding of each, the
        // next item reads as null, the guard's cut, which ends the list, and the outline is kept as it was read.
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines << /First 21 0 R >> >>");
        var pages = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var fillers = Enumerable.Range(30, 70).ToDictionary(number => number, number => file.Object(number, "(f)"));
        var ten = file.PaddedObjectStream(10, [(23, "<< /Title (2) /Next 22 0 R >>"), (25, "<< /Title (4) /Next 24 0 R >>")], Decoded);
        var eleven = file.PaddedObjectStream(11, [(21, "<< /Title (1) /Next 23 0 R >>"), (22, "<< /Title (3) /Next 25 0 R >>"), (24, "<< /Title (5) >>")], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            100,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, pages, 0),
                3 => (1, page, 0),
                >= 30 => (1, fillers[number], 0),
                10 => (1, ten, 0),
                11 => (1, eleven, 0),
                21 or 22 or 24 => (2, 11, number == 21 ? 0 : number / 2 - 10),
                23 or 25 => (2, 10, (number - 23) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var options = new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);

        var outline = document.Outline;

        outline.Count.Should().BeLessThan(5);
        outline.Add(new PdfOutlineItem("More")).IsCut.Should().BeTrue("what is written of it lacks the items the guard cut");
        document.Diagnostics.Should().Contain(entry => entry.Code == PdfDiagnosticCode.LimitObjectStreamDecodes);
        document.Outline.Should().BeSameAs(outline);
    }

    // ---- The guard ----

    [Fact]
    public void An_outline_past_the_guard_is_read_up_to_it_and_reported()
    {
        var objects = Titled(10, 1000);
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 6600 };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Outlines << /First 6 0 R >>", objects);

        document.Outline.Count.Should().Be(3, "an item weighs about 2,185, its title read and decoded: the fourth passes it");

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitOutline)
            .Which.Message.Should().Contain("up to its first 3 items").And.Contain(nameof(PdfReaderLimits.MaxOutlineLength));
    }

    [Fact]
    public void An_outline_past_the_guard_is_refused_when_the_caller_asks()
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1000 };
        using var document = Open(new PdfReaderOptions { Limits = limits, ThrowOnLimit = true }, "/Outlines << /First 6 0 R >>", Titled(2, 1000));

        var read = () => document.Outline;

        read.Should().Throw<PdfLimitExceededException>();
        read.Should().Throw<PdfLimitExceededException>("a read that failed is not kept");
    }

    [Theory]
    [InlineData(329, 1)]
    [InlineData(328, 0)]
    public void An_outline_of_the_guard_s_very_length_is_read_whole(int bound, int count)
    {
        // The item: 128, its dictionary 16, its keys 7, its values 48, its title's byte and its text's character 2; and the
        // array of three numbers, 64, for each of the two keys that read it.
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = bound };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Outlines << /First 6 0 R >>", "<< /Title (T) /C 7 0 R /F 7 0 R >>", "[1 0 0]");

        document.Outline.Count.Should().Be(count);
        document.Diagnostics.Count(entry => entry.Code == PdfDiagnosticCode.LimitOutline).Should().Be(1 - count);
    }

    [Fact]
    public void A_name_tree_that_fills_the_guard_exactly_is_read_whole()
    {
        // The item weighs 164, and the tree's only node, whose key is empty, 104.
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 268 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >> /Names << /Dests 7 0 R >>",
            "<< /Dest () >>",
            "<< /Names [() [3 0 R /Fit]] >>");

        document.Outline.Items.Should().ContainSingle().Which.Target
            .Should().BeOfType<PdfNamedDestinationTarget>().Which.Destination.Should().Be(new PdfDestination((PdfPageIndex)0));
    }

    [Fact]
    public void A_name_many_items_give_leads_them_to_one_destination()
    {
        using var document = Document(
            "/Outlines << /First 6 0 R >> /Names << /Dests << /Names [(x) [3 0 R /Fit]] >> >>",
            "<< /Dest (x) /Next 7 0 R >>",
            "<< /Dest (x) >>");

        var items = document.Outline.Items;

        ((PdfNamedDestinationTarget)items[1].Target!).Destination
            .Should().NotBeNull().And.BeSameAs(((PdfNamedDestinationTarget)items[0].Target!).Destination);
    }

    [Fact]
    public void The_object_of_a_text_many_items_share_is_weighed_once_and_the_text_at_each()
    {
        var objects = new string[51];

        for (var i = 0; i < 50; i++)
        {
            objects[i] = $"<< /Title 56 0 R /Dest 56 0 R {(i < 49 ? $"/Next {7 + i} 0 R" : string.Empty)} >>";
        }

        objects[50] = $"({new string('t', 1000)})";
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = (50 * (210 + 2000)) + 5300 };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Outlines << /First 6 0 R >>", objects);

        document.Outline.Count.Should().Be(50);
        document.Diagnostics.Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /S /JavaScript /JS (@) >>")]
    [InlineData("<< /S /X /Deep [[<< /K (@) >>]] >>")]
    [InlineData("<< /S /URI /URI (@) >>")]
    [InlineData("<< /S /GoToR /F (@) >>")]
    [InlineData("<< /S /GoToE /T << /R /C /N (@) >> >>")]
    public void What_an_action_holds_is_weighed(string action)
    {
        var objects = new[]
        {
            $"<< /Title (T) /A {action.Replace("@", new string('a', 1000), StringComparison.Ordinal)} >>",
        };
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1000 };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Outlines << /First 6 0 R >>", objects);

        document.Outline.Count.Should().Be(0);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void An_action_many_items_share_is_weighed_once()
    {
        var objects = new string[51];

        for (var i = 0; i < 50; i++)
        {
            objects[i] = $"<< /Title (T) /A 56 0 R {(i < 49 ? $"/Next {7 + i} 0 R" : string.Empty)} >>";
        }

        objects[50] = $"<< /S /JavaScript /JS ({new string('a', 1000)}) >>";
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = (50 * (210 + "JavaScript".Length)) + 1200 };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Outlines << /First 6 0 R >>", objects);

        document.Outline.Count.Should().Be(50);
    }

    [Theory]
    [InlineData("/Title 7 0 R", "[(@)]")]
    [InlineData("/Title 7 0 R", "/@")]
    [InlineData("/F 7 0 R", "(@)")]
    [InlineData("/C 7 0 R", "<< /K (@) >>")]
    [InlineData("/X (@)", "null")]
    [InlineData("/@ 0", "null")]
    [InlineData("/Dest 7 0 R", "[(@)]")]
    [InlineData("/A << /S /GoToE /T << /R /C /N (n) /T 7 0 R >> >>", "[(@)]")]
    [InlineData("/Dest (named)", "[3 0 R /Fit (@)]")]
    [InlineData("/Dest (named)", "<< /D 8 0 R /K (@) >>")]
    public void What_an_item_is_read_from_is_weighed_whatever_it_is(string entry, string own)
    {
        var text = new string('w', 1000);
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1000 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >> /Names << /Dests << /Names [(named) 7 0 R] >> >>",
            $"<< {entry.Replace("@", text, StringComparison.Ordinal)} >>",
            own.Replace("@", text, StringComparison.Ordinal));

        document.Outline.Count.Should().Be(0);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitOutline);
    }

    [Theory]
    [InlineData("/First 7 0 R", "(@)")]
    [InlineData("/Next 7 0 R", "[(@)]")]
    public void What_an_item_leads_to_is_weighed_though_it_is_no_item(string entry, string own)
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1000 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >>",
            $"<< /Title (T) {entry} >>",
            own.Replace("@", new string('w', 1000), StringComparison.Ordinal));

        Shown(document.Outline).Should().Equal("0 T");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void The_names_the_catalog_gives_are_weighed()
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1000 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            $"/Outlines << /First 6 0 R >> /Dests << /{new string('n', 1000)} [3 0 R /Fit] /named [3 0 R /Fit] >>",
            "<< /Title (T) /Dest /named >>");

        document.Outline.Count.Should().Be(0);
    }

    [Fact]
    public void A_name_tree_written_in_the_catalog_is_weighed()
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1000 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            $"/Outlines << /First 6 0 R >> /Names << /Dests << /Names [({new string('k', 1000)}) [3 0 R /Fit]] >> >>",
            "<< /Title (T) /Dest (x) >>");

        document.Outline.Count.Should().Be(0);
    }

    [Fact]
    public void A_destination_that_refers_to_null_leaves_the_item_to_its_action()
    {
        using var document = Document("/Outlines << /First 6 0 R >>", "<< /Title (T) /Dest 7 0 R /A << /S /URI /URI (a:b) >> >>", "null");

        document.Outline.Items[0].Target.Should().Be(PdfOutlineTarget.ToUri("a:b"));
    }

    [Fact]
    public void A_destination_of_its_own_is_weighed_for_each_use_made_of_it()
    {
        // 1,000 characters to tell that it is given, as many to read it, and as many for its text.
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 2800 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >>",
            "<< /Title (T) /Dest 7 0 R >>",
            $"({new string('d', 1000)})");

        document.Outline.Count.Should().Be(0);
    }

    [Theory]
    [InlineData("[3 0 R 7 0 R]")]
    [InlineData("[3 0 R /XYZ 7 0 R 0]")]
    public void What_a_destination_s_operand_is_read_from_is_weighed_once_whatever_it_is(string destination)
    {
        // Each item weighs under 400 characters, the object they share 3,000, a character of its text for three.
        PdfDocument Shared(int bound) => Open(
            new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxOutlineLength = bound } },
            "/Outlines << /First 6 0 R >>",
            $"<< /Title (A) /Next 8 0 R /Dest {destination} >>",
            $"({new string('d', 1000)})",
            $"<< /Title (B) /Next 9 0 R /Dest {destination} >>",
            $"<< /Title (C) /Dest {destination} >>");

        using var once = Shared(4_500);
        using var lacking = Shared(3_000);

        once.Outline.Count.Should().Be(3);
        lacking.Outline.Count.Should().Be(0);
        lacking.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void An_operand_many_destinations_share_is_read_once()
    {
        // The operand, a large object, is let go of by the cache of 64 objects between two items.
        const int items = 300;
        var objects = new List<string> { "null", $"[{string.Concat(Enumerable.Repeat("0 ", 50_000))}]" };

        for (var item = 0; item < items; item++)
        {
            objects.Add($"<< /Title {9 + (2 * item)} 0 R /Dest [3 0 R /XYZ 7 0 R 0] {(item + 1 < items ? $"/Next {10 + (2 * item)} 0 R" : string.Empty)} >>");
            objects.Add("(T)");
        }

        using var document = Open(new PdfReaderOptions { ObjectCacheCapacity = 64 }, "/Outlines << /First 8 0 R >>", [.. objects]);
        _ = document.GetObject(7);
        var allocated = GC.GetAllocatedBytesForCurrentThread();

        document.Outline.Count.Should().Be(items);

        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        allocated.Should().BeLessThan(10_000_000, "the array, of about a megabyte, is read a few times at most");
    }

    [Fact]
    public void An_item_is_read_only_when_its_turn_comes()
    {
        // The item below the first passes the guard: the next, which cannot be read, is not, nor reported.
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1500 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >>",
            "<< /Title (T) /First 7 0 R /Next 8 0 R >>",
            $"<< /Title ({new string('w', 1000)}) >>",
            "<< /Title >> ]");

        Shown(document.Outline).Should().Equal("0 T");
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void An_item_past_the_guard_reads_nothing_more()
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1000 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >>",
            "<< /Title 7 0 R /C 8 0 R >>",
            $"({new string('w', 1000)})",
            "8 0 R");

        document.Outline.Count.Should().Be(0);
        document.Diagnostics.Should().ContainSingle("the color's reference, which loops, is not followed")
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void A_destination_s_name_is_weighed_by_its_bytes_not_by_the_text_they_read_as()
    {
        // A language escape, which the text leaves out: a name of 8,002 bytes that reads as nothing.
        var name = "FEFF" + string.Concat(Enumerable.Repeat("001B0065006E001B", 1000));
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 8000 };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Outlines << /First 6 0 R >>", $"<< /Title (T) /Dest <{name}> >>");

        document.Outline.Count.Should().Be(0);
    }

    [Fact]
    public void A_name_tree_the_guard_cut_short_leaves_its_faults_to_a_whole_read()
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1500 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >> /Names << /Dests << /Kids [7 0 R 8 0 R] >> >>",
            "<< /Title (T) /Dest (x) >>",
            "<< /Names [(a) [3 0 R /Fit] (a) [3 0 R /Fit]] >>",
            $"<< /Names [({new string('k', 1000)}) [3 0 R /Fit] 12 [3 0 R /Fit]] >>");

        _ = document.Outline;
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitOutline);

        _ = NameTreeReader.Read(document, document.Catalog.GetDictionary(PdfName.Names)!.GetRaw(PdfName.Dests), PdfName.Dests);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.NameTreeEntriesIgnored)
            .Which.Message.Should().Contain("1 key(s) met again, 1 pair(s)");
    }

    [Theory]
    [InlineData("/Title 6 0 R")]
    [InlineData("/Title (T) /Dest 6 0 R")]
    [InlineData("/Title (T) /A << /S /URI /URI 6 0 R >>")]
    [InlineData("/Title (T) /A << /S /GoToR /F 6 0 R >>")]
    [InlineData("/Title (T) /A << /S /GoToR /F (f) /D 6 0 R >>")]
    [InlineData("/Title (T) /A << /S /GoToE /T << /R /C /N 6 0 R >> >>")]
    [InlineData("/Title (T) /A << /S /GoToE /T << /R /C /N (n) >> /D 6 0 R >>")]
    [InlineData("/Title (T) /A << /S 6 0 R >>", "/")]
    public void A_text_items_share_weighs_at_each(string shares, string kind = "(")
    {
        // One text of a thousand characters, which whatever writes the outline writes at each item.
        var text = kind + new string('k', 1000) + (kind == "(" ? ")" : string.Empty);
        var objects = new string[51];
        objects[0] = text;

        for (var item = 1; item < objects.Length; item++)
        {
            objects[item] = $"<< {shares} {(item < 50 ? $"/Next {7 + item} 0 R" : string.Empty)} >>";
        }

        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 20_000 };
        using var document = Open(new PdfReaderOptions { Limits = limits }, "/Outlines << /First 7 0 R >>", objects);

        document.Outline.Count.Should().BeInRange(8, 16);
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void Many_values_an_action_holds_are_weighed_each()
    {
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 10_000 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits },
            "/Outlines << /First 6 0 R >>",
            $"<< /Title (T) /A << /S /X /Many [{string.Concat(Enumerable.Repeat("0 ", 1000))}] >> >>");

        document.Outline.Count.Should().Be(0);
    }

    [Theory]
    [InlineData("(@)", "[3 0 R /Fit]")]
    [InlineData("50 0 R", "[3 0 R /Fit]")]
    [InlineData("50 0 R", "null", "[(@)]")]
    [InlineData("(short)", "[3 0 R /Fit (@)]")]
    public void The_name_tree_an_item_s_destination_is_looked_up_in_is_weighed(string key, string value, string own = "(@)")
    {
        var text = new string('k', 1000);
        var objects = new string[45];
        Array.Fill(objects, "null");
        objects[0] = "<< /Title (Kept) /Next 7 0 R >>";
        objects[1] = "<< /Title (Cut) /Dest (absent) >>";

        // The node after it, never reached, would report that its chain of references is cut.
        for (var link = 0; link < 40; link++)
        {
            objects[3 + link] = $"{10 + link} 0 R";
        }

        objects[2] = $"<< /Names [{key.Replace("@", text, StringComparison.Ordinal)} {value.Replace("@", text, StringComparison.Ordinal)}] >>";
        objects[44] = own.Replace("@", text, StringComparison.Ordinal);
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 1500 };
        using var document = Open(
            new PdfReaderOptions { Limits = limits }, "/Outlines << /First 6 0 R >> /Names << /Dests << /Kids [8 0 R 9 0 R] >> >>", objects);

        Shown(document.Outline).Should().Equal("0 Kept");
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LimitOutline);
    }

    [Fact]
    public void Long_names_in_compressed_streams_cost_no_more_than_the_guard()
    {
        // Each key is a string of its own, of a million bytes, that a few hundred bytes of the file compress.
        const int keys = 60;
        const int length = 1_000_000;
        var file = new HandWrittenFile(version: "1.5");
        var offsets = new long[13 + (2 * keys)];
        offsets[1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines << /First 4 0 R >> /Names << /Dests 5 0 R >> >>");
        offsets[2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        offsets[3] = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        offsets[4] = file.Object(4, "<< /Title (T) /Dest (x) >>");
        offsets[5] = file.Object(5, $"<< /Names [{string.Concat(Enumerable.Range(0, keys).Select(key => $"{13 + key} 0 R [3 0 R /Fit] "))}] >>");

        for (var key = 0; key < keys; key++)
        {
            offsets[13 + keys + key] = file.PaddedObjectStream(13 + keys + key, [(13 + key, $"({key}{new string('k', length)})")], length + 100);
        }

        file.CompressedCrossReferenceStream(
            12,
            13 + (2 * keys),
            number => number >= 13 && number < 13 + keys ? (2, 13 + keys + (number - 13), 0) : offsets[number] > 0 ? (1, offsets[number], 0) : (0, 0, 0),
            "/Root 1 0 R");
        var limits = PdfReaderLimits.Default with { MaxOutlineLength = 9_000_000 };
        using var document = new PdfReader(new PdfReaderOptions { Limits = limits }).Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);

        var allocated = GC.GetAllocatedBytesForCurrentThread();
        document.Outline.Count.Should().Be(0);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;

        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitOutline);
        allocated.Should().BeLessThan(60_000_000, "three or four keys are read of the sixty");
    }

    [Theory]
    [InlineData("7 0 R")]
    [InlineData("<< /D 7 0 R >>")]
    public void A_value_many_names_lead_to_is_read_once(string value)
    {
        // The value, a large object, is let go of by the cache of 64 objects between two names.
        const int names = 300;
        const int numbers = 50_000;
        var objects = new List<string> { "<< /Title (T) /Next 100 0 R /Dest (0) >>", $"[3 0 R /Fit {string.Concat(Enumerable.Repeat("0 ", numbers))}]" };

        while (objects.Count < 94)
        {
            objects.Add("null");
        }

        for (var item = 1; item < names; item++)
        {
            var at = 94 + (2 * (item - 1));
            objects.Add($"<< /Title {at + 7} 0 R /Dest ({item}) {(item + 1 < names ? $"/Next {at + 8} 0 R" : string.Empty)} >>");
            objects.Add("(T)");
        }

        var tree = string.Concat(Enumerable.Range(0, names).Select(name => $"({name}) {value} "));
        using var document = Open(
            new PdfReaderOptions { ObjectCacheCapacity = 64 }, $"/Outlines << /First 6 0 R >> /Names << /Dests << /Names [{tree}] >> >>", [.. objects]);
        _ = document.GetObject(7);
        var allocated = GC.GetAllocatedBytesForCurrentThread();

        document.Outline.Count.Should().Be(names);

        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        allocated.Should().BeLessThan(10_000_000, "the array, of about a megabyte, is read a few times at most");
    }

    // ---- Made by a caller ----

    [Fact]
    public void An_outline_made_of_items_counts_them_at_every_level()
    {
        var outline = new PdfOutline([
            new PdfOutlineItem("One") { Children = [new PdfOutlineItem("One.One") { Children = [new PdfOutlineItem("Deep")] }, new PdfOutlineItem("One.Two")] },
            new PdfOutlineItem("Two", PdfOutlineTarget.ToPage((PdfPageIndex)0)),
        ]);

        (outline.Count, outline.Depth).Should().Be((5, 3));
        Shown(outline).Should().Equal("0 One", "1 One.One", "2 Deep", "1 One.Two", "0 Two");
    }

    [Fact]
    public void An_outline_and_an_item_copy_the_lists_they_are_given()
    {
        var items = new List<PdfOutlineItem> { new("One") };
        var outline = new PdfOutline(items);
        var parent = new PdfOutlineItem("Parent") { Children = items };

        items.Add(new("Two"));

        outline.Items.Should().ContainSingle();
        parent.Children.Should().ContainSingle();
    }

    [Fact]
    public void An_item_changed_is_another_and_the_first_is_kept()
    {
        var item = new PdfOutlineItem("One") { Children = [new("Below")] };

        var changed = item with { Title = "Two", IsBold = true };

        (item.Title, item.IsBold).Should().Be(("One", false));
        (changed.Title, changed.IsBold).Should().Be(("Two", true));
        changed.Children.Should().Equal(item.Children);
        new PdfOutline([item with { Children = [] }]).Depth.Should().Be(1, "the items below it are counted again");
    }

    [Fact]
    public void Outlines_are_equal_where_every_item_is()
    {
        PdfOutline Made(Func<PdfOutlineItem, PdfOutlineItem>? change = null)
        {
            var deep = new PdfOutlineItem("Deep", PdfOutlineTarget.ToUri("https://example.com/"))
            {
                Color = new PdfRgbColor(1, 0, 0),
                IsBold = true,
                IsItalic = true,
                IsOpen = true,
                Children = [new("Below")],
            };
            return new([new PdfOutlineItem("One") { Children = [change is null ? deep : change(deep)] }]);
        }

        var outline = Made();

        outline.Equals(Made()).Should().BeTrue();
        outline.GetHashCode().Should().Be(Made().GetHashCode());
        outline.Items[0].Should().Be(Made().Items[0]);

        foreach (var change in (Func<PdfOutlineItem, PdfOutlineItem>[])
        [
            item => item with { Title = "Other" },
            item => item with { Target = null },
            item => item with { Color = null },
            item => item with { IsBold = false },
            item => item with { IsItalic = false },
            item => item with { IsOpen = false },
            item => item with { Children = [] },
            item => item with { Children = [new("Other")] },
            item => item with { Children = [new("Below"), new("Next")] },
        ])
        {
            outline.Should().NotBe(Made(change));
        }

        outline.Should().NotBe(new PdfOutline([.. outline.Items, new("Two")]));
        outline.Items[0].Equals(null).Should().BeFalse();
        outline.Equals(null).Should().BeFalse();
    }

    [Fact]
    public void A_target_gives_what_it_was_made_with()
    {
        var there = new PdfDestination((PdfPageIndex)3) { Top = 700, Fit = PdfDestinationFit.Create("FitH") };

        PdfOutlineTarget.ToPage((PdfPageIndex)3).Should().Be(PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)3)));
        PdfOutlineTarget.ToPage(there).Destination.Should().BeSameAs(there);
        PdfOutlineTarget.ToNamedDestination("chapter").Name.Should().Be("chapter");
        PdfOutlineTarget.ToNamedDestination("chapter").Destination.Should().BeNull();
        PdfOutlineTarget.ToRemote("a.pdf", there).File.Should().Be("a.pdf");
        PdfOutlineTarget.ToEmbedded("a.pdf", there).Attachment.Should().Be("a.pdf");
        PdfOutlineTarget.ToUri("https://example.com/").Uri.Should().Be("https://example.com/");

        foreach (var made in (PdfRemoteDestination[])[PdfOutlineTarget.ToRemote("a.pdf", there).Destination, PdfOutlineTarget.ToEmbedded("a.pdf", there).Destination])
        {
            Opened(made).Should().Be((3, null));
        }

        Opened(PdfOutlineTarget.ToRemote("a.pdf", "chapter").Destination).Should().Be((null, "chapter"));
        Opened(PdfOutlineTarget.ToRemote("a.pdf").Destination).Should().Be((null, null));
    }

    [Fact]
    public void Targets_are_equal_where_all_they_give_is()
    {
        var there = new PdfDestination((PdfPageIndex)3);
        PdfOutlineTarget[] apart =
        [
            PdfOutlineTarget.ToPage(there), PdfOutlineTarget.ToNamedDestination("a"), PdfOutlineTarget.ToUri("a"),
            PdfOutlineTarget.ToRemote("a"), PdfOutlineTarget.ToRemote("a", there), PdfOutlineTarget.ToRemote("a", "b"),
            PdfOutlineTarget.ToEmbedded("a"), PdfOutlineTarget.ToEmbedded("a", there), PdfOutlineTarget.ToEmbedded("a", "b"),
        ];

        apart.Distinct().Should().HaveCount(apart.Length);
        PdfOutlineTarget.ToRemote("a", new PdfDestination((PdfPageIndex)3)).Should().Be(apart[4]);
        PdfOutlineTarget.ToRemote("a", new PdfDestination((PdfPageIndex)3)).GetHashCode().Should().Be(apart[4].GetHashCode());
        PdfOutlineTarget.ToEmbedded("a", "b").Should().Be(apart[8]);
    }

    [Fact]
    public void What_no_file_can_hold_is_refused()
    {
        Action[] refused =
        [
            () => _ = new PdfOutline(null!),
            () => _ = new PdfOutline([null!]),
            () => _ = new PdfOutlineItem(null!),
            () => _ = new PdfOutlineItem("\ud800"),
            () => _ = new PdfOutlineItem("T") with { Title = "a\udc00" },
            () => _ = new PdfOutlineItem("T") { Children = null! },
            () => _ = new PdfOutlineItem("T") { Children = [null!] },
            () => _ = PdfOutlineTarget.ToPage((PdfDestination)null!),
            () => _ = PdfOutlineTarget.ToNamedDestination(string.Empty),
            () => _ = PdfOutlineTarget.ToNamedDestination("\ud800"),
            () => _ = PdfOutlineTarget.ToRemote(string.Empty),
            () => _ = PdfOutlineTarget.ToRemote("a.pdf", string.Empty),
            () => _ = PdfOutlineTarget.ToEmbedded(string.Empty),
            () => _ = PdfOutlineTarget.ToEmbedded("a.pdf", string.Empty),
            () => _ = PdfOutlineTarget.ToUri(string.Empty),
            () => _ = PdfOutlineTarget.ToUri("https://example.com/é"),
            () => _ = new PdfRgbColor(-0.1, 0, 0),
            () => _ = new PdfRgbColor(0, 1.1, 0),
            () => _ = new PdfRgbColor(0, 0, double.NaN),
        ];

        foreach (var make in refused)
        {
            make.Should().Throw<ArgumentException>();
        }
    }

    [Fact]
    public void Items_past_what_an_outline_counts_are_refused()
    {
        // 2^30 items below each: one more level of two passes what an int counts.
        IReadOnlyList<PdfOutlineItem> items = [new("T"), new("T")];

        for (var level = 1; level < 30; level++)
        {
            var item = new PdfOutlineItem("T") { Children = items };
            items = [item, item];
        }

        new PdfOutline(items).Count.Should().Be(int.MaxValue - 1);
        new PdfOutline([.. items, new("T")]).Count.Should().Be(int.MaxValue);
        new PdfOutline(items).Equals(new PdfOutline(items)).Should().BeTrue("a list both hold is not compared with itself");
        var below = () => new PdfOutlineItem("T") { Children = [new("T") { Children = items }, new("T"), new("T")] };
        var top = () => new PdfOutline([.. items, new("T"), new("T")]);

        below.Should().Throw<ArgumentException>();
        top.Should().Throw<ArgumentException>();
    }

    /// <summary>Gives each item, its level and its title, in the order a viewer lists them.</summary>
    private static List<string> Shown(PdfOutline outline)
    {
        var shown = new List<string>();
        var pending = new Stack<(PdfOutlineItem Item, int Level)>();
        Push(outline.Items, 0);

        while (pending.TryPop(out var next))
        {
            shown.Add(string.Create(CultureInfo.InvariantCulture, $"{next.Level} {next.Item.Title}"));
            Push(next.Item.Children, next.Level + 1);
        }

        return shown;

        void Push(IReadOnlyList<PdfOutlineItem> items, int level)
        {
            for (var at = items.Count - 1; at >= 0; at--)
            {
                pending.Push((items[at], level));
            }
        }
    }

    private static string Reported(PdfDocument document) =>
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.OutlineItemsIgnored).Which.Message;

    /// <summary>The target of a document's only item, whose dictionary holds <paramref name="entry"/>; object 9 is a name's string.</summary>
    private static PdfOutlineTarget? TargetOf(string entry, string catalog = "")
    {
        using var document = Document($"/Outlines << /First 6 0 R >> {catalog}", $"<< /Title (T) {entry} >>", "null", "null", "(chapter)");
        return document.Outline.Items.Should().ContainSingle().Which.Target;
    }

    private static string[] Titled(int items, int length)
    {
        var objects = new string[items];

        for (var i = 0; i < items; i++)
        {
            objects[i] = $"<< /Title ({new string('t', length)}) {(i + 1 < items ? $"/Next {7 + i} 0 R" : string.Empty)} >>";
        }

        return objects;
    }

    private static PdfDocument Document(string entries, params string[] objects) => Open(PdfReaderOptions.Default, entries, objects);

    /// <summary>A document of three pages, objects 3 to 5, whose catalog holds <paramref name="entries"/>; its other objects from 6.</summary>
    private static PdfDocument Open(PdfReaderOptions options, string entries, params string[] objects)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entries} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R >>");

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(6 + i, objects[i]);
        }

        return new PdfReader(options).Open(builder.BuildClassic(rootNumber: 1));
    }
}
