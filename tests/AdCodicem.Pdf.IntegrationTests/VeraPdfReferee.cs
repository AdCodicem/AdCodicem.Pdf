using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>veraPDF as a referee: whether a document's PDF/A claim is upheld.</summary>
/// <remarks>
/// veraPDF picks the profile from the claim the document's XMP makes, and checks it — a document that claims nothing is
/// checked as PDF/A-1b, its default, which it fails. The PDF/UA profile it also runs on a document that claims both is
/// left out, since the question here is the PDF/A claim (M13 asks the other).
/// </remarks>
public sealed class VeraPdfReferee(VeraPdfContainer container)
{
    /// <summary>Gives veraPDF's verdict on the PDF/A level the document claims, or null when no PDF/A profile ran.</summary>
    public async Task<VeraPdfVerdict?> VerdictAsync(string path)
    {
        var (_, stdout, stderr) = await container.RunAsync(VeraPdfContainer.VeraPdf, "--format", "json", container.Map(path)).ConfigureAwait(false);

        JsonDocument report;

        try
        {
            report = JsonDocument.Parse(stdout);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException($"veraPDF gave no report on {path}:\n{stdout}{stderr}", exception);
        }

        using (report)
        {
            foreach (var job in report.RootElement.GetProperty("report").GetProperty("jobs").EnumerateArray())
            {
                if (!job.TryGetProperty("validationResult", out var results) || results.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var result in results.EnumerateArray())
                {
                    var profile = result.GetProperty("profileName").GetString()!;

                    if (profile.StartsWith("PDF/A-", StringComparison.Ordinal))
                    {
                        // "PDF/A-2b validation profile" names the level claimed.
                        return new VeraPdfVerdict(profile.Split(' ')[0], result.GetProperty("compliant").GetBoolean());
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Says whether veraPDF upholds the document's PDF/A claim: false for a claim it rejects, or no claim.</summary>
    /// <remarks>It does not say which level: a test holding an output to its input compares their
    /// <see cref="VerdictAsync"/>, claim and verdict, so that a level changed by a rewrite is seen.</remarks>
    public async Task<bool> IsUpheldAsync(string path) => (await VerdictAsync(path).ConfigureAwait(false))?.IsCompliant == true;
}
