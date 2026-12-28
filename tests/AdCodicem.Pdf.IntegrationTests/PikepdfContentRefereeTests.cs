using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M08's third slice: what <see cref="PdfContentWriter"/> writes, pikepdf's content parser — qpdf's tokenizer — reads as the
/// operations that were asked for, with their operands, on a page and in a form.
/// </summary>
/// <remarks>That what is refused is refused, and that the library's own reader agrees, is the unit tests' to hold.</remarks>
[Collection(PythonRefereeCollection.Name)]
public class PikepdfContentRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const int Scripts = 150;

    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task Every_generated_content_stream_reads_as_it_was_written()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var scripts = Enumerable.Range(1, Scripts).Select(seed => ContentScript.Run(seed, seed * 2)).ToList();
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Count {Scripts} /MediaBox [0 0 612 792] /Resources << >> /Kids [{string.Join(' ', Enumerable.Range(0, Scripts).Select(i => $"{3 + (2 * i)} 0 R"))}] >>");

        for (var i = 0; i < Scripts; i++)
        {
            builder.WithObject(3 + (2 * i), $"<< /Type /Page /Parent 2 0 R /Contents {4 + (2 * i)} 0 R >>").Stream(4 + (2 * i), string.Empty, scripts[i].Content.ToArray());
        }

        var path = output.PathOf("generated-content.pdf");
        await File.WriteAllBytesAsync(path, builder.BuildClassic(1), token);

        var pages = (await _pikepdf.ContentAsync([path])).Should().ContainSingle().Which;

        pages.Should().HaveCount(Scripts);

        for (var i = 0; i < Scripts; i++)
        {
            pages![i].Refused.Should().BeNull();
            pages[i].Balance.Take(5).Should().OnlyContain(count => count == 0, "a content finished leaves nothing open");

            if (pages[i].Digest != ContentLines.Digest([.. scripts[i].Operations]))
            {
                var (lines, _) = await _pikepdf.ContentLinesAsync(path, i);
                lines.Should().Equal(scripts[i].Operations, string.Create(CultureInfo.InvariantCulture, $"script {i + 1} reads as it was written"));
            }
        }
    }
}
