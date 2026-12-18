using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's open action (#1032): read from a document's catalog as a destination on one of its pages or an action
/// (<c>OpenActionReader</c>), and set by the caller on a document made of parts (<see cref="PdfAssemblyOptions.OpenAction"/>).
/// </summary>
public class OpenActionTests
{
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");

    [Fact]
    public void A_document_that_gives_none_opens_at_nothing_read()
    {
        using var document = Document(string.Empty);

        document.OpenAction.Should().BeNull();
    }

    [Theory]
    [InlineData("[4 0 R /XYZ 10 700 1.5]", 1, "XYZ", 10d, 700d, null, null, 1.5d)]
    [InlineData("[4 0 R /XYZ null 700 0]", 1, "XYZ", null, 700d, null, null, 0d)]
    [InlineData("[3 0 R /Fit]", 0, "Fit", null, null, null, null, null)]
    [InlineData("[5 0 R /FitH 620]", 2, "FitH", null, 620d, null, null, null)]
    [InlineData("[5 0 R /FitBH 620]", 2, "FitBH", null, 620d, null, null, null)]
    [InlineData("[5 0 R /FitV 15]", 2, "FitV", 15d, null, null, null, null)]
    [InlineData("[5 0 R /FitBV 15]", 2, "FitBV", 15d, null, null, null, null)]
    [InlineData("[4 0 R /XYZ 10 700]", 1, "XYZ", 10d, 700d, null, null, null)]
    [InlineData("[4 0 R /XYZ null null -3]", 1, "XYZ", null, null, null, null, null)]
    [InlineData("[5 0 R /FitH]", 2, "FitH", null, null, null, null, null)]
    [InlineData("[5 0 R /FitV null]", 2, "FitV", null, null, null, null, null)]
    [InlineData("[3 0 R /FitR 1 2 3 4]", 0, "FitR", 1d, 4d, 3d, 2d, null)]
    [InlineData("[3 0 R /FitR 1.5 -2 3 4]", 0, "FitR", 1.5d, 4d, 3d, -2d, null)]
    [InlineData("[3 0 R /FitB]", 0, "FitB", null, null, null, null, null)]
    public void An_explicit_destination_is_read_with_the_numbers_its_fit_takes(
        string destination, int page, string fit, double? left, double? top, double? right, double? bottom, double? zoom)
    {
        using var document = Document($"/OpenAction {destination}");

        document.OpenAction.Should().BeEquivalentTo(new PdfOpenAction(new PdfDestination((PdfPageIndex)page)
        {
            Fit = PdfDestinationFit.Create(fit),
            Left = left,
            Top = top,
            Right = right,
            Bottom = bottom,
            Zoom = zoom,
        }));
    }

    [Theory]
    [InlineData("[4 0 R]", "a destination that names no fit")]
    [InlineData("[4 0 R (XYZ) 1 2 3]", "a fit that is no name")]
    [InlineData("[4 0 R /Zoomed]", "a name no fit holds")]
    [InlineData("[4 0 R /fit]", "a fit's name in another case")]
    [InlineData("[4 0 R /Fit#00H 3]", "a name no fit holds, with a byte 0")]
    [InlineData("[4 0 /XYZ 1 2 3]", "a reference that lost its R, read as an index and a number")]
    [InlineData("[4 0]", "a reference cut before its R")]
    [InlineData("[4 0 R /XYZ]", "an XYZ without its operands")]
    [InlineData("[4 0 R /XYZ 1]", "an XYZ with one operand")]
    [InlineData("[4 0 R /XYZ 1 2 3 4]", "an XYZ with four operands")]
    [InlineData("[4 0 R /XYZ (1) 2 3]", "an operand that is no number")]
    [InlineData("[4 0 R /XYZ 1 6 0 R 3]", "an operand held as an object of its own")]
    [InlineData("[4 0 R /Fit 1]", "a Fit with an operand")]
    [InlineData("[4 0 R /FitB null]", "a FitB with an operand")]
    [InlineData("[4 0 R /FitH 1 2]", "a FitH with two operands")]
    [InlineData("[4 0 R /FitBV /Left]", "a FitBV whose operand is a name")]
    [InlineData("[4 0 R /FitR 1 2 3]", "a FitR with three operands")]
    [InlineData("[4 0 R /FitR 1 null 3 4]", "a FitR with a null")]
    [InlineData("[4 0 R /FitR 1 2 3 4 5]", "a FitR with five operands")]
    public void A_destination_ISO_32000_does_not_define_opens_at_nothing_read(string destination, string because)
    {
        using var document = Document($"/OpenAction {destination}", "2");

        document.OpenAction.Should().BeNull(because);
    }

    [Theory]
    [InlineData("[2 /Fit]", 2)]
    [InlineData("[0 /Fit]", 0)]
    public void A_destination_that_names_its_page_by_index_opens_that_page(string destination, int page)
    {
        using var document = Document($"/OpenAction {destination}");

        document.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)page);
    }

    [Theory]
    [InlineData("[3 /Fit]", "an index past the last page")]
    [InlineData("[-1 /Fit]", "a negative index")]
    [InlineData("[2 0 R /Fit]", "the page tree's node, which is no page")]
    [InlineData("[9 0 R /Fit]", "an object the file lacks")]
    [InlineData("[(page) /Fit]", "a string")]
    [InlineData("[]", "no page at all")]
    [InlineData("/Fit", "a name, which is neither a destination nor an action")]
    [InlineData("7", "a number")]
    public void A_destination_that_lands_on_no_page_listed_opens_at_nothing_read(string destination, string because)
    {
        using var document = Document($"/OpenAction {destination}");

        document.OpenAction.Should().BeNull(because);
    }

    [Fact]
    public void A_destination_held_as_an_object_of_its_own_is_resolved()
    {
        using var document = Document("/OpenAction 6 0 R", "[5 0 R /FitH 300]");

        document.OpenAction!.Destination.Should().BeEquivalentTo(new PdfDestination((PdfPageIndex)2) { Fit = PdfDestinationFit.FitH, Top = 300 });
    }

    [Fact]
    public void A_go_to_action_gives_its_dictionary_its_type_and_where_it_leads()
    {
        using var document = Document("/OpenAction 6 0 R", "<< /S /GoTo /D [4 0 R /Fit] >>");

        var opened = document.OpenAction!;
        opened.ActionType.Should().Be(PdfName.Get("GoTo"));
        ReferenceEquals(opened.Action, document.GetObject(new PdfObjectId(6, 0))).Should().BeTrue("the action is given as the document holds it");
        opened.Destination.Should().BeEquivalentTo(new PdfDestination((PdfPageIndex)1));
    }

    [Theory]
    [InlineData("<< /S /JavaScript /JS (app.alert\\(1\\)) >>", "JavaScript")]
    [InlineData("<< /S /Named /N /Print >>", "Named")]
    [InlineData("<< /S /GoTo /D [9 0 R /Fit] >>", "GoTo")]
    [InlineData("<< /S /GoTo /D (missing) >>", "GoTo")]
    [InlineData("<< /S /GoTo /D /missing >>", "GoTo")]
    [InlineData("<< /S /GoTo /D [4 0 R /Zoomed] >>", "GoTo")]
    [InlineData("<< /S /GoTo >>", "GoTo")]
    public void An_action_that_leads_to_no_page_listed_is_given_without_a_destination(string action, string type)
    {
        using var document = Document($"/OpenAction {action}");

        var opened = document.OpenAction!;
        opened.Action.Should().NotBeNull();
        opened.ActionType.Should().Be(PdfName.Get(type));
        opened.Destination.Should().BeNull();
    }

    [Fact]
    public void An_action_that_names_no_type_is_given_without_one()
    {
        using var document = Document("/OpenAction << /D [3 0 R /Fit] >>");

        document.OpenAction!.ActionType.Should().BeNull();
        document.OpenAction!.Destination.Should().BeNull("only a go-to action leads to a destination");
    }

    [Theory]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) [5 0 R /Fit]] >> >>", "a string, in the name tree")]
    [InlineData("/D /chapter >> /Dests << /chapter [5 0 R /Fit] >>", "a name, in the catalog's /Dests")]
    [InlineData("/D (chapter) >> /Dests << /chapter [5 0 R /Fit] >>", "a string held only as a name")]
    [InlineData("/D /chapter >> /Names << /Dests << /Names [(chapter) [5 0 R /Fit]] >> >>", "a name held only as a string")]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [<FEFF0063006800610070007400650072> [5 0 R /Fit]] >> >>", "a key that reads as its text")]
    [InlineData("/D <FEFF0063006800610070007400650072> >> /Dests << /chapter [5 0 R /Fit] >>", "a string whose text a name holds")]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) << /D [5 0 R /Fit] >>] >> >>", "a value that is a dictionary")]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) 6 0 R] >> >>", "a value held as an object of its own")]
    [InlineData("/D /chapter >> /Names << /Dests << /Names [<FEFF0063006800610070007400650072> [5 0 R /Fit]] >> >>", "a name whose text a string holds")]
    [InlineData("/D (chapter) >> /Dests << /chapter [5 0 R /Fit] >> /Names << /Dests << /Names [<FEFF0063006800610070007400650072> [3 0 R /Fit]] >> >>", "a name holding the bytes before a string holding the text")]
    [InlineData("/D <FEFF0063006800610070007400650072> >> /Dests << /chapter [3 0 R /Fit] >> /Names << /Dests << /Names [<EFBBBF63686170746572> [5 0 R /Fit]] >> >>", "a string holding the text before a name holding it")]
    [InlineData("/D /chapter >> /Names << /Dests << /Names [<FEFF0063006800610070007400650072> [3 0 R /Fit] <EFBBBF63686170746572> [5 0 R /Fit]] >> >>", "the key whose bytes come first among those holding the text")]
    [InlineData("/D /chapter >> /Names << /Dests << /Names [<EFBBBF63686170746572> [5 0 R /Fit] <FEFF0063006800610070007400650072> [3 0 R /Fit]] >> >>", "the key whose bytes come first, given first")]
    public void A_go_to_action_s_named_destination_is_looked_up_as_viewers_look_it_up(string entries, string because)
    {
        using var document = Document($"/OpenAction << /S /GoTo {entries}", "[5 0 R /Fit]");

        document.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2, because);
    }

    [Theory]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) << /S /GoTo >>] >> >>", "a value with no /D")]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) << /D (other) >> (other) [5 0 R /Fit]] >> >>", "a value whose /D is another name")]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) (other) (other) [5 0 R /Fit]] >> >>", "a value that is another name")]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) /other] >> >> /Dests << /other [5 0 R /Fit] >>", "a value that is a name")]
    [InlineData("/D (chapter) >> /Names << /Dests << /Names [(chapter) << /D << /D [5 0 R /Fit] >> >>] >> >>", "a /D that is a dictionary in its turn")]
    public void A_named_destination_leads_to_one_destination_never_to_a_second_name(string entries, string because)
    {
        using var document = Document($"/OpenAction << /S /GoTo {entries}");

        document.OpenAction!.Destination.Should().BeNull(because);
    }

    [Fact]
    public void A_name_held_both_ways_opens_where_its_own_kind_holds_it()
    {
        const string Held = "/Dests << /chapter [3 0 R /Fit] >> /Names << /Dests << /Names [(chapter) [5 0 R /Fit]] >> >>";
        using var named = Document($"/OpenAction << /S /GoTo /D /chapter >> {Held}");
        using var stringed = Document($"/OpenAction << /S /GoTo /D (chapter) >> {Held}");

        named.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)0);
        stringed.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2);
    }

    [Fact]
    public void A_key_held_by_its_bytes_wins_over_one_that_reads_as_its_text()
    {
        using var document = Document(
            "/OpenAction << /S /GoTo /D (chapter) >> /Names << /Dests << /Names " +
            "[<FEFF0063006800610070007400650072> [3 0 R /Fit] (chapter) [5 0 R /Fit]] >> >>");
        using var encoded = Document(
            "/OpenAction << /S /GoTo /D <FEFF0063006800610070007400650072> >> /Names << /Dests << /Names " +
            "[<FEFF0063006800610070007400650072> [3 0 R /Fit] (chapter) [5 0 R /Fit]] >> >>");

        document.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2);
        encoded.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)0, "its bytes win over a key whose bytes come first");
    }

    [Fact]
    public void A_name_tree_walked_for_a_name_reports_what_it_left_out()
    {
        using var document = Document("/OpenAction << /S /GoTo /D (chapter) >> /Names << /Dests << /Names [7 [3 0 R /Fit] (chapter) [5 0 R /Fit]] >> >>");

        document.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2);
        document.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2, "a second read reads the tree again");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.NameTreeEntriesIgnored);
    }

    [Fact]
    public void A_name_tree_that_loops_ends_and_reports_what_it_left_out()
    {
        using var document = Document("/OpenAction << /S /GoTo /D (chapter) >> /Names << /Dests 6 0 R >>", "<< /Kids [6 0 R 7 0 R] >>", "<< /Kids [6 0 R] >>");

        document.OpenAction!.Destination.Should().BeNull();
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.NameTreeEntriesIgnored);
    }

    [Fact]
    public void A_name_found_in_the_catalog_s_dests_leaves_the_name_tree_unread()
    {
        using var document = Document("/OpenAction << /S /GoTo /D /chapter >> /Dests << /chapter [5 0 R /Fit] >> /Names << /Dests << /Names [7 [3 0 R /Fit]] >> >>");

        document.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2);
        document.Diagnostics.Should().BeEmpty("the tree, which /Dests made needless, was not walked");
    }

    [Fact]
    public void The_open_action_is_read_from_the_catalog_given_now()
    {
        using var document = Document("/OpenAction [3 0 R /Fit]");
        document.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)0);
        var catalog = document.Catalog!.Clone();
        catalog.Set(OpenAction, new PdfArray(5)
        {
            new PdfReference(new PdfObjectId(5, 0)), PdfName.Get("XYZ"), new PdfReal(double.NaN), new PdfReal(double.PositiveInfinity), new PdfReal(-1),
        });

        document.SetObject(new PdfObjectId(1, 0), catalog);

        document.OpenAction.Should().BeEquivalentTo(
            new PdfOpenAction(new PdfDestination((PdfPageIndex)2) { Fit = PdfDestinationFit.XYZ }),
            "a number that is not finite, and a negative magnification, keep what the viewer shows");
    }

    [Fact]
    public void A_document_opens_where_the_assembly_s_option_says_over_the_base_s()
    {
        using var first = Document("/OpenAction << /S /JavaScript /JS (app.alert\\(1\\)) >>");
        using var second = Document("/OpenAction [3 0 R /Fit]");
        var options = new PdfAssemblyOptions
        {
            OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)4) { Fit = PdfDestinationFit.FitH, Top = 612.5 }),
        };

        var (report, merged) = Assemble(options, first, second);

        using (merged)
        {
            merged.Catalog!.GetArray(OpenAction)![0].Should().BeOfType<PdfReference>().Which.Id.Should().Be(merged.Pages[(PdfPageIndex)4].Id);
            merged.OpenAction.Should().BeEquivalentTo(options.OpenAction);
            report.Entries.Should().BeEmpty("the caller replaced every part's open action");
        }
    }

    [Fact]
    public void Corpus_documents_open_as_their_producers_wrote_and_an_assembly_can_set_another()
    {
        using var script = new PdfReader().Open(Corpus.PathOf("vendor/opf-format-corpus/make-pdf-javascript-openaction.pdf"));
        using var fitted = new PdfReader().Open(Corpus.PathOf("vendor/eu-publications/3heights-eu-consolidated-regulation-2026.pdf"));
        using var report = new PdfReader().Open(Corpus.PathOf("documents/report/libreoffice-report-fr.pdf"));

        script.OpenAction!.ActionType.Should().Be(PdfName.Get("JavaScript"));
        script.OpenAction!.Destination.Should().BeNull();
        fitted.OpenAction.Should().BeEquivalentTo(new PdfOpenAction(new PdfDestination((PdfPageIndex)0)));
        report.OpenAction.Should().BeEquivalentTo(new PdfOpenAction(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.XYZ, Zoom = 0 }));

        // A volume whose base runs a script opens where the caller says instead, and runs none.
        var (_, carried) = Assemble(PdfAssemblyOptions.Default, script, report);
        var (_, replaced) = Assemble(new PdfAssemblyOptions { OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)2)) }, script, report);

        using (carried)
        using (replaced)
        {
            carried.OpenAction!.ActionType.Should().Be(PdfName.Get("JavaScript"));
            replaced.OpenAction.Should().BeEquivalentTo(new PdfOpenAction(new PdfDestination((PdfPageIndex)2)));
        }
    }

    [Theory]
    [InlineData("XYZ", "[{0} /XYZ 1 null 0.5]")]
    [InlineData("Fit", "[{0} /Fit]")]
    [InlineData("FitH", "[{0} /FitH 2]")]
    [InlineData("FitBH", "[{0} /FitBH 2]")]
    [InlineData("FitV", "[{0} /FitV 1]")]
    [InlineData("FitBV", "[{0} /FitBV 1]")]
    [InlineData("FitR", "[{0} /FitR 1 3 4 2]")]
    [InlineData("FitB", "[{0} /FitB]")]
    public void A_destination_given_is_written_with_the_numbers_its_fit_takes(string fit, string expected)
    {
        var destination = new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.Create(fit), Left = 1, Top = 2, Right = 4, Bottom = 3 };
        destination = fit == "XYZ" ? destination with { Top = null, Zoom = 0.5 } : destination;
        var page = new PdfReference(new PdfObjectId(8, 0));

        var written = OpenActionReader.Written(destination, page);

        Serialize(written).Should().Be(string.Format(System.Globalization.CultureInfo.InvariantCulture, expected, "8 0 R"));
    }

    [Fact]
    public async Task An_open_action_at_a_page_past_the_last_written_is_refused_before_anything_is_written()
    {
        using var first = Document(string.Empty);
        var options = new PdfAssemblyOptions { OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)3)) };
        var assembler = new PdfAssembler(options);
        var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(first)]);
        using var output = new MemoryStream();

        var write = () => assembler.Write(plan, output);
        var writeAsync = () => assembler.WriteAsync(plan, output, cancellationToken: TestContext.Current.CancellationToken).AsTask();

        write.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("plan").WithMessage(
            "PdfAssemblyOptions.OpenAction opens at page 3, counted from 0, and the plan writes 3 pages: give a page the document written has.*");
        await writeAsync.Should().ThrowAsync<ArgumentOutOfRangeException>().WithParameterName("plan");
        output.Length.Should().Be(0);
    }

    [Fact]
    public void An_open_action_at_the_last_page_written_opens_it()
    {
        using var first = Document(string.Empty);
        var options = new PdfAssemblyOptions { OpenAction = new PdfOpenAction(new PdfDestination((PdfPageIndex)2)) };

        var (_, merged) = Assemble(options, first);

        using (merged)
        {
            merged.OpenAction.Should().BeEquivalentTo(options.OpenAction);
        }
    }

    [Fact]
    public void An_action_read_from_a_document_is_not_one_an_assembly_is_given()
    {
        using var document = Document("/OpenAction << /S /Named /N /Print >>");

        var given = () => new PdfAssemblyOptions { OpenAction = document.OpenAction };

        given.Should().Throw<ArgumentException>().WithParameterName(nameof(PdfAssemblyOptions.OpenAction));
        new PdfAssemblyOptions { OpenAction = null }.OpenAction.Should().BeNull("null keeps the first part's");
    }

    [Theory]
    [InlineData(null, 2d, 3d, 4d)]
    [InlineData(1d, null, 3d, 4d)]
    [InlineData(1d, 2d, null, 4d)]
    [InlineData(1d, 2d, 3d, null)]
    public void A_rectangle_given_without_its_four_numbers_is_refused(double? left, double? bottom, double? right, double? top)
    {
        var destination = new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.FitR, Left = left, Bottom = bottom, Right = right, Top = top };

        var given = () => new PdfAssemblyOptions { OpenAction = new PdfOpenAction(destination) };

        given.Should().Throw<ArgumentException>().WithParameterName(nameof(PdfAssemblyOptions.OpenAction));
        new PdfAssemblyOptions { OpenAction = new PdfOpenAction(destination with { Left = 1, Bottom = 2, Right = 3, Top = 4 }) }
            .OpenAction!.Destination!.Fit.Should().Be(PdfDestinationFit.FitR);
    }

    [Fact]
    public void A_destination_refuses_what_no_viewer_can_show()
    {
        var destination = new PdfDestination((PdfPageIndex)0);

        destination.Fit.Should().Be(PdfDestinationFit.Fit);
        ((Action)(() => _ = destination with { Fit = default })).Should().Throw<ArgumentException>().WithParameterName("Fit");
        ((Action)(() => _ = destination with { Left = double.NaN })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Left");
        ((Action)(() => _ = destination with { Top = double.PositiveInfinity })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Top");
        ((Action)(() => _ = destination with { Right = double.NegativeInfinity })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Right");
        ((Action)(() => _ = destination with { Bottom = double.NaN })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Bottom");
        ((Action)(() => _ = destination with { Zoom = -0.5 })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Zoom");
        ((Action)(() => _ = destination with { Zoom = double.NaN })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("Zoom");
        ((Action)(() => _ = new PdfOpenAction(null!))).Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData("XYZ", true)]
    [InlineData("Fit", true)]
    [InlineData("FitH", true)]
    [InlineData("FitV", true)]
    [InlineData("FitR", true)]
    [InlineData("FitB", true)]
    [InlineData("FitBH", true)]
    [InlineData("FitBV", true)]
    [InlineData("", false)]
    [InlineData("fit", false)]
    [InlineData("xyz", false)]
    [InlineData("Zoomed", false)]
    [InlineData("FitBHV", false)]
    [InlineData("Fix", false)]
    [InlineData("FitX", false)]
    [InlineData("FixH", false)]
    [InlineData("FitBX", false)]
    [InlineData("FixBH", false)]
    public void A_fit_is_one_of_the_eight_ISO_32000_defines(string value, bool accepted)
    {
        PdfDestinationFit.TryCreate(value, out var fit).Should().Be(accepted);

        if (accepted)
        {
            fit.Value.Should().Be(value);
            PdfDestinationFit.Create(value).Should().Be(fit);
        }
        else
        {
            FluentActions.Invoking(() => PdfDestinationFit.Create(value)).Should().Throw<AdCodicem.ValueObjects.ValueObjectException>();
        }
    }

    [Fact]
    public void An_open_action_read_is_equal_to_another_where_it_holds_the_same_action()
    {
        using var document = Document("/OpenAction 6 0 R", "<< /S /GoTo /D [4 0 R /Fit] >>");
        using var copy = Document("/OpenAction 6 0 R", "<< /S /GoTo /D [4 0 R /Fit] >>");

        document.OpenAction.Should().Be(document.OpenAction, "each read gives the document's own dictionary");
        document.OpenAction.Should().NotBe(copy.OpenAction, "another document's dictionary is another object");
        new PdfOpenAction(new PdfDestination((PdfPageIndex)1)).Should().Be(new PdfOpenAction(new PdfDestination((PdfPageIndex)1)));
    }

    private static string Serialize(PdfObject value)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        new PdfObjectSerializer(PdfObjectParser.DefaultMaxDepth).Write(value, buffer);
        return System.Text.Encoding.Latin1.GetString(buffer.WrittenSpan);
    }

    private static PdfDocument Document(string entries, params string[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {entries} >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        builder.WithObject(4, "<< /Type /Page /Parent 2 0 R >>");
        builder.WithObject(5, "<< /Type /Page /Parent 2 0 R >>");

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(6 + i, objects[i]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static (PdfOperationReport Report, PdfDocument Merged) Assemble(PdfAssemblyOptions options, params PdfDocument[] documents)
    {
        var assembler = new PdfAssembler(options);
        var plan = assembler.Analyze([.. documents.Select(document => PdfAssemblyPart.FromDocument(document))]);
        var output = new MemoryStream();
        var report = assembler.Write(plan, output);
        return (report, new PdfReader().Open(output.ToArray()));
    }
}
