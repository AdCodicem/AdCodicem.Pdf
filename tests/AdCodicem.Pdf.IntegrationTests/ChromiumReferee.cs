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
        return await AskAsync<IReadOnlyList<ChromiumSelection>, int[]?[][]>("select", questions).ConfigureAwait(false);
    }

    /// <summary>Has Chromium compute the style of the element of pages whose <c>id</c> is <c>subject</c>, in one run.</summary>
    /// <param name="questions">The pages, each with the declarations the element has in turn.</param>
    /// <returns>For each page and each text of declarations, what the properties it changes compute to, or null where Chromium takes no declaration of it.</returns>
    public async Task<IReadOnlyList<IReadOnlyList<Dictionary<string, string>?>>> ComputeAsync(IReadOnlyList<ChromiumComputation> questions) =>
        await AskAsync<IReadOnlyList<ChromiumComputation>, Dictionary<string, string>?[][]>("compute", questions).ConfigureAwait(false);

    /// <summary>Has Chromium compute the style of every element of pages as they are printed, in one run.</summary>
    /// <param name="questions">The pages.</param>
    /// <returns>What each has.</returns>
    public async Task<IReadOnlyList<ChromiumCascade>> CascadeAsync(IReadOnlyList<ChromiumPage> questions) =>
        await AskAsync<IReadOnlyList<ChromiumPage>, ChromiumCascade[]>("cascade", questions).ConfigureAwait(false);

    /// <summary>Has Chromium lay out pages of 800 by 1000 CSS pixels, in one run.</summary>
    /// <param name="pages">The pages.</param>
    /// <returns>For each page, where the boxes of its body are, those in a line left out.</returns>
    public async Task<IReadOnlyList<IReadOnlyList<ChromiumBox>>> LayOutAsync(IReadOnlyList<string> pages) =>
        await AskAsync<IReadOnlyList<string>, ChromiumBox[][]>("layout", pages).ConfigureAwait(false);

    /// <summary>Has Chromium print pages, in one run.</summary>
    /// <param name="pages">The pages, each with the fonts it needs and the size of its paper.</param>
    /// <returns>For each page, the PDF.</returns>
    public async Task<IReadOnlyList<byte[]>> PrintAsync(IReadOnlyList<string> pages) =>
        await AskAsync<IReadOnlyList<string>, byte[][]>("print", pages).ConfigureAwait(false);

    private async Task<TAnswer> AskAsync<TQuestion, TAnswer>(string command, TQuestion questions)
    {
        var path = output.PathOf($"chromium-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, JsonSerializer.Serialize(questions, JsonSerializerOptions.Web), TestContext.Current.CancellationToken).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(command, container.Map(path)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<TAnswer>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"Chromium could not answer:\n{stderr}");
    }
}
