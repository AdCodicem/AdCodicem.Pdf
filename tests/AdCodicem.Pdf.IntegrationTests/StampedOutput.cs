using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Writes corpus documents with a line of text stamped on every page, for the referees to read beside the original.</summary>
internal static class StampedOutput
{
    /// <summary>The line stamped.</summary>
    public const string Said = "MARKED 42";

    /// <summary>
    /// The committed documents every page of which can be stamped. Damaged files none or a part of whose pages is an object, and
    /// encrypted ones, are the unit suite's (<c>CorpusStampTests</c>).
    /// </summary>
    public static TheoryData<string> Documents =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable && !document.Expect.PagesLost)];

    /// <summary>The documents of <see cref="Documents"/> the manifest says have text.</summary>
    public static TheoryData<string> DocumentsWithText =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable && !document.Expect.PagesLost && document.Expect.HasExtractableText == true)];

    /// <summary>Stamps every page of <paramref name="file"/> and saves it under a name that starts with <paramref name="prefix"/>.</summary>
    /// <returns>
    /// The path written, and the pages whose content the save could not read whole: a viewer may stop at the damage there, and
    /// show nothing of what follows it, the page's own content or the mark.
    /// </returns>
    public static (string Path, HashSet<int> Unverified) Write(RefereeOutput output, string file, string prefix, PdfSaveMode mode)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file));

        try
        {
            new PdfStamper().Stamp(document, PdfStamp.CreateBuilder().Line(Said).Build());
        }
        catch (InvalidOperationException refused) when (refused.Message.Contains("no page object of its own", StringComparison.Ordinal))
        {
            Assert.Skip($"{entry.Name}: {refused.Message}");
        }

        var path = output.PathOf($"{prefix}-{file.Replace('/', '_')}");
        var result = document.Save(path, new PdfSaveOptions { Mode = mode, AllowInvalidatingSignatures = true });
        return (path, [.. result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ContentUnverified).Select(entry => entry.PageIndex!.Value.Value)]);
    }

    /// <summary>
    /// Holds each page's words after the stamp to its words before it and the stamp's, whatever their order; on a page of
    /// <paramref name="unverified"/>, to its words before it, with the stamp or without.
    /// </summary>
    public static void ShouldSayTheirWordsAndTheStamp(string file, IReadOnlyList<string[]> before, IReadOnlyList<string[]> after, HashSet<int> unverified)
    {
        after.Count.Should().Be(before.Count, $"{file} keeps its pages");

        for (var page = 0; page < before.Count; page++)
        {
            string[] expected = [.. before[page], .. Said.Split(' ')];
            var said = after[page].Order(StringComparer.Ordinal).ToArray();

            if (unverified.Contains(page) && said.SequenceEqual(before[page].Order(StringComparer.Ordinal)))
            {
                TestContext.Current.SendDiagnosticMessage($"{file}: page {page} stops before the stamp");
                continue;
            }

            said.Should().Equal(expected.Order(StringComparer.Ordinal), $"page {page} of {file} says what it said, and the stamp");
        }
    }
}
