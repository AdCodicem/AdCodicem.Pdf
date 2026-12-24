using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The volume the corpus's committed portfolio unpacks into, which the referees read.</summary>
internal static class UnpackedVolume
{
    private const string File = "documents/contract/qpdf-portfolio-fr-folders.pdf";

    /// <summary>The portfolio's path.</summary>
    public static string Portfolio => Corpus.PathOf(File);

    /// <summary>Writes the volume as <paramref name="name"/>, unpacked under <paramref name="options"/>, and gives its path and the pages it has.</summary>
    public static (string Path, int Pages) Write(RefereeOutput output, string name, PdfUnpackOptions? options = null)
    {
        using var document = new PdfReader(CorpusOptions.For(Corpus.Get(File))).Open(Portfolio, cancellationToken: TestContext.Current.CancellationToken);
        var unpacker = new PdfUnpacker(options);
        using var plan = unpacker.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var path = output.PathOf(name);
        using var file = System.IO.File.Create(path);
        unpacker.Write(plan, file, cancellationToken: TestContext.Current.CancellationToken);
        return (path, plan.PageCount);
    }
}
