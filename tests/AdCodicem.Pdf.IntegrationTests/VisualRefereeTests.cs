using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The visual referee itself: it approves pages, lets the same ones through, and tells what a reader would miss from them, down to a letter;
/// over directories of its own, since what the repository approves is <see cref="VisualReferenceTests"/>'s.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public sealed class VisualRefereeTests(PythonRefereeContainer referee, RefereeOutput output) : IDisposable
{
    /// <summary>The corpus's renderings of one report, of several pages, shown beside ours.</summary>
    private const string Chromium = "documents/report/chromium-report-fr.pdf";
    private const string LibreOffice = "documents/report/libreoffice-report-fr.pdf";

    private const string Changed = "Soit 𝔸 un ensemble";

    private static readonly VisualNames All = new("all");
    private static readonly VisualNames None = new((string?)null);

    private readonly string _root = Directory.CreateTempSubdirectory("adcodicem-visual-").FullName;

    private string References => Path.Combine(_root, "references");

    private string Reports => Path.Combine(_root, "reports");

    [Fact]
    public async Task A_page_matches_what_was_approved_of_it_until_a_line_moves_or_a_word_a_letter_or_a_page_goes()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var sample = Sample();
        string[] names = ["same", "moved", "nudged", "last-word", "word", "letter", "line", "size"];

        (await Referee(approving: All).CompareAsync([.. names.Select(name => new VisualDocument(name, sample))], token)).Should().BeEmpty();
        var approved = names.ToDictionary(name => name, name => File.ReadAllBytes(Path.Combine(References, name, "page-001.png")));

        // What was approved is reported too: whoever reviews it has nothing else to look at.
        Images(Reports).Should().Equal(names.Order(StringComparer.Ordinal).Select(name => $"{name}/page-001.png"));

        var faults = await Referee().CompareAsync(
            [
                new("same", sample),
                new("moved", Sample(static (line, y) => line == Changed ? (line, y - 15) : (line, y))),
                new("nudged", Sample(static (line, y) => line == Changed ? (line, y - 0.5) : (line, y))),
                new("last-word", Sample(static (line, y) => (line == Changed ? "Soit 𝔸 un" : line, y))),
                new("word", Sample(static (line, y) => (line == Changed ? "Soit 𝔸 ensemble" : line, y))),
                new("letter", Sample(static (line, y) => (line == Changed ? "Soit 𝔸 un ensembl" : line, y))),
                new("line", Sample(static (line, y) => (line == Changed ? " " : line, y))),
                new("size", Blank(PdfPageSize.A5)),
            ],
            token);

        faults.Should().SatisfyRespectively(
            [
                .. names[1..^1].Select<string, Action<string>>(name => fault => fault.Should().StartWith($"{name}, page 1: ").And.Contain("differ")),
                fault => fault.Should().Be("size, page 1: 875 by 1241 pixels, where the reference is 1241 by 1754"),
            ]);

        // A page that matches leaves no report, not even the one its approval had, and no reference is written that nobody asked for.
        Images(Reports).Should().Equal(names[1..].Order(StringComparer.Ordinal).Select(name => $"{name}/page-001.png"));
        names.Should().OnlyContain(name => File.ReadAllBytes(Path.Combine(References, name, "page-001.png")).SequenceEqual(approved[name]));
    }

    /// <summary>What is on each page before, and after: marks within whole pixels, 0.48 points each at 150 dpi, on a page of 1,000 by 1,000.</summary>
    [Fact]
    public async Task A_page_matches_up_to_the_regression_threshold_and_no_further()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        (string Name, string Before, string After, string? Fault)[] pages =
        [
            ("three-together", Marks(3, apart: 1), string.Empty, null),
            ("four-together", Marks(4, apart: 1), string.Empty, "4 pixels that touch one another differ"),
            ("a-hundred", Marks(100, apart: 3), string.Empty, null),
            ("one-more", Marks(101, apart: 3), string.Empty, "0.0101% of its pixels differ"),
            ("pale", "0.98 g 48.04 48.04 95.92 95.92 re f", string.Empty, "4.0000% of its pixels differ"),
            ("paler-still", "0.9935 g 48.04 48.04 95.92 95.92 re f", string.Empty, null),
            ("nearly-black", "0 g 48.04 48.04 95.92 95.92 re f", "0 0 0.1 rg 48.04 48.04 95.92 95.92 re f", "4.0000% of its pixels differ"),

            // Names that begin as the files of another do, and more documents than one command draws.
            ("page", string.Empty, string.Empty, null),
            ("page-page", string.Empty, string.Empty, null),
            ("page-page-1", string.Empty, string.Empty, null),
            ("last", "0 g 48.04 48.04 95.92 95.92 re f", string.Empty, "4.0000% of its pixels differ"),
        ];

        await Referee(approving: All).CompareAsync([.. pages.Select(page => new VisualDocument(page.Name, Drawn(page.Before)))], token);
        Images(References).Should().BeEquivalentTo(pages.Select(page => $"{page.Name}/page-001.png"));

        var faults = await Referee().CompareAsync([.. pages.Select(page => new VisualDocument(page.Name, Drawn(page.After)))], token);

        faults.Should().Equal(pages.Where(page => page.Fault is not null).Select(page => $"{page.Name}, page 1: {page.Fault}"));
    }

    [Fact]
    public async Task Each_page_has_its_reference_and_a_report_shows_the_other_renderings_beside_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var report = new VisualDocument("report", await File.ReadAllBytesAsync(Corpus.PathOf(Chromium), token)) { Chromium = Chromium, LibreOffice = LibreOffice };
        var shorter = new VisualDocument("report", Sample());
        int pages;

        using (var document = new PdfReader().Open(Corpus.PathOf(Chromium), cancellationToken: token))
        {
            pages = document.Pages.Count;
        }

        pages.Should().BeGreaterThan(1);
        (await Referee().CompareAsync([report], token)).Should().Equal(Enumerable.Range(1, pages).Select(page => $"report, page {page}: no reference is approved for it"));
        Directory.Exists(References).Should().BeFalse();

        await Referee(approving: new VisualNames("other, report")).CompareAsync([report], token);
        Images(References).Should().HaveCount(pages);

        // Reported though it matches, where it is asked for.
        (await Referee(reported: new VisualNames("report")).CompareAsync([report], token)).Should().BeEmpty();
        Images(Reports).Should().HaveCount(pages);
        var (width, height) = SizeOf(Path.Combine(Reports, "report", "page-001.png"));
        width.Should().BeGreaterThan(5 * 1241);
        height.Should().BeGreaterThan(1754);

        (await Referee().CompareAsync([shorter], token)).Skip(1).Should()
            .Equal(Enumerable.Range(2, pages - 1).Select(page => $"report, page {page}: approved, and the document has no such page"));
        Images(Reports).Should().HaveCount(pages);

        // Approved again, it keeps the pages it has.
        await Referee(approving: All).CompareAsync([shorter], token);
        Images(References).Should().Equal("report/page-001.png");
    }

    [Fact]
    public async Task A_name_that_is_no_plain_directory_is_refused()
    {
        foreach (var name in (string[])["", "..", "a/b", "A", "a b", "-a", "a\n"])
        {
            await Referee().Awaiting(visual => visual.CompareAsync([new(name, default)], TestContext.Current.CancellationToken)).Should().ThrowAsync<ArgumentException>();
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("1", false)]
    [InlineData("invoice-b", false)]
    [InlineData("letter, invoice", true)]
    [InlineData("all", true)]
    public void A_variable_names_documents_or_all_of_them(string? variable, bool included) => new VisualNames(variable).Include("invoice").Should().Be(included);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static byte[] Sample(Func<string, double, (string Line, double Y)>? changed = null) => GeneratedSample.Generate(PdfGenerationOptions.Default, changed: changed).File;

    private static byte[] Blank(PdfPageSize size)
    {
        using var file = new MemoryStream();
        var document = new PdfGenerator().Begin(file);
        document.AddPage(size);
        document.Finish();
        return file.ToArray();
    }

    /// <summary>Gives the operators of so many black pixels, one every <paramref name="apart"/> from left to right, in rows as far from one another.</summary>
    private static string Marks(int count, int apart) =>
        string.Join('\n', Enumerable.Range(0, count).Select(mark =>
            string.Create(CultureInfo.InvariantCulture, $"{0.04 + (0.48 * (100 + (mark % 50 * apart))):0.##} {0.04 + (0.48 * (100 + (mark / 50 * apart))):0.##} 0.4 0.4 re f")));

    /// <summary>Writes a page of 480 by 480 points with these operators, and no cross-reference table, which MuPDF makes again.</summary>
    private static byte[] Drawn(string operators) => Encoding.ASCII.GetBytes(
        $"""
        %PDF-1.7
        1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj
        2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 >> endobj
        3 0 obj << /Type /Page /Parent 2 0 R /MediaBox [0 0 480 480] /Contents 4 0 R >> endobj
        4 0 obj << /Length {operators.Length.ToString(CultureInfo.InvariantCulture)} >> stream
        {operators}
        endstream endobj
        trailer << /Root 1 0 R >>
        """);

    private static List<string> Images(string root) =>
        [.. Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(root, path).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    /// <summary>Gives the size a PNG declares, which its first chunk begins with.</summary>
    private static (int Width, int Height) SizeOf(string path)
    {
        var header = File.ReadAllBytes(path).AsSpan(16, 8);
        return (BinaryPrimitives.ReadInt32BigEndian(header), BinaryPrimitives.ReadInt32BigEndian(header[4..]));
    }

    private VisualReferee Referee(VisualNames? approving = null, VisualNames? reported = null) =>
        new(referee, output, References, Reports, approving ?? None, reported ?? None);
}
