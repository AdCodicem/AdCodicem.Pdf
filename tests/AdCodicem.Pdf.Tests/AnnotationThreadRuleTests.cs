using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>What the validator says of what annotations say of one another.</summary>
public sealed class AnnotationThreadRuleTests
{
    [Fact]
    public void A_thread_and_its_windows_have_no_finding() =>
        Findings(("30", "/Subtype /Text /Popup 31 0 R"), ("31", "/Subtype /Popup /Parent 30 0 R"), ("32", "/Subtype /Text /IRT 30 0 R /Popup 33 0 R"), ("33", "/Subtype /Popup"), ("34", "/Subtype /Text /IRT 32 0 R"))
            .Should().BeEmpty();

    [Fact]
    public void Each_circle_of_replies_is_one_finding_however_many_answer_it()
    {
        var findings = Findings(
            ("30", "/Subtype /Text /IRT 31 0 R"), ("31", "/Subtype /Text /IRT 32 0 R"), ("32", "/Subtype /Text /IRT 31 0 R"),
            ("33", "/Subtype /Text /IRT 30 0 R"), ("34", "/Subtype /Text /IRT 34 0 R"), ("35", "/Subtype /Text /IRT 99 0 R"));

        findings.Where(finding => finding.RuleId == PdfValidationRuleId.AnnotationReplyCycle).Select(finding => finding.Location.Object!.Value.Number).Should().Equal(31, 34);
        findings.Should().OnlyContain(finding => finding.Severity == PdfValidationSeverity.Warning || finding.RuleId != PdfValidationRuleId.AnnotationReplyCycle);
    }

    [Theory]
    [InlineData("/Parent 32 0 R", "The popup annotation is opened by the annotation 30 0 R and names 32 0 R as what opens it*")]
    [InlineData("/Parent << /Subtype /Text >>", "The popup annotation is opened by the annotation 30 0 R and names no object as what opens it*")]
    [InlineData("/Parent 31 0 R", "The popup annotation names itself as the annotation that opens it*")]
    public void A_popup_that_names_another_annotation_than_the_one_that_opens_it_is_a_warning(string parent, string message)
    {
        var finding = Findings(("30", "/Subtype /Text /Popup 31 0 R"), ("31", $"/Subtype /Popup {parent}"), ("32", "/Subtype /Text"))
            .Should().ContainSingle(entry => entry.RuleId == PdfValidationRuleId.AnnotationPopupParentMismatch).Subject;

        finding.Location.Object!.Value.Number.Should().Be(31);
        finding.Message.Should().Match(message);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
    }

    [Fact]
    public void What_is_no_annotation_and_pages_that_share_an_array_are_read_once()
    {
        var file = ImposedDocument.Of(["/Annots 40 0 R", "/Annots 40 0 R", "/Annots 7", "/Annots [30 0 R (a) 41 0 R]"], more: builder => builder
            .WithObject(30, "<< /Subtype /Text /IRT 30 0 R /Popup (a) >>").WithObject(40, "[30 0 R << /Subtype /Text /IRT 30 0 R >>]").WithObject(41, "[1]"));
        using var document = new PdfReader().Open(file);

        new PdfValidator().Validate(document).Findings.Should().ContainSingle(finding => finding.RuleId == PdfValidationRuleId.AnnotationReplyCycle);
    }

    [Theory]
    [InlineData("[30 0 R]", "/IRT 30 0 R {0}", "")]
    [InlineData("[30 0 R {1}]", "/IRT 30 0 R", "")]
    [InlineData("[30 0 R]", "/Popup 31 0 R", "/Parent 32 0 R {0}")]
    public void What_a_guard_cut_is_not_judged(string annotations, string first, string popup)
    {
        IReadOnlyList<PdfValidationFinding> With(int length)
        {
            var options = PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxObjectLength = length } };
            using var document = new PdfReader(options).Open(ImposedDocument.Of(["/Annots 40 0 R"], more: builder => builder
                .WithObject(40, Filled(annotations)).WithObject(30, $"<< /Subtype /Text {Filled(first)} >>").WithObject(31, $"<< /Subtype /Popup {Filled(popup)} >>")));
            return Judged(document);
        }

        With(4096).Should().BeEmpty();
        With(100_000).Should().ContainSingle();

        static string Filled(string entries) => string.Format(
            System.Globalization.CultureInfo.InvariantCulture, entries, $"/ZZ ({new string('a', 8000)})", string.Concat(Enumerable.Repeat("99 0 R ", 2000)));
    }

    [Fact]
    public void An_annotation_a_page_lists_twice_is_judged_once()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(
            ["/Annots [30 0 R 30 0 R]", "/Annots [30 0 R]"], more: builder => builder.WithObject(30, "<< /Subtype /Popup /Parent 30 0 R >>")));

        Judged(document).Should().ContainSingle();
    }

    [Fact]
    public void An_array_every_page_names_is_read_once()
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(
            [.. Enumerable.Repeat("/Annots 40 0 R", 20_000)],
            more: builder => builder.WithObject(30, "<< /Subtype /Text /IRT 30 0 R >>").WithObject(40, $"[{string.Concat(Enumerable.Repeat("30 0 R ", 100_000))}]")));
        var clock = System.Diagnostics.Stopwatch.StartNew();

        new PdfValidator(new PdfValidatorOptions { IncludeContentRules = false, FindingCapacity = int.MaxValue }).Validate(document).Findings
            .Should().ContainSingle(finding => finding.RuleId == PdfValidationRuleId.AnnotationReplyCycle);

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "two billion entries take longer to look at");
    }

    [Fact]
    public void Findings_past_the_report_s_room_are_counted()
    {
        var annotations = Enumerable.Range(30, 5).Select(number => ($"{number}", $"/Subtype /Popup /IRT {number} 0 R /Parent {number} 0 R")).ToArray();
        using var document = new PdfReader().Open(File(annotations));

        var report = new PdfValidator(new PdfValidatorOptions { FindingCapacity = 1 }).Validate(document);

        report.Findings.Should().ContainSingle();
        report.WarningCount.Should().BeGreaterThanOrEqualTo(10);
    }

    private static byte[] File(params (string Number, string Entries)[] annotations) => ImposedDocument.Of(
        [$"/Annots [{string.Join(' ', annotations.Select(annotation => $"{annotation.Number} 0 R"))}]"],
        more: builder => Array.ForEach(annotations, annotation => builder.WithObject(int.Parse(annotation.Number, System.Globalization.CultureInfo.InvariantCulture), $"<< /Type /Annot /Rect [0 0 1 1] {annotation.Entries} >>")));

    private static IReadOnlyList<PdfValidationFinding> Findings(params (string Number, string Entries)[] annotations)
    {
        using var document = new PdfReader().Open(File(annotations));
        return Judged(document);
    }

    private static IReadOnlyList<PdfValidationFinding> Judged(IPdfDocument document) =>
        [.. new PdfValidator().Validate(document).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.AnnotationReplyCycle || finding.RuleId == PdfValidationRuleId.AnnotationPopupParentMismatch)];
}
