using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The <c>annotation</c> and <c>destination</c> families of M02's fifth slice: widget annotations that belong to no field,
/// destinations that go to no page or view, and named destinations nothing defines — each on a file that breaks it, a sound
/// file, and one unusual and legal.
/// </summary>
public class NavigationRuleTests
{
    [Fact]
    public void A_document_whose_navigation_is_sound_has_no_finding()
    {
        // An outline item, an /OpenAction, a link with a /Dest, a go-to action chained through /Next, a named destination in
        // the name tree and another in the catalog's /Dests, and a widget the form lists.
        var report = Validate(Document(
            catalog: "/Outlines 10 0 R /OpenAction [3 0 R /Fit] /Dests << /Old [3 0 R /FitH 700] >> /Names << /Dests 20 0 R >> /AcroForm << /Fields [12 0 R] >>",
            annotations: "[11 0 R 12 0 R 13 0 R]",
            extra: new()
            {
                [10] = "<< /Type /Outlines /First 14 0 R /Last 14 0 R /Count 1 >>",
                [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (Intro) >>",
                [12] = "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Rect [0 0 10 10] >>",
                [13] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /A << /S /URI /URI (https://example.org) /Next << /S /GoTo /D /Old >> >> >>",
                [14] = "<< /Title (Intro) /Parent 10 0 R /Dest [3 0 R /XYZ 0 842 null] >>",
                [20] = "<< /Names [(Intro) [3 0 R /FitR 0 0 100 100]] >>",
            }));

        report.Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("[9 0 R /Fit]", "goes to object 9, which is not a page of the page tree")]
    [InlineData("[2 0 R /Fit]", "goes to object 2, which is not a page of the page tree")]
    [InlineData("[0 /Fit]", "goes to page 0 given as a number, which only a destination in another file is (12.3.2.2)")]
    [InlineData("[/P6 /XYZ 0 0 null]", "goes to a name, not a page")]
    [InlineData("[]", "gives an empty destination array, which names no page")]
    [InlineData("[3 0 R]", "gives no view, where ISO 32000 defines /XYZ, /Fit, /FitH, /FitV, /FitR, /FitB, /FitBH and /FitBV (Table 151)")]
    [InlineData("[3 0 R /Zoom]", "gives the view /Zoom, where ISO 32000 defines /XYZ, /Fit, /FitH, /FitV, /FitR, /FitB, /FitBH and /FitBV (Table 151)")]
    [InlineData("[3 0 R /XYZ 0 0]", "gives the view /XYZ 2 parameters, where it takes 3 (Table 151)")]
    [InlineData("[3 0 R /FitR 0 0 (a) 1]", "gives the view /FitR a string as parameter 2, where it takes a number or null (Table 151)")]
    [InlineData("42", "is a number, not a destination")]
    [InlineData("[3 0 R 5]", "gives the view a number, where ISO 32000 defines /XYZ, /Fit, /FitH, /FitV, /FitR, /FitB, /FitBH and /FitBV (Table 151)")]
    [InlineData("[3 0 R /FitV]", "gives the view /FitV 0 parameters, where it takes 1 (Table 151)")]
    [InlineData("[3 0 R /FitBH]", "gives the view /FitBH 0 parameters, where it takes 1 (Table 151)")]
    [InlineData("[3 0 R /FitH]", "gives the view /FitH 0 parameters, where it takes 1 (Table 151)")]
    public void A_destination_that_goes_to_no_page_or_view_is_a_warning_at_the_object_holding_it(string destination, string what)
    {
        // Object 9 is a dictionary of /Type /Page no node lists; object 2 is the page tree's root.
        var report = Validate(Document(
            catalog: string.Empty,
            annotations: "[11 0 R]",
            extra: new()
            {
                [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
                [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest " + destination + " >>",
            }));

        var finding = Single(report, PdfValidationRuleIds.DestinationTargetInvalid);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(11));
        finding.Message.Should().Be("Object 11 gives under /Dest a destination that " + what + ".");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("[3 0 R /XYZ null null null]")]
    [InlineData("[3 0 R /FitBV 12.5]")]
    [InlineData("[3 0 R /FitB]")]
    [InlineData("[3 0 R /Fit]")]
    [InlineData("[3 0 R /FitV 10]")]
    [InlineData("[3 0 R /FitBH 10]")]
    [InlineData("[3 0 R /XYZ 0 0 0 7]")]
    public void Nulls_reals_and_parameters_past_those_a_view_takes_are_left_as_viewers_read_them(string destination)
    {
        Validate(Document(string.Empty, "[11 0 R]", new() { [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest " + destination + " >>" }))
            .Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/OpenAction [9 0 R /Fit]", "The catalog, object 1, gives under /OpenAction a destination that goes to object 9")]
    [InlineData("/OpenAction << /S /GoTo /D [9 0 R /Fit] >>", "The catalog, object 1, under /OpenAction gives under /D a destination that goes to object 9")]
    [InlineData("/AA << /WC << /S /GoTo /D [9 0 R /Fit] >> >>", "The catalog, object 1, under /AA/WC gives under /D a destination that goes to object 9")]
    [InlineData("/Outlines << /First 14 0 R >>", "Object 14 gives under /Dest a destination that goes to object 9")]
    [InlineData("/OpenAction << /S /Named /N /NextPage /Next [<< /S /GoTo /D [3 0 R /Fit] >> 15 0 R] >>", "Object 15 gives under /D a destination that goes to object 9")]
    public void Destinations_are_judged_wherever_navigation_reaches_them(string catalog, string start)
    {
        var report = Validate(Document(
            catalog,
            annotations: "[]",
            extra: new()
            {
                [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
                [14] = "<< /Title (Lost) /Dest [9 0 R /Fit] >>",
                [15] = "<< /S /GoTo /D [9 0 R /Fit] >>",
            }));

        Single(report, PdfValidationRuleIds.DestinationTargetInvalid).Message.Should().StartWith(start);
    }

    [Fact]
    public void A_remote_go_to_s_destination_is_another_file_s_and_not_judged()
    {
        Validate(Document("/OpenAction << /S /GoToR /F (other.pdf) /D [0 /Fit] >>", "[]", []))
            .Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("(Missing)", "the named destination (Missing)")]
    [InlineData("/Missing", "the named destination /Missing")]
    public void A_named_destination_nothing_defines_is_a_warning(string name, string shown)
    {
        var report = Validate(Document(
            "/Names << /Dests 20 0 R >>",
            "[11 0 R]",
            new()
            {
                [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest " + name + " >>",
                [20] = "<< /Names [(Intro) [3 0 R /Fit]] >>",
            }));

        var finding = Single(report, PdfValidationRuleIds.DestinationNameUnresolved);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(11));
        finding.Message.Should().Be(
            $"Object 11 gives under /Dest {shown}, which neither the catalog's /Dests nor its /Dests name tree defines: a viewer goes nowhere.");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("/Dests << /Intro [3 0 R /Fit] >>", "(Intro)")]
    [InlineData("/Names << /Dests 20 0 R >>", "/Intro")]
    [InlineData("/Names << /Dests << /Kids [21 0 R 20 0 R] >> >>", "(Intro)")]
    [InlineData("/Names << /Dests 20 0 R >>", "(Wrapped)")]
    [InlineData("/Names << /Dests << /Names 22 0 R >> >>", "(Intro)")]
    [InlineData("/Names << /Dests << /Names [(Intro) [3 0 R /Fit]] >> >>", "/Intro")]
    public void A_name_and_a_string_find_each_other_s_definitions_as_viewers_find_them(string catalog, string name)
    {
        // A name is looked for among the string keys of the name tree, and a string among the catalog's /Dests, by their
        // bytes; a named destination may be a dictionary whose /D is the array (12.3.2.3); a tree's kids are walked, a node
        // listed twice once; a node's pairs are found again where they are written — an array of their own, a node, or the
        // tree's root written in the catalog's /Names.
        Validate(Document(
            catalog,
            "[11 0 R]",
            new()
            {
                [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest " + name + " >>",
                [20] = "<< /Names [(Intro) [3 0 R /Fit] (Wrapped) << /D [3 0 R /FitH 10] >>] >>",
                [21] = "<< /Kids [20 0 R] >>",
                [22] = "[(Intro) [3 0 R /Fit]]",
            })).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_named_destination_that_goes_to_no_page_says_so_through_its_name()
    {
        var report = Validate(Document(
            "/Dests << /Old [9 0 R /Fit] /Bare 42 >>",
            "[11 0 R 12 0 R]",
            new()
            {
                [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
                [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest /Old >>",
                [12] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest /Bare >>",
            }));

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.DestinationTargetInvalid).Select(finding => finding.Message).Should().Equal(
            "Object 11 gives under /Dest a destination that goes through the named destination /Old to object 9, which is not a page of the page tree.",
            "Object 12 gives under /Dest a destination that names the destination /Bare, which is a number, not a destination.");
    }

    [Fact]
    public void An_encrypted_document_s_named_destinations_are_not_judged()
    {
        // Its strings, and the name tree's keys, are ciphertext before M16.
        var file = Document(
            "/Names << /Dests 20 0 R >>",
            "[11 0 R]",
            new()
            {
                [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (Missing) >>",
                [20] = "<< /Names [(Intro) [3 0 R /Fit]] >>",
                [30] = SecurityRuleTests.Rc4,
            },
            trailer: "/Encrypt 30 0 R " + SecurityRuleTests.IdEntry);

        Validate(file).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/AcroForm << /Fields [] >>", "neither its /Fields nor a field's /Kids lists it")]
    [InlineData("", "the catalog gives no /AcroForm")]
    public void A_widget_that_belongs_to_no_field_is_a_warning_on_its_page(string catalog, string why)
    {
        var report = Validate(Document(catalog, "[12 0 R]", new() { [12] = "<< /Type /Annot /Subtype /Widget /Rect [0 0 10 10] >>" }));

        var finding = Single(report, PdfValidationRuleIds.AnnotationWidgetFieldMissing);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(12));
        finding.Location.PageIndex.Should().BeNull("a widget is located on its page through the tree, which lists pages, not annotations");
        finding.Message.Should().Be($"Object 12, a widget annotation, belongs to no field of the interactive form: {why}.");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_widget_a_field_s_kids_list_belongs_to_it()
    {
        // Field 15 lists widget 12 among its kids, beside a loop back to itself, which the walk passes over.
        Validate(Document(
            "/AcroForm << /Fields [15 0 R] >>",
            "[12 0 R]",
            new()
            {
                [12] = "<< /Type /Annot /Subtype /Widget /Parent 15 0 R /Rect [0 0 10 10] >>",
                [15] = "<< /FT /Btn /T (choice) /Kids [12 0 R 15 0 R] >>",
            })).Findings.Should().BeEmpty();
    }

    [Fact]
    public void Loops_in_the_outline_and_among_actions_end()
    {
        // The outline's items name each other as /Next, and an action is its own /Next.
        var report = Validate(Document(
            "/Outlines 10 0 R /OpenAction 16 0 R",
            "[]",
            new()
            {
                [10] = "<< /Type /Outlines /First 14 0 R /Last 17 0 R >>",
                [14] = "<< /Title (A) /Parent 10 0 R /Next 17 0 R /First 14 0 R >>",
                [16] = "<< /S /GoTo /D [3 0 R /Fit] /Next 16 0 R >>",
                [17] = "<< /Title (B) /Parent 10 0 R /Next 14 0 R >>",
            }));

        report.Findings.Should().BeEmpty();
    }

    [Fact]
    public void What_a_limit_cut_or_left_out_is_not_judged()
    {
        // MaxObjectLength cuts the annotation inside its destination, the form inside its /Fields, and the name tree inside
        // its /Names: the page, the field, the name may lie past the cut (ADR 34). Read whole, each is judged.
        var pad = "(" + new string('x', 300) + ")";
        var file = Document(
            "/AcroForm 15 0 R /Names << /Dests 20 0 R >>",
            "[11 0 R 12 0 R 13 0 R]",
            new()
            {
                [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
                [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest [9 0 R /Fit] >>",
                [12] = "<< /Type /Annot /Subtype /Widget /Rect [0 0 10 10] >>",
                [13] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (Missing) >>",
                [15] = "<< /Pad " + pad + " /Fields [12 0 R] >>",
                [20] = "<< /Pad " + pad + " /Names [(Missing) [3 0 R /Fit]] >>",
            });

        var whole = Validate(file).Findings.Select(finding => finding.RuleId).ToList();
        whole.Should().Contain(PdfValidationRuleId.DestinationTargetInvalid).And.NotContain(PdfValidationRuleId.AnnotationWidgetFieldMissing)
            .And.NotContain(PdfValidationRuleId.DestinationNameUnresolved);

        var cut = Validate(file, PdfReaderLimits.Default with { MaxObjectLength = 128 }).Findings.Select(finding => finding.RuleId).ToList();
        cut.Should().NotContain(PdfValidationRuleId.AnnotationWidgetFieldMissing).And.NotContain(PdfValidationRuleId.DestinationNameUnresolved);
    }

    [Theory]
    [InlineData("fields", 10_000)]
    [InlineData("names", 10_000)]
    [InlineData("annotations", 6_000)]
    public void An_array_many_objects_share_is_walked_once(string shared, int count)
    {
        // Fields whose /Kids, name tree nodes whose /Kids, or pages whose /Annots name one array of all of them: walked once
        // for each object, the array costs the square of the objects — tens of seconds here.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>();
        var all = string.Join(" ", Enumerable.Range(100, count).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var catalog = shared switch
        {
            "fields" => "/AcroForm << /Fields 99 0 R >>",
            "names" => "/Names << /Dests << /Kids 99 0 R >> >>",
            _ => string.Empty,
        };
        var kids = shared == "annotations" ? all : "3 0 R";
        rows[1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R " + catalog + " >>");
        rows[2] = file.Object(2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{kids}] /count {(shared == "annotations" ? count : 1)} >>"));
        rows[3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> /Annots [4 0 R] >>");
        rows[4] = file.Object(4, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (x) >>");
        rows[99] = file.Object(99, "[" + all + "]");

        for (var number = 100; number < 100 + count; number++)
        {
            rows[number] = file.Object(number, shared switch
            {
                "fields" => "<< /T (f) /Kids 99 0 R >>",
                "names" => "<< /Kids 99 0 R >>",
                _ => "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> /Annots 99 0 R >>",
            });
        }

        file.Table(100 + count, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {100 + count} /Root 1 0 R"));
        using var document = new PdfReader().Open(file.Bytes);
        var started = ThreadCpuTime.Used;

        _ = new PdfValidator().Validate(document);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData("/AcroForm << /Fields 16 0 R >>", "[(PAD) 12 0 R]", PdfValidationRuleIds.AnnotationWidgetFieldMissing)]
    [InlineData("/AcroForm << /Fields [17 0 R] >>", "[(PAD) 12 0 R]", PdfValidationRuleIds.AnnotationWidgetFieldMissing)]
    [InlineData("/Names 18 0 R", "[]", PdfValidationRuleIds.DestinationNameUnresolved)]
    [InlineData("/Names << /Dests << /Names 16 0 R >> >>", "[(Pad) (PAD) (Here) [3 0 R /Fit]]", PdfValidationRuleIds.DestinationNameUnresolved)]
    [InlineData("/Pad (PAD) /AcroForm << /Fields [12 0 R] >> /Dests << /Here [3 0 R /Fit] >>", "[]", PdfValidationRuleIds.AnnotationWidgetFieldMissing)]
    [InlineData("/Dests 16 0 R", "<< /Pad (PAD) /Here [3 0 R /Fit] >>", PdfValidationRuleIds.DestinationNameUnresolved)]
    public void An_indirect_array_or_dictionary_a_limit_cut_leaves_what_it_would_say_unjudged(string catalog, string sixteen, string rule)
    {
        // MaxObjectLength cuts object 16, 17's /Kids, 18's /Dests or the catalog itself before what defines the widget's field
        // or the name: whole, nothing is reported; cut, nothing either (ADR 34).
        var pad = new string('x', 300);
        var file = Document(
            catalog.Replace("PAD", pad, StringComparison.Ordinal),
            "[12 0 R 13 0 R]",
            new()
            {
                [12] = "<< /Type /Annot /Subtype /Widget /Rect [0 0 10 10] >>",
                [13] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest (Here) >>",
                [16] = sixteen.Replace("PAD", pad, StringComparison.Ordinal),
                [17] = "<< /T (f) /Kids 16 0 R >>",
                [18] = "<< /Pad (" + pad + ") /Dests << /Names [(Here) [3 0 R /Fit]] >> >>",
            });

        Validate(file).Findings.Should().NotContain(finding => finding.RuleId.Value == rule);
        Validate(file, PdfReaderLimits.Default with { MaxObjectLength = 200 }).Findings.Should().NotContain(finding => finding.RuleId.Value == rule);
    }

    [Theory]
    [InlineData("pages")]
    [InlineData("kid")]
    [InlineData("names")]
    [InlineData("tree")]
    [InlineData("dests")]
    [InlineData("form")]
    [InlineData("field")]
    public void What_the_file_lacks_leaves_what_it_would_have_said_unjudged(string lost)
    {
        // A truncated file loses objects: the page tree's root or a node, the name tree or its /Names dictionary, the form or
        // a field. A destination to a page, a name, a widget's field may lie in what was lost: unknown, not wrong.
        var catalog = lost switch
        {
            "pages" => "/Names << /Dests 20 0 R >>",
            "names" => "/Names 40 0 R",
            "tree" => "/Names << /Dests 40 0 R >>",
            "dests" => "/Dests 40 0 R",
            "form" => "/AcroForm 40 0 R",
            "field" => "/AcroForm << /Fields [40 0 R] >>",
            _ => string.Empty,
        };
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages " + (lost == "pages" ? "41 0 R" : "2 0 R") + " " + catalog + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R" + (lost == "kid" ? " 41 0 R" : string.Empty) + "] /Count 2 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> /Annots [11 0 R 12 0 R] >>"),
            [9] = file.Object(9, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> >>"),
            [11] = file.Object(11, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest " + (lost switch { "pages" or "kid" => "[9 0 R /Fit]", "form" or "field" => "[3 0 R /Fit]", _ => "(Here)" }) + " >>"),
            [12] = file.Object(12, "<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] >>"),
            [20] = file.Object(20, "<< /Names [(Other) [9 0 R /Fit]] >>"),
        };
        file.Table(42, rows, "/Size 42 /Root 1 0 R");

        var findings = Validate(file.Bytes).Findings.Select(finding => finding.RuleId).ToList();

        findings.Should().NotContain(PdfValidationRuleId.DestinationTargetInvalid).And.NotContain(PdfValidationRuleId.DestinationNameUnresolved);
        // Lost, the tree's root leaves no page whose widgets are walked; the form or a field may list the widget.
        findings.Contains(PdfValidationRuleId.AnnotationWidgetFieldMissing).Should().Be(lost is not ("pages" or "form" or "field"));
    }

    [Theory]
    [InlineData("<FEFF00480069>", "Hi")]
    [InlineData("(a\\001b)", "a·b")]
    public void A_name_given_as_a_text_string_is_quoted_as_text(string name, string shown)
    {
        var report = Validate(Document(string.Empty, "[11 0 R]", new() { [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest " + name + " >>" }));

        Single(report, PdfValidationRuleIds.DestinationNameUnresolved).Message.Should().Contain($"the named destination ({shown})");
    }

    [Theory]
    [InlineData("[11 0 R]", "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [9 0 R /Fit] /Pad (PAD) >>", "")]
    [InlineData("[<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest 11 0 R >>]", "[9 0 R /Fit (PAD)]", "")]
    [InlineData("[<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest /There >>]", "[9 0 R /Fit (PAD)]", "/Dests << /There 11 0 R >>")]
    [InlineData("[<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [11 0 R /Fit] >>]", "<< /Type /Page /Pad (PAD) >>", "")]
    public void A_destination_through_an_object_a_limit_cut_is_not_judged(string annotations, string eleven, string catalog)
    {
        // Object 11 — the annotation, the destination, the named destination's value, the page — runs past MaxObjectLength:
        // what it holds past the cut is unknown (ADR 34). Read whole, each goes to object 9, no page of the tree.
        var pad = new string('x', 300);
        var file = Document(catalog, annotations, new()
        {
            [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
            [11] = eleven.Replace("PAD", pad, StringComparison.Ordinal),
        });

        var whole = Validate(file).Findings.Select(finding => finding.RuleId);
        var cut = Validate(file, PdfReaderLimits.Default with { MaxObjectLength = 200 }).Findings.Select(finding => finding.RuleId);

        whole.Should().Contain(PdfValidationRuleId.DestinationTargetInvalid);
        cut.Should().NotContain(PdfValidationRuleId.DestinationTargetInvalid);
    }

    [Fact]
    public void A_destination_to_an_object_the_file_lacks_is_the_missing_reference_s()
    {
        var report = Validate(Document(string.Empty, "[11 0 R]", new() { [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [99 0 R /Fit] >>" }));

        report.Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.ObjectReferenceMissing)
            .And.NotContain(PdfValidationRuleId.DestinationTargetInvalid);
    }

    [Fact]
    public void An_array_of_next_actions_two_actions_share_is_walked_once()
    {
        // Both open actions chain to array 30, which holds a go-to to object 9: one finding, from the first.
        var report = Validate(Document(
            "/OpenAction << /S /Named /N /NextPage /Next 30 0 R >> /AA << /WC << /S /Named /N /PrevPage /Next 30 0 R >> >>",
            "[]",
            new()
            {
                [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
                [30] = "[<< /S /GoTo /D [9 0 R /Fit] >>]",
            }));

        report.Findings.Count(finding => finding.RuleId == PdfValidationRuleId.DestinationTargetInvalid).Should().Be(1);
    }

    [Theory]
    [InlineData("/Dests << /Bare << /S /GoTo >> >>", "/Bare")]
    [InlineData("/Names << /Dests << /Kids [42 0 R] /Names [(Here) [3 0 R /Fit]] >> >>", "(Here)")]
    public void What_names_a_destination_without_one_or_a_tree_node_that_is_no_node_is_passed_over(string catalog, string name)
    {
        // A named destination's dictionary without /D goes nowhere ISO 32000 says; a kid that is a number is no node.
        Validate(Document(catalog, "[11 0 R]", new()
        {
            [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest " + name + " >>",
            [42] = "42",
        })).Findings.Where(finding => finding.RuleId.Value.StartsWith("destination.", StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void A_long_name_is_quoted_cut()
    {
        var name = new string('n', 200);
        var report = Validate(Document(string.Empty, "[11 0 R]", new() { [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (" + name + ") >>" }));

        Single(report, PdfValidationRuleIds.DestinationNameUnresolved).Message.Should().Contain("(" + new string('n', 127) + "…)");
    }

    [Fact]
    public void An_encrypted_document_s_names_given_as_names_are_not_judged_either()
    {
        var file = Document("/Dests << /Here [3 0 R /Fit] >>", "[11 0 R]", new()
        {
            [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 10 10] /Dest /Missing >>",
            [30] = SecurityRuleTests.Rc4,
        }, trailer: "/Encrypt 30 0 R " + SecurityRuleTests.IdEntry);

        Validate(file).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("<< /MediaBox [0 0 10 10] >>")]
    [InlineData("[0 0 10 10]")]
    public void Where_the_tree_lost_a_kid_an_object_that_is_no_page_is_still_judged(string nine)
    {
        // The exemption the lost kid opens is for objects of /Type /Page alone.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [9 0 R /Fit] >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R 41 0 R] /Count 2 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> >>"),
            [9] = file.Object(9, nine),
        };
        file.Table(42, rows, "/Size 42 /Root 1 0 R");

        Validate(file.Bytes).Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.DestinationTargetInvalid);
    }

    [Fact]
    public void A_widget_merged_with_its_field_has_its_actions_walked_once()
    {
        var report = Validate(Document(
            "/AcroForm << /Fields [12 0 R] >>",
            "[12 0 R]",
            new()
            {
                [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
                [12] = "<< /Type /Annot /Subtype /Widget /FT /Btn /T (b) /Rect [0 0 10 10] /AA << /U << /S /GoTo /D [9 0 R /Fit] >> >> >>",
            }));

        Single(report, PdfValidationRuleIds.DestinationTargetInvalid).Message.Should().StartWith("Object 12 under /AA/U gives under /D");
    }

    [Fact]
    public void An_indirect_array_of_next_actions_is_walked()
    {
        var report = Validate(Document(
            "/OpenAction << /S /Named /N /NextPage /Next 30 0 R >>",
            "[]",
            new()
            {
                [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
                [30] = "[<< /S /GoTo /D [9 0 R /Fit] >>]",
            }));

        Single(report, PdfValidationRuleIds.DestinationTargetInvalid).Message.Should().Contain("goes to object 9");
    }

    [Fact]
    public void Each_finding_past_the_report_s_room_is_counted_not_written()
    {
        // #168: one finding per destination, as many as the pages list links.
        var links = string.Join(" ", Enumerable.Range(0, 5).Select(index => string.Create(CultureInfo.InvariantCulture, $"<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [{index} /Fit] >>")));
        using var document = new PdfReader().Open(Document(string.Empty, "[" + links + "]", []));

        var report = new PdfValidator(new PdfValidatorOptions { FindingCapacity = 2 }).Validate(document);

        report.Findings.Should().HaveCount(2);
        report.WarningCount.Should().Be(5);
    }

    /// <summary>
    /// Writes a one-page document — catalog 1 with <paramref name="catalog"/>, tree 2, page 3 listing
    /// <paramref name="annotations"/> — with the objects <paramref name="extra"/> gives, and <paramref name="trailer"/> in its
    /// trailer.
    /// </summary>
    private static byte[] Document(string catalog, string annotations, Dictionary<int, string> extra, string trailer = "")
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R " + catalog + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> /Annots " + annotations + " >>"),
        };

        foreach (var (number, body) in extra)
        {
            rows[number] = file.Object(number, body);
        }

        var size = rows.Keys.Max() + 1;
        file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R {trailer}"));
        return file.Bytes;
    }

    private static PdfValidationReport Validate(byte[] file, PdfReaderLimits? limits = null) => SecurityRuleTests.Validate(file, limits);

    private static PdfValidationFinding Single(PdfValidationReport report, string ruleId) => SecurityRuleTests.Single(report, ruleId);
}
