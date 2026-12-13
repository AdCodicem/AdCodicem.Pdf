using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The navigation walk's guards on what one of the reader's limits cut, and on a loop a name tree writes directly: what the
/// cut leaves is unknown and judged by no navigation rule (ADR 34), and every walk ends.
/// </summary>
public class NavigationGuardTests
{
    private static readonly string Pad = new('x', 300);
    private static readonly PdfReaderLimits Cut = PdfReaderLimits.Default with { MaxObjectLength = 200 };

    private static List<string> Rules(byte[] file, PdfReaderLimits? limits = null) =>
        SecurityRuleTests.Validate(file, limits).Findings.Select(finding => finding.RuleId.Value).ToList();

    [Fact]
    public void The_fields_of_a_form_a_limit_cut_are_not_walked()
    {
        var file = Document("/AcroForm 15 0 R", "[]", new()
        {
            [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
            [15] = "<< /Fields [16 0 R] /Pad (" + Pad + ") >>",
            [16] = "<< /T (f) /AA << /K << /S /GoTo /D [9 0 R /Fit] >> >> >>",
        });
        Rules(file).Should().Contain(PdfValidationRuleIds.DestinationTargetInvalid);
        Rules(file, Cut).Should().NotContain(PdfValidationRuleIds.DestinationTargetInvalid);
    }

    [Fact]
    public void A_field_a_limit_cut_is_not_walked()
    {
        var file = Document("/AcroForm << /Fields [16 0 R] >>", "[]", new()
        {
            [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
            [16] = "<< /T (f) /AA << /K << /S /GoTo /D [9 0 R /Fit] >> >> /Pad (" + Pad + ") >>",
        });
        Rules(file).Should().Contain(PdfValidationRuleIds.DestinationTargetInvalid);
        Rules(file, Cut).Should().NotContain(PdfValidationRuleIds.DestinationTargetInvalid);
    }

    [Fact]
    public void The_keys_of_a_name_tree_node_a_limit_cut_are_not_taken()
    {
        var file = Document("/Names << /Dests 20 0 R >>", "[11 0 R]", new()
        {
            [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
            [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (Here) >>",
            [20] = "<< /Names [(Here) [9 0 R /Fit]] /Pad (" + Pad + ") >>",
        });
        Rules(file).Should().Contain(PdfValidationRuleIds.DestinationTargetInvalid);
        Rules(file, Cut).Should().NotContain(PdfValidationRuleIds.DestinationTargetInvalid).And.NotContain(PdfValidationRuleIds.DestinationNameUnresolved);
    }

    [Fact]
    public async Task A_name_tree_node_among_its_own_kids_written_directly_is_read_once()
    {
        var file = Document("/Names << /Dests << /Kids [21 0 R] >> >>", "[11 0 R]", new()
        {
            [11] = "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (Here) >>",
            [21] = "<< /Kids [21 0 R] /Names [(Here) [3 0 R /Fit]] >>",
        });
        var task = Task.Run(() => Rules(file), TestContext.Current.CancellationToken);
        var done = await Task.WhenAny(task, Task.Delay(10_000, TestContext.Current.CancellationToken));
        done.Should().BeSameAs(task);
        (await task).Should().BeEmpty();
    }

    [Fact]
    public void An_annotations_array_a_limit_cut_is_not_walked()
    {
        var file = Document(string.Empty, "16 0 R", new()
        {
            [9] = "<< /Type /Page /MediaBox [0 0 10 10] >>",
            [16] = "[<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [9 0 R /Fit] >> (" + Pad + ")]",
        });
        Rules(file).Should().Contain(PdfValidationRuleIds.DestinationTargetInvalid);
        Rules(file, Cut).Should().NotContain(PdfValidationRuleIds.DestinationTargetInvalid);
    }

    [Fact]
    public void A_page_tree_root_the_file_lacks_leaves_page_objects_unjudged()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 41 0 R /OpenAction [9 0 R /Fit] >>"),
            [9] = file.Object(9, "<< /Type /Page /MediaBox [0 0 10 10] >>"),
        };
        file.Table(42, rows, "/Size 42 /Root 1 0 R");
        Rules(file.Bytes).Should().NotContain(PdfValidationRuleIds.DestinationTargetInvalid);
    }

    [Fact]
    public void A_page_tree_a_limit_cut_leaves_destinations_unjudged()
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [9 0 R /Fit] >>"),
            [2] = file.Object(2, "<< /Type /Pages /Pad (" + Pad + ") /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> >>"),
            [9] = file.Object(9, "<< /MediaBox [0 0 10 10] >>"),
        };
        file.Table(10, rows, "/Size 10 /Root 1 0 R");
        Rules(file.Bytes).Should().Contain(PdfValidationRuleIds.DestinationTargetInvalid);
        Rules(file.Bytes, Cut).Should().NotContain(PdfValidationRuleIds.DestinationTargetInvalid);
    }

    [Fact]
    public void A_cut_object_named_under_another_generation_leaves_the_fields_partial()
    {
        var file = Document("/AcroForm << /Fields 16 1 R >>", "[12 0 R]", new()
        {
            [12] = "<< /Type /Annot /Subtype /Widget /Rect [0 0 10 10] >>",
            [16] = "[(" + Pad + ") 12 0 R]",
        });
        Rules(file, Cut).Should().NotContain(PdfValidationRuleIds.AnnotationWidgetFieldMissing);
    }

    private static byte[] Document(string catalog, string annotations, Dictionary<int, string> extra)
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

        var size = Math.Max(rows.Keys.Max() + 1, 42);
        file.Table(size, rows, string.Create(CultureInfo.InvariantCulture, $"/Size {size} /Root 1 0 R"));
        return file.Bytes;
    }
}
