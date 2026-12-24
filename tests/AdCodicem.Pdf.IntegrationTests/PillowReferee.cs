using System.Globalization;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pillow as a referee of image files (<c>Referees/pillow_referee.py</c>).</summary>
/// <remarks>
/// Paths are corpus-relative, as the manifest names a file, or files of the output directory
/// (<see cref="RefereeOutput.PathOf"/>). One run reads a whole list, handed over in a file of the output directory.
/// </remarks>
public sealed class PillowReferee(PythonRefereeContainer container, RefereeOutput output)
{
    /// <summary>How many pixels wide and high a pixel of an image is in the renderings compared: the script's own constant.</summary>
    public const int Scale = 8;

    private const string Script = "pillow_referee.py";

    /// <summary>
    /// Reads every frame of each TIFF and the one image of any other file, as stored, before its orientation is applied; null
    /// for a file Pillow reads no image in.
    /// </summary>
    public async Task<IReadOnlyList<CorpusImageFrame[]?>> FramesAsync(IReadOnlyList<string> paths) =>
        await RunAsync<CorpusImageFrame[]?[]>("frames", paths).ConfigureAwait(false);

    /// <summary>
    /// Compares each file after the first with the first, both turned as their orientation says: the largest mean difference
    /// of a channel, out of 255, and 255 where their sizes differ.
    /// </summary>
    public async Task<IReadOnlyList<double>> DifferencesOnceUprightAsync(IReadOnlyList<string> paths) =>
        await RunAsync<double[]>("upright", paths).ConfigureAwait(false);

    /// <summary>
    /// Compares each frame of an image file, turned as its orientation says, with a page rendered at one pixel for each of the
    /// frame's: the largest mean difference of a channel over squares of four pixels, out of 255, and 255 where their sizes differ.
    /// </summary>
    public async Task<IReadOnlyList<double>> DifferencesFromPagesAsync(IReadOnlyList<(string File, int Frame, string Page)> shown) =>
        await RunAsync<double[]>(
            "shown",
            [.. shown.Select(pair => string.Create(CultureInfo.InvariantCulture, $"{container.Map(pair.File)}\t{pair.Frame}\t{container.Map(pair.Page)}"))],
            mapped: true).ConfigureAwait(false);

    /// <summary>
    /// Compares each image file with a rendering of it on a white page, <see cref="Scale"/> pixels for one of its own: the largest
    /// difference of a channel at the middle of each pixel, out of 255, and 255 where their sizes differ; null for a file Pillow
    /// reads no image in. The image is turned as its orientation says and laid on white.
    /// </summary>
    public async Task<IReadOnlyList<int?>> DifferencesOnceRenderedAsync(IEnumerable<(string Image, string Rendering)> pairs) =>
        await RunAsync<int?[]>("rendered", [.. pairs.Select(pair => $"{container.Map(pair.Image)}\t{container.Map(pair.Rendering)}")], mapped: true).ConfigureAwait(false);

    private async Task<T> RunAsync<T>(string command, IReadOnlyList<string> paths, bool mapped = false)
    {
        var listed = output.PathOf($"pillow-{command}.txt");
        await File.WriteAllLinesAsync(listed, mapped ? paths : paths.Select(container.Map)).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(Script, command, container.Map(listed)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<T>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"Pillow could not answer {command}:\n{stderr}");
    }
}
