using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Chromium as a referee of the HTML engine (<c>Referees/chromium/chromium_referee.py</c>).</summary>
public sealed class ChromiumReferee(ChromiumRefereeContainer container, RefereeOutput output)
{
    /// <summary>Has Chromium select the elements of pages, in one run.</summary>
    /// <param name="questions">The pages, each with the selectors asked of it.</param>
    /// <returns>For each page and each of its selectors, the places among all the elements of those it matches, or null where Chromium refuses it.</returns>
    public async Task<IReadOnlyList<IReadOnlyList<int[]?>>> SelectAsync(IReadOnlyList<ChromiumSelection> questions)
    {
        var path = output.PathOf($"chromium-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(questions, JsonSerializerOptions.Web), TestContext.Current.CancellationToken).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("select", container.Map(path)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<int[]?[][]>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"Chromium could not answer:\n{stderr}");
    }
}
