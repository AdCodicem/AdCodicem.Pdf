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
        return [.. new PdfValidator().Validate(document).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.AnnotationReplyCycle || finding.RuleId == PdfValidationRuleId.AnnotationPopupParentMismatch)];
    }
}
