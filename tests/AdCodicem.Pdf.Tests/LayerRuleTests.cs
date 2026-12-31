using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>The <c>layer</c> family of rules: layers a content names and the document does not declare, what the configurations list that is none, and layers nothing names.</summary>
public sealed class LayerRuleTests
{
    /// <summary>A page whose resources put a content in the four layers.</summary>
    private static readonly (int, string) UsesAll = Page("/Properties << /A 10 0 R /B 11 0 R /C 12 0 R /D 13 0 R >>");

    [Fact]
    public void Layers_declared_used_and_listed_have_no_finding()
    {
        // One by a resource, one by a form, one by an annotation, one through a membership's expression; a property list is no layer.
        var report = Validate(
            $"{Declared} /D << /ON [10 0 R] /OFF [11 0 R null 99 0 R] /Order [(Title) 10 0 R [(Under) 11 0 R]] /RBGroups [[10 0 R 11 0 R]] /Locked 24 0 R /AS [<< /Event /View /Category [/View] /OCGs [12 0 R] >>] >> /Configs [<< /OFF [13 0 R] >>]",
            (3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /Properties 20 0 R /XObject << /X 21 0 R >> >> /Annots [22 0 R] >>"),
            (20, "<< /MC0 10 0 R /MC1 23 0 R /MC2 << /Metadata 3 0 R >> /MC3 25 0 R >>"),
            (21, "<< /Subtype /Form /BBox [0 0 1 1] /OC 11 0 R >>"),
            (22, "<< /Type /Annot /Subtype /Square /Rect [0 0 1 1] /OC 12 0 R >>"),
            (23, "<< /Type /OCMD /OCGs [11 0 R] /VE [/Not [/And 13 0 R 23 0 R]] >>"),
            (24, "[13 0 R]"),
            (25, "<< /Lang (fr) >>"));

        report.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/Properties << /A 10 0 R >>", 3)]
    [InlineData("/Properties 20 0 R", 20)]
    [InlineData("/Properties << /A 21 0 R /B 21 0 R >>", 21)]
    [InlineData("/Properties << /A 22 0 R >>", 22)]
    [InlineData("/Properties << /A 24 0 R >>", 24)]
    [InlineData("/XObject << /X << /OC 10 0 R >> >>", 3)]
    [InlineData("/XObject << /X << /OC << /Type /OCMD /OCGs 10 0 R >> >> >>", 3)]
    [InlineData("/XObject << /X << /OC << /Type /OCMD /VE [/Not [/Or 10 0 R]] >> >> >>", 3)]
    [InlineData("/Properties << /A << /Type /OCMD /OCGs [10 0 R] >> >>", 3)]
    [InlineData("/Properties 25 0 R", 25)]
    public void A_layer_named_and_not_declared_is_a_warning_where_it_is_named(string resources, int holder)
    {
        var finding = Validate(
            "/OCGs []", Page(resources), (20, "<< /A 10 0 R /B 10 0 R >>"), (21, "<< /Type /OCMD /OCGs 10 0 R >>"), (22, "<< /Type /OCMD /VE [/Not [/Or 23 0 R]] >>"),
            (23, "10 0 R"), (24, "<< /Type /OCMD /OCGs [10 0 R 10 0 R] >>"),
            (25, "<< /A << /Type /OCMD /OCGs [10 0 R] >> >>"))
            .Should().ContainSingle().Subject;

        finding.RuleId.Should().Be(PdfValidationRuleId.LayerGroupUndeclared);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(holder, 0));
        finding.Message.Should().Contain("layer 10");
    }

    [Fact]
    public void A_layer_named_in_the_trailer_is_located_at_it()
    {
        var file = new TestPdfBuilder().WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>").WithObject(10, "<< /Type /OCG /Name (A) >>")
            .BuildClassic(1, trailerEntries: "/Info << /OC 10 0 R >>");

        var finding = LayerFindings(file).Should().ContainSingle().Subject;

        finding.Location.Object.Should().BeNull();
        finding.Location.Position.Should().BePositive();
    }

    [Theory]
    [InlineData("/D << /ON [3 0 R] >>", 1, "object 3 in its /ON")]
    [InlineData("/D << /OFF [7] >>", 1, "no reference in its /OFF")]
    [InlineData("/D 20 0 R", 20, "object 3 in its /Locked")]
    [InlineData("/D << /Order [10 0 R [(Title) [3 0 R 3 0 R]]] /ON [3 0 R] >>", 1, "object 3 in its /ON")]
    [InlineData("/D << /RBGroups [21 0 R 21 0 R] /Order 21 0 R >>", 21, "object 3 in its /Order")]
    [InlineData("/D << /AS [22 0 R 22 0 R 5] >>", 22, "object 3 in its /AS")]
    [InlineData("/D << /AS 23 0 R >>", 23, "object 3 in its /AS")]
    [InlineData("/D << /Locked [(Text)] >>", 1, "no reference in its /Locked")]
    [InlineData("/Configs 24 0 R", 24, "object 3 in its /OFF")]
    public void What_a_configuration_lists_that_is_no_layer_is_a_warning(string configuration, int holder, string what)
    {
        var finding = Validate(
            $"{Declared} {configuration}", UsesAll, (20, "<< /Locked [3 0 R] >>"), (21, "[3 0 R]"), (22, "<< /Event /View /Category [/View] /OCGs [3 0 R 10 0 R] >>"),
            (23, "[<< /Event /View /Category [/View] /OCGs [3 0 R] >>]"), (24, "[<< /OFF [3 0 R] >>]"))
            .Should().ContainSingle().Subject;

        finding.RuleId.Should().Be(PdfValidationRuleId.LayerConfigurationUnknownGroup);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(holder, 0));
        finding.Message.Should().Contain(what);
    }

    [Fact]
    public void Each_configuration_answers_for_what_it_lists() =>
        Validate($"{Declared} /D << /ON [3 0 R] >> /Configs [<< /ON [3 0 R] /OFF [2 0 R] >> 9]", UsesAll).Should().HaveCount(3)
            .And.OnlyContain(static finding => finding.RuleId == PdfValidationRuleId.LayerConfigurationUnknownGroup);

    [Fact]
    public void A_layer_nothing_names_is_said_so()
    {
        var finding = Validate("/OCGs [10 0 R 11 0 R] /D << /Order [10 0 R 11 0 R] >>", Page("/Properties << /A 10 0 R >>")).Should().ContainSingle().Subject;

        finding.RuleId.Should().Be(PdfValidationRuleId.LayerGroupUnused);
        finding.Severity.Should().Be(PdfValidationSeverity.Information);
        finding.Location.Object.Should().Be(new PdfObjectId(11, 0));
    }

    /// <summary>What waits on a dictionary written in place that is no membership, or on what is no dictionary, waits on no layer.</summary>
    [Theory]
    [InlineData("<< /Type /OCG /Name (Loose) /OCGs [11 0 R] >>")]
    [InlineData("<< /OCGs [11 0 R] >>")]
    [InlineData("[11 0 R]")]
    public void What_is_written_in_place_and_is_no_membership_names_no_layer(string written) =>
        Validate("/OCGs [10 0 R 11 0 R] /D << >>", Page($"/Properties << /A 10 0 R /B {written} >> /XObject << /X 20 0 R >>"), (20, $"<< /OC {written} >>"))
            .Should().ContainSingle().Which.RuleId.Should().Be(PdfValidationRuleId.LayerGroupUnused);

    [Fact]
    public void Nothing_is_judged_where_a_limit_cut_an_object()
    {
        var file = Bytes(
            "/OCGs [10 0 R 11 0 R] /D << /ON [2 0 R] >>", Page("/Properties << /A 12 0 R >> /XObject << /X 20 0 R >>"), (20, $"<< /OC 10 0 R /Pad ({new string('x', 400)}) >>"));

        LayerFindings(file).Select(static finding => finding.RuleId).Should().Equal(
            PdfValidationRuleId.LayerGroupUndeclared, PdfValidationRuleId.LayerConfigurationUnknownGroup, PdfValidationRuleId.LayerGroupUnused);
        LayerFindings(file, PdfReaderLimits.Default with { MaxObjectLength = 300 }).Should().BeEmpty();
    }

    [Fact]
    public void Findings_past_the_report_s_room_are_counted()
    {
        var file = Bytes("/OCGs [10 0 R 11 0 R 12 0 R 13 0 R]");
        using var document = new PdfReader().Open(file);

        var report = new PdfValidator(new PdfValidatorOptions { FindingCapacity = 2 }).Validate(document);

        report.Findings.Should().HaveCount(2);
        report.InformationCount.Should().Be(4);
    }

    private static (int, string) Page(string resources) => (3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << {resources} >> >>");

    private static List<PdfValidationFinding> Validate(string properties, params ReadOnlySpan<(int, string)> objects) => LayerFindings(Bytes(properties, objects));

    private static List<PdfValidationFinding> LayerFindings(byte[] file, PdfReaderLimits? limits = null) =>
        [.. SecurityRuleTests.Validate(file, limits).Findings.Where(static finding => finding.RuleId.Value.StartsWith("layer.", StringComparison.Ordinal))];

    [Fact]
    public void Findings_past_the_report_s_room_are_counted_and_not_written()
    {
        using var document = Open($"{Declared} /D << /ON [1 0 R 2 0 R 3 0 R] >>");
        var pages = PageTreeWalk.Run(document);

        var walk = LayerWalk.Run(document, ObjectGraph.Run(document, pages), pages, room: 1);

        (walk.Unknown.Kept, walk.Unknown.Total).Should().Be((1, 3));
        (walk.Unused.Kept, walk.Unused.Total).Should().Be((1, 4));
    }

    [Fact]
    public void A_list_a_content_and_a_configuration_share_is_judged_for_each()
    {
        var findings = Validate("/OCGs [10 0 R] /D << /ON 20 0 R >>", Page("/Properties << /A 21 0 R >>"), (20, "[10 0 R 11 0 R]"), (21, "<< /Type /OCMD /OCGs 20 0 R >>"));

        findings.Select(static finding => finding.RuleId).Should().BeEquivalentTo([PdfValidationRuleId.LayerGroupUndeclared, PdfValidationRuleId.LayerConfigurationUnknownGroup]);
    }

    [Theory]
    [InlineData("/OCGs [10 0 R {0}]", "10 0 R ", "")]
    [InlineData("/OCGs [10 0 R] /D << /ON [{0}] >>", "10 0 R ", "")]
    [InlineData("/OCGs [10 0 R] /Configs [{0}]", "<< >> ", "")]
    [InlineData("/OCGs [10 0 R]", "", "/A{0} 10 0 R ")]
    public void The_operation_s_token_is_checked_at_each_layer_and_each_thing_that_names_one(string properties, string named, string resource)
    {
        (Checks(100) - Checks(0)).Should().Be(100);

        long Checks(int count)
        {
            var resources = string.Concat(Enumerable.Range(0, count).Select(at => string.Format(CultureInfo.InvariantCulture, resource, at)));
            using var document = Open(
                properties.Replace("{0}", string.Concat(Enumerable.Repeat(named, count)), StringComparison.Ordinal), Page("/Properties 20 0 R"), (20, $"<< {resources} >>"));
            var pages = PageTreeWalk.Run(document);
            var graph = ObjectGraph.Run(document, pages);
            document.Reader.BeginOperation(new OperationMonitor(null, default, long.MaxValue));

            try
            {
                _ = LayerWalk.Run(document, graph, pages);
            }
            finally
            {
                document.Reader.EndOperation();
            }

            return document.Reader.LastOperationChecks;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_rules_judge_the_file_and_the_document_keeps_its_edits(bool isReadFirst)
    {
        using var document = Open($"{Declared} /D 30 0 R", (30, "<< /OFF [10 0 R] >>"), (32, "<< /OFF [12 0 R 3 0 R] >>"));
        var fresh = Judged(document);
        document.SetObject(new PdfObjectId(30, 0), document.GetObject(new PdfObjectId(32, 0)));
        document.SetObject(new PdfObjectId(13, 0), document.GetObject(new PdfObjectId(10, 0)));

        if (isReadFirst)
        {
            document.Shown().Should().Be("ABA");
        }

        Judged(document).Should().Equal(fresh);
        document.Layers.Names().Should().Be("ABCA");
        document.Shown().Should().Be("ABA");
    }

    private static string[] Judged(PdfDocument document) =>
        [.. new PdfValidator().Validate(document).Findings.Where(static finding => finding.RuleId.Value.StartsWith("layer.", StringComparison.Ordinal)).Select(static finding => finding.ToString()!)];
}
