using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What a generated document says of itself, held to pikepdf's reader of XMP, and the file to qpdf under it (ADR 40).</summary>
[Collection(PythonRefereeCollection.Name)]
public class GeneratedMetadataPikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    [Theory]
    [InlineData(PdfOutputVersion.Pdf17, "1.7")]
    [InlineData(PdfOutputVersion.Pdf20, "2.0")]
    public async Task Pikepdf_reads_in_xmp_what_a_generated_document_says_of_itself(PdfOutputVersion version, string written)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf($"generated-metadata-{written}.pdf");
        var options = new PdfGenerationOptions
        {
            Version = version,
            Information = new PdfDocumentInformation
            {
                Title = "Été & <co>",
                Author = "A; B",
                Keywords = "due, owed",
                CreationDate = new DateTimeOffset(2026, 12, 29, 8, 30, 0, TimeSpan.FromHours(1)),
            },
        };
        await File.WriteAllBytesAsync(path, GeneratedTextRefereeTests.GenerateForm(options), TestContext.Current.CancellationToken);

        var description = await new PikepdfReferee(referee).DescribeAsync(path);

        description.Version.Should().Be(written);
        description.Warnings.Should().BeEmpty();
        description.Xmp.Should().HaveCount(4);
        description.Xmp[$"{{{XmpPropertyInfo.DublinCore}}}title"].GetString().Should().Be("Été & <co>");
        description.Xmp[$"{{{XmpPropertyInfo.DublinCore}}}creator"].EnumerateArray().Select(item => item.GetString()).Should().Equal("A; B");
        description.Xmp[$"{{{XmpPropertyInfo.AdobePdf}}}Keywords"].GetString().Should().Be("due, owed");
        description.Xmp[$"{{{XmpPropertyInfo.XmpBasic}}}CreateDate"].GetString().Should().Be("2026-12-29T08:30:00+01:00");
    }
}
