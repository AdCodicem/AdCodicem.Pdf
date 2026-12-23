using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Pillow as a referee of image files (<c>Referees/pillow_referee.py</c>).</summary>
/// <remarks>
/// Paths are corpus-relative, as the manifest names a file, or files of the output directory
/// (<see cref="RefereeOutput.PathOf"/>). One run reads a whole list, handed over in a file of the output directory.
/// </remarks>
public sealed class PillowReferee(PythonRefereeContainer container, RefereeOutput output)
{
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

    private async Task<T> RunAsync<T>(string command, IReadOnlyList<string> paths)
    {
        var listed = output.PathOf($"pillow-{command}.txt");
        await File.WriteAllLinesAsync(listed, paths.Select(container.Map)).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(Script, command, container.Map(listed)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<T>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"Pillow could not answer {command}:\n{stderr}");
    }
}
