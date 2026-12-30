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
    public async Task<VeraPdfVerdict?> VerdictAsync(string path) => (await VerdictsAsync(path).ConfigureAwait(false))[0];

    /// <summary>
    /// Gives <see cref="VerdictAsync"/>'s verdict on each document, in their order, in one run of veraPDF: its start takes ten times
    /// what a document does.
    /// </summary>
    public async Task<IReadOnlyList<VeraPdfVerdict?>> VerdictsAsync(params string[] paths)
    {
        var (jobs, _) = await ReportAsync([], paths).ConfigureAwait(false);

        return [.. paths.Select(path => ResultsOf(jobs, path)
            .Where(static result => result.GetProperty("profileName").GetString()!.StartsWith("PDF/A-", StringComparison.Ordinal))

            // "PDF/A-2b validation profile" names the level claimed.
            .Select(static result => new VeraPdfVerdict(result.GetProperty("profileName").GetString()!.Split(' ')[0], result.GetProperty("compliant").GetBoolean()))
            .FirstOrDefault())];
    }

    /// <summary>
    /// Runs veraPDF's PDF/UA profile, part 1 or <paramref name="part"/>, on a document, whatever it claims, and gives the rules it fails — each as its clause and
    /// test number, <c>7.1-3</c> — with how many checks of each failed and what the rule asks.
    /// </summary>
    public Task<IReadOnlyDictionary<string, string>> FailedUaRulesAsync(string path, int part = 1) => FailedRulesAsync(path, $"ua{part}");

    /// <summary>Runs one of veraPDF's profiles on a document, whatever it claims, and gives the rules it fails, as <see cref="FailedUaRulesAsync"/> does.</summary>
    /// <param name="path">The document.</param>
    /// <param name="flavour">The profile as veraPDF's option names it: <c>2u</c> for PDF/A-2u, <c>ua1</c> for PDF/UA-1.</param>
    public async Task<IReadOnlyDictionary<string, string>> FailedRulesAsync(string path, string flavour) =>
        (await FailedRulesAsync(flavour, [path]).ConfigureAwait(false))[0];

    /// <summary>Gives the rules each document fails, in their order, as the other overload does of one, in one run of veraPDF.</summary>
    /// <param name="flavour">The profile, as veraPDF's option names it.</param>
    /// <param name="paths">The documents.</param>
    /// <param name="ofInput">
    /// Whether the first document is one of the corpus as it came, and the others were written from it: where veraPDF cannot read that one, it says
    /// nothing of what we wrote, and the test is skipped.
    /// </param>
    public async Task<IReadOnlyList<IReadOnlyDictionary<string, string>>> FailedRulesAsync(string flavour, string[] paths, bool ofInput = false)
    {
        var profile = flavour.StartsWith("ua", StringComparison.Ordinal) ? $"PDF/UA-{flavour[2..]}" : $"PDF/A-{flavour}";
        var (jobs, text) = await ReportAsync(["--flavour", flavour], paths).ConfigureAwait(false);

        Assert.SkipWhen(ofInput && FailedRules(ResultsOf(jobs, paths[0]), profile) is null, $"veraPDF cannot read {paths[0]} as it came");
        return [.. paths.Select(path => FailedRules(ResultsOf(jobs, path), profile) ?? throw new InvalidOperationException($"veraPDF ran no {profile} profile on {path}:\n{text}"))];
    }

    private static Dictionary<string, string>? FailedRules(IEnumerable<JsonElement> results, string profile)
    {
        Dictionary<string, string>? failed = null;

        foreach (var result in results.Where(result => result.GetProperty("profileName").GetString()!.StartsWith(profile, StringComparison.OrdinalIgnoreCase)))
        {
            failed ??= new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var rule in result.GetProperty("details").GetProperty("ruleSummaries").EnumerateArray().Where(static rule => rule.GetProperty("status").GetString() == "failed"))
            {
                failed[$"{rule.GetProperty("clause").GetString()}-{rule.GetProperty("testNumber").GetInt32()}"] =
                    $"{rule.GetProperty("failedChecks").GetInt32()} check(s): {rule.GetProperty("description").GetString()}";
            }
        }

        return failed;
    }

    /// <summary>Runs veraPDF on the documents, and gives what it reports of each, with the text it is read from.</summary>
    /// <remarks>
    /// A report cut short is veraPDF killed at the end of a command's time: over 100 seconds go to a document of 65,542 objects, and as many to
    /// what is written from it. Each is then asked about alone.
    /// </remarks>
    private async Task<(IReadOnlyList<JsonElement> Jobs, string Text)> ReportAsync(string[] options, string[] paths)
    {
        var (_, stdout, stderr) = await container.RunAsync([VeraPdfContainer.VeraPdf, .. options, "--format", "json", .. paths.Select(container.Map)]).ConfigureAwait(false);

        try
        {
            using var report = JsonDocument.Parse(stdout);
            return ([.. report.RootElement.GetProperty("report").GetProperty("jobs").EnumerateArray().Select(static job => job.Clone())], $"{stdout}{stderr}");
        }
        catch (JsonException exception) when (paths.Length == 1)
        {
            throw new InvalidOperationException($"veraPDF gave no report on {paths[0]}:\n{stdout}{stderr}", exception);
        }
        catch (JsonException)
        {
            List<JsonElement> jobs = [];
            var text = string.Empty;

            foreach (var path in paths)
            {
                var (alone, said) = await ReportAsync(options, [path]).ConfigureAwait(false);
                jobs.AddRange(alone);
                text += said;
            }

            return (jobs, text);
        }
    }

    /// <summary>Gives what each profile veraPDF ran on <paramref name="path"/> says of it; none for a document it could not read.</summary>
    private IEnumerable<JsonElement> ResultsOf(IReadOnlyList<JsonElement> jobs, string path)
    {
        var name = container.Map(path);

        return jobs
            .Where(job => job.GetProperty("itemDetails").GetProperty("name").GetString() == name)
            .SelectMany(static job => job.TryGetProperty("validationResult", out var results) && results.ValueKind == JsonValueKind.Array ? results.EnumerateArray().ToArray() : []);
    }

    /// <summary>Says whether veraPDF upholds the document's PDF/A claim: false for a claim it rejects, or no claim.</summary>
    /// <remarks>It does not say which level: a test holding an output to its input compares their
    /// <see cref="VerdictAsync"/>, claim and verdict, so that a level changed by a rewrite is seen.</remarks>
    public async Task<bool> IsUpheldAsync(string path) => (await VerdictAsync(path).ConfigureAwait(false))?.IsCompliant == true;
}
