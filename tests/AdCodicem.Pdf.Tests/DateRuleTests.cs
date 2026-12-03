using System.Text;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// <c>metadata.date-malformed</c>, M02's fifth slice: every value the Arlington model types as a date is one, in a form
/// readers accept — ISO 32000-1's, and what poppler reads besides.
/// </summary>
public class DateRuleTests
{
    [Theory]
    [InlineData("D:20261203184500+01'00'")]
    [InlineData("D:20261203184500Z")]
    [InlineData("D:20261203184500Z'")]
    [InlineData("D:20261203184500")]
    [InlineData("D:2026")]
    [InlineData("20261203184500")]
    [InlineData("D:20261203184500 ")]
    [InlineData("D:20261203184500Z\0")]
    [InlineData("D:20261203184500+05:30")]
    [InlineData("D:19991231235960Z")]
    [InlineData("D:20044228114208")]
    [InlineData("D:2026-12-03")]
    [InlineData("D:26")]
    [InlineData("D: 2026")]
    [InlineData("D:191000329144121")]
    [InlineData("D:19150101000000+01'00'")]
    public void A_date_poppler_reads_is_one(string date)
    {
        // poppler reads a year, then what fields follow, checks no range and ignores what is left; a year below 1930 in a
        // string past 14 characters is Distiller 3's 19100, read as such.
        DateSyntax.IsDate(Encoding.ASCII.GetBytes(date)).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("D")]
    [InlineData("D:")]
    [InlineData("D:0000")]
    [InlineData("D:-2026")]
    [InlineData("D:19x00329144121xx")]
    [InlineData("Fri, Jan 20, 1995")]
    [InlineData("Tuesday, July 28, 1998 4:00:09 PM")]
    public void A_date_poppler_cannot_read_is_not_one(string date)
    {
        // No year, a year of 0 or less, a 19100 whose seven fields do not all read, words.
        DateSyntax.IsDate(Encoding.ASCII.GetBytes(date)).Should().BeFalse();
    }

    [Fact]
    public void A_date_written_as_a_text_string_is_read_as_its_ascii_characters()
    {
        var utf16 = (byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("D:20261203")];
        var utf8 = (byte[])[0xEF, 0xBB, 0xBF, .. Encoding.ASCII.GetBytes("D:20261203")];
        var accented = (byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("éD:2026")];
        var words = (byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("janvier")];

        DateSyntax.IsDate(utf16).Should().BeTrue();
        DateSyntax.IsDate(utf8).Should().BeTrue();
        DateSyntax.IsDate(accented).Should().BeTrue("poppler drops a character outside ASCII before it reads");
        DateSyntax.IsDate(words).Should().BeFalse();
    }

    [Theory]
    [InlineData(254, true)]
    [InlineData(255, false)]
    public void Only_a_string_s_first_256_bytes_are_looked_at(int dropped, bool date)
    {
        // Characters poppler drops cost no more than a date: of "2004" behind them, past 256 bytes, less than a year is seen.
        var bytes = (byte[])[.. Enumerable.Repeat((byte)0x80, dropped), .. "2004"u8.ToArray()];

        DateSyntax.IsDate(bytes).Should().Be(date);
    }

    [Fact]
    public void A_malformed_date_of_the_document_information_is_a_warning_at_its_object()
    {
        var report = Validate("<< /CreationDate (Fri, Jan 20, 1995) /ModDate (D:20261203) >>");

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleIds.MetadataDateMalformed);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        finding.Message.Should().Be(
            "Object 4 0, a DocInfo in the Arlington model, has /CreationDate as the string (Fri, Jan 20, 1995), which no reader reads as a date: ISO 32000-1 writes one D:YYYYMMDDHHmmSSOHH'mm (7.9.4).");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void A_key_the_model_also_allows_any_text_string_for_is_not_judged()
    {
        // An annotation's /M is a date or a text string (Table 168): "yesterday" is a text string.
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace(
            "/Resources << >> >>", "/Resources << >> /Annots [<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /M (yesterday) /CreationDate (soon) >>] >>", StringComparison.Ordinal));

        SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataDateMalformed).Message.Should().Contain("/CreationDate as the string (soon)");
    }

    [Fact]
    public void An_encrypted_document_s_dates_are_not_judged()
    {
        // Its strings are ciphertext before M16.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, SecurityRuleTests.Rc4),
            [5] = file.Object(5, "<< /CreationDate <8F2A41C3> >>"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R /Info 5 0 R /Encrypt 4 0 R " + SecurityRuleTests.IdEntry);

        SecurityRuleTests.Validate(file.Bytes).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/Encrypt 42")]
    [InlineData("/Encrypt /Standard")]
    public void A_document_whose_trailer_gives_an_encrypt_however_damaged_has_its_dates_unjudged(string encrypt)
    {
        // Damage may leave the document read as unencrypted while its strings are ciphertext (#514).
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /Info 4 0 R " + encrypt, StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("endobj\nxref\n", "endobj\n4 0 obj\n<< /CreationDate (never) >>\nendobj\nxref\n", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed);
    }

    [Theory]
    [InlineData("<8F2A41C3>", false)]
    [InlineData("(never)", true)]
    public void After_a_rebuild_a_date_that_may_be_ciphertext_is_unjudged(string date, bool judged)
    {
        // The rebuild may have lost the trailer that gave /Encrypt: a string with bytes outside printable ASCII may be
        // ciphertext; words are words.
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /Info 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("endobj\nxref\n", "endobj\n4 0 obj\n<< /CreationDate " + date + " >>\nendobj\nxref\n", StringComparison.Ordinal)
            .Replace("startxref\n{xref:1}", "startxref\n0", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Any(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed).Should().Be(judged);
    }

    [Fact]
    public void Many_malformed_dates_of_one_kind_are_one_finding_counting_them()
    {
        var annotations = string.Join(" ", Enumerable.Range(0, 3).Select(_ => "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /CreationDate (never) >>"));
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace("/Resources << >> >>", "/Resources << >> /Annots [" + annotations + "] >>", StringComparison.Ordinal));

        SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataDateMalformed).Message.Should().Contain("; 3 objects give /CreationDate such a date, the first");
    }

    private static PdfValidationReport Validate(string info) =>
        SecurityRuleTests.Validate(PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /Info 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("endobj\nxref\n", "endobj\n4 0 obj\n" + info + "\nendobj\nxref\n", StringComparison.Ordinal)));
}
