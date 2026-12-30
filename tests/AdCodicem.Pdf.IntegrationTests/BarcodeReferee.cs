using System.Globalization;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>zxing-cpp and zbar as referees of the codes on a document's pages (<c>Referees/barcodes/barcode_referee.py</c>).</summary>
public sealed class BarcodeReferee(BarcodeRefereeContainer container)
{
    /// <summary>The resolutions every page is read at, in dots per inch: an office printer's, and a coarse scan's.</summary>
    public static readonly IReadOnlyList<int> Resolutions = [300, 150];

    /// <summary>Reads every page of a document, rendered by poppler and by MuPDF at each of <see cref="Resolutions"/>, in one run.</summary>
    /// <param name="path">A file of the corpus or of the output directory.</param>
    public async Task<IReadOnlyList<BarcodeReading>> ReadAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(
            ["read", container.Map(path), .. Resolutions.Select(resolution => resolution.ToString(CultureInfo.InvariantCulture))]).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<BarcodeReading[]>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"The barcode decoders could not answer:\n{stderr}");
    }
}
