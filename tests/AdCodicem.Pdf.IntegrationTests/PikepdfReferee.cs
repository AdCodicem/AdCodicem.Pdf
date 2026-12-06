using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pikepdf — qpdf's reading, through its Python binding — as a referee (<c>Referees/pikepdf_referee.py</c>).</summary>
/// <remarks>
/// Paths are corpus-relative, as the manifest names a document, or files of the output directory
/// (<see cref="RefereeOutput.PathOf"/>). An answer pikepdf cannot give — a file it cannot open — throws, with what it said.
/// </remarks>
public sealed class PikepdfReferee(PythonRefereeContainer container)
{
    private const string Script = "pikepdf_referee.py";

    /// <summary>Says whether the object graphs of two documents, walked from their trailers, are isomorphic.</summary>
    /// <remarks>
    /// The graph starts at the trailer's <c>/Root</c>, <c>/Info</c> and <c>/Encrypt</c>: what else a trailer holds
    /// describes the file a writer made. Two graphs are isomorphic when their indirect objects pair one to one, each pair
    /// of the same type and value — names, strings and stream data byte for byte, stream data as stored, encoded;
    /// numbers by type and value; a stream's dictionary without <c>/Length</c>. An object direct on one side and indirect
    /// on the other differs; a null is a null however it is reached, and a dictionary entry whose value is null is one
    /// that does not exist (ISO 32000-2, 7.3.7 and 7.3.10). The graphs compared are the ones qpdf recovers: what it had to
    /// repair in each is in the answer, and a sound output is one with no warning (<see cref="PikepdfIsomorphism"/>).
    /// </remarks>
    public async Task<PikepdfIsomorphism> AreIsomorphicAsync(string first, string second)
    {
        using var answer = await RunAsync("isomorphic", container.Map(first), container.Map(second)).ConfigureAwait(false);
        var root = answer.RootElement;
        return new PikepdfIsomorphism(
            root.GetProperty("isomorphic").GetBoolean(),
            root.GetProperty("objects").GetInt32(),
            root.GetProperty("difference").GetString(),
            Strings(root.GetProperty("warningsA")),
            Strings(root.GetProperty("warningsB")));
    }

    /// <summary>Reads a document's header version, its developer extension level and its XMP packet's properties.</summary>
    public async Task<PikepdfDescription> DescribeAsync(string path)
    {
        using var answer = await RunAsync("describe", container.Map(path)).ConfigureAwait(false);
        var root = answer.RootElement;
        var xmp = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        foreach (var property in root.GetProperty("xmp").EnumerateObject())
        {
            xmp.Add(property.Name, property.Value.Clone());
        }

        return new PikepdfDescription(
            root.GetProperty("version").GetString()!, root.GetProperty("extensionLevel").GetInt32(), xmp, Strings(root.GetProperty("warnings")));
    }

    /// <summary>Reads an object's value in qpdf's JSON (version 2): names as <c>/Name</c>, references as <c>n g R</c>.</summary>
    public async Task<JsonElement> ObjectAsync(string path, int number, int generation)
    {
        using var answer = await RunAsync(
            "object", container.Map(path), number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            generation.ToString(System.Globalization.CultureInfo.InvariantCulture)).ConfigureAwait(false);
        return answer.RootElement.GetProperty("json").Clone();
    }

    /// <summary>Writes qpdf's own full rewrite of a document — objects renumbered, streams copied as stored — to a file
    /// of the output directory: a writer we did not write, against which the isomorphism itself is checked.</summary>
    public async Task RewriteAsync(string source, string destination)
    {
        using var _ = await RunAsync("rewrite", container.Map(source), container.Map(destination)).ConfigureAwait(false);
    }

    private static List<string> Strings(JsonElement array)
    {
        var strings = new List<string>();

        foreach (var value in array.EnumerateArray())
        {
            strings.Add(value.GetString()!);
        }

        return strings;
    }

    private async Task<JsonDocument> RunAsync(params string[] arguments)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(Script, arguments).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pikepdf could not answer {string.Join(' ', arguments)}:\n{stderr}");
        }

        return JsonDocument.Parse(stdout);
    }
}
