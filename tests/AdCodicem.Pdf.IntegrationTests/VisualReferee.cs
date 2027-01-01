using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Holds the pages of documents to the images approved for them, <c>&lt;references&gt;/&lt;document&gt;/page-NNN.png</c>: MuPDF draws them at 150 dpi in
/// the Python referee's container, and <c>pymupdf_referee.py</c> compares them there under the regression threshold it states.
/// </summary>
/// <remarks>
/// A page that does not match, and every page of a document <paramref name="reported"/> names, leaves
/// <c>&lt;reports&gt;/&lt;document&gt;/page-NNN.png</c>: our page, the one approved, where they differ, and Chromium's and LibreOffice's renderings of the
/// same source. References are written for the documents <paramref name="approving"/> names and for no other; <c>tests/visual/APPROVALS.md</c> says how.
/// </remarks>
/// <param name="referee">The container.</param>
/// <param name="output">Where the container reads and writes.</param>
/// <param name="references">The directory of the references.</param>
/// <param name="reports">The directory of the reports.</param>
/// <param name="approving">The documents whose references are written from what is drawn.</param>
/// <param name="reported">The documents reported whether or not they match.</param>
internal sealed partial class VisualReferee(
    PythonRefereeContainer referee, RefereeOutput output, string references, string reports, VisualNames approving, VisualNames reported)
{
    /// <summary>The environment variable naming the documents whose references are written: <c>all</c>, or names parted by commas.</summary>
    public const string ApproveVariable = "ADCODICEM_APPROVE_VISUAL";

    /// <summary>The environment variable naming the documents reported though they match, in the same way.</summary>
    public const string ReportVariable = "ADCODICEM_VISUAL_REPORT";

    /// <summary>How many documents one command draws: few enough to stay within its time where each of their pages is reported.</summary>
    private const int Together = 10;

    private static int _runs;

    /// <summary>Gets the directory of the references the repository holds.</summary>
    public static string Approved { get; } = Path.Combine(Path.GetDirectoryName(Corpus.Root)!, "visual");

    /// <summary>Gets the referee of the references the repository holds, which writes its reports where CI keeps them from.</summary>
    public static VisualReferee OfRepository(PythonRefereeContainer referee, RefereeOutput output) => new(
        referee,
        output,
        Approved,
        Path.GetFullPath(Path.Combine(Corpus.Root, "..", "..", "artifacts", "visual")),
        new VisualNames(Environment.GetEnvironmentVariable(ApproveVariable)),
        new VisualNames(Environment.GetEnvironmentVariable(ReportVariable)));

    /// <summary>Draws the documents and says what does not match, a sentence a page; the references of one being approved are written instead.</summary>
    public async Task<IReadOnlyList<string>> CompareAsync(IReadOnlyList<VisualDocument> documents, CancellationToken cancellationToken)
    {
        var faults = new List<string>();

        foreach (var together in documents.Chunk(Together))
        {
            faults.AddRange(await CompareTogetherAsync(together, cancellationToken).ConfigureAwait(false));
        }

        return faults;
    }

    private async Task<List<string>> CompareTogetherAsync(VisualDocument[] documents, CancellationToken cancellationToken)
    {
        var run = string.Create(CultureInfo.InvariantCulture, $"visual-{Interlocked.Increment(ref _runs)}");
        var entries = new List<object>();

        foreach (var (index, document) in documents.Index())
        {
            if (!PlainName().IsMatch(document.Name))
            {
                throw new ArgumentException($"'{document.Name}' names no directory of references: lowercase letters, digits and hyphens do.", nameof(documents));
            }

            // By its place rather than its name, which another's may begin with.
            var written = Written(run, index);
            var ours = output.PathOf($"{written}.pdf");
            await File.WriteAllBytesAsync(ours, document.File, cancellationToken).ConfigureAwait(false);
            var approved = new List<string>();

            foreach (var page in Pages(Path.Combine(references, document.Name)))
            {
                var copy = output.PathOf($"{written}-approved-{Path.GetFileName(page)}");
                File.Copy(page, copy);
                approved.Add(referee.Map(copy));
            }

            var approves = approving.Include(document.Name);
            entries.Add(new
            {
                document = referee.Map(ours),
                approved,
                other = new[] { Beside("Chromium", document.Chromium), Beside("LibreOffice", document.LibreOffice) },
                pages = approves ? referee.Map(output.PathOf($"{written}-page-")) : null,
                report = referee.Map(output.PathOf($"{written}-report-")),
                always = approves || reported.Include(document.Name),
            });
        }

        var list = output.PathOf($"{run}.json");
        await File.WriteAllTextAsync(list, JsonSerializer.Serialize(entries), cancellationToken).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", "visual", referee.Map(list)).ConfigureAwait(false);
        exitCode.Should().Be(0, stderr);
        var answers = JsonSerializer.Deserialize<string[][]>(stdout)!;
        var faults = new List<string>();

        answers.Should().HaveSameCount(documents);

        foreach (var (index, document) in documents.Index())
        {
            Replace(reports, document.Name, $"{Written(run, index)}-report-");

            if (approving.Include(document.Name))
            {
                Replace(references, document.Name, $"{Written(run, index)}-page-");
            }
            else
            {
                faults.AddRange(answers[index].Select(fault => $"{document.Name}, {fault}"));
            }
        }

        return faults;
    }

    /// <summary>Gives the images of a directory in the order of the pages, which their names count from 001 on.</summary>
    public static IReadOnlyList<string> Pages(string directory) =>
        Directory.Exists(directory) ? [.. Directory.EnumerateFiles(directory, "page-*.png").Order(StringComparer.Ordinal)] : [];

    private static string Written(string run, int index) => string.Create(CultureInfo.InvariantCulture, $"{run}-{index}");

    private string?[] Beside(string label, string? file) => [label, file is null ? null : referee.Map(file)];

    /// <summary>Puts the images the container wrote in the directory of the document, in place of those it held.</summary>
    private void Replace(string root, string name, string written)
    {
        var directory = Path.Combine(root, name);

        foreach (var stale in Pages(directory))
        {
            File.Delete(stale);
        }

        foreach (var image in Directory.EnumerateFiles(output.Root, $"{written}*.png"))
        {
            Directory.CreateDirectory(directory);
            File.Copy(image, Path.Combine(directory, $"page-{Path.GetFileName(image)[written.Length..]}"));
        }
    }

    [GeneratedRegex(@"\A[a-z0-9]+(-[a-z0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();
}
