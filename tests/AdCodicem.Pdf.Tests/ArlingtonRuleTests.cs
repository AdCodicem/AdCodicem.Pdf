extern alias ArlingtonTool;

using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using Tool = ArlingtonTool::AdCodicem.Pdf.Arlington;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The rules generated from the Arlington PDF Model — keys missing, values of the wrong type, <c>/Type</c> and
/// <c>/Subtype</c> values the model does not list, deprecated keys —, and the walk that types every object reachable
/// from the trailer: each rule on a file that breaks it, a sound file and a file that is unusual and legal, the
/// overrides <c>tools/AdCodicem.Pdf.Arlington/overrides.tsv</c> records, and what the walk must survive.
/// </summary>
public class ArlingtonRuleTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";
    private const string Root = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>";

    private static readonly PdfValidationRuleId[] GeneratedRules =
    [
        PdfValidationRuleId.ObjectKeyMissing,
        PdfValidationRuleId.ObjectValueTypeWrong,
        PdfValidationRuleId.ObjectTypeValueWrong,
        PdfValidationRuleId.ObjectKeyDeprecated,
    ];

    [Fact]
    public void A_sound_document_earns_no_finding_of_the_generated_rules()
    {
        Validate(Pdf(Catalog, Root, Page)).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_catalog_without_type_lacks_a_key_the_model_requires()
    {
        var report = Validate(Pdf("<< /Pages 2 0 R >>", Root, Page));

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectKeyMissing);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning, "readers take a dictionary with /Pages for the catalog (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(1));
        finding.Message.Should().Be("Object 1 0, a Catalog in the Arlington model, lacks /Type, which the model requires.");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_catalog_given_a_null_type_lacks_it()
    {
        // null in a dictionary is absence (ISO 32000-1, 7.3.7), written there or as an object.
        Single(Validate(Pdf("<< /Type null /Pages 2 0 R >>", Root, Page)), PdfValidationRuleIds.ObjectKeyMissing);
        Single(Validate(Pdf("<< /Type 4 0 R /Pages 2 0 R >>", Root, Page, "null")), PdfValidationRuleIds.ObjectKeyMissing);
    }

    [Fact]
    public void A_catalog_without_pages_lacks_them_for_no_other_rule_reports_it()
    {
        var report = Validate(Pdf("<< /Type /Catalog >>", Root, Page));

        Single(report, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().Be(
            "Object 1 0, a Catalog in the Arlington model, lacks /Pages, which the model requires.");
        report.Findings.Select(finding => finding.RuleId).Should().BeEquivalentTo(
            [PdfValidationRuleId.ObjectKeyMissing, PdfValidationRuleId.PageTreePageOrphaned], "the page nothing lists is another fault");
    }

    [Theory]
    [InlineData("2 1 R")]
    [InlineData("9 0 R")]
    public void Pages_under_a_generation_its_object_does_not_carry_are_given_and_name_an_object_the_file_lacks(string pages)
    {
        // #185: a reference under another generation names an object the file lacks, as one to a free entry does: the key is
        // given, and the reference is object.reference-missing's alone.
        var report = Validate(Pdf($"<< /Type /Catalog /Pages {pages} >>", Root, Page));

        report.Contains(PdfValidationRuleId.ObjectReferenceMissing).Should().BeTrue();
        report.Contains(PdfValidationRuleId.ObjectKeyMissing).Should().BeFalse("the catalog gives /Pages");
    }

    [Theory]
    [InlineData("/A 4 1 R /Outlines 4 0 R")]
    [InlineData("/Outlines 4 0 R /PageLabels 4 1 R")]
    public void A_reference_under_another_generation_neither_takes_nor_gives_the_class_of_the_object_of_its_number(string entries)
    {
        // #185: object 4 carries generation 0. Classes are remembered by number: 4 1 R, met first, must not leave object 4 a
        // null, nor, met after, take object 4's class.
        var report = Validate(Pdf(
            $"<< /Type /Catalog /Pages 2 0 R {entries} >>",
            Root,
            Page,
            "<< /Type /Wrong /Count 0 /Length 0 >>\nstream\n\nendstream"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "Object 1 0, a Catalog in the Arlington model, has /Outlines as a stream, where the model wants a dictionary.");
        report.Contains(PdfValidationRuleId.ObjectReferenceMissing).Should().BeTrue();
    }

    [Fact]
    public void A_root_typed_pagez_has_a_type_the_model_does_not_list()
    {
        var report = Validate(Pdf(Catalog, "<< /Type /Pagez /Kids [3 0 R] /Count 1 >>", Page));

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectTypeValueWrong);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(2));
        finding.Message.Should().Be("Object 2 0, a PageTreeNodeRoot in the Arlington model, has /Type /Pagez, where the model wants /Pages.");
    }

    [Fact]
    public void A_type_value_holding_control_characters_is_quoted_escaped()
    {
        var report = Validate(Pdf(Catalog, "<< /Type /Pa#0Age#1B /Kids [3 0 R] /Count 1 >>", Page));

        Single(report, PdfValidationRuleIds.ObjectTypeValueWrong).Message.Should().Be(
            "Object 2 0, a PageTreeNodeRoot in the Arlington model, has /Type /Pa#0Age#1B, where the model wants /Pages.");
    }

    [Fact]
    public void A_page_typed_font_is_still_a_page_whose_type_the_model_does_not_list()
    {
        var report = Validate(Pdf(Catalog, Root, Page.Replace("/Type /Page ", "/Type /Font ", StringComparison.Ordinal)));

        var finding = Single(report, PdfValidationRuleIds.ObjectTypeValueWrong);
        finding.Location.PageIndex.Should().Be((PdfPageIndex)0, "the object is the first page");
        finding.Message.Should().Be("Object 3 0, a PageObject in the Arlington model, has /Type /Font, where the model wants /Page or /Template.");
    }

    [Fact]
    public void A_type_left_out_where_the_model_makes_it_optional_is_sound()
    {
        // A form XObject's /Type is optional (Table 95), and a template page is a page.
        var report = Validate(Pdf(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>",
            Page.Replace("/Resources << >>", "/Resources << /XObject << /Fm0 4 0 R >> >>", StringComparison.Ordinal),
            "<< /Subtype /Form /BBox [0 0 1 1] /Resources << >> /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Template /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"));

        report.Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_page_given_a_stream_body_is_the_page_tree_rule_s_alone()
    {
        // The kid's fault is page-tree.kid-invalid's: ArrayOfPageTreeNodeKids/* is covered by it (overrides.tsv).
        var report = Validate(Pdf(Catalog, Root, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> /Length 0 >>\nstream\n\nendstream"));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.PageTreeKidInvalid);
    }

    [Fact]
    public void A_stream_where_a_dictionary_belongs_is_reported_on_its_holder_and_not_walked()
    {
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            Root,
            Page,
            "<< /Type /Wrong /Count 0 /Length 0 >>\nstream\n\nendstream"));

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectValueTypeWrong);
        finding.Location.Object.Should().Be(new PdfObjectId(1));
        finding.Message.Should().Be("Object 1 0, a Catalog in the Arlington model, has /Outlines as a stream, where the model wants a dictionary.");
    }

    [Theory]
    [InlineData("/Filter /FlateDecode /DecodeParms << /Predictor 12.0 /Columns 3.0 >>", "FilterFlateDecode", 2)]
    [InlineData("/Filter /FlateDecode /DecodeParms << /Predictor (twelve) /Columns 3 >>", "FilterFlateDecode", 1)]
    [InlineData("/Filter [/FlateDecode] /DecodeParms [<< /Predictor 12.0 /Columns 3.0 >>]", "FilterFlateDecode", 2)]
    [InlineData("/Filter /FlateDecode /DecodeParms [<< /Predictor 12.0 >>]", "FilterFlateDecode", 1)]
    [InlineData("/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms [null << /Predictor /Twelve >>]", "FilterFlateDecode", 1)]
    [InlineData("/Filter /LZWDecode /DecodeParms << /Predictor 12.0 >>", "FilterLZWDecode", 1)]
    [InlineData("/Filter [/LZWDecode] /DecodeParms << /Predictor 12.0 >>", "FilterLZWDecode", 1)]
    [InlineData("/Filter /FlateDecode /DecodeParms [<< /Predictor 1 >> << /Predictor 12.0 >>]", "", 0)]
    [InlineData("/F (data.bin) /FFilter /FlateDecode /FDecodeParms << /Predictor 12.0 >>", "FilterFlateDecode", 1)]
    [InlineData("/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 3 >>", "", 0)]
    [InlineData("/Filter [/ASCIIHexDecode /FlateDecode] /DecodeParms << /Predictor 12.0 >>", "", 0)]
    [InlineData("/Filter /ASCIIHexDecode /DecodeParms << /Predictor 12.0 >>", "", 0)]
    [InlineData("/Filter /Fl /DecodeParms << /Predictor 12.0 >>", "FilterFlateDecode", 1)]
    [InlineData("/Filter [5 /FlateDecode] /DecodeParms [<< /Predictor 12.0 >> << /Predictor 1 >>]", "", 0)]
    [InlineData("/DecodeParms << /Predictor 12.0 >>", "", 0)]
    public void A_stream_s_filter_parameters_are_the_type_of_the_filter_at_their_place(string entries, string type, int findings)
    {
        // Flate's parameters and LZW's share every key but /EarlyChange: what a dictionary holds cannot tell them apart, and
        // two candidates that score alike leave it unchecked. The filter at the same place says whose parameters they
        // are, an abbreviation the filter it abbreviates (#250); where none does — a dictionary beside several filters, a
        // filter that takes none, an element that names none, or no filter at all —, they stay unchecked (#219).
        var report = Validate(Pdf(
            Catalog,
            Root,
            Page.Replace(">> >>", ">> /Contents 4 0 R >>", StringComparison.Ordinal),
            $"<< {entries} /Length 0 >>\nstream\n\nendstream"));

        var wrong = report.Findings
            .Where(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong && finding.Message.Contains("DecodeParms", StringComparison.Ordinal))
            .ToArray();
        wrong.Should().HaveCount(findings, string.Join("; ", report.Findings));
        wrong.Should().OnlyContain(finding => finding.Message.Contains($", a {type} in the Arlington model,", StringComparison.Ordinal));
    }

    [Fact]
    public void Filter_parameters_typed_by_their_filter_are_counted_and_tie_no_more()
    {
        var file = Pdf(
            Catalog,
            Root,
            Page.Replace(">> >>", ">> /Contents 4 0 R >>", StringComparison.Ordinal),
            "<< /Filter [/FlateDecode /LZWDecode] /DecodeParms [<< /Predictor 12 /Columns 3 >> 5 0 R] /Length 0 >>\nstream\n\nendstream",
            "<< /Predictor 12 /Columns 3 >>");

        var walk = Walk(file);

        walk.ChosenByFilter.Should().Be(2);
        walk.Ties.Should().Be(0);
    }

    [Fact]
    public void A_value_is_judged_by_its_class_never_converted()
    {
        var report = Validate(Pdf(Catalog, Root, Page.Replace(">> >>", ">> /Rotate 90.0 >>", StringComparison.Ordinal)));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "Object 3 0, a PageObject in the Arlington model, has /Rotate as a real number, where the model wants an integer.");
    }

    [Theory]
    [InlineData("/AcroForm << /Fields [] /NeedAppearances (yes) >>", "The dictionary under /AcroForm of object 1 0, an InteractiveForm in the Arlington model, has /NeedAppearances as a string, where the model wants a boolean.")]
    [InlineData("/PageLabels (i)", "Object 1 0, a Catalog in the Arlington model, has /PageLabels as a string, where the model wants a number tree.")]
    [InlineData("/Names << /Dests (none) >>", "The dictionary under /Names of object 1 0, a Name in the Arlington model, has /Dests as a string, where the model wants a name tree.")]
    [InlineData("/OpenAction << /S /URI /URI (https://example.org) /Next /None >>", "The dictionary under /OpenAction of object 1 0, an ActionURI in the Arlington model, has /Next as a name, where the model wants an array or a dictionary.")]
    public void A_message_says_what_the_model_wants_in_words(string entry, string message)
    {
        var report = Validate(Pdf($"<< /Type /Catalog /Pages 2 0 R {entry} >>", Root, Page));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(message);
    }

    [Theory]
    [InlineData("/Annots [<< /Type /Annot /Subtype /Link /Rect (all) >>]", "The dictionary under /Annots[0] of object 3 0, an AnnotLink in the Arlington model, has /Rect as a string, where the model wants a rectangle.")]
    [InlineData("/Resources << /XObject << /Fm0 4 0 R >> >>", "Object 4 0, an XObjectFormType1 in the Arlington model, has /Matrix as a string, where the model wants a matrix.")]
    public void A_message_names_rectangles_and_matrices(string entry, string message)
    {
        var report = Validate(Pdf(
            Catalog,
            Root,
            $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] {(entry.StartsWith("/Resources", StringComparison.Ordinal) ? entry : "/Resources << >> " + entry)} >>",
            "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Matrix (identity) /Resources << >> /Length 0 >>\nstream\n\nendstream"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(message);
    }

    [Fact]
    public void A_message_names_a_date()
    {
        var report = Validate(Declaring("1.7", "/Info 4 0 R", Catalog, Root, Page, "<< /CreationDate 20240101 >>"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "Object 4 0, a DocInfo in the Arlington model, has /CreationDate as an integer, where the model wants a date.");
    }

    [Fact]
    public void A_type_among_many_is_counted_rather_than_listed()
    {
        var report = Validate(StructureWith("/A << /O /Layout /Type /Bogus >>"));

        Single(report, PdfValidationRuleIds.ObjectTypeValueWrong).Message.Should().Be(
            "The dictionary under /A of object 5 0, a StructureAttributesDict in the Arlington model, has /Type /Bogus, where the model wants one of the 5 names it lists.");
    }

    [Fact]
    public void An_integer_where_a_number_belongs_is_sound()
    {
        var report = Validate(Pdf(Catalog, Root, Page.Replace(">> >>", ">> /UserUnit 2 >>", StringComparison.Ordinal)));

        report.Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_value_written_inside_another_object_is_located_at_that_object_with_its_path()
    {
        var report = Validate(Pdf(Catalog, Root, Page.Replace("/Resources << >>", "/Resources << /Font (none) >>", StringComparison.Ordinal)));

        var finding = Single(report, PdfValidationRuleIds.ObjectValueTypeWrong);
        finding.Location.Object.Should().Be(new PdfObjectId(3));
        finding.Location.PageIndex.Should().Be((PdfPageIndex)0);
        finding.Message.Should().Be(
            "The dictionary under /Resources of object 3 0, a Resource in the Arlington model, has /Font as a string, where the model wants a dictionary.");
    }

    [Fact]
    public void Several_objects_with_one_fault_are_one_finding_at_the_first_with_their_count()
    {
        var report = Validate(Pdf(
            Catalog,
            "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 595 842] /Resources << >> >>",
            "<< /Type /Page /Parent 2 0 R /Rotate (90) >>",
            "<< /Type /Page /Parent 2 0 R /Rotate (180) >>",
            "<< /Type /Page /Parent 2 0 R /Rotate /Left >>"));

        var finding = Single(report, PdfValidationRuleIds.ObjectValueTypeWrong);
        finding.Location.Object.Should().Be(new PdfObjectId(3));
        finding.Message.Should().Be(
            "A PageObject has /Rotate as a string, where the Arlington model wants an integer; 3 objects give /Rotate a type it does not allow, the first object 3 0.");
    }

    [Fact]
    public void An_object_that_breaks_a_row_several_times_is_counted_once()
    {
        var report = Validate(Pdf(
            Catalog,
            Root,
            Page.Replace("/Resources << >>", "/Resources << /ProcSet [1 2 3] /ColorSpace << /CS0 (a) /CS1 7 >> >>", StringComparison.Ordinal)));

        // One array with three integers, one dictionary with two values of the wrong type: one object each.
        report.Findings.Select(finding => finding.Message).Should().Equal(
            "The dictionary under /Resources/ColorSpace of object 3 0, a ColorSpaceMap in the Arlington model, has /CS0 as a string, where the model wants an array or a name.",
            "The array under /Resources/ProcSet of object 3 0, an ArrayOfNamesForProcSet in the Arlington model, has element 0 as an integer, where the model wants a name.");
    }

    [Fact]
    public void The_trailer_s_own_entries_are_the_file_family_s_and_what_it_leads_to_is_checked()
    {
        var report = Validate(Declaring("1.7", "/ID [<00> 7] /Info 4 0 R", Catalog, Root, Page, "<< /Author 7 >>"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "Object 4 0, a DocInfo in the Arlington model, has /Author as an integer, where the model wants a string.");
    }

    [Fact]
    public void A_dictionary_written_in_the_trailer_is_located_at_the_trailer()
    {
        var report = Validate(Declaring("1.7", "/Info << /Author 7 >>", Catalog, Root, Page));

        var finding = Single(report, PdfValidationRuleIds.ObjectValueTypeWrong);
        finding.Message.Should().Be(
            "The dictionary under /Info of the trailer, a DocInfo in the Arlington model, has /Author as an integer, where the model wants a string.");
        finding.Location.Object.Should().BeNull();
        finding.Location.Position.Should().BePositive();
    }

    [Fact]
    public void A_key_the_model_does_not_know_is_not_judged()
    {
        Validate(Pdf(Catalog, Root, Page.Replace(">> >>", ">> /ACME_Private (x) >>", StringComparison.Ordinal))).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_tie_between_candidates_leaves_the_value_unchecked()
    {
        // A link's [page /XYZ left top zoom] is DestXYZArray or DestXYZStructArray alike: element 0 is a dictionary for
        // both, and only a look at what it names would tell them apart.
        var file = Pdf(Catalog, Root, Page.Replace(">> >>", ">> /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [3 0 R /XYZ (left) 0 0] >>] >>", StringComparison.Ordinal));

        // A string as /XYZ's left is destination.target-invalid's, which this leaves aside.
        Validate(file).Findings.Where(finding => !finding.RuleId.Value.StartsWith("destination.", StringComparison.Ordinal))
            .Should().BeEmpty("a value the walk cannot type is not judged");
        Walk(file).Ties.Should().Be(1);
    }

    [Fact]
    public void An_object_many_contexts_tie_on_is_weighed_once()
    {
        var links = string.Concat(Enumerable.Repeat("<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest 4 0 R >> ", 500));
        var file = Pdf(Catalog, Root, Page.Replace(">> >>", $">> /Annots [{links}] >>", StringComparison.Ordinal), "[3 0 R /XYZ (left) 0 0]");

        Validate(file).Findings.Where(finding => !finding.RuleId.Value.StartsWith("destination.", StringComparison.Ordinal)).Should().BeEmpty();
        Walk(file).Ties.Should().Be(1, "the object ties on the same candidates in every context");
    }

    [Fact]
    public void A_value_a_tie_leaves_untyped_is_typed_by_a_later_context()
    {
        // Object 10 is first met as a link's destination, where the two XYZ candidates tie, then at the end of an outline,
        // where only DestXYZArray is linked: the later context types it, and its fault is judged.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            Root,
            Page.Replace(">> >>", ">> /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest 10 0 R >>] >>", StringComparison.Ordinal),
            "<< /Type /Outlines /First 5 0 R /Last 9 0 R /Count 5 >>",
            "<< /Title (A) /Parent 4 0 R /Next 6 0 R >>",
            "<< /Title (B) /Parent 4 0 R /Prev 5 0 R /Next 7 0 R >>",
            "<< /Title (C) /Parent 4 0 R /Prev 6 0 R /Next 8 0 R >>",
            "<< /Title (D) /Parent 4 0 R /Prev 7 0 R /Next 9 0 R >>",
            "<< /Title (E) /Parent 4 0 R /Prev 8 0 R /Dest 10 0 R >>",
            "[3 0 R /XYZ (left) 0 0]"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "Object 10 0, a DestXYZArray in the Arlington model, has element 2 as a string, where the model wants null or a number.");
    }

    [Fact]
    public void A_parent_types_nothing_even_under_a_key_a_wildcard_allows()
    {
        // Object 5 is any dictionary to the structure tree's OBJR, so its /Parent falls under the model's wildcard: were it
        // followed, object 6 would be typed "any dictionary" a step before the outline reaches it as an outline item.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 7 0 R /StructTreeRoot 4 0 R >>",
            Root,
            Page,
            "<< /Type /StructTreeRoot /K << /Type /StructElem /S /Figure /P 4 0 R /K << /Type /OBJR /Pg 3 0 R /Obj 5 0 R >> >> >>",
            "<< /Parent 6 0 R >>",
            "<< /Title 42 /Parent 7 0 R /Prev 11 0 R >>",
            "<< /Type /Outlines /First 8 0 R /Count 5 >>",
            "<< /Title (A) /Parent 7 0 R /Next 9 0 R >>",
            "<< /Title (B) /Parent 7 0 R /Prev 8 0 R /Next 10 0 R >>",
            "<< /Title (C) /Parent 7 0 R /Prev 9 0 R /Next 11 0 R >>",
            "<< /Title (D) /Parent 7 0 R /Prev 10 0 R /Next 6 0 R >>"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "Object 6 0, an OutlineItem in the Arlington model, has /Title as an integer, where the model wants a string.");
    }

    [Fact]
    public void A_root_that_leads_to_no_catalog_is_the_file_rule_s_alone()
    {
        // /Root names the page tree, and no object is a catalog: file.root-invalid's, with nothing to type as a catalog.
        var file = PdfTemplate.Build(Template("<< /Pages 2 0 R /Type /Book >>", Root, Page).Replace("/Root 1 0 R", "/Root 2 0 R", StringComparison.Ordinal));

        var report = Validate(file);

        report.Contains(PdfValidationRuleId.FileRootInvalid).Should().BeTrue();
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules);
    }

    [Fact]
    public void A_discriminator_chooses_the_candidate_and_its_rules_apply()
    {
        // /S /URI names ActionURI among the actions, which requires /URI.
        var report = Validate(Pdf("<< /Type /Catalog /Pages 2 0 R /OpenAction << /S /URI >> >>", Root, Page));

        Single(report, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().Be(
            "The dictionary under /OpenAction of object 1 0, an ActionURI in the Arlington model, lacks /URI, which the model requires.");
    }

    [Fact]
    public void A_repeating_group_skips_an_optional_member_that_is_absent()
    {
        // ArrayOfAttributeRevisions is [dictionary integer?]*: the integers that follow attributes are optional.
        Validate(StructureWith("/A [<< /O /Layout >> << /O /List >> 0 << /O /Table >>]")).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_repeating_group_member_of_the_wrong_type_is_reported_as_its_element()
    {
        var report = Validate(StructureWith("/A [<< /O /Layout >> 0 << /O /List >> (x)]"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "The array under /A of object 5 0, an ArrayOfAttributeRevisions in the Arlington model, has element 3 as a string, where the model wants a dictionary or a stream.");
    }

    [Fact]
    public void An_array_shorter_than_its_required_elements_lacks_those_it_does_not_hold()
    {
        var report = Validate(Pdf(Catalog, Root, Page.Replace("/Resources << >>", "/Resources << /ColorSpace << /CS0 [/Indexed /DeviceRGB 1] >> >>", StringComparison.Ordinal)));

        Single(report, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().Be(
            "The array under /Resources/ColorSpace/CS0 of object 3 0, an IndexedColorSpace in the Arlington model, lacks element 3, which the model requires: it holds 3 elements.");
    }

    [Fact]
    public void A_path_of_more_than_eight_keys_keeps_its_first_and_last_four()
    {
        var nested = "/S (x)";

        for (var level = 0; level < 10; level++)
        {
            nested = "/S /P /K << " + nested + " >>";
        }

        var report = Validate(StructureWith("/K << " + nested + " >>"));

        // Eleven structure elements nest under /K; the path keeps the four first and the four last.
        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().StartWith(
            "The dictionary under /K/K/K/K (3 steps) /K/K/K/K of object 5 0, ");
    }

    [Fact]
    public void A_path_through_a_key_holding_control_characters_quotes_it_escaped()
    {
        var report = Validate(Pdf(Catalog, Root, Page.Replace("/Resources << >>", "/Resources << /ColorSpace << /C#0AS#1B0 [/Indexed /DeviceRGB 1] >> >>", StringComparison.Ordinal)));

        Single(report, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().StartWith(
            "The array under /Resources/ColorSpace/C#0AS#1B0 of object 3 0, an IndexedColorSpace in the Arlington model, lacks element 3");
    }

    [Fact]
    public void An_inheritable_key_an_ancestor_gives_is_not_missing()
    {
        var form = "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>";

        var inherited = Validate(Pdf(form, Root, Page, "<< /FT /Tx /T (parent) /DA (/Helv 0 Tf 0 g) /Kids [5 0 R] >>", "<< /FT /Tx /T (child) /Parent 4 0 R >>"));
        var lacking = Validate(Pdf(form, Root, Page, "<< /FT /Tx /T (parent) /Kids [5 0 R] >>", "<< /FT /Tx /T (child) /Parent 4 0 R >>"));

        inherited.Findings.Should().BeEmpty();
        Single(lacking, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().Be(
            "A FieldTx lacks /DA, which the Arlington model requires; 2 objects do, the first object 4 0.");
    }

    [Fact]
    public void A_field_takes_its_default_appearance_from_the_interactive_form()
    {
        // O6: ISO 32000-1 Table 218 makes the AcroForm's /DA the document-wide default, which the model does not encode.
        var withDefault = Validate(Pdf("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /DA (/Helv 0 Tf 0 g) >> >>", Root, Page, "<< /FT /Tx /T (a) >>"));
        var without = Validate(Pdf("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>", Root, Page, "<< /FT /Tx /T (a) >>"));

        withDefault.Findings.Should().BeEmpty();
        Single(without, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().Be(
            "Object 4 0, a FieldTx in the Arlington model, lacks /DA, which the model requires.");
    }

    [Fact]
    public void A_reference_to_an_object_the_file_lacks_is_present_and_not_judged()
    {
        // /Type names nothing: the key is there, its value unknown, and object.reference-missing reports the fault.
        var report = Validate(Pdf("<< /Type 9 0 R /Pages 2 0 R /Outlines 8 0 R >>", Root, Page));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.ObjectReferenceMissing);
    }

    [Fact]
    public void An_object_the_reader_could_not_produce_is_present_and_not_judged()
    {
        // Object 6's header is gone: its entry leads nowhere, which xref.entry-broken reports; the outline item's
        // /Title is there, of a value no one can know.
        var template = Template(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>",
            Root,
            Page,
            "<< /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >>",
            "<< /Title 6 0 R /Parent 4 0 R >>",
            "(Title)");

        var report = Validate(PdfTemplate.Build(template.Replace("6 0 obj\n", "6 0 obk\n", StringComparison.Ordinal)));

        report.Contains(PdfValidationRuleId.XRefEntryBroken).Should().BeTrue();
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules);
    }

    [Fact]
    public void A_null_written_in_an_array_is_judged_and_one_an_object_holds_is_not()
    {
        var direct = Validate(Pdf(Catalog, Root, Page.Replace("/Resources << >>", "/Resources << /ProcSet [null] >>", StringComparison.Ordinal)));
        var referenced = Validate(Pdf(Catalog, Root, Page.Replace("/Resources << >>", "/Resources << /ProcSet [4 0 R] >>", StringComparison.Ordinal), "null"));

        Single(direct, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "The array under /Resources/ProcSet of object 3 0, an ArrayOfNamesForProcSet in the Arlington model, has element 0 as null, where the model wants a name.");
        referenced.Findings.Should().BeEmpty("a reference that reads as null may be an object the reader lost, whose fault is not the array's");
    }

    [Theory]
    [InlineData("1.0", 1)]
    [InlineData("1.2", 0)]
    [InlineData("1.7", 0)]
    [InlineData("9.9", 0)]
    public void A_key_required_in_one_version_is_judged_in_that_version_alone(string version, int missing)
    {
        // A form XObject's /Name is required in PDF 1.0 only (O8); an unknown version judges no version-bound key.
        var report = Validate(Declaring(
            version,
            string.Empty,
            Catalog,
            Root,
            Page.Replace("/Resources << >>", "/Resources << /XObject << /Fm0 4 0 R >> >>", StringComparison.Ordinal),
            "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Resources << >> /Length 0 >>\nstream\n\nendstream"));

        var findings = report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectKeyMissing).ToList();
        findings.Should().HaveCount(missing);
        findings.Should().OnlyContain(finding => finding.Message ==
            "Object 4 0, an XObjectFormType1 in the Arlington model, lacks /Name, which the model requires.");
    }

    [Theory]
    [InlineData("2.0", "", true)]
    [InlineData("1.7", "", false)]
    [InlineData("1.7", "/Version /2.0", true)]
    [InlineData("2.x", "", false)]
    public void A_key_deprecated_in_the_declared_version_is_information(string header, string catalogVersion, bool reported)
    {
        var report = Validate(Declaring(
            header,
            "/Info 4 0 R",
            $"<< /Type /Catalog /Pages 2 0 R {catalogVersion} >>",
            Root,
            Page,
            "<< /Author (A. Writer) >>"));

        var findings = report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectKeyDeprecated).ToList();

        if (!reported)
        {
            findings.Should().BeEmpty();
            return;
        }

        var finding = findings.Should().ContainSingle().Which;
        finding.Severity.Should().Be(PdfValidationSeverity.Information, "a deprecated key still conforms (ADR 45)");
        finding.Message.Should().Be(
            "Object 4 0, a DocInfo in the Arlington model, has /Author, which the model says PDF 2.0 deprecates; the file declares PDF 2.0.");
    }

    [Fact]
    public void The_version_is_the_header_s_or_the_catalog_s_when_later_and_none_without_a_header()
    {
        Version("1.4", string.Empty).Should().Be(14);
        Version("1.4", "/Version /1.6").Should().Be(16);
        Version("1.7", "/Version /1.4").Should().Be(17, "a catalog cannot lower the header's version");
        Version("1.9", string.Empty).Should().Be(0, "1.9 is no version of PDF");
        Version("1.9", "/Version /1.5").Should().Be(0, "the file declares 1.9, which is no version of PDF");
        Version("1.4", "/Version /1.8").Should().Be(0, "the file declares 1.8, which the model does not describe");

        using var headerless = new PdfReader().Open(Headerless(Pdf(Catalog, Root, Page)));
        headerless.Version.Should().BeNull("a file without a header declares no version");
        ArlingtonWalk.DeclaredVersion(headerless).Should().Be(0);

        using var catalogOnly = new PdfReader().Open(Headerless(Pdf("<< /Type /Catalog /Pages 2 0 R /Version /1.7 >>", Root, Page)));
        catalogOnly.Version.Should().BeNull("a catalog's version is later than a header's, and there is none to be later than");
        ArlingtonWalk.DeclaredVersion(catalogOnly).Should().Be(0, "without a header, the file declares no version the rules rely on");
    }

    [Fact]
    public void O1_a_form_without_resources_is_judged_only_in_PDF_2_0()
    {
        const string form = "<< /Type /XObject /Subtype /Form /BBox [0 0 1 1] /Length 0 >>\nstream\n\nendstream";
        var page = Page.Replace("/Resources << >>", "/Resources << /XObject << /Fm0 4 0 R >> >>", StringComparison.Ordinal);

        Validate(Declaring("1.7", string.Empty, Catalog, Root, page, form)).Findings.Should().BeEmpty();
        Validate(Declaring("9.9", string.Empty, Catalog, Root, page, form)).Contains(PdfValidationRuleId.ObjectKeyMissing).Should().BeFalse(
            "a file that declares no version of PDF is held to no key a version requires");
        Single(Validate(Declaring("2.0", string.Empty, Catalog, Root, page, form)), PdfValidationRuleIds.ObjectKeyMissing).Message.Should().Be(
            "Object 4 0, an XObjectFormType1 in the Arlington model, lacks /Resources, which the model requires.");
    }

    [Fact]
    public void O2_an_encoding_in_a_form_s_resources_is_not_deprecated()
    {
        // In PDF 2.0 the form's resources are judged, and /ProcSet is deprecated there; /Encoding is not.
        var report = Validate(Declaring(
            "2.0",
            SecurityRuleTests.IdEntry,
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] /DR << /Encoding << /PDFDocEncoding 4 0 R >> /ProcSet [/PDF] >> >> >>",
            Root,
            Page,
            "<< /Type /Encoding /Differences [24 /breve] >>"));

        report.Findings.Should().OnlyContain(finding => finding.RuleId == PdfValidationRuleId.ObjectKeyDeprecated)
            .And.Contain(finding => finding.Message ==
                "The dictionary under /AcroForm/DR of object 1 0, a Resource in the Arlington model, has /ProcSet, which the model says PDF 2.0 deprecates; the file declares PDF 2.0.")
            .And.NotContain(finding => finding.Message.Contains("/Encoding", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("400.0", false)]
    [InlineData("400", false)]
    [InlineData("(bold)", true)]
    public void O3_a_font_weight_is_a_number(string weight, bool reported)
    {
        var report = Validate(Pdf(
            Catalog,
            Root,
            Page.Replace("/Resources << >>", "/Resources << /Font << /F0 4 0 R >> >>", StringComparison.Ordinal),
            "<< /Type /Font /Subtype /TrueType /BaseFont /Arial /FirstChar 32 /LastChar 32 /Widths [250] /FontDescriptor 5 0 R >>",
            $"<< /Type /FontDescriptor /FontName /Arial /Flags 32 /FontBBox [0 0 1 1] /ItalicAngle 0 /Ascent 1 /Descent 0 /CapHeight 1 /StemV 80 /FontWeight {weight} >>"));

        report.Contains(PdfValidationRuleId.ObjectValueTypeWrong).Should().Be(reported);

        // The font embeds no program, which the font rules say apart.
        report.Findings.Where(finding => finding.RuleId.Value is not (PdfValidationRuleIds.ObjectValueTypeWrong or PdfValidationRuleIds.FontNotEmbedded))
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("/REx /11.0.0", false)]
    [InlineData("/REx (11.0.0)", false)]
    [InlineData("/REx 11", true)]
    public void O4_and_O5_a_signature_s_build_data_is_Adobe_s_to_specify(string revision, bool reported)
    {
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
            Root,
            Page,
            "<< /FT /Sig /T (Signature) /V 5 0 R >>",
            $"<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 0 0 0] /Contents <00> /Prop_Build << /Filter << /Name /Adobe.PPKLite /V 2 >> /App << /Name /Acrobat {revision} /V 11 >> >> >>"));

        report.Contains(PdfValidationRuleId.ObjectKeyDeprecated).Should().BeFalse("ISO 32000-1 deprecates nothing in Prop_Build");
        report.Contains(PdfValidationRuleId.ObjectValueTypeWrong).Should().Be(reported);
        report.Findings.Where(finding => finding.RuleId.Value is not (PdfValidationRuleIds.ObjectValueTypeWrong or PdfValidationRuleIds.SignatureUnsignedPlaceholder))
            .Should().BeEmpty("the range of zeros is a placeholder, which the signature family reports");
    }

    [Theory]
    [InlineData("[4 0 R []]", false)]
    [InlineData("[4 0 R [(Label) 4 0 R]]", false)]
    [InlineData("[4 0 R [[4 0 R]]]", true)]
    public void O7_an_empty_order_sub_array_is_sound_and_a_nested_one_is_not(string order, bool reported)
    {
        var report = Validate(Pdf(
            $"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R] /D << /Order {order} >> >> >>",
            Root,
            Page,
            "<< /Type /OCG /Name (Layer) >>"));

        report.Contains(PdfValidationRuleId.ObjectValueTypeWrong).Should().Be(reported, "ISO 32000-1 Table 101 does not describe a sub-array nested in a sub-array");
        report.Contains(PdfValidationRuleId.ObjectKeyMissing).Should().BeFalse("nothing requires a sub-array to hold an element");
    }

    [Theory]
    [InlineData("1.2", "/Subtype /Form /BBox [0 0 1 1]", false)]
    [InlineData("1.2", "/Subtype /Form /FormType 1 /BBox [0 0 1 1] /Matrix [1 0 0 1 0 0] /Name /Fm0", false)]
    [InlineData("1.2", "/BBox [0 0 1 1]", true)]
    public void O8_a_form_s_type_and_matrix_are_optional_in_every_version(string version, string entries, bool reported)
    {
        // ISO 32000-1 Table 95 makes /FormType and /Matrix optional and /Name required in PDF 1.0 only; /Subtype stays
        // required. Distiller 2 and 3 wrote such forms, the second as appearance streams without /Subtype.
        var report = Validate(Declaring(
            version,
            string.Empty,
            Catalog,
            Root,
            Page.Replace("/Resources << >>", "/Resources << >> /Annots [5 0 R]", StringComparison.Ordinal),
            $"<< {entries} /Resources << >> /Length 0 >>\nstream\n\nendstream",
            "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /AP << /N << /On 4 0 R >> >> /AS /On >>"));

        if (!reported)
        {
            report.Findings.Should().BeEmpty();
            return;
        }

        Single(report, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().Be(
            "Object 4 0, an XObjectFormType1 in the Arlington model, lacks /Subtype, which the model requires.");
    }

    [Theory]
    [InlineData("<< /Type /Encoding /Differences [65 /A] >>", false)]
    [InlineData("/WinAnsiEncoding", true)]
    [InlineData("(WinAnsiEncoding)", true)]
    public void A_type_3_font_s_encoding_is_the_dictionary_ISO_32000_1_requires(string encoding, bool reported)
    {
        var report = Validate(Pdf(
            Catalog,
            Root,
            Page.Replace("/Resources << >>", "/Resources << /Font << /T0 4 0 R >> >>", StringComparison.Ordinal),
            $"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1 1] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << /A 5 0 R >> /Encoding {encoding} /FirstChar 65 /LastChar 65 /Widths [1000] /Resources << >> >>",
            "<< /Length 0 >>\nstream\n\nendstream"));

        report.Contains(PdfValidationRuleId.ObjectValueTypeWrong).Should().Be(
            reported, "ISO 32000-1 Table 112 requires \"An encoding dictionary whose Differences array shall specify the complete character encoding\"");
        report.Findings.Where(finding => finding.RuleId != PdfValidationRuleId.ObjectValueTypeWrong).Should().BeEmpty();
    }

    [Theory]
    [InlineData("/Creator (Esri) /Subtype /Artwork", null)]
    [InlineData("/Creator (Esri) /Subtype /Artwork /SubType (Layer)", null)]
    [InlineData("/Creator (Esri) /SubType (Layer)", PdfValidationRuleIds.ObjectKeyMissing)]
    [InlineData("/Creator (Esri) /Subtype (Artwork)", PdfValidationRuleIds.ObjectValueTypeWrong)]
    public void O9_a_misspelled_creator_subtype_is_an_additional_entry_and_the_key_it_stands_for_stays_required(string entries, string? ruleId)
    {
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [4 0 R] /D << /Order [4 0 R] >> >> >>",
            Root,
            Page.Replace("/Resources << >>", "/Resources << /Properties << /Layer 4 0 R >> >>", StringComparison.Ordinal),
            $"<< /Type /OCG /Name (Layer) /Usage << /CreatorInfo << {entries} >> >> >>"));

        report.Findings.Select(finding => finding.RuleId).Should().BeEquivalentTo<PdfValidationRuleId>(ruleId is null ? [] : [PdfValidationRuleId.Create(ruleId)]);
    }

    [Theory]
    [InlineData("/Type /Page /Parent 2 0 R /Resources << >>", PdfValidationRuleIds.PageTreeMediaBoxInvalid)]
    [InlineData("/Type /Page /Parent 2 0 R /Resources << >> /MediaBox (A4)", PdfValidationRuleIds.PageTreeMediaBoxInvalid)]
    [InlineData("/Type /Page /Parent 2 0 R /MediaBox [0 0 595 842]", PdfValidationRuleIds.PageTreeResourcesMissing)]
    [InlineData("/Type /Page /Parent (2) /MediaBox [0 0 595 842] /Resources << >>", PdfValidationRuleIds.PageTreeParentWrong)]
    public void A_page_s_fault_a_page_tree_rule_reports_is_that_rule_s_alone(string page, string ruleId)
    {
        var report = Validate(Pdf(Catalog, Root, $"<< {page} >>"));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.Create(ruleId));
    }

    [Theory]
    [InlineData("/Type /Pages /Count 1", PdfValidationRuleIds.PageTreeKidsMissing)]
    [InlineData("/Type /Pages /Kids (3 0 R) /Count 1", PdfValidationRuleIds.PageTreeKidsMissing)]
    [InlineData("/Type /Pages /Kids [3 0 R]", PdfValidationRuleIds.PageTreeCountMismatch)]
    [InlineData("/Type /Pages /Kids [3 0 R] /Count 1 /MediaBox /A4", PdfValidationRuleIds.PageTreeMediaBoxInvalid)]
    [InlineData("/Type /Pages /Kids [3 0 R null] /Count 2", PdfValidationRuleIds.PageTreeKidInvalid)]
    public void A_node_s_fault_a_page_tree_rule_reports_is_that_rule_s_alone(string node, string ruleId)
    {
        var report = Validate(Pdf(Catalog, $"<< {node} >>", Page));

        report.Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.Create(ruleId)).And.NotContain(GeneratedRules);
    }

    [Theory]
    [InlineData("/Type /Pages /Kids 4 0 R /Count 1", "<< /Kids [3 0 R] >>", PdfValidationRuleIds.PageTreeKidsMissing)]
    [InlineData("/Type /Pages /Kids 4 0 R /Count 1", "7", PdfValidationRuleIds.PageTreeKidsMissing)]
    [InlineData("/Type /Pages /Kids 4 0 R /Count 1", "null", PdfValidationRuleIds.PageTreeKidsMissing)]
    [InlineData("/Type /Pages /Kids [3 0 R] /Count 4 0 R", "null", PdfValidationRuleIds.PageTreeCountMismatch)]
    [InlineData("/Type /Pages", "null", PdfValidationRuleIds.PageTreeCountMismatch)]
    [InlineData("/Type /Pages /Kids [3 0 R 2 0 R]", "null", PdfValidationRuleIds.PageTreeCountMismatch)]
    public void A_node_s_fault_given_through_a_reference_or_a_null_is_still_the_page_tree_rule_s(string node, string fourth, string ruleId)
    {
        var report = Validate(Pdf(Catalog, $"<< {node} >>", Page, fourth));

        report.Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.Create(ruleId)).And.NotContain(GeneratedRules);
    }

    [Theory]
    [InlineData("/MediaBox 4 0 R /Resources << >>", PdfValidationRuleIds.PageTreeMediaBoxInvalid)]
    [InlineData("/MediaBox null /Resources << >>", PdfValidationRuleIds.PageTreeMediaBoxInvalid)]
    [InlineData("/MediaBox [0 0 595 842] /Resources 4 0 R", PdfValidationRuleIds.PageTreeResourcesMissing)]
    [InlineData("/MediaBox [0 0 595 842] /Resources null", PdfValidationRuleIds.PageTreeResourcesMissing)]
    public void A_page_s_fault_given_through_a_reference_or_a_null_is_still_the_page_tree_rule_s(string entries, string ruleId)
    {
        var report = Validate(Pdf(Catalog, Root, $"<< /Type /Page /Parent 2 0 R {entries} >>", "null"));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.Create(ruleId));
    }

    [Fact]
    public void A_kid_of_a_kids_array_that_is_an_object_of_its_own_is_the_page_tree_rule_s_alone()
    {
        var report = Validate(Pdf(Catalog, "<< /Type /Pages /Kids 4 0 R /Count 2 >>", Page, "[3 0 R (4 0 R)]"));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.PageTreeKidInvalid);
    }

    [Fact]
    public void A_page_the_tree_does_not_list_is_the_generated_rules_to_judge()
    {
        // Page 4 is only a destination's: no page tree rule judges its /Parent, its box or its resources.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction [4 0 R /Fit] >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 595 842] /Resources << >> >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent (2 0 R) /Contents 5 0 R >>",
            "<< /Length 0 >>\nstream\n\nendstream"));

        // The /OpenAction going to it is destination.target-invalid's, which this leaves aside.
        report.Findings.Select(finding => finding.RuleId).Where(id => !id.Value.StartsWith("destination.", StringComparison.Ordinal)).Should().Equal(
            PdfValidationRuleId.ObjectKeyMissing,
            PdfValidationRuleId.ObjectKeyMissing,
            PdfValidationRuleId.ObjectValueTypeWrong,
            PdfValidationRuleId.PageTreePageOrphaned);
        report.Findings.Take(3).Select(finding => finding.Message).Should().Equal(
            "Object 4 0, a PageObject in the Arlington model, lacks /MediaBox, which the model requires.",
            "Object 4 0, a PageObject in the Arlington model, lacks /Resources, which the model requires.",
            "Object 4 0, a PageObject in the Arlington model, has /Parent as a string, where the model wants a dictionary.");
    }

    [Fact]
    public void A_parent_the_page_tree_cannot_compare_is_the_generated_rules_to_judge()
    {
        // Page 3 lies under a node written in the root's /Kids, which has no number for a /Parent to name.
        var report = Validate(Pdf(
            Catalog,
            "<< /Type /Pages /Kids [<< /Type /Pages /Parent 2 0 R /Kids [3 0 R] /Count 1 >>] /Count 1 >>",
            "<< /Type /Page /Parent (2 0 R) /MediaBox [0 0 595 842] /Resources << >> >>"));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.ObjectValueTypeWrong, PdfValidationRuleId.PageTreeKidInvalid);
    }

    [Fact]
    public void A_node_without_parent_is_the_page_tree_rule_s_alone()
    {
        var report = Validate(Pdf(
            Catalog,
            "<< /Type /Pages /Kids [4 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 595 842] /Resources << >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.PageTreeParentWrong);
    }

    [Theory]
    [InlineData("/Count 1.0", PdfValidationRuleIds.ObjectValueTypeWrong)]
    [InlineData("/Resources (none)", PdfValidationRuleIds.ObjectValueTypeWrong)]
    public void A_fault_the_page_tree_rules_leave_is_a_generated_rule_s(string entry, string ruleId)
    {
        // A /Count that is no integer is not count-mismatch's, nor a /Resources that is no dictionary resources-missing's.
        var file = entry.StartsWith("/Count", StringComparison.Ordinal)
            ? Pdf(Catalog, $"<< /Type /Pages /Kids [3 0 R] {entry} >>", Page)
            : Pdf(Catalog, Root, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] {entry} >>");

        Validate(file).Findings.Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.Create(ruleId));
    }

    [Fact]
    public void The_overrides_name_the_generated_rules_by_their_identifiers()
    {
        Tool.OverrideFile.KeyMissing.Should().Be(PdfValidationRuleIds.ObjectKeyMissing);
        Tool.OverrideFile.ValueTypeWrong.Should().Be(PdfValidationRuleIds.ObjectValueTypeWrong);
        Tool.OverrideFile.TypeValueWrong.Should().Be(PdfValidationRuleIds.ObjectTypeValueWrong);
        Tool.OverrideFile.KeyDeprecated.Should().Be(PdfValidationRuleIds.ObjectKeyDeprecated);
    }

    [Fact]
    public void A_long_outline_chain_is_walked_without_recursion()
    {
        const int items = 20_000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Outlines /First 5 0 R /Last {4 + items} 0 R /Count {items} >>"));

        for (var number = 5; number < 5 + items; number++)
        {
            var next = number + 1 < 5 + items ? string.Create(CultureInfo.InvariantCulture, $" /Next {number + 1} 0 R") : string.Empty;
            var previous = number > 5 ? string.Create(CultureInfo.InvariantCulture, $" /Prev {number - 1} 0 R") : string.Empty;
            builder.WithObject(number, $"<< /Title (Item) /Parent 4 0 R{previous}{next} >>");
        }

        var file = builder.BuildClassic(rootNumber: 1);
        var started = ThreadCpuTime.Used;

        var report = Validate(file);

        (ThreadCpuTime.Used - started).Should().BeLessThan(TimeSpan.FromSeconds(20));
        report.Findings.Should().BeEmpty();
        Walk(file).Checked.Should().BeGreaterThanOrEqualTo(items);
    }

    [Fact]
    public void Fields_under_one_long_chain_of_parents_find_an_inherited_key_without_walking_the_chain_again_for_each()
    {
        // Each of the 600 fields of the chain lacks /DA and inherits it from the top one. What each object's ancestors give
        // is remembered, so that each field's search stops at its parent. The cache keeps 64 objects, so an ancestor looked
        // at again further down the chain is read again from the file: a search through the whole chain from each field
        // read the most-read object 518 times, where the catalog, which the validation reads a set number of times whatever
        // lies under it, was read 5. No object is read more often than the catalog: what each field's search reads does not
        // grow with the chain above it. Without what is remembered, that fails under every cache of up to 512 objects
        // measured; one that holds nearly the whole chain reads nothing again either way. Counted, not timed, the measure
        // does not depend on the machine.
        using var source = new OffsetCountingSource(FieldChain(600));
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.Index.TryGet(1, out var catalog).Should().BeTrue();

        new PdfValidator().Validate(document).Findings.Should().BeEmpty("every field inherits /DA from the top of the chain");

        // A load of the catalog reads from the byte before the row that places it.
        source.Reads.Values.Max().Should().BeLessThanOrEqualTo(
            source.Reads[catalog.Offset - 1], "what each field's search reads does not grow with the chain above it");
    }

    [Fact]
    public void A_parent_cycle_among_fields_ends_the_search_for_an_inherited_key()
    {
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Root,
            Page,
            "<< /FT /Tx /T (a) /Parent 5 0 R /Kids [5 0 R] >>",
            "<< /FT /Tx /T (b) /Parent 4 0 R >>"));

        Single(report, PdfValidationRuleIds.ObjectKeyMissing).Message.Should().StartWith("A FieldTx lacks /DA");
    }

    [Fact]
    public void A_name_tree_whose_kids_loop_is_walked_once()
    {
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 4 0 R >> >>",
            Root,
            Page,
            "<< /Kids [5 0 R] >>",
            "<< /Kids [4 0 R 5 0 R] /Names [(a) << /D [3 0 R /Fit] /Extra 1 >> (b) << /D 7 >>] >>"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "The dictionary under /Names[3] of object 5 0, a DestDict in the Arlington model, has /D as an integer, where the model wants an array.");
    }

    [Fact]
    public void A_name_tree_s_nodes_are_walked_in_the_order_it_lists_them()
    {
        // Both kids name a destination dictionary whose /D is an integer: the finding's first occurrence is under the kid the
        // tree lists first.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 4 0 R >> >>",
            Root,
            Page,
            "<< /Kids [5 0 R 6 0 R] >>",
            "<< /Limits [(a) (a)] /Names [(a) << /D 7 >>] >>",
            "<< /Limits [(b) (b)] /Names [(b) << /D 8 >>] >>"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Location.Object.Should().Be(new PdfObjectId(5));
    }

    [Fact]
    public void A_dictionary_two_contexts_reach_at_one_level_takes_the_model_s_own_type_over_the_universal_one()
    {
        // The structure tree names annotation 6 through an object reference, which types it as any dictionary, at the level
        // the page's /Annots names it at, which types it as a link annotation: the annotation lacks /Rect.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot << /Type /StructTreeRoot /K << /Type /StructElem /S /Link /K [<< /Type /OBJR /Obj 6 0 R >>] >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots [6 0 R] >>",
            "null",
            "null",
            "<< /Type /Annot /Subtype /Link >>"));

        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.ObjectKeyMissing && finding.Location.Object == new PdfObjectId(6));
    }

    [Fact]
    public void An_array_two_contexts_reach_at_one_level_takes_the_model_s_own_type_over_the_universal_one()
    {
        // The structure tree names array 5 through an object reference, which types it as any array, at the level the page's
        // /Annots names it at, which types it as an array of annotations: its element 1 is an integer.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot << /Type /StructTreeRoot /K << /Type /StructElem /S /Link /K << /Type /OBJR /Obj 5 0 R >> >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Annots 5 0 R >>",
            "null",
            "[6 0 R 42]",
            "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] >>"));

        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong && finding.Location.Object == new PdfObjectId(5));
    }

    [Fact]
    public void An_object_a_deeper_context_claimed_first_is_checked_once_by_the_shallowest()
    {
        // The catalog's open action names action 6 at the end of a chain of actions written inside it, deeper than the page's
        // additional actions name it and action 7, and before: each action is checked once, /Type /A reported for two.
        const string Step = "/S /GoTo /D [3 0 R /Fit] /Next ";
        var file = Pdf(
            "<< /Type /Catalog /Pages 2 0 R /OpenAction << " + Step + "<< " + Step + "<< " + Step + "<< " + Step + "<< " + Step + "6 0 R >> >> >> >> >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /AA << /O 6 0 R /C 7 0 R >> >>",
            "null",
            "null",
            "<< /Type /A /S /URI /URI (http://example.org/) >>",
            "<< /Type /A /S /URI /URI (http://example.org/) >>");
        using var document = new PdfReader().Open(file);
        var walk = ArlingtonWalk.Run(document, PageTreeWalk.Run(document));

        Single(Validate(file), PdfValidationRuleIds.ObjectTypeValueWrong).Message.Should().Contain("; 2 objects give /Type");
        walk.Checked.Should().Be(18, "every object and value the walk types is checked once, actions 6 and 7 among them");
    }

    [Fact]
    public void No_candidate_set_of_the_model_holds_the_universal_dictionary_or_array()
    {
        // The walk weighs a reference against a universal claim waiting for its object by one candidate, which holds only
        // while no candidate set links to the universal types.
        var sets = new List<string>();

        foreach (var type in Enum.GetValues<AdCodicem.Pdf.Validation.Arlington.ArlingtonType>())
        {
            for (var index = 0; index < AdCodicem.Pdf.Validation.Arlington.ArlingtonModel.ObjectCount; index++)
            {
                var candidate = AdCodicem.Pdf.Validation.Arlington.ArlingtonModel.GetObject(index);

                for (var position = 0; position < candidate.RowCount; position++)
                {
                    var row = candidate.GetRow(position);

                    if (row.TryGetLink(type, out var link) && link.IsCandidateSet)
                    {
                        for (var member = 0; member < link.CandidateCount; member++)
                        {
                            if (link.GetCandidate(member).ToString().StartsWith("_Universal", StringComparison.Ordinal))
                            {
                                sets.Add(row.ToString());
                            }
                        }
                    }
                }
            }
        }

        sets.Should().BeEmpty();
    }

    [Theory(Timeout = 60_000)]
    [InlineData("/Names << /Dests << /Kids 4 0 R >> >>")]
    [InlineData("/PageLabels << /Kids 4 0 R >>")]
    public async Task A_tree_node_written_in_the_kids_array_it_names_is_expanded_once(string entry)
    {
        var file = Pdf($"<< /Type /Catalog /Pages 2 0 R {entry} >>", Root, Page, "[<< /Kids 4 0 R >>]");

        var report = await Task.Run(() => Validate(file), TestContext.Current.CancellationToken);

        report.Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_tree_two_entries_name_is_walked_once_as_the_first_types_it()
    {
        // /Dests comes first in ordinal order: its destination is judged, and the tree is not walked again as files.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles 4 0 R /Dests 4 0 R >> >>",
            Root,
            Page,
            "<< /Names [(a) << /D 7 >>] >>"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "The dictionary under /Names[1] of object 4 0, a DestDict in the Arlington model, has /D as an integer, where the model wants an array.");
        report.Findings.Should().ContainSingle();
    }

    [Fact(Timeout = 60_000)]
    public async Task Tree_nodes_that_share_one_kids_array_expand_it_once()
    {
        const int nodes = 3_000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Kids 4 0 R >> >> >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, "[" + string.Join(' ', Enumerable.Range(5, nodes).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R"))) + "]");

        for (var number = 5; number < 5 + nodes; number++)
        {
            builder.WithObject(number, "<< /Kids 4 0 R >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var pages = PageTreeWalk.Run(document);
        await Task.Run(() => ArlingtonWalk.Run(document, pages), TestContext.Current.CancellationToken);

        // Read once already: what a second walk allocates is its own.
        var allocated = await Task.Run(
            () =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                ArlingtonWalk.Run(document, pages);
                return GC.GetAllocatedBytesForCurrentThread() - before;
            },
            TestContext.Current.CancellationToken);

        allocated.Should().BeLessThan(2 * 1024 * 1024, "the shared array is expanded once, not once per node that names it");
    }

    [Fact(Timeout = 60_000)]
    public async Task Tree_nodes_that_share_one_names_array_have_its_values_checked_once()
    {
        const int nodes = 1_000;
        var leaves = new StringBuilder("[");

        for (var index = 0; index < nodes; index++)
        {
            leaves.Append(CultureInfo.InvariantCulture, $"(d{index:D4}) << /D [3 0 R /Fit] >> ");
        }

        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Names << /Dests << /Kids [" +
                string.Join(' ', Enumerable.Range(5, nodes).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R"))) + "] >> >> >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, leaves.Append(']').ToString());

        for (var number = 5; number < 5 + nodes; number++)
        {
            builder.WithObject(number, "<< /Names 4 0 R >>");
        }

        var file = builder.BuildClassic(rootNumber: 1);

        var walk = await Task.Run(() => Walk(file), TestContext.Current.CancellationToken);

        walk.Checked.Should().BeLessThan(3 * nodes, "each destination and its array are checked once, however many nodes name the array");
    }

    [Fact(Timeout = 60_000)]
    public async Task A_tree_node_many_chains_of_references_lead_to_is_expanded_once()
    {
        // The catalog's /PageLabels lists, as its kids, 400 objects that each hold the reference 4 0 R, and object 4 itself:
        // node 4, with 400 page labels, is expanded once, as the object every chain leads to, and its labels checked once —
        // where it was expanded for each chain, its labels checked 400 times over (#173).
        const int Links = 400;
        var labels = new StringBuilder("[");

        for (var index = 0; index < Links; index++)
        {
            labels.Append(CultureInfo.InvariantCulture, $"{index} << /S /D >> ");
        }

        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Kids [" +
                string.Join(' ', Enumerable.Range(10, Links).Select(static number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R"))) + " 4 0 R] >> >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, "<< /Nums " + labels.Append(']') + " >>");

        for (var number = 10; number < 10 + Links; number++)
        {
            builder.WithObject(number, "4 0 R");
        }

        var file = builder.BuildClassic(rootNumber: 1);

        var walk = await Task.Run(() => Walk(file), TestContext.Current.CancellationToken);

        walk.Checked.Should().BeLessThan(2 * Links, "node 4 and each of its labels are checked once, however many chains lead to it");
    }

    [Theory]
    [InlineData("4 0 R")]
    [InlineData("10 0 R")]
    public void A_tree_node_reached_through_a_chain_the_walk_judged_before_is_expanded_as_that_chain_leads(string ten)
    {
        // The catalog's /Legal names object 10, which names node 4 — or itself —, judged before /PageLabels, whose kids list
        // object 10: the tree takes the chain as the walk found it, node 4 expanded and its label's /S judged, or a chain that
        // reaches no value expanded to nothing (#173).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Legal 10 0 R /PageLabels << /Kids [10 0 R] >> >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, "<< /Nums [0 << /S 5 >>] >>")
            .WithObject(10, ten)
            .BuildClassic(rootNumber: 1);

        var report = Validate(file);

        report.Findings.Any(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong && finding.Message.Contains("/S", StringComparison.Ordinal))
            .Should().Be(ten == "4 0 R", string.Join("; ", report.Findings));
    }

    [Theory]
    [InlineData("[4 0 R 4 1 R]")]
    [InlineData("[4 0 R 10 1 R]")]
    [InlineData("[4 0 R 12 0 R]")]
    [InlineData("[4 0 R 11 0 R]")]
    [InlineData("[13 0 R]")]
    public void A_tree_kid_under_a_generation_its_object_does_not_carry_leaves_the_node_of_its_number_to_be_expanded(string kids)
    {
        // The catalog's /Legal names object 10, which names node 4, and /Legal2 object 12, which names 4 1 R, both judged
        // before /PageLabels; object 11 names 4 1 R too, and 13 names node 4, neither judged before. A kid under a generation
        // its object does not carry — directly, or through a chain, judged before or not — names no object, and leaves node 4,
        // which the tree lists after it, to be expanded, its label's /S judged; a kid that leads to node 4 under its own
        // generation expands it (#185).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Legal 10 0 R /Legal2 12 0 R /PageLabels << /Kids " + kids + " >> >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, "<< /Nums [0 << /S 5 >>] >>")
            .WithObject(10, "4 0 R")
            .WithObject(11, "4 1 R")
            .WithObject(12, "4 1 R")
            .WithObject(13, "4 0 R")
            .BuildClassic(rootNumber: 1);

        var report = Validate(file);

        report.Findings.Any(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong && finding.Message.Contains("/S", StringComparison.Ordinal))
            .Should().BeTrue(string.Join("; ", report.Findings));
    }

    [Theory]
    [InlineData("/A 4 1 R /Outlines 4 0 R")]
    [InlineData("/A 12 0 R /Outlines 4 0 R")]
    [InlineData("/A 12 0 R /Outlines 4 0 R /PageLabels 12 0 R")]
    public void A_chain_under_a_generation_its_object_does_not_carry_neither_takes_nor_gives_the_class_of_the_object_of_its_number(string entries)
    {
        // #185: object 4 carries generation 0, and no walk read it before the Arlington walk; object 12 names 4 1 R. A
        // reference under another generation, met before object 4 is read, or a chain that ends at one, judged first or met
        // again, must not leave object 4 a null, nor take object 4's class.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R " + entries + " >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, "<< /Type /Wrong /Count 0 /Length 0 >>\nstream\n\nendstream")
            .WithObject(12, "4 1 R")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(file);
        var pages = PageTreeWalk.Run(document);
        ArlingtonWalk walk;
        document.Reader.BeginWalk("validation");

        try
        {
            walk = ArlingtonWalk.Run(document, pages);
        }
        finally
        {
            document.Reader.EndWalk();
        }

        walk.ValueTypesWrong.Select(finding => finding.Message).Should().Equal(
            "Object 1 0, a Catalog in the Arlington model, has /Outlines as a stream, where the model wants a dictionary.");
    }

    [Theory]
    [InlineData("[11 0 R 20 0 R]")]
    [InlineData("[20 0 R 11 0 R]")]
    public void A_tree_node_named_directly_is_expanded_though_a_link_a_limit_cut_also_names_it(string kids)
    {
        // The catalog's /PageLabels lists node 11 and object 20, whose value, 11 0 R, MaxObjectLength cuts after the reference
        // it left whole: object 20 is judged as cut, and not expanded; node 11, named directly, is expanded whatever the order,
        // its label's /S judged — where the walk took node 11 for entered through object 20 (#173).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels << /Kids " + kids + " >> >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(11, "<< /Nums [0 << /S 5 >>] >>")
            .WithObject(20, "11 0 R\n%" + new string('=', 1_100))
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1_024 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Contain("/S");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_value_whose_first_link_a_limit_cut_is_judged_as_cut_not_through_the_reference_the_cut_left(bool cut)
    {
        // The catalog's /Outlines names object 20, whose value, 21 0 R, MaxObjectLength cuts after the reference it left
        // whole — or does not —, and object 21 is a string. Cut, object 20 is unknown, as any object a limit cut, and nothing
        // is judged; whole, the chain leads to the string, which an outline tree is not (#173).
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 20 0 R >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(20, "21 0 R" + (cut ? "\n%" + new string('=', 1_100) : string.Empty))
            .WithObject(21, "(outlines)")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1_024 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        report.Contains(PdfValidationRuleId.ObjectValueTypeWrong).Should().Be(!cut, string.Join("; ", report.Findings));
    }

    [Fact]
    public void The_parameters_of_a_filter_named_through_a_chain_of_references_are_typed_by_that_filter()
    {
        // A metadata stream's /Filter names object 9, which names object 10, /FlateDecode: its /DecodeParms are Flate's,
        // whose /Predictor is an integer, as they are where /Filter names object 10 itself; the walk typed none, the chain's
        // first link holding a reference (#173).
        var file = Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>",
            Root,
            Page,
            "<< /Type /Metadata /Subtype /XML /Length 0 /Filter 9 0 R /DecodeParms << /Predictor (bad) >> >>\nstream\n\nendstream",
            "null",
            "null",
            "null",
            "null",
            "10 0 R",
            "/FlateDecode");

        Single(Validate(file), PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Contain("/Predictor");
    }

    [Fact]
    public void Two_validations_give_the_same_findings_in_the_same_order()
    {
        var file = Pdf(
            "<< /Pages 2 0 R /OpenAction << /S /URI >> /Outlines 4 0 R >>",
            "<< /Type /Pagez /Kids [3 0 R] /Count 1 >>",
            Page.Replace(">> >>", ">> /Rotate (90) /UserUnit /Big >>", StringComparison.Ordinal),
            "<< /Type /Outline >>");
        using var document = new PdfReader().Open(file);
        var validator = new PdfValidator();

        var first = validator.Validate(document);
        var second = validator.Validate(document);

        first.Findings.Should().HaveCountGreaterThan(3);
        second.Findings.Should().Equal(first.Findings);
    }

    [Fact]
    public void An_object_a_limit_cut_is_not_judged()
    {
        // The catalog runs past 128 bytes, its /Pages beyond them: what it lacks may lie past the limit.
        var file = Pdf("<< /Type /Catalog" + new string(' ', 150) + "/Pages 2 0 R >>", Root, Page);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        document.Reader.IsCutAtLimit(1).Should().BeTrue();
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules);
    }

    [Fact]
    public void A_value_inside_a_tree_node_a_limit_cut_is_not_judged()
    {
        // The node runs past 128 bytes: the destination in it is read only as far as the limit, without its /D.
        var file = Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 4 0 R >> >>",
            Root,
            Page,
            "<< /Names [(a) <<" + new string(' ', 150) + "/D [3 0 R /Fit] >>] >>");
        using var document = new PdfReader(Limited(maxObjectLength: 128)).Open(file);

        var report = new PdfValidator().Validate(document);

        document.Reader.IsCutAtLimit(4).Should().BeTrue();
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules);
    }

    [Fact]
    public void A_key_an_ancestor_a_limit_cut_may_give_is_not_missing()
    {
        // Field 5 inherits /DA from field 4, which gives it past the 128 bytes the reader reads of it.
        var file = Pdf(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>",
            Root,
            Page,
            "<< /FT /Tx /T (a) /Kids [5 0 R]" + new string(' ', 150) + "/DA (/Helv 0 Tf 0 g) >>",
            "<< /FT /Tx /T (b) /Parent 4 0 R >>");
        using var document = new PdfReader(Limited(maxObjectLength: 128)).Open(file);

        var report = new PdfValidator().Validate(document);

        document.Reader.IsCutAtLimit(4).Should().BeTrue();
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules);
        Validate(file).Findings.Should().BeEmpty("read whole, field 4 gives field 5 its /DA");
    }

    [Fact]
    public void A_key_an_ancestor_a_guard_left_out_of_the_index_may_give_is_not_missing()
    {
        // T3-05: field 5 inherits /DA from field 6, which MaxIndexEntries leaves out of the index: unknown, as an ancestor a
        // limit cut, rather than an ancestor that gives nothing.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>"),
            [2] = file.Object(2, Root),
            [3] = file.Object(3, Page),
            [5] = file.Object(5, "<< /FT /Tx /T (b) /Parent 6 0 R >>"),
            [6] = file.Object(6, "<< /FT /Tx /T (a) /Kids [5 0 R] /DA (/Helv 0 Tf 0 g) >>"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxIndexEntries = 6 } }).Open(file.Bytes);

        var report = new PdfValidator().Validate(document);

        document.Reader.GetPresence(6).Should().Be(ObjectPresence.Unindexed);
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules);
        Validate(file.Bytes).Findings.Should().BeEmpty("read whole, field 6 gives field 5 its /DA");
    }

    [Fact]
    public void An_object_an_object_stream_s_decoding_limit_cut_is_not_judged()
    {
        // Object 4 lies whole within the 100 bytes decoded, and item 5 runs past them, its /Title beyond.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, "<< /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >>")
            .WithObject(5, "<< /Parent 4 0 R" + new string(' ', 200) + "/Title (x) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [4, 5], compressObjectStream: true);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxDecodedStreamLength = 100 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitDecodedStream);
        document.Reader.IsCutAtLimit(5).Should().BeTrue();
        document.Reader.IsCutAtLimit(4).Should().BeFalse("it ends before the limit does");
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules);
        Validate(file).Findings.Should().BeEmpty("read whole, item 5 has its /Title");
    }

    [Fact]
    public void What_a_trailer_a_limit_cut_refers_to_before_the_cut_is_judged()
    {
        // The trailer runs past MaxTrailerLength after its /Root and its /Info, both references: a reference is whole, and
        // the objects it names, read whole, are judged as they were read. Only a value written in the cut trailer is left
        // unjudged (mutant R-cuttrailer-reference took a reference for one, and left the whole document unchecked).
        var file = Declaring(
            "1.7",
            "/Info 4 0 R /Pad (" + new string('x', 400) + ")",
            "<< /Type /Catalog /Pages 2 0 R /PageMode 7 >>",
            Root,
            Page,
            "<< /Author 7 >>");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 300, MaxXRefSectionLength = 128 } };
        using var document = new PdfReader(options).Open(file);

        var report = new PdfValidator().Validate(document);

        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitTrailer);
        document.Trailer.GetRaw(PdfName.Info).Should().BeOfType<PdfReference>();
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectValueTypeWrong).Select(finding => finding.Message)
            .Should().BeEquivalentTo(
                "Object 1 0, a Catalog in the Arlington model, has /PageMode as an integer, where the model wants a name.",
                "Object 4 0, a DocInfo in the Arlington model, has /Author as an integer, where the model wants a string.");
    }

    [Fact]
    public void A_trailer_entry_a_newer_trailer_gives_is_judged_though_an_older_trailer_a_limit_cut_writes_one()
    {
        // R-cuttrailer-identity: the original trailer writes an /Info of its own before running past MaxTrailerLength; the
        // update's trailer refers to object 4, and the document's trailer takes that one. What the walk leaves unjudged is a
        // value the document's trailer takes from the cut trailer, not any key that trailer writes: object 4 is judged.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, Catalog),
            [2] = file.Object(2, Root),
            [3] = file.Object(3, Page),
        };
        var first = file.Table(4, rows, "/Size 4 /Root 1 0 R /Info << /Title (Original) >> /Pad (" + new string('x', 400) + ")");
        rows[4] = file.Object(4, "<< /Author 7 >>");
        file.Table(5, rows, string.Create(CultureInfo.InvariantCulture, $"/Size 5 /Root 1 0 R /Info 4 0 R /Prev {first}"));
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 300, MaxXRefSectionLength = 128 } };
        using var document = new PdfReader(options).Open(file.Bytes);

        var report = new PdfValidator().Validate(document);

        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitTrailer);
        document.Trailer.GetRaw(PdfName.Info).Should().BeOfType<PdfReference>();
        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "Object 4 0, a DocInfo in the Arlington model, has /Author as an integer, where the model wants a string.");
        document.Reader.IsWrittenInCutTrailer(PdfName.Info).Should().BeFalse("the document's trailer takes /Info from the update");
    }

    [Fact]
    public void A_catalog_written_in_the_trailer_is_checked_there()
    {
        var template = Template("<< /Title (Direct) >>", Root, Page)
            .Replace("/Root 1 0 R", "/Root << /Type /Catalog /Pages 2 0 R /PageMode 7 >> /Info 1 0 R", StringComparison.Ordinal);

        var finding = Single(Validate(PdfTemplate.Build(template)), PdfValidationRuleIds.ObjectValueTypeWrong);

        finding.Message.Should().Be(
            "The dictionary under /Root of the trailer, a Catalog in the Arlington model, has /PageMode as an integer, where the model wants a name.");
        finding.Location.Object.Should().BeNull();
        finding.Location.Position.Should().BePositive();
    }

    [Theory]
    [InlineData("/Root << /Type /Catalog", "/Pages 2 0 R >>")]
    [InlineData("/Root 1 0 R /Info << /Author 7", "/Title (t) >>")]
    public void A_dictionary_written_in_a_trailer_a_limit_cut_is_not_judged(string before, string after)
    {
        // The trailer runs past MaxTrailerLength inside the dictionary written in it: the catalog gives its /Type before the
        // cut and its /Pages past it, the document information an /Author of the wrong type before it. What it lacks may lie
        // past the cut, and nothing of what it holds is judged either (#175). Mutant A-trailer-skip-off judged both.
        var file = PdfTemplate.SoundWith(
            "<< /Size 4 /Root 1 0 R >>",
            "<< /Size 4 " + before + " /Pad (" + new string('x', 400) + ") " + after + " >>");
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxTrailerLength = 300, MaxXRefSectionLength = 128 } };
        using var document = new PdfReader(options).Open(file);

        var report = new PdfValidator().Validate(document);

        document.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitTrailer);
        report.Findings.Select(finding => finding.RuleId).Should().NotContain(GeneratedRules, string.Join("; ", report.Findings));
    }

    [Fact]
    public void A_type_written_as_an_object_of_its_own_is_judged_by_the_name_it_holds()
    {
        var report = Validate(Pdf(Catalog, Root, Page.Replace("/Type /Page ", "/Type 4 0 R ", StringComparison.Ordinal), "/Font"));

        Single(report, PdfValidationRuleIds.ObjectTypeValueWrong).Message.Should().Be(
            "Object 3 0, a PageObject in the Arlington model, has /Type /Font, where the model wants /Page or /Template.");
    }

    [Fact]
    public void A_tree_node_written_as_a_stream_has_its_values_judged()
    {
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Names << /Dests 4 0 R >> >>",
            Root,
            Page,
            "<< /Kids [5 0 R] >>",
            "<< /Names [(a) << /D 7 >>] /Length 0 >>\nstream\n\nendstream"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "The dictionary under /Names[1] of object 5 0, a DestDict in the Arlington model, has /D as an integer, where the model wants an array.");
    }

    [Fact]
    public void Arrays_of_a_tree_met_first_under_another_key_are_still_expanded()
    {
        // The private keys come first in ordinal order: objects 5 and 7 are read there, before the tree reaches them as
        // its /Kids and its /Names.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /Names << /ACME_Kids 5 0 R /ACME_Names 7 0 R /Dests 4 0 R >> >>",
            Root,
            Page,
            "<< /Kids 5 0 R >>",
            "[6 0 R]",
            "<< /Names 7 0 R >>",
            "[(a) << /D 8 >>]"));

        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "The dictionary at [1] in object 7 0, a DestDict in the Arlington model, has /D as an integer, where the model wants an array.");
    }

    [Fact]
    public void An_object_a_rebuild_turns_into_an_integer_mid_walk_is_not_checked()
    {
        // The chain names a section that is not there: the index is rebuilt when /PageLabels asks for an object it lacks,
        // after /Outlines typed object 4 and before object 4 is checked. A later definition of object 4, which the
        // rebuilt index takes, leaves no outline to judge. Validation meets the rebuild before the walk, when the
        // object graph resolves every object; the walk run alone does not.
        var template = Template(
            "<< /Type /Catalog /Pages 2 0 R /Outlines 4 0 R /PageLabels 9 0 R >>",
            Root,
            Page,
            "<< /Type /Outlines /Count (x) >>").Replace("/Root 1 0 R", "/Root 1 0 R /Prev 999999", StringComparison.Ordinal);

        var kept = Walk(PdfTemplate.Build(template));
        var redefined = Walk(PdfTemplate.Build(template + "4 0 obj\n7\nendobj\n"));

        kept.ValueTypesWrong.Should().ContainSingle().Which.Message.Should().Be(
            "Object 4 0, an Outline in the Arlington model, has /Count as a string, where the model wants an integer.");
        redefined.ValueTypesWrong.Should().NotContain(finding => finding.Message.Contains("Outline", StringComparison.Ordinal));
        redefined.Checked.Should().Be(kept.Checked - 1, "object 4 is read again as it is checked, and is an integer by then");
    }

    [Theory]
    [InlineData("tree node", "<< /Type /Catalog /Pages 2 0 R /Names << /ACME 5 0 R /AP 9 0 R /Dests 4 0 R >> >>", "<< /Kids [5 0 R] >>", "<< /Names [(a) << /D 7 >>] >>", 5)]
    [InlineData("candidate", "<< /Type /Catalog /Pages 2 0 R /ACME 4 0 R /ACMF 9 0 R /OpenAction 4 0 R >>", "<< /S /GoTo /D [3 0 R /Fit] >>", "null", 4)]
    [InlineData("ancestor", "<< /Type /Catalog /Pages 2 0 R /ACME 5 0 R /ACMF 9 0 R /OpenAction [4 0 R /Fit] >>", "<< /Type /Page /Parent 5 0 R /Resources << >> >>", "<< /Type /Pages /Kids [4 0 R] /Count 1 /MediaBox [0 0 1 1] >>", 5)]
    public void An_object_a_rebuild_turns_into_a_number_mid_walk_is_skipped_without_throwing(string role, string catalog, string four, string five, int redefined)
    {
        // The chain names a section that is not there: the index is rebuilt when /ACMF or /AP asks for object 9, which
        // the file lacks, after the walk met object 4 or 5 as a dictionary and before it read that object again as a
        // tree node, a candidate to type, or an ancestor to inherit from. The rebuilt index takes a later definition,
        // a number: the walk skips what is no longer a dictionary rather than throwing. Validation meets the rebuild
        // before the walk, when the object graph resolves every object; the walk run alone does not.
        var template = Template(catalog, Root, Page, four, five).Replace("/Root 1 0 R", "/Root 1 0 R /Prev 999999", StringComparison.Ordinal)
            + string.Create(CultureInfo.InvariantCulture, $"{redefined} 0 obj\n7\nendobj\n");

        using var document = new PdfReader().Open(PdfTemplate.Build(template));
        var walk = ArlingtonWalk.Run(document, PageTreeWalk.Run(document));

        document.Diagnostics.Contains(PdfDiagnosticCode.XRefRebuilt).Should().BeTrue(role);
        document.GetObject(new PdfObjectId(redefined)).Should().BeOfType<PdfInteger>(role);
        walk.Checked.Should().BePositive(role);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("9 0 R")]
    public void A_discriminator_written_as_null_or_naming_nothing_leaves_the_candidates_to_be_weighed(string subtype)
    {
        // /S is the plan's key among the actions, and gives it no name to read: /Flags 1, a value only ActionResetForm
        // lists, makes it the best score, and the action is checked as one.
        var file = Pdf($"<< /Type /Catalog /Pages 2 0 R /OpenAction << /S {subtype} /Flags 1 /Fields (all) >> >>", Root, Page);

        Single(Validate(file), PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "The dictionary under /OpenAction of object 1 0, an ActionResetForm in the Arlington model, has /Fields as a string, where the model wants an array.");
        Walk(file).ChosenByScore.Should().Be(1);
    }

    [Fact]
    public void A_discriminator_several_objects_share_through_a_reference_chooses_for_each_of_them()
    {
        // Object 4 is read once, for the first annotation; the second reads the name the walk already knows.
        var file = Pdf(
            Catalog,
            Root,
            Page.Replace(">> >>", ">> /Annots [<< /Type /Annot /Subtype 4 0 R /Rect (a) >> << /Type /Annot /Subtype 4 0 R /Rect (b) >>] >>", StringComparison.Ordinal),
            "/Link");

        Single(Validate(file), PdfValidationRuleIds.ObjectValueTypeWrong).Message.Should().Be(
            "An AnnotLink has /Rect as a string, where the Arlington model wants a rectangle; 2 objects give /Rect a type it does not allow, the first the dictionary under /Annots[0] of object 3 0.");

        var walk = Walk(file);
        walk.ChosenByScore.Should().Be(0, "the plan reads /Link for both annotations");
        walk.Ties.Should().Be(0);
    }

    [Fact]
    public void An_inheritable_key_a_parent_written_as_a_stream_gives_is_not_missing()
    {
        // The stream's dictionary gives /DA to field 5: its parent's being a stream is the one fault.
        var report = Validate(Pdf(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>",
            Root,
            Page,
            "<< /FT /Tx /T (parent) /DA (/Helv 0 Tf 0 g) /Kids [5 0 R] /Length 0 >>\nstream\n\nendstream",
            "<< /FT /Tx /T (child) /Parent 4 0 R >>"));

        report.Findings.Should().ContainSingle().Which.Message.Should().Be(
            "Object 5 0, a FieldTx in the Arlington model, has /Parent as a stream, where the model wants a dictionary.");
    }

    [Fact]
    public void A_key_only_an_extension_requires_is_not_required_of_the_file()
    {
        // Adobe's Extension Level 3 requires /Symbology, /Width, /Height, /XSymWidth and /YSymHeight of a PaperMetaData;
        // no version of ISO 32000 does. The dictionary is checked all the same: its /Version is no number.
        var report = Validate(Pdf(
            Catalog,
            Root,
            Page.Replace(">> >>", ">> /Annots [<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] /PMD << /Type /PaperMetaData /Version (1) >> >>] >>", StringComparison.Ordinal)));

        report.Findings.Should().ContainSingle().Which.Message.Should().Be(
            "The dictionary under /Annots[0]/PMD of object 3 0, a PaperMetaData in the Arlington model, has /Version as a string, where the model wants a number.");
    }

    [Theory]
    [MemberData(nameof(RebuiltTrailers.Shapes), MemberType = typeof(RebuiltTrailers))]
    public void A_value_of_a_trailer_only_a_rebuild_finds_is_located_at_the_newest_trailer_it_merged(string shape)
    {
        // Not at what startxref names, which lies past the end of the file, holds no trailer or wraps, nor at the end of
        // a table that runs to it: at the trailer the reader read (#126).
        var (file, trailer) = RebuiltTrailers.Build(shape, "/Info << /Author 7 >>");

        var finding = Single(Validate(file), PdfValidationRuleIds.ObjectValueTypeWrong);

        finding.Message.Should().Be(
            "The dictionary under /Info of the trailer, a DocInfo in the Arlington model, has /Author as an integer, where the model wants a string.");
        finding.Location.Position.Should().Be(trailer);
    }

    [Fact]
    public void A_value_set_on_a_trailer_the_reader_merged_none_of_is_located_at_the_document()
    {
        // The file has no trailer: the rebuild recovers /Root alone, which nothing locates at the trailer. A value a caller
        // sets on the trailer has no trailer in the file to point at.
        var file = PdfTemplate.SoundWith("trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{xref:1}\n", string.Empty);
        using var document = new PdfReader().Open(file);
        document.Reader.TrailerLocation.Should().Be(-1);
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Author"), PdfInteger.Create(7));
        document.Trailer.SetEntry(PdfName.Get("Info"), info);

        var finding = Single(new PdfValidator().Validate(document), PdfValidationRuleIds.ObjectValueTypeWrong);

        finding.Message.Should().StartWith("The dictionary under /Info of the trailer");
        finding.Location.IsDocument.Should().BeTrue();
    }

    [Fact]
    public void A_parent_whose_cut_chain_the_walk_s_guard_cuts_later_gives_the_keys_it_is_asked_for_at_its_next_visit()
    {
        // Pages 20 and 21, which the tree does not list, take their /Parent from object 40, a reference to itself, in object
        // stream 10. Page 20, reached first, through /OpenAction, lacks /MediaBox and /Resources: its parent's chain loops and
        // gives nothing. Its annotations, read next, lie in turn in streams 10 and 11, of 17 MB each, past what a walk may
        // decode again, and the last is a stream whose /Length is object 40: read as null for the walk's guard, object 40 is
        // one it cut. Page 21, reached last, through an outline item, asks the same parent again: an ancestor a guard cut
        // gives the key, for it may lie past the cut, though the chain was found looping before (#173).
        const string Annotation = "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>";
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [20 0 R /Fit] /Outlines 5 0 R >>");
        var root = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 595 842] /Resources << >> >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var outlines = file.Object(5, "<< /Type /Outlines /First 50 0 R /Last 50 0 R /Count 1 >>");
        var first = file.Object(20, "<< /Type /Page /Parent 40 0 R /Annots 23 0 R >>");
        var second = file.Object(21, "<< /Type /Page /Parent 40 0 R >>");
        var annotations = string.Join(' ', Enumerable.Range(100, 140).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var array = file.Object(23, "[" + annotations + " 30 0 R]");
        var measured = file.Object(30, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /Length 40 0 R >>\nstream\nxx\nendstream");
        var item = file.Object(50, "<< /Title (item) /Parent 5 0 R /Dest [21 0 R /Fit] >>");
        var ten = file.PaddedObjectStream(
            10, [(40, "40 0 R"), .. Enumerable.Range(100, 140).Where(number => number % 2 == 0).Select(number => (number, Annotation))], 17 * 1024 * 1024);
        var eleven = file.PaddedObjectStream(
            11, [.. Enumerable.Range(100, 140).Where(number => number % 2 == 1).Select(number => (number, Annotation))], 17 * 1024 * 1024);
        file.CompressedCrossReferenceStream(
            250,
            251,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, root, 0),
                3 => (1, page, 0),
                5 => (1, outlines, 0),
                10 => (1, ten, 0),
                11 => (1, eleven, 0),
                20 => (1, first, 0),
                21 => (1, second, 0),
                23 => (1, array, 0),
                30 => (1, measured, 0),
                40 => (2, 10, 0),
                50 => (1, item, 0),
                >= 100 and < 240 => number % 2 == 0 ? (2, 10, 1 + ((number - 100) / 2)) : (2, 11, (number - 101) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var options = new PdfReaderOptions { ObjectCacheCapacity = 0, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } };
        using var document = new PdfReader(options).Open(file.Bytes);
        var pages = PageTreeWalk.Run(document);
        ArlingtonWalk walk;
        bool cut;
        document.Reader.BeginWalk("validation");

        try
        {
            walk = ArlingtonWalk.Run(document, pages);
            cut = document.Reader.IsCutAtLimit(40);
        }
        finally
        {
            document.Reader.EndWalk();
        }

        cut.Should().BeTrue();
        walk.KeysMissing.Select(finding => finding.Message).Should().Equal(
            "Object 20 0, a PageObject in the Arlington model, lacks /MediaBox, which the model requires.",
            "Object 20 0, a PageObject in the Arlington model, lacks /Resources, which the model requires.");
    }

    private static PdfReaderOptions Limited(int maxObjectLength) =>
        new() { Limits = PdfReaderLimits.Default with { MaxObjectLength = maxObjectLength } };

    /// <summary>A structure tree whose one element, object 5, carries <paramref name="entries"/>.</summary>
    private static byte[] StructureWith(string entries) => Pdf(
        "<< /Type /Catalog /Pages 2 0 R /StructTreeRoot 4 0 R >>",
        Root,
        Page,
        "<< /Type /StructTreeRoot /K 5 0 R >>",
        $"<< /Type /StructElem /S /Document /P 4 0 R {entries} >>");

    private static byte Version(string header, string catalog)
    {
        using var document = new PdfReader().Open(Declaring(header, string.Empty, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>", Root, Page));
        return ArlingtonWalk.DeclaredVersion(document);
    }

    private static ArlingtonWalk Walk(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        return ArlingtonWalk.Run(document, PageTreeWalk.Run(document));
    }

    /// <summary>
    /// A form whose <paramref name="fields"/> text fields, from object 4 on, form one chain of kids, each the
    /// <c>/Parent</c> of the next; only the first gives <c>/DA</c>.
    /// </summary>
    private static byte[] FieldChain(int fields)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>")
            .WithObject(2, Root)
            .WithObject(3, Page)
            .WithObject(4, "<< /FT /Tx /T (f) /DA (/Helv 0 Tf 0 g) /Kids [5 0 R] >>");

        for (var number = 5; number < 4 + fields; number++)
        {
            var kids = number + 1 < 4 + fields ? string.Create(CultureInfo.InvariantCulture, $" /Kids [{number + 1} 0 R]") : string.Empty;
            builder.WithObject(number, string.Create(CultureInfo.InvariantCulture, $"<< /FT /Tx /T (f) /Parent {number - 1} 0 R{kids} >>"));
        }

        return builder.BuildClassic(rootNumber: 1);
    }

    /// <summary>A PDF 1.7 file whose objects, numbered from 1, are <paramref name="bodies"/>.</summary>
    private static byte[] Pdf(params string[] bodies) => Declaring("1.7", string.Empty, bodies);

    /// <summary>A file whose header declares <paramref name="version"/>, whose trailer adds <paramref name="trailer"/>, and whose objects are <paramref name="bodies"/>.</summary>
    private static byte[] Declaring(string version, string trailer, params string[] bodies) =>
        PdfTemplate.Build(Template(bodies).Replace("%PDF-1.7", "%PDF-" + version, StringComparison.Ordinal).Replace("/Root 1 0 R", "/Root 1 0 R " + trailer, StringComparison.Ordinal));

    private static string Template(params string[] bodies)
    {
        var text = new StringBuilder("%PDF-1.7\n");

        for (var index = 0; index < bodies.Length; index++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{bodies[index]}\nendobj\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"xref\n0 {bodies.Length + 1}\n{{free}}\n");

        for (var index = 0; index < bodies.Length; index++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{{row:{index + 1}}}\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {bodies.Length + 1} /Root 1 0 R >>\nstartxref\n{{xref:1}}\n%%EOF\n");
        return text.ToString();
    }

    /// <summary>The file with its header overwritten, every offset unchanged.</summary>
    private static byte[] Headerless(byte[] file)
    {
        var copy = (byte[])file.Clone();
        "%XYZ-1.7"u8.CopyTo(copy);
        return copy;
    }

    private static PdfValidationFinding Single(PdfValidationReport report, string ruleId)
    {
        report.Findings.Where(finding => finding.RuleId.Value == ruleId).Should().ContainSingle(
            $"one finding of {ruleId}, among: {string.Join("; ", report.Findings)}");
        return report.Findings.First(finding => finding.RuleId.Value == ruleId);
    }

    private static PdfValidationReport Validate(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        return new PdfValidator().Validate(document);
    }
}
