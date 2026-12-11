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
/// changes —; and small files built here hold each of its checks to a difference it must see — an object shared or
/// copied, direct or indirect, stream data — and to a damaged copy it reads as the same graph, with qpdf's repair in
/// the answer.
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

    /// <summary>The documents qpdf rebuilds the table of and then writes a trailer without <c>/Size</c> for: its output
    /// is the same graph, which the warnings say it had to repair again.</summary>
    private static readonly HashSet<string> QpdfWritesWithoutSize = new(StringComparer.Ordinal)
    {
        "documents/damaged/invoice-no-xref.pdf",
        "documents/damaged/invoice-truncated-tail.pdf",
        "documents/damaged/libreoffice-invoice-fr-no-xref.pdf",
    };

    /// <summary>The documents pikepdf cannot open at all, and why: qpdf's repair supplies no catalog or page tree for
    /// them, which the reader still recovers. They are named, so that another is a regression of the referee to look at.</summary>
    private static readonly Dictionary<string, string> Unreadable = new(StringComparer.Ordinal)
    {
        ["documents/damaged/finereader8-frb-sr0115-examiner-guidance-truncated-tail.pdf"] = "the page tree's root went with the tail",
        ["documents/damaged/qpdf-objstm-report-no-xref.pdf"] = "its trailer went with its cross-reference stream, and qpdf's scan finds none",
        ["documents/damaged/reportlab-subscription-form-truncated-tail.pdf"] = "the page tree's root went with the tail",
        ["documents/damaged/pdfmaker707-word-va-esig-developer-guide-zeroed-block.pdf"] = "the page tree's nodes went with the zeroed block",
    };

    private readonly PikepdfReferee _pikepdf = new(referee);

    public static TheoryData<string> Committed => Theory(Corpus.PathsWhere(document =>
        document.Origin != "remote" && !document.Expect.Encrypted));

    [Theory]
    [MemberData(nameof(Committed))]
    public async Task Every_committed_document_is_isomorphic_to_itself(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        if (await IsUnreadableAsync(file))
        {
            return;
        }

        var answer = await _pikepdf.AreIsomorphicAsync(file, file);

        answer.IsIsomorphic.Should().BeTrue($"{file} parts from itself at {answer.Difference}");
        answer.ObjectsPaired.Should().BePositive();
        answer.SecondWarnings.Should().Equal(answer.FirstWarnings);
    }

    [Theory]
    [MemberData(nameof(Committed))]
    public async Task Qpdfs_own_rewrite_is_isomorphic_to_its_input_where_qpdf_changes_nothing(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        if (await IsUnreadableAsync(file))
        {
            return;
        }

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

        if (QpdfWritesWithoutSize.Contains(file))
        {
            answer.SecondWarnings.Should().Contain(warning => warning.Contains("trailer dictionary lacks /Size key", StringComparison.Ordinal));
            return;
        }

        answer.SecondWarnings.Should().BeEmpty("qpdf's own output needs no repair");
    }

    /// <summary>Whether the document is one pikepdf cannot open, holding the referee to the refusal named for it.</summary>
    private async Task<bool> IsUnreadableAsync(string file)
    {
        if (!Unreadable.TryGetValue(file, out var reason))
        {
            return false;
        }

        (await _pikepdf.CannotReadAsync(file)).Should().NotBeNull($"pikepdf cannot open {file}: {reason}");
        return true;
    }

    [Fact]
    public async Task Two_different_documents_are_not_isomorphic()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var answer = await _pikepdf.AreIsomorphicAsync("vendor/verapdf/pdfa4-metadata-pass.pdf", "vendor/verapdf/pdf20-version-mismatch.pdf");

        answer.IsIsomorphic.Should().BeFalse();
        answer.Difference.Should().StartWith("trailer/Root");
    }

    [Fact]
    public async Task A_copy_whose_offsets_are_wrong_is_isomorphic_but_reported_repaired()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var sound = Write("sound.pdf", TwoPages(sharedResources: true).BuildClassic(1));
        var shifted = Write("shifted-offsets.pdf", TwoPages(sharedResources: true).BuildClassic(1, offsetError: 3));

        var answer = await _pikepdf.AreIsomorphicAsync(sound, shifted);

        // qpdf rebuilds the table and serves the same graph: only the warnings tell the damage.
        answer.IsIsomorphic.Should().BeTrue();
        answer.FirstWarnings.Should().BeEmpty();
        answer.SecondWarnings.Should().Contain(warning => warning.Contains("reconstruct cross-reference table", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_object_shared_is_not_two_copies_of_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var shared = Write("shared.pdf", TwoPages(sharedResources: true).BuildClassic(1));
        var copies = Write("copies.pdf", TwoPages(sharedResources: false).BuildClassic(1));

        var answer = await _pikepdf.AreIsomorphicAsync(shared, copies);

        answer.IsIsomorphic.Should().BeFalse();
        answer.Difference.Should().Contain("pairs with");
    }

    [Fact]
    public async Task An_object_written_direct_is_not_the_same_object_written_indirect()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var indirect = Write("indirect.pdf", OnePage("/Resources 4 0 R", "BT ET").WithObject(4, "<< /ProcSet [/PDF] >>").BuildClassic(1));
        var direct = Write("direct.pdf", OnePage("/Resources << /ProcSet [/PDF] >>", "BT ET").BuildClassic(1));

        var answer = await _pikepdf.AreIsomorphicAsync(indirect, direct);

        answer.IsIsomorphic.Should().BeFalse();
        answer.Difference.Should().EndWith("/Resources: direct on one side, indirect on the other");
    }

    [Fact]
    public async Task Streams_whose_data_differ_are_not_the_same_stream()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var first = Write("data-first.pdf", OnePage("/Resources << >>", "BT ET").BuildClassic(1));
        var second = Write("data-second.pdf", OnePage("/Resources << >>", "BT  ET").BuildClassic(1));

        var answer = await _pikepdf.AreIsomorphicAsync(first, second);

        answer.IsIsomorphic.Should().BeFalse();
        answer.Difference.Should().EndWith("/Contents: stream data differ");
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

    /// <summary>Two pages whose resources are one object both name, or one copy each.</summary>
    private static TestPdfBuilder TwoPages(bool sharedResources) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 2 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources 4 0 R >>")
        .WithObject(4, "<< /ProcSet [/PDF] >>")
        .WithObject(5, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources {(sharedResources ? 4 : 6)} 0 R >>")
        .WithObject(6, "<< /ProcSet [/PDF] >>");

    /// <summary>One page with the given resources entry and content.</summary>
    private static TestPdfBuilder OnePage(string resources, string content) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] {resources} /Contents 5 0 R >>")
        .Stream(5, string.Empty, content);

    private string Write(string name, byte[] bytes)
    {
        var path = output.PathOf(name);
        File.WriteAllBytes(path, bytes);
        return path;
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
