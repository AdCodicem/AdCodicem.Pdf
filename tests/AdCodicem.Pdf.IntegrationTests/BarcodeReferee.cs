using System.Globalization;
using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>zxing-cpp, zbar and dmtxread as referees of the codes on a document's pages, and segno of the payment codes (<c>Referees/barcodes/barcode_referee.py</c>).</summary>
public sealed class BarcodeReferee(BarcodeRefereeContainer container)
{
    /// <summary>The resolutions every page is read at, in dots per inch: an office printer's, and a coarse scan's.</summary>
    public static readonly IReadOnlyList<int> Resolutions = [300, 150];

    /// <summary>Reads every page of a document, rendered by poppler and by MuPDF at each of <see cref="Resolutions"/>, in one run.</summary>
    /// <param name="path">A file of the corpus or of the output directory.</param>
    public Task<BarcodeReading[]> ReadAsync(string path) =>
        AskAsync<BarcodeReading[]>(["read", container.Map(path), .. Resolutions.Select(resolution => resolution.ToString(CultureInfo.InvariantCulture))]);

    /// <summary>Reads the first page of each document as <see cref="ReadAsync"/> does, by zxing-cpp alone, in one run.</summary>
    /// <param name="paths">Files of the corpus or of the output directory.</param>
    /// <returns>For each document, in the order given, its readings.</returns>
    public Task<BarcodeReading[][]> ReadFirstPagesAsync(IEnumerable<string> paths) =>
        AskAsync<BarcodeReading[][]>(["first", string.Join(',', Resolutions), .. paths.Select(container.Map)]);

    private async Task<T> AskAsync<T>(string[] arguments)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(arguments).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<T>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"The barcode decoders could not answer:\n{stderr}");
    }

    /// <summary>Has poppler render a rectangle of the first page, 20 pixels to the millimeter.</summary>
    /// <param name="path">A file of the corpus or of the output directory.</param>
    /// <param name="rectangle">Its left, its top, its width and its height, in millimeters from the page's top left corner.</param>
    /// <returns>Its rows from the top, a character for each pixel: <c>1</c> where it is dark.</returns>
    public async Task<IReadOnlyList<string>> RenderAsync(string path, params IEnumerable<double> rectangle)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(
            ["dark", container.Map(path), .. rectangle.Select(side => side.ToString(CultureInfo.InvariantCulture))]).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<string[]>(stdout)!
            : throw new InvalidOperationException($"poppler could not answer:\n{stderr}");
    }

    /// <summary>Has segno make the code of each SEPA credit transfer, and zxing-cpp read it.</summary>
    /// <param name="path">A JSON file of the output directory: an array of the arguments of segno's <c>make_epc_qr</c>.</param>
    /// <returns>The bytes of each code, in hexadecimal.</returns>
    public async Task<IReadOnlyList<string>> ReadSepaCodesOfSegnoAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("sepa", container.Map(path)).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<string[]>(stdout)!
            : throw new InvalidOperationException($"segno could not answer:\n{stderr}");
    }
}
