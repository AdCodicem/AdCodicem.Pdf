using System.Text.Json;
using AdCodicem.Pdf.Documents;
using AwesomeAssertions.Execution;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Committed documents stamped on every page, put to PyMuPDF (M09, slices 1 and 2): MuPDF, which shares nothing with poppler, finds
/// the words each page had and the stamp's, finds the stamps where they were asked for, and paints them upright.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class PyMuPdfStampRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string> DocumentsWithText => StampedOutput.DocumentsWithText;

    [Theory]
    [MemberData(nameof(DocumentsWithText))]
    public async Task A_stamped_page_says_its_words_and_the_stamp(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // An update, whose pages' objects are the only ones replaced, where poppler is given a rewrite.
        var (path, unverified) = StampedOutput.Write(output, file, "stamp-pymupdf", PdfSaveMode.Incremental);

        var words = JsonSerializer.Deserialize<string[][][]>(await PyMuPdfReferee.AskAsync(referee, file, ["words", referee.Map(file)], ["words", referee.Map(file), referee.Map(path)]))!;
        StampedOutput.ShouldSayTheirWordsAndTheStamp(file, words[0], words[1], unverified);
    }

    public static TheoryData<string> DocumentsHardToPlaceOn => StampedOutput.DocumentsHardToPlaceOn;

    [Theory]
    [MemberData(nameof(DocumentsHardToPlaceOn))]
    public async Task Stamps_stand_upright_in_the_corners_of_the_page_as_it_is_shown(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Stamps_stand_upright_in_the_corners_of_the_page_as_it_is_shown)), $"{file}: {entry.Expect.Unsupported}");
        var (path, unverified, under) = StampedOutput.WritePlaced(output, file);
        var stdout = await PyMuPdfReferee.AskAsync(referee, file, ["marks", referee.Map(file), .. StampedOutput.Corners], ["marks", referee.Map(path), .. StampedOutput.Corners]);
        var pages = JsonSerializer.Deserialize<Page[]>(stdout, JsonSerializerOptions.Web)!;
        using var _ = new AssertionScope();

        for (var i = 0; i < pages.Length; i++)
        {
            var (size, words, magenta) = pages[i];
            var because = $"page {i} of {file}, {size[0]} by {size[1]} points as shown";

            if (unverified.Contains(i) && words.Count == 0)
            {
                TestContext.Current.SendDiagnosticMessage($"{file}: page {i} stops before the stamps");
                continue;
            }

            // A line of 12 points stands in the middle of 14.4.
            const double Middle = 24 + (14.4 / 2);

            foreach (var word in StampedOutput.Corners)
            {
                if (!words.TryGetValue(word, out var mark))
                {
                    words.Should().ContainKey(word, because);
                    continue;
                }

                mark.Level.Should().BeTrue($"{word} reads from left to right on {because}");
                (word[3] == 'L' ? mark.Box[0] : size[0] - mark.Box[2]).Should().BeApproximately(24, 0.5, $"{word} is that far from the side of {because}");
                var middle = (mark.Box[1] + mark.Box[3]) / 2;
                (word[2] == 'T' ? middle : size[1] - middle).Should().BeApproximately(Middle, 0.5, $"{word} is that far from the edge of {because}");
            }

            if (under.Contains(i) && magenta is null)
            {
                TestContext.Current.SendDiagnosticMessage($"{file}: the content of page {i} hides the square put under it");
                continue;
            }

            // The lower left quarter of the square in the middle, y going down.
            double[] quarter = [(size[0] / 2) - 20, size[1] / 2, size[0] / 2, (size[1] / 2) + 20];
            magenta.Should().NotBeNull(because).And.HaveCount(4);
            magenta?.Zip(quarter).Should().OnlyContain(side => Math.Abs(side.First - side.Second) <= 0.75, $"the square is upright in the middle of {because}");
        }
    }

    public static TheoryData<string> DamagedDocuments => StampedOutput.DamagedDocuments;

    [Theory]
    [MemberData(nameof(DamagedDocuments))]
    public async Task MuPDF_and_PDFium_show_a_mark_on_the_pages_whose_content_is_damaged(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (path, under) = StampedOutput.WriteSquared(output, file, "stamp-damaged-python");

        foreach (var script in new[] { "pymupdf_referee.py", "pdfium_referee.py" })
        {
            var (exitCode, stdout, stderr) = await referee.RunScriptAsync(script, ["painted", referee.Map(path), .. under.Select(page => $"{page}")]);
            exitCode.Should().Be(0, $"{script} draws {file} stamped: {stderr}");
            JsonSerializer.Deserialize<double[]>(stdout).Should().HaveCount(under.Length).And
                .OnlyContain(share => share >= StampedOutput.ShownAtLeast, $"{script} shows the mark on pages {string.Join(", ", under)} of {file}");
        }
    }

    /// <summary>What <c>pymupdf_referee.py marks</c> says of a page.</summary>
    private sealed record Page(double[] Size, Dictionary<string, Mark> Words, double[]? Magenta);

    private sealed record Mark(double[] Box, bool Level);
}
