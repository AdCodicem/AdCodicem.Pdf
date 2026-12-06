using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Pins pikepdf's answers on the committed originals, so that a slice comparing its output with its input compares
/// against a known baseline: each document's graph isomorphic to itself, the version and extension level it reads on the
/// documents that declare unusual ones, an XMP packet and an object's value.
/// </summary>
/// <remarks>
/// The isomorphism is itself checked against a writer we did not write: qpdf's own full rewrite of each document, whose
/// objects it renumbers, must come back isomorphic — except where qpdf changes the graph, each named with what it
/// changes — and two different documents must not.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class PikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    /// <summary>The documents whose graph qpdf's own rewrite changes, and how: the referee must see it.</summary>
    private static readonly Dictionary<string, string> QpdfChanges = new(StringComparer.Ordinal)
    {
        ["vendor/lu-legilux/antenna-house-legilux-memorial-pades-lta.pdf"] = "trailer/Root/Metadata: keys ['/Filter'] on one side only",
        ["vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf"] = "trailer/Root/Extensions/ADBE/BaseVersion: b'/1.7' against b'/1.4'",
        ["vendor/pikepdf/handwritten-cyclic-toc.pdf"] = "trailer/Root/Pages: keys ['/Count'] on one side only",
    };

    private readonly PikepdfReferee _pikepdf = new(referee);

    public static TheoryData<string> Committed => Theory(Corpus.PathsWhere(document =>
        document.Origin != "remote" && !document.Expect.Encrypted));

    [Theory]
    [MemberData(nameof(Committed))]
    public async Task Every_committed_document_is_isomorphic_to_itself(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var answer = await _pikepdf.AreIsomorphicAsync(file, file);

        answer.IsIsomorphic.Should().BeTrue($"{file} parts from itself at {answer.Difference}");
        answer.ObjectsPaired.Should().BePositive();
    }

    [Theory]
    [MemberData(nameof(Committed))]
    public async Task Qpdfs_own_rewrite_is_isomorphic_to_its_input_where_qpdf_changes_nothing(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var rewritten = output.PathOf($"qpdf-{Path.GetFileName(file)}");
        await _pikepdf.RewriteAsync(file, rewritten);

        var answer = await _pikepdf.AreIsomorphicAsync(file, rewritten);

        if (QpdfChanges.TryGetValue(file, out var change))
        {
            answer.IsIsomorphic.Should().BeFalse($"qpdf changes {file}");
            answer.Difference.Should().EndWith(change);
            return;
        }

        answer.IsIsomorphic.Should().BeTrue($"qpdf's rewrite of {file} parts from it at {answer.Difference}");
    }

    [Fact]
    public async Task Two_different_documents_are_not_isomorphic()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var answer = await _pikepdf.AreIsomorphicAsync("vendor/verapdf/pdfa4-metadata-pass.pdf", "vendor/verapdf/pdf20-version-mismatch.pdf");

        answer.IsIsomorphic.Should().BeFalse();
        answer.Difference.Should().StartWith("trailer/Root");
    }

    [Theory]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "1.4", 3)]
    [InlineData("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf", "1.7", 8)]
    [InlineData("vendor/opf-format-corpus/pdfmaker11-word-pdf17-header-says-18.pdf", "1.8", 0)]
    [InlineData("vendor/verapdf/pdfa4-metadata-pass.pdf", "2.0", 0)]
    [InlineData("vendor/verapdf/pdf20-version-mismatch.pdf", "2.0", 0)]
    [InlineData("vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum-image.pdf", "1.3", 0)]
    public async Task Pikepdf_reads_the_header_version_and_the_extension_level(string file, string version, int extensionLevel)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var description = await _pikepdf.DescribeAsync(file);

        // pikepdf gives the header's version: the iBooks Author file's catalog says /1.4 over a 1.3 header, which
        // mutool and pdfinfo read as 1.4 (MutoolRefereeTests).
        description.Version.Should().Be(version);
        description.ExtensionLevel.Should().Be(extensionLevel);
    }

    [Fact]
    public async Task Pikepdf_reads_the_xmp_packet()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var xmp = (await _pikepdf.DescribeAsync("vendor/verapdf/pdfa4-metadata-pass.pdf")).Xmp;

        xmp["{http://www.aiim.org/pdfa/ns/id/}part"].GetString().Should().Be("4");
        xmp["{http://ns.adobe.com/pdf/1.3/}Producer"].GetString().Should().Be("veraPDF Test Builder 1.0");
        xmp["{http://purl.org/dc/elements/1.1/}creator"].EnumerateArray().Select(value => value.GetString()).Should().Equal("veraPDF Consortium");
    }

    [Fact]
    public async Task Pikepdf_reads_an_objects_value()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var catalog = await _pikepdf.ObjectAsync("vendor/verapdf/pdfa4-metadata-pass.pdf", 1, 0);

        catalog.GetProperty("/Type").GetString().Should().Be("/Catalog");
        catalog.GetProperty("/Pages").GetString().Should().Be("5 0 R");
        catalog.GetProperty("/OutputIntents").ValueKind.Should().Be(JsonValueKind.Array);
    }

    private static TheoryData<string> Theory(IReadOnlyList<string> paths)
    {
        var data = new TheoryData<string>();

        foreach (var path in paths)
        {
            data.Add(path);
        }

        return data;
    }
}
