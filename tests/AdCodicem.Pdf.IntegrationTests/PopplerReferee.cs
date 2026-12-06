using System.Globalization;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>poppler's <c>pdfinfo</c> and <c>pdftotext</c> as referees: a second engine beside qpdf, whose parser pikepdf
/// shares.</summary>
public sealed class PopplerReferee(RefereeContainer container)
{
    /// <summary>Counts a document's pages as <c>pdfinfo</c> does, or gives null when it cannot open the document.</summary>
    /// <param name="path">The document.</param>
    /// <param name="password">The user password of an encrypted document, null for none.</param>
    public async Task<int?> PageCountAsync(string path, string? password = null)
    {
        var (exitCode, stdout, _) = await container.RunAsync(Command("pdfinfo", path, password)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            return null;
        }

        foreach (var line in stdout.Split('\n'))
        {
            if (line.StartsWith("Pages:", StringComparison.Ordinal))
            {
                return int.Parse(line["Pages:".Length..].Trim(), CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    /// <summary>Reads the version <c>pdfinfo</c> reports — the header's, or the catalog's <c>/Version</c> when higher.</summary>
    public async Task<string?> VersionAsync(string path, string? password = null)
    {
        var (exitCode, stdout, _) = await container.RunAsync(Command("pdfinfo", path, password)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            return null;
        }

        foreach (var line in stdout.Split('\n'))
        {
            if (line.StartsWith("PDF version:", StringComparison.Ordinal))
            {
                return line["PDF version:".Length..].Trim();
            }
        }

        return null;
    }

    /// <summary>Extracts a document's text as <c>pdftotext</c> does, in UTF-8, or gives null when it cannot open the document.</summary>
    public async Task<string?> TextAsync(string path, string? password = null)
    {
        string[] command = password is null
            ? ["pdftotext", "-enc", "UTF-8", container.Map(path), "-"]
            : ["pdftotext", "-enc", "UTF-8", "-upw", password, container.Map(path), "-"];
        var (exitCode, stdout, _) = await container.RunAsync(command).ConfigureAwait(false);
        return exitCode == 0 ? stdout : null;
    }

    private string[] Command(string tool, string path, string? password) =>
        password is null ? [tool, container.Map(path)] : [tool, "-upw", password, container.Map(path)];
}
