using System.Globalization;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pdf.js — what a viewer built on it shows — as a referee (<c>Referees/pdfjs/pdfjs_referee.mjs</c>).</summary>
/// <remarks>
/// A command takes every document of a test at once and answers one JSON line per document, in the order given: starting
/// Node and loading pdf.js costs more than reading a small file. Paths are corpus-relative, as the manifest names a
/// document, or files of the output directory (<see cref="RefereeOutput.PathOf"/>). A document pdf.js cannot open throws,
/// with what it said.
/// </remarks>
public sealed class PdfJsReferee(PdfJsRefereeContainer container)
{
    /// <summary>Reads the default optional-content configuration pdf.js applies to each document.</summary>
    public async Task<IReadOnlyList<PdfJsLayers>> LayersAsync(params string[] paths)
    {
        var layers = new List<PdfJsLayers>(paths.Length);

        foreach (var answer in await AnswerAsync("optional-content", paths).ConfigureAwait(false))
        {
            var groups = new List<(string? Name, bool Visible)>();

            foreach (var group in answer.GetProperty("groups").EnumerateArray())
            {
                groups.Add((group.GetProperty("name").GetString(), group.GetProperty("visible").GetBoolean()));
            }

            layers.Add(new PdfJsLayers(
                answer.GetProperty("name").GetString(), answer.GetProperty("creator").GetString(), groups, answer.GetProperty("order")));
        }

        return layers;
    }

    /// <summary>Reads what pdf.js shows of each document's layers, and of the contents of its pages that wait on them, on a screen and on paper.</summary>
    public async Task<IReadOnlyList<PdfJsLayerStates>> LayerStatesAsync(params string[] paths)
    {
        var states = new List<PdfJsLayerStates>(paths.Length);

        foreach (var answer in await AnswerAsync("layers", paths).ConfigureAwait(false))
        {
            var groups = answer.GetProperty("groups").Deserialize<bool[][]>()!;
            var pages = answer.GetProperty("pages").Deserialize<bool[][][]>()!;
            states.Add(new PdfJsLayerStates(
                [.. groups[0].Zip(groups[1])],
                [.. pages.Select(static page => (IReadOnlyList<(bool, bool)>)[.. page.Select(static content => (content[0], content[1]))])]));
        }

        return states;
    }

    /// <summary>
    /// Reads what pdf.js draws of each page of each document on a screen, what it hides passed over: each text shown, and the name of each other operator that paints,
    /// after a slash.
    /// </summary>
    public async Task<IReadOnlyList<IReadOnlyList<IReadOnlyList<string>>>> ShownAsync(params string[] paths) =>
    [
        .. (await AnswerAsync("shown", paths).ConfigureAwait(false)).Select(static answer => answer.GetProperty("pages").EnumerateArray()
            .Select(static page => (IReadOnlyList<string>)[.. page.EnumerateArray().Select(static drawn => drawn.GetString()!)]).ToList()),
    ];

    /// <summary>Draws each document's first page as on a screen and as on paper, and gives what tells the pixels of one from those of another.</summary>
    public async Task<IReadOnlyList<(string OnScreen, string Printed)>> DrawnAsync(params string[] paths) =>
        [.. (await AnswerAsync("drawn", paths).ConfigureAwait(false)).Select(static answer => (answer.GetProperty("display").GetString()!, answer.GetProperty("print").GetString()!))];

    /// <summary>Reads each document's page labels as <c>getPageLabels()</c> returns them: one per page, or null.</summary>
    public async Task<IReadOnlyList<IReadOnlyList<string>?>> PageLabelsAsync(params string[] paths)
    {
        var labels = new List<IReadOnlyList<string>?>(paths.Length);

        foreach (var answer in await AnswerAsync("pagelabels", paths).ConfigureAwait(false))
        {
            var value = answer.GetProperty("labels");

            if (value.ValueKind == JsonValueKind.Null)
            {
                labels.Add(null);
                continue;
            }

            var page = new List<string>();

            foreach (var label in value.EnumerateArray())
            {
                page.Add(label.GetString()!);
            }

            labels.Add(page);
        }

        return labels;
    }

    /// <summary>
    /// Reads where each document's bookmarks and links lead, as pdf.js resolves them: its outline depth first, each page's
    /// links, and each page's rotation (<see cref="NavigationView.FromJson"/>).
    /// </summary>
    public async Task<IReadOnlyList<NavigationView>> NavigationAsync(params string[] paths)
    {
        var views = new List<NavigationView>(paths.Length);

        foreach (var answer in await AnswerAsync("navigation", paths).ConfigureAwait(false))
        {
            views.Add(NavigationView.FromJson(answer));
        }

        return views;
    }

    /// <summary>Draws pages as PNG files at 150 dpi, with their annotations, in one run.</summary>
    /// <param name="list">A file of the output directory to list them in.</param>
    /// <param name="pages">The document, the page and the file to write of each.</param>
    public Task RenderAsync(string list, params (string Document, int Page, string Target)[] pages) =>
        RenderAsync(list, [.. pages.Select(static page => (page.Document, page.Page, page.Target, false))]);

    /// <summary>Draws pages as <see cref="RenderAsync(string, ValueTuple{string, int, string}[])"/> does, each as on a screen or as on paper.</summary>
    /// <param name="list">A file of the output directory to list them in.</param>
    /// <param name="pages">The document, the page and the file to write of each, and whether it is drawn as on paper.</param>
    public async Task RenderAsync(string list, params (string Document, int Page, string Target, bool IsPrinted)[] pages)
    {
        await File.WriteAllLinesAsync(list, pages.Select(page => string.Create(
            CultureInfo.InvariantCulture, $"{container.Map(page.Document)}\t{page.Page}\t{container.Map(page.Target)}\t{(page.IsPrinted ? "print" : "display")}"))).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("render", container.Map(list)).ConfigureAwait(false);
        exitCode.Should().Be(0, stderr);
        stdout.Should().NotContain("\"error\"", stderr);
    }

    /// <summary>Runs a command of the script over documents: its answers, one per document, in the order given.</summary>
    public async Task<IReadOnlyList<JsonElement>> AnswerAsync(string command, params string[] paths)
    {
        var mapped = new string[paths.Length];

        for (var i = 0; i < paths.Length; i++)
        {
            mapped[i] = container.Map(paths[i]);
        }

        var (exitCode, stdout, stderr) = await container.RunScriptAsync(command, mapped).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pdf.js could not answer {command}:\n{stderr}");
        }

        var answers = new List<JsonElement>(paths.Length);

        foreach (var line in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            using var document = JsonDocument.Parse(line);
            var answer = document.RootElement;

            if (answer.TryGetProperty("error", out var error))
            {
                throw new InvalidOperationException($"pdf.js could not answer {command} on {paths[answers.Count]}: {error.GetString()}\n{stderr}");
            }

            answers.Add(answer.Clone());
        }

        answers.Should().HaveCount(paths.Length, $"pdf.js answers {command} once per document\n{stderr}");
        return answers;
    }
}
