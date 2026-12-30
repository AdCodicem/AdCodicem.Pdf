using System.Text;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>GS1's Barcode Syntax Engine as a referee of GS1 data (<c>Referees/gs1/gs1_referee.mjs</c>).</summary>
public sealed class Gs1Referee(Gs1RefereeContainer container)
{
    /// <summary>Has the engine read what a scanner sends, in one run.</summary>
    /// <param name="scans">Symbology identifiers, each with the element string after it.</param>
    /// <returns>For each, its text with the AIs in parentheses, or what the engine refuses it for.</returns>
    public async Task<IReadOnlyList<Gs1Reading>> ReadAsync(params IReadOnlyList<string> scans)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync([.. scans.Select(scan => Convert.ToHexStringLower(Encoding.Latin1.GetBytes(scan)))]).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<Gs1Reading[]>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"GS1's engine could not answer:\n{stderr}");
    }
}
