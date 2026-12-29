using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every corpus document the library rewrites to pikepdf, running in a container, in both cross-reference formats — a
/// classic table without object streams, a cross-reference stream with them —: qpdf reads each output with no more to repair
/// than in the original, and finds the two outputs' graphs isomorphic to each other and, where it reads the original sound,
/// to the original's (M03, slice 4) — and, rewritten in 2.0, to the original's but for the metadata 2.0 output rewrites
/// (#669).
/// </summary>
/// <remarks>
/// qpdf serves the graph it recovers, and recovers a damaged file in its own way — a stream whose <c>/Length</c> lies taken
/// at another length than the library's reader takes it —, so an original qpdf had to repair is held to its rewrites only
/// through the warnings: the two rewrites, which only the library's reading made, are held to each other, the same graph
/// whatever section locates it.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class PikepdfRoundTripTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private static readonly PdfSaveOptions Table = new()
    {
        Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures,
        CrossReference = PdfCrossReferenceFormat.Table,
        ObjectStreams = PdfObjectStreamMode.Never,
    };

    private static readonly PdfSaveOptions Streams = new()
    {
        Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures,
        CrossReference = PdfCrossReferenceFormat.Stream,
        ObjectStreams = PdfObjectStreamMode.Generate,
    };

    private readonly PikepdfReferee _pikepdf = new(referee);

    public static TheoryData<string> RewritableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.CatalogRecoverable)];

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public async Task The_rewritten_graph_is_the_original_graph(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(The_rewritten_graph_is_the_original_graph)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var unreadable = await _pikepdf.CannotReadAsync(file);
        Assert.SkipWhen(unreadable is not null, $"pikepdf cannot read {file}: {unreadable}");

        var (table, tableDropped, metadata) = Rewrite(file, Table, "table");
        var (streams, streamsDropped, _) = Rewrite(file, Streams, "streams");

        // The metadata a save carried into XMP, or brought in step, is the metadata tests' to hold (Pdf20MetadataRefereeTests).
        var withTable = await _pikepdf.AreIsomorphicAsync(file, table, metadata);
        var withStreams = await _pikepdf.AreIsomorphicAsync(file, streams, metadata);
        var between = await _pikepdf.AreIsomorphicAsync(table, streams);

        withTable.SecondWarnings.Count.Should().BeLessThanOrEqualTo(withTable.FirstWarnings.Count, $"qpdf repairs no more in {file} rewritten with a table:\n{string.Join('\n', withTable.SecondWarnings)}");
        withStreams.SecondWarnings.Count.Should().BeLessThanOrEqualTo(withStreams.FirstWarnings.Count, $"qpdf repairs no more in {file} rewritten with streams:\n{string.Join('\n', withStreams.SecondWarnings)}");
        Same(between, tableDropped != streamsDropped).Should().BeTrue($"{file} rewritten with a table and with streams is the same graph: {between.Difference}");

        if (withTable.FirstWarnings.Count == 0)
        {
            Same(withTable, tableDropped).Should().BeTrue($"{file} rewritten with a table is the original's graph: {withTable.Difference}");
            Same(withStreams, streamsDropped).Should().BeTrue($"{file} rewritten with streams is the original's graph: {withStreams.Difference}");
        }
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public async Task The_graph_rewritten_in_pdf_2_0_is_the_original_graph(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(The_graph_rewritten_in_pdf_2_0_is_the_original_graph)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var unreadable = await _pikepdf.CannotReadAsync(file);
        Assert.SkipWhen(unreadable is not null, $"pikepdf cannot read {file}: {unreadable}");

        // The trailer's /Info and the catalog's /Metadata are what 2.0 output rewrites, which the metadata tests hold
        // (Pdf20MetadataRefereeTests); the rest of the graph is the original's.
        var (written, dropped, _) = Rewrite(file, Table with { Version = PdfOutputVersion.Pdf20 }, "pdf20");
        var isomorphism = await _pikepdf.AreIsomorphicAsync(file, written, withoutMetadata: true);

        isomorphism.SecondWarnings.Count.Should().BeLessThanOrEqualTo(isomorphism.FirstWarnings.Count, $"qpdf repairs no more in {file} rewritten in 2.0:\n{string.Join('\n', isomorphism.SecondWarnings)}");

        if (isomorphism.FirstWarnings.Count == 0)
        {
            Same(isomorphism, dropped).Should().BeTrue($"{file} rewritten in 2.0 is the original's graph but for its metadata: {isomorphism.Difference}");
        }
    }

    /// <summary>
    /// Whether two graphs are the same, but for a catalog <c>/Version</c> one save removed as lower than the header it wrote
    /// (#240): a cross-reference stream raises the version to 1.5, which a catalog's 1.4 then falls below.
    /// </summary>
    private static bool Same(PikepdfIsomorphism isomorphism, bool versionDropped) =>
        isomorphism.IsIsomorphic || (versionDropped && isomorphism.Difference == "trailer/Root: keys ['/Version'] on one side only");

    private (string Written, bool VersionDropped, bool MetadataRewritten) Rewrite(string file, PdfSaveOptions options, string format)
    {
        var entry = Corpus.Get(file);
        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
        var written = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"{format}-{file.Replace('/', '_')}"));
        var result = document.Save(written, options, cancellationToken: TestContext.Current.CancellationToken);
        return (
            written,
            result.Diagnostics.Contains(Diagnostics.PdfDiagnosticCode.WriteCatalogVersionDropped),
            result.Diagnostics.Any(diagnostic => diagnostic.Code.Value is Diagnostics.PdfDiagnosticCodes.WriteMetadataMovedToXmp or Diagnostics.PdfDiagnosticCodes.WriteMetadataSynchronized or Diagnostics.PdfDiagnosticCodes.WriteMetadataConflict));
    }
}
