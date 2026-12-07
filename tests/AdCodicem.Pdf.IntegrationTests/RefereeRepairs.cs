using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Reads what poppler and MuPDF say on standard error about the document they read: the repairs a
/// <see cref="RefereeAnswer{T}"/> carries.</summary>
public static partial class RefereeRepairs
{
    /// <summary>poppler's categories for what it found wrong in the file: a <c>Syntax Error</c> or <c>Syntax Warning</c>,
    /// and the <c>Internal Error</c> it prints before reconstructing a cross-reference table. Its other categories — a
    /// command line, a password, an I/O failure, a configuration — are about the run, not the file.</summary>
    private static readonly string[] PopplerPrefixes = ["Syntax Error", "Syntax Warning", "Internal Error"];

    /// <summary>The lines of poppler's standard error that say what it found wrong in the file and worked around.</summary>
    /// <param name="stderr">What <c>pdfinfo</c> or <c>pdftotext</c> printed on standard error.</param>
    public static IReadOnlyList<string> FromPoppler(string stderr) => Lines(stderr, IsPopplerRepair);

    /// <summary>The lines of <c>mutool</c>'s standard error that say what it found wrong and worked around: its warnings,
    /// and its errors, which it prints as <c>error:</c> or under their kind — <c>format error:</c>, <c>syntax
    /// error:</c>. MuPDF gives the run's failures — a file it cannot open, a password it refuses — the same prefix, so
    /// they are counted too; the line it adds when it folds a warning repeated, <c>... repeated N times...</c>, is not,
    /// since the folding follows the order objects are read in, not what is wrong with them.</summary>
    /// <param name="stderr">What <c>mutool</c> printed on standard error.</param>
    public static IReadOnlyList<string> FromMupdf(string stderr) => Lines(stderr, IsMupdfRepair);

    /// <summary>
    /// Whether qpdf rebuilt a document's cross-reference table to read it, as what it said shows: the graph it then serves,
    /// its pages and its warnings, are its own recovery's, from a scan of every byte of the file. A test holds an output to
    /// what qpdf says of an original only where it read the original through its table: the library recovers a damaged
    /// file in its own way, and an update's appended bytes are part of what the scan reads.
    /// </summary>
    /// <param name="said">What <c>qpdf --check</c> printed about the document, both streams.</param>
    public static bool QpdfReconstructed(string said) =>
        said.Contains("Attempting to reconstruct cross-reference table", StringComparison.Ordinal);

    /// <summary>
    /// Whether poppler rebuilt a document's cross-reference table to read it — it found no trailer, or no table where the
    /// file said, and scanned the file —: its pages and its text are then its own recovery's, which a rewrite of the
    /// library's recovery is not held to, as <see cref="QpdfReconstructed"/> says of qpdf.
    /// </summary>
    /// <param name="repairs">The repairs a poppler answer carries (<see cref="FromPoppler"/>).</param>
    public static bool PopplerReconstructed(IReadOnlyList<string> repairs)
    {
        foreach (var line in repairs)
        {
            // Not "try to reconstruct": poppler prints it for any reference to an object the table does not list, a table it
            // reads whole included.
            if (line.Contains("Couldn't find trailer dictionary", StringComparison.Ordinal) || line.Contains("Couldn't read xref table", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Writes a referee's repairs of a committed original to the test's output: recorded, not failed on.</summary>
    /// <param name="referee">The tool that answered, as the output names it.</param>
    /// <param name="file">The document, as the manifest names it.</param>
    /// <param name="repairs">The repairs its answer carries.</param>
    public static void Record(string referee, string file, IReadOnlyList<string> repairs)
    {
        if (repairs.Count > 0)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"{referee} repaired {file} to answer:\n{string.Join('\n', repairs)}");
        }
    }

    private static bool IsPopplerRepair(string line)
    {
        foreach (var prefix in PopplerPrefixes)
        {
            if (line.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsMupdfRepair(string line) =>
        (line.StartsWith("warning:", StringComparison.Ordinal) || MupdfError().IsMatch(line)) && !MupdfRepeated().IsMatch(line);

    [GeneratedRegex(@"^(\w+ )?error:", RegexOptions.CultureInvariant)]
    private static partial Regex MupdfError();

    [GeneratedRegex(@"repeated \d+ times", RegexOptions.CultureInvariant)]
    private static partial Regex MupdfRepeated();

    private static List<string> Lines(string stderr, Func<string, bool> isRepair)
    {
        var lines = new List<string>();

        foreach (var raw in stderr.Split('\n'))
        {
            var line = raw.TrimEnd('\r');

            if (isRepair(line))
            {
                lines.Add(line);
            }
        }

        return lines;
    }
}
