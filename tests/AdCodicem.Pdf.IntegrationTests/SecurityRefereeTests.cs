using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Checks the security rules' verdicts on each encrypted corpus document against what qpdf reads of its encryption
/// dictionary, running in a container.
/// </summary>
/// <remarks>
/// <c>qpdf --show-encryption</c> prints the standard security handler's revision and permissions as it read them —
/// <c>R = 4</c>, <c>P = -1028</c> —, with the right password or without it. Where it reads them, the validator must have
/// read the same dictionary: it calls no value invalid and no two values incoherent, qpdf having made one key of them,
/// and it calls the permissions invalid exactly where the value qpdf read breaks Table 22's reserved bits. On the corpus
/// of 2026-12-03, one document of the 23 encrypted ones breaks it: the IRS form Acrobat Distiller 2 wrote in 1996, whose
/// <c>/P</c> 65516 leaves bits 17 to 32 clear.
/// </remarks>
[Collection(RefereeCollection.Name)]
public partial class SecurityRefereeTests(RefereeContainer referee)
{
    public static TheoryData<string> EncryptedDocuments
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var path in Corpus.Paths)
            {
                if (Corpus.Get(path).Expect.Encrypted)
                {
                    data.Add(path);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(EncryptedDocuments))]
    public async Task Permissions_are_called_invalid_exactly_where_those_qpdf_reads_break_table_22(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var entry = Corpus.Get(file);
        var output = await ShowEncryption(entry);

        if (Permissions().Match(output) is not { Success: true } match)
        {
            return;
        }

        var bits = unchecked((uint)long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture));
        var breaks = (bits & 0x3) != 0 || (bits & 0xC0) != 0xC0 || (bits & 0xFFFFF000) != 0xFFFFF000;

        Validate(entry).Findings.Any(finding => finding.RuleId == PdfValidationRuleId.SecurityPermissionsInvalid)
            .Should().Be(breaks, $"qpdf reads the permissions of {file} as {match.Groups[1].Value}, and said:\n{output}");
    }

    [Theory]
    [MemberData(nameof(EncryptedDocuments))]
    public async Task An_encryption_dictionary_qpdf_reads_is_neither_invalid_nor_incoherent(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var entry = Corpus.Get(file);
        var output = await ShowEncryption(entry);

        if (!Revision().IsMatch(output))
        {
            return;
        }

        Validate(entry).Findings
            .Where(finding => finding.RuleId.Value is PdfValidationRuleIds.SecurityEncryptionInvalid or PdfValidationRuleIds.SecurityEncryptionIncoherent)
            .Select(finding => finding.ToString())
            .Should().BeEmpty($"qpdf reads the encryption dictionary of {file}, and said:\n{output}");
    }

    /// <summary>Runs <c>qpdf --show-encryption</c> on a document, with its password when it has one.</summary>
    private async Task<string> ShowEncryption(CorpusDocument entry)
    {
        var path = RefereeContainer.PathInContainer(entry.File);
        var (_, stdout, stderr) = entry.Expect.Password is { } password
            ? await referee.RunAsync("qpdf", "--show-encryption", $"--password={password}", path)
            : await referee.RunAsync("qpdf", "--show-encryption", path);

        return stdout + stderr;
    }

    /// <summary>Validates a document as the corpus's own tests do, encrypted or not.</summary>
    private static PdfValidationReport Validate(CorpusDocument entry)
    {
        using var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.Read(entry.File));
        return new PdfValidator().Validate(document);
    }

    [GeneratedRegex(@"^P = (-?\d+)$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Permissions();

    [GeneratedRegex(@"^R = \d+$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex Revision();
}
