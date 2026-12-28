using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>veraPDF as a referee: whether a document's PDF/A claim is upheld, and what PDF/UA-1 rules it fails.</summary>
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

    /// <summary>
    /// Runs veraPDF's PDF/UA profile, part 1 or <paramref name="part"/>, on a document, whatever it claims, and gives the rules it fails — each as its clause and
    /// test number, <c>7.1-3</c> — with how many checks of each failed and what the rule asks.
    /// </summary>
    public Task<IReadOnlyDictionary<string, string>> FailedUaRulesAsync(string path, int part = 1) => FailedRulesAsync(path, $"ua{part}");

    /// <summary>Runs one of veraPDF's profiles on a document, whatever it claims, and gives the rules it fails, as <see cref="FailedUaRulesAsync"/> does.</summary>
    /// <param name="path">The document.</param>
    /// <param name="flavour">The profile as veraPDF's option names it: <c>2u</c> for PDF/A-2u, <c>ua1</c> for PDF/UA-1.</param>
    public async Task<IReadOnlyDictionary<string, string>> FailedRulesAsync(string path, string flavour)
    {
        var profile = flavour.StartsWith("ua", StringComparison.Ordinal) ? $"PDF/UA-{flavour[2..]}" : $"PDF/A-{flavour}";
        var (_, stdout, stderr) = await container.RunAsync(VeraPdfContainer.VeraPdf, "--flavour", flavour, "--format", "json", container.Map(path)).ConfigureAwait(false);
        var failed = new Dictionary<string, string>(StringComparer.Ordinal);
        var ran = false;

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
                    if (!result.GetProperty("profileName").GetString()!.StartsWith(profile, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    ran = true;

                    foreach (var rule in result.GetProperty("details").GetProperty("ruleSummaries").EnumerateArray())
                    {
                        if (rule.GetProperty("status").GetString() == "failed")
                        {
                            failed[$"{rule.GetProperty("clause").GetString()}-{rule.GetProperty("testNumber").GetInt32()}"] =
                                $"{rule.GetProperty("failedChecks").GetInt32()} check(s): {rule.GetProperty("description").GetString()}";
                        }
                    }
                }
            }
        }

        return ran ? failed : throw new InvalidOperationException($"veraPDF ran no {profile} profile on {path}:\n{stdout}{stderr}");
    }

    /// <summary>Says whether veraPDF upholds the document's PDF/A claim: false for a claim it rejects, or no claim.</summary>
    /// <remarks>It does not say which level: a test holding an output to its input compares their
    /// <see cref="VerdictAsync"/>, claim and verdict, so that a level changed by a rewrite is seen.</remarks>
    public async Task<bool> IsUpheldAsync(string path) => (await VerdictAsync(path).ConfigureAwait(false))?.IsCompliant == true;
}
