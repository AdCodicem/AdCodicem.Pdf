using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>FreeType, fontTools and the OpenType Sanitizer as referees of font programs.</summary>
public sealed class FontReferee(PythonRefereeContainer container, RefereeOutput output)
{
    /// <summary>Reads the faces at the given indexes of the given fonts, each put in the output directory first.</summary>
    public async Task<IReadOnlyList<RefereeFace>> ReadAsync(IReadOnlyList<(byte[] Font, int Face)> faces)
    {
        var lines = new List<string>(faces.Count);

        foreach (var (font, face) in faces)
        {
            var path = await WriteAsync(font).ConfigureAwait(false);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{path}\t{face}"));
        }

        return await AskAsync<RefereeFace>("read", lines).ConfigureAwait(false);
    }

    /// <summary>Tells what is wrong with each subset of a face, against its source: nothing where it is sound and draws the same glyphs.</summary>
    internal async Task<IReadOnlyList<string[]>> CompareAsync(IReadOnlyList<(byte[] Source, int Face, FontSubset Subset)> subsets)
    {
        var lines = new List<string>(subsets.Count);

        foreach (var (source, face, subset) in subsets)
        {
            var (from, to) = (await WriteAsync(source).ConfigureAwait(false), await WriteAsync(subset.Program.ToArray()).ConfigureAwait(false));
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{from}\t{face}\t{to}\t{string.Join(',', subset.Glyphs)}"));
        }

        return await AskAsync<string[]>("subset", lines).ConfigureAwait(false);
    }

    /// <summary>
    /// Tells what is wrong with the program of each composite font a document draws with, by the font's name: nothing where the sanitizer takes it,
    /// it holds the glyphs drawn, their parts and <c>.notdef</c>, and no other, and no glyph drawn for a letter shows nothing.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string[]>> EmbeddedAsync(string document) =>
        (await AskAsync<Dictionary<string, string[]>>("embedded", [container.Map(document)]).ConfigureAwait(false)).Single();

    /// <summary>Puts a font in the output directory; gives its path in the container.</summary>
    private async Task<string> WriteAsync(byte[] font)
    {
        var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"font-{Guid.NewGuid():N}"));
        await File.WriteAllBytesAsync(path, font).ConfigureAwait(false);
        return container.Map(path);
    }

    private async Task<T[]> AskAsync<T>(string command, List<string> lines)
    {
        var listed = output.PathOf($"fonts-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(listed, lines).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("font_referee.py", command, container.Map(listed)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<T[]>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"The referees of fonts could not answer:\n{stderr}");
    }
}
