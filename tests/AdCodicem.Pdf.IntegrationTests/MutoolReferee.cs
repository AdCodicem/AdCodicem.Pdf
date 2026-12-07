namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>MuPDF's <c>mutool info</c> as a referee: the version a third engine reads.</summary>
/// <remarks>Each answer carries what MuPDF repaired to give it (<see cref="RefereeAnswer{T}"/>): <c>mutool</c> answers on a
/// file whose table it rebuilt — <c>trying to repair broken xref</c> — with exit code 0.</remarks>
public sealed class MutoolReferee(RefereeContainer container)
{
    /// <summary>Reads the version <c>mutool info</c> prints — <c>1.7</c> for its <c>PDF-1.7</c> line —, the header's or
    /// the catalog's <c>/Version</c> when higher; null when it cannot open the document.</summary>
    public async Task<RefereeAnswer<string?>> VersionAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunAsync("mutool", "info", container.Map(path)).ConfigureAwait(false);
        return new(exitCode == 0 ? Version(stdout) : null, RefereeRepairs.FromMupdf(stderr));
    }

    private static string? Version(string stdout)
    {
        foreach (var line in stdout.Split('\n'))
        {
            if (line.StartsWith("PDF-", StringComparison.Ordinal))
            {
                return line["PDF-".Length..].Trim();
            }
        }

        return null;
    }
}
