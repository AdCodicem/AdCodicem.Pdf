using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>Annotations written to cost more than they weigh: each ends, in time and memory that follow the file's length.</summary>
public sealed class AnnotationHostileTests
{
    /// <summary>What no test here comes near, on the slowest machine: what each would take without its defense is hours.</summary>
    private static readonly TimeSpan Ample = TimeSpan.FromMinutes(1);

    [Theory]
    [InlineData("/Subtype /Text /Contents 41 0 R /T 41 0 R /NM 41 0 R")]
    [InlineData("/Subtype /Highlight /QuadPoints 42 0 R")]
    [InlineData("/Subtype /Ink /InkList [42 0 R 42 0 R]")]
    [InlineData("/Subtype /Polygon /Vertices 42 0 R")]
    [InlineData("/Subtype /Text /RC 43 0 R")]
    [InlineData("/Subtype /Text /OC 44 0 R")]
    [InlineData("/Subtype /Text /OC << /OCGs [44 0 R] >>")]
    [InlineData("/Subtype /FileAttachment /FS 45 0 R")]
    [InlineData("/Subtype /Text /M 41 0 R")]
    [InlineData("/Subtype /Square /Rect 42 0 R")]
    public void A_long_value_many_annotations_share_is_read_once(string entries)
    {
        const int Count = 20_000;
        var text = new string('a', 2_000_000);
        using var document = Open($"/Annots [{string.Concat(Enumerable.Repeat($"<< {entries} >>", Count))}]", file => file
            .WithObject(41, $"({text})")
            .WithObject(42, $"[{string.Concat(Enumerable.Repeat("1 ", 800_000))}]")
            .Stream(43, "", $"<p>{text}</p>")
            .WithObject(44, $"<< /Type /OCG /Name ({text}) >>")
            .WithObject(45, $"<< /F ({text}) >>"));
        var clock = Stopwatch.StartNew();

        document.Annotations.Count().Should().Be(Count);

        clock.Elapsed.Should().BeLessThan(Ample);
    }

    [Theory]
    [InlineData("<!DOCTYPE p [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"><!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]><p>&c;</p>")]
    [InlineData("<!DOCTYPE p SYSTEM \"file:///etc/hostname\"><p>a</p>")]
    [InlineData("<!DOCTYPE p [<!ENTITY a SYSTEM \"file:///etc/hostname\">]><p>&a;</p>")]
    [InlineData("<p>&a;</p>")]
    [InlineData("<p>")]
    [InlineData("")]
    public void Rich_text_that_declares_an_entity_or_is_no_xml_is_absent(string markup)
    {
        using var document = Open("/Annots [<< /Subtype /Text /RC 41 0 R >>]", file => file.Stream(41, "", markup));

        document.Annotations.Single().Should().BeOfType<PdfNoteAnnotation>().Which.RichText.Should().BeNull();
    }

    [Theory]
    [InlineData("<p>A <b>b</b> <i>c</i></p>\n<p>D<br/>e</p>", "A b c\nD\ne")]
    [InlineData("<?xml version=\"1.0\"?><body><!-- no --><p>A &amp; b<![CDATA[ <c>]]></p></body>", "A & b <c>")]
    [InlineData("<p></p>", "")]
    [InlineData("a", "a")]
    public void Rich_text_reads_as_its_text(string markup, string text)
    {
        using var document = Open("/Annots [<< /Subtype /Text /RC 41 0 R >>]", file => file.Stream(41, "", markup));

        document.Annotations.Single().Should().BeOfType<PdfNoteAnnotation>().Which.RichText.Should().Be(text);
    }

    [Fact]
    public void Rich_text_of_elements_a_million_deep_ends()
    {
        const int Depth = 1_000_000;
        using var document = Open("/Annots [<< /Subtype /Text /RC 41 0 R >>]", file => file
            .Stream(41, "", string.Concat(string.Concat(Enumerable.Repeat("<b>", Depth)), "a", string.Concat(Enumerable.Repeat("</b>", Depth)))));

        document.Annotations.Single().Should().BeOfType<PdfNoteAnnotation>().Which.RichText.Should().Be("a");
    }

    [Theory]
    [InlineData("/Subtype /Popup /Parent {0} 0 R /Popup {0} 0 R")]
    [InlineData("/Subtype /Text /IRT {0} 0 R")]
    public void A_chain_of_annotations_that_name_one_another_is_followed_once(string entries)
    {
        const int Count = 100_000;
        using var document = Open("/Annots 40 0 R", file =>
        {
            var annotations = new StringBuilder("[");

            for (var i = 0; i < Count; i++)
            {
                _ = annotations.Append(CultureInfo.InvariantCulture, $"{100 + i} 0 R ");
                _ = file.WithObject(100 + i, string.Format(CultureInfo.InvariantCulture, $"<< {entries} >>", 100 + ((i + 1) % Count)));
            }

            _ = file.WithObject(40, annotations.Append(']').ToString());
        });
        var clock = Stopwatch.StartNew();
        using var output = new MemoryStream();

        document.Annotations.Count().Should().Be(Count);
        using (var writer = new Utf8JsonWriter(output))
        {
            document.Annotations.WriteJson(writer);
        }

        output.Position = 0;
        using var parsed = JsonDocument.Parse(output);
        parsed.RootElement.GetProperty("annotations").GetArrayLength().Should().BePositive();
        new PdfValidator(new PdfValidatorOptions { IncludeContentRules = false }).Validate(document).Findings
            .Should().Contain(finding => finding.RuleId == PdfValidationRuleId.AnnotationReplyCycle || finding.RuleId == PdfValidationRuleId.AnnotationPopupParentMismatch);
        clock.Elapsed.Should().BeLessThan(Ample);
    }

    /// <summary>What reads the memory of the whole process, which no other test may allocate in meanwhile.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        [Fact]
        public void A_page_of_a_million_annotations_is_listed_without_keeping_them()
        {
            const int Count = 1_000_000;
            var annotations = new StringBuilder("[", Count * 9);

            for (var i = 0; i < Count; i++)
            {
                _ = annotations.Append("<</F 4>>");
            }

            using var document = Open("/Annots 40 0 R", file => file.WithObject(40, annotations.Append(']').ToString()));
            _ = document.Annotations.OnPage((PdfPageIndex)0).First();
            var before = GC.GetTotalMemory(forceFullCollection: true);
            var count = 0;

            foreach (var annotation in document.Annotations)
            {
                count++;

                if (count == Count / 2)
                {
                    (GC.GetTotalMemory(forceFullCollection: true) - before).Should().BeLessThan(16L << 20, "the annotations given are not kept");
                }
            }

            count.Should().Be(Count);
        }
    }

    private static PdfDocument Open(string page, Action<TestPdfBuilder> more) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of([page], more: more));
}
