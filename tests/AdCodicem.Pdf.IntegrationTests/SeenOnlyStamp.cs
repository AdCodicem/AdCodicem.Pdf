using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Documents of the corpus with a "COPIE" stamp seen on paper or on the screen alone.</summary>
internal static class SeenOnlyStamp
{
    /// <summary>Stamps the first page of <paramref name="file"/>, and gives where it is written.</summary>
    /// <param name="output">Where it is written.</param>
    /// <param name="file">The document.</param>
    /// <param name="visibility">Where the stamp is seen.</param>
    /// <param name="isAnnotation">Whether it is expected as an annotation, and not in a layer.</param>
    /// <param name="stamper">What stamps it; null for one with the default options.</param>
    public static string Write(RefereeOutput output, string file, PdfVisibility visibility, bool isAnnotation, PdfStamper? stamper = null)
    {
        var path = output.PathOf($"seen-only-{visibility}-{Path.GetFileName(file)}");
        using var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var (annotations, layers) = (document.Annotations.Count(), document.Layers.Count);

        (stamper ?? new PdfStamper()).Stamp(document, PdfStamp.CreateBuilder().Line("COPIE").OnPages(0).Build() with { Visibility = visibility });

        document.Annotations.Count().Should().Be(annotations + (isAnnotation ? 1 : 0), file);
        document.Layers.Count.Should().Be(layers + (isAnnotation ? 0 : 1), file);
        document.Save(path, cancellationToken: TestContext.Current.CancellationToken);
        return path;
    }
}
