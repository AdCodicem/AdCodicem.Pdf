using System.Globalization;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>poppler's <c>pdfsig</c> as a referee: each signature's validity and signed ranges.</summary>
/// <remarks>
/// <c>pdfsig</c> runs with <c>-nocert</c>: it checks that each signature's digest matches the bytes its ranges cover,
/// not whether anyone trusts the signer, so the verdict needs neither a network nor a trust store, and does not change
/// as certificates expire. It is pointed at the empty NSS database the container made
/// (<see cref="RefereeContainer.NssDatabase"/>). Usage rights are not signature fields, and it does not see them.
/// </remarks>
public sealed class PdfsigReferee(RefereeContainer container)
{
    private const string Header = "Signature #";
    private const string FieldLine = "  - Signature Field Name: ";
    private const string RangesLine = "  - Signed Ranges: ";
    private const string ValidationLine = "  - Signature Validation: ";

    /// <summary>Gives each signature <c>pdfsig</c> finds, in its order, with its verdict and signed ranges.</summary>
    public async Task<IReadOnlyList<PdfsigSignature>> VerifyAsync(string path)
    {
        var (_, stdout, stderr) = await container.RunAsync(
            "pdfsig", "-nssdir", RefereeContainer.NssDatabase, "-nocert", container.Map(path)).ConfigureAwait(false);

        if (stdout.Contains("does not contain any signatures", StringComparison.Ordinal))
        {
            return [];
        }

        if (!stdout.Contains(Header, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"pdfsig could not read the signatures of {path}:\n{stdout}{stderr}");
        }

        return Parse(stdout);
    }

    /// <summary>Reads <c>pdfsig</c>'s report, one block per signature.</summary>
    private static List<PdfsigSignature> Parse(string report)
    {
        var signatures = new List<PdfsigSignature>();
        string? field = null;
        string? validation = null;
        List<(long, long)> ranges = [];
        bool? total = null;
        var open = false;

        foreach (var line in report.Split('\n'))
        {
            if (line.StartsWith(Header, StringComparison.Ordinal))
            {
                Close();
                open = true;
                field = null;
                validation = null;
                ranges = [];
                total = null;
            }
            else if (line.StartsWith(FieldLine, StringComparison.Ordinal))
            {
                field = line[FieldLine.Length..];
            }
            else if (line.StartsWith(RangesLine, StringComparison.Ordinal))
            {
                ranges = ParseRanges(line[RangesLine.Length..]);
            }
            else if (line == "  - Total document signed")
            {
                total = true;
            }
            else if (line == "  - Not total document signed")
            {
                total = false;
            }
            else if (line.StartsWith(ValidationLine, StringComparison.Ordinal))
            {
                validation = line[ValidationLine.Length..];
            }
        }

        Close();
        return signatures;

        void Close()
        {
            if (open)
            {
                signatures.Add(new PdfsigSignature(field ?? string.Empty, validation ?? string.Empty, ranges, total));
            }
        }
    }

    /// <summary>Reads <c>[0 - 100527], [125181 - 141702]</c>: each range's first byte and the byte after its last.</summary>
    private static List<(long, long)> ParseRanges(string text)
    {
        var ranges = new List<(long, long)>();

        foreach (var part in text.Split(','))
        {
            var bounds = part.Trim().Trim('[', ']').Split(" - ");
            ranges.Add((long.Parse(bounds[0], CultureInfo.InvariantCulture), long.Parse(bounds[1], CultureInfo.InvariantCulture)));
        }

        return ranges;
    }
}
