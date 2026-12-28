using System.Globalization;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>FreeType and fontTools as referees of font programs.</summary>
public sealed class FontReferee(PythonRefereeContainer container, RefereeOutput output)
{
    /// <summary>Reads the faces at the given indexes of the given fonts, each put in the output directory first.</summary>
    public async Task<IReadOnlyList<RefereeFace>> ReadAsync(IReadOnlyList<(byte[] Font, int Face)> faces)
    {
        var lines = new List<string>(faces.Count);

        foreach (var (font, face) in faces)
        {
            var path = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"font-{Guid.NewGuid():N}"));
            await File.WriteAllBytesAsync(path, font).ConfigureAwait(false);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{container.Map(path)}\t{face}"));
        }

        var listed = output.PathOf($"fonts-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(listed, lines).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("font_referee.py", "read", container.Map(listed)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<RefereeFace[]>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"FreeType and fontTools could not answer:\n{stderr}");
    }
}
