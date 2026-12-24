using System.Globalization;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>poppler's <c>pdfinfo</c> and <c>pdftotext</c> as referees: a second engine beside qpdf, whose parser pikepdf
/// shares.</summary>
/// <remarks>Each answer carries what poppler repaired to give it (<see cref="RefereeAnswer{T}"/>): <c>pdfinfo</c> counts the
/// pages of a file whose table it rebuilt with exit code 0.</remarks>
public sealed class PopplerReferee(RefereeContainer container)
{
    /// <summary>Counts a document's pages as <c>pdfinfo</c> does, or gives null when it cannot open the document.</summary>
    /// <param name="path">The document.</param>
    /// <param name="password">The user password of an encrypted document, null for none.</param>
    public async Task<RefereeAnswer<int?>> PageCountAsync(string path, string? password = null)
    {
        var (exitCode, stdout, stderr) = await container.RunAsync(Command("pdfinfo", path, password)).ConfigureAwait(false);
        var pages = exitCode == 0 && Field(stdout, "Pages:") is { } count ? int.Parse(count, CultureInfo.InvariantCulture) : (int?)null;
        return new(pages, RefereeRepairs.FromPoppler(stderr));
    }

    /// <summary>Reads the version <c>pdfinfo</c> reports — the header's, or the catalog's <c>/Version</c> when higher.</summary>
    public async Task<RefereeAnswer<string?>> VersionAsync(string path, string? password = null)
    {
        var (exitCode, stdout, stderr) = await container.RunAsync(Command("pdfinfo", path, password)).ConfigureAwait(false);
        return new(exitCode == 0 ? Field(stdout, "PDF version:") : null, RefereeRepairs.FromPoppler(stderr));
    }

    /// <summary>
    /// Lists a document's named destinations as <c>pdfinfo -dests</c> prints them, a line each — the page, counted from 1, the
    /// fit, its operands as integers and the name —, or gives null when it cannot open the document.
    /// </summary>
    public async Task<RefereeAnswer<IReadOnlyList<string>?>> DestinationsAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunAsync("pdfinfo", "-dests", container.Map(path)).ConfigureAwait(false);
        var lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));
        return new(exitCode == 0 ? [.. lines] : null, RefereeRepairs.FromPoppler(stderr));
    }

    /// <summary>Extracts a document's text as <c>pdftotext</c> does, in UTF-8, or gives null when it cannot open the document.</summary>
    public async Task<RefereeAnswer<string?>> TextAsync(string path, string? password = null)
    {
        string[] command = password is null
            ? ["pdftotext", "-enc", "UTF-8", container.Map(path), "-"]
            : ["pdftotext", "-enc", "UTF-8", "-upw", password, container.Map(path), "-"];
        var (exitCode, stdout, stderr) = await container.RunAsync(command).ConfigureAwait(false);
        return new(exitCode == 0 ? stdout : null, RefereeRepairs.FromPoppler(stderr));
    }

    private static string? Field(string stdout, string name)
    {
        foreach (var line in stdout.Split('\n'))
        {
            if (line.StartsWith(name, StringComparison.Ordinal))
            {
                return line[name.Length..].Trim();
            }
        }

        return null;
    }

    private string[] Command(string tool, string path, string? password) =>
        password is null ? [tool, container.Map(path)] : [tool, "-upw", password, container.Map(path)];
}
