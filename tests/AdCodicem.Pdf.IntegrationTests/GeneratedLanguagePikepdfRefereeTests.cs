using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The language a generated document says it is in, held to pikepdf.</summary>
[Collection(PythonRefereeCollection.Name)]
public class GeneratedLanguagePikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task The_catalog_gives_the_language_of_a_generated_document()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf("generated-language.pdf");
        await File.WriteAllBytesAsync(path, GeneratedTextRefereeTests.GenerateForm(new PdfGenerationOptions { Language = (PdfLanguage)"fr-FR" }), TestContext.Current.CancellationToken);
        using var ours = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken);
        var root = ours.Trailer[PdfName.Root].Should().BeOfType<PdfReference>().Subject.Id;

        var catalog = await new PikepdfReferee(referee).ObjectAsync(path, root.Number, root.Generation);

        catalog.GetProperty("/Lang").GetString().Should().EndWith("fr-FR");
    }
}
