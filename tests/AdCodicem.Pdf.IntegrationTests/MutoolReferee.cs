namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>MuPDF's <c>mutool info</c> as a referee: the version a third engine reads.</summary>
public sealed class MutoolReferee(RefereeContainer container)
{
    /// <summary>Reads the version <c>mutool info</c> prints — <c>1.7</c> for its <c>PDF-1.7</c> line —, the header's or
    /// the catalog's <c>/Version</c> when higher; null when it cannot open the document.</summary>
    public async Task<string?> VersionAsync(string path)
    {
        var (exitCode, stdout, _) = await container.RunAsync("mutool", "info", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            return null;
        }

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
