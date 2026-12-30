using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>SwissQRBill as a referee of the texts of Swiss QR codes (<c>Referees/swissqrbill/SwissQrBillReferee.java</c>).</summary>
public sealed class SwissQrBillReferee(SwissQrBillRefereeContainer container, RefereeOutput output)
{
    /// <summary>What ends a text in the file the script reads: a character none of them holds.</summary>
    private const char End = '\u001E';

    /// <summary>Reads every text in one run, for the time a Java machine takes to start.</summary>
    /// <param name="name">The name of the file the texts are given in, in the output directory.</param>
    /// <param name="texts">The texts, none of them empty.</param>
    /// <returns>What is read in each, in their order.</returns>
    public async Task<IReadOnlyList<SwissQrBillReading>> ReadAsync(string name, IReadOnlyCollection<string> texts)
    {
        var path = output.PathOf(name);
        await File.WriteAllTextAsync(path, string.Concat(texts.Select(text => text + End)), TestContext.Current.CancellationToken).ConfigureAwait(false);
        var (exitCode, stdout, stderr) = await container.RunScriptAsync(path).ConfigureAwait(false);

        return exitCode == 0
            ? JsonSerializer.Deserialize<SwissQrBillReading[]>(stdout, JsonSerializerOptions.Web)!
            : throw new InvalidOperationException($"SwissQRBill could not answer:\n{stderr}");
    }
}
