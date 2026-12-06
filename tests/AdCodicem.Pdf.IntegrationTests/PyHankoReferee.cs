using System.Text.Json;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pyHanko as a referee: what each embedded signature's byte range covers (<c>Referees/pyhanko_referee.py</c>).</summary>
/// <remarks>
/// No trust is needed and none is checked: <c>evaluate_signature_coverage()</c> says how much of the file a signature
/// covers, which an incremental update must leave as it was. A document pyHanko cannot read — a signature whose
/// contents are no CMS structure, as the unsigned placeholder's — throws, with what it said.
/// </remarks>
public sealed class PyHankoReferee(PythonRefereeContainer container)
{
    /// <summary>Gives each embedded signature, in the file's order, with its byte range and its coverage.</summary>
    public async Task<IReadOnlyList<PyHankoSignature>> CoverageAsync(string path)
    {
        var (exitCode, stdout, stderr) = await container.RunScriptAsync("pyhanko_referee.py", "coverage", container.Map(path)).ConfigureAwait(false);

        if (exitCode != 0)
        {
            throw new InvalidOperationException($"pyHanko could not evaluate the signatures of {path}:\n{stderr}");
        }

        using var answer = JsonDocument.Parse(stdout);
        var signatures = new List<PyHankoSignature>();

        foreach (var signature in answer.RootElement.GetProperty("signatures").EnumerateArray())
        {
            var range = new List<long>();

            foreach (var value in signature.GetProperty("byteRange").EnumerateArray())
            {
                range.Add(value.GetInt64());
            }

            signatures.Add(new PyHankoSignature(
                signature.GetProperty("field").GetString()!,
                range,
                Enum.Parse<PyHankoCoverage>(signature.GetProperty("coverage").GetString()!.Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true)));
        }

        return signatures;
    }
}
