using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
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
    [InlineData("26")]
    [InlineData("D:5")]
    [InlineData("D:0001")]
    [InlineData("2026xxxxxxxxxxx")]
    [InlineData("1930xxxxxxxxxxx")]
    [InlineData("1915xxxxxxxxxx")]
    [InlineData("D:02-150101000000")]
    [InlineData("D:001000101000000")]
    public void A_date_poppler_reads_is_one(string date)
    {
        // poppler reads a year, then what fields follow, checks no range and ignores what is left; a year below 1930 in a
        // string past 14 characters is Distiller 3's 19100, read as such, its century and years summed whatever their sign.
        // Two characters at least, a year of one digit, 1930 and 14 characters the edges of the work-around.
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
    [InlineData("5")]
    [InlineData("1929xxxxxxxxxxx")]
    [InlineData("1915xxxxxxxxxxx")]
    [InlineData("191550xxxxxxxxx")]
    [InlineData("D:1910003291441xx")]
    public void A_date_poppler_cannot_read_is_not_one(string date)
    {
        // No year, a year of 0 or less, a 19100 whose seven fields do not all read — its year of four digits first, its
        // seventh field last —, words, a single character.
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

    [Fact]
    public void A_text_string_of_any_length_or_parity_is_read_without_overrunning()
    {
        // Past 64 characters nothing more is kept; a UTF-16BE string whose last byte is alone ends before it; a character
        // from U+0080 up is dropped, U+0080 itself among them.
        var longAscii = Encoding.ASCII.GetBytes("D:2026" + new string('x', 100));
        var longUtf16 = (byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes("D:2026" + new string('x', 100))];
        var odd = (byte[])[0xFE, 0xFF, 0x00, 0x32, 0x00, 0x30, 0x00];
        var dropped = (byte[])[0xFE, 0xFF, 0x00, 0x80, .. Encoding.BigEndianUnicode.GetBytes("2026")];

        DateSyntax.IsDate(longAscii).Should().BeTrue();
        DateSyntax.IsDate(longUtf16).Should().BeTrue();
        DateSyntax.IsDate(odd).Should().BeTrue();
        DateSyntax.IsDate(dropped).Should().BeTrue();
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
    public void A_long_malformed_date_is_quoted_cut_with_its_unprintable_bytes_shown_as_dots()
    {
        var report = Validate("<< /CreationDate (" + new string('x', 70) + "\\001) >>");

        var message = report.Findings.Should().ContainSingle().Which.Message;
        message.Should().Contain("(" + new string('x', 64) + "…)");
        Validate("<< /CreationDate (never\\001) >>").Findings.Should().ContainSingle().Which.Message.Should().Contain("(never·)");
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
    [InlineData("<1F1F>", false)]
    [InlineData("<7F7F>", false)]
    [InlineData("(no date)", true)]
    [InlineData("(~~)", true)]
    [InlineData("<FEFF0078>", true)]
    [InlineData("<EFBBBF78>", true)]
    [InlineData("<FE41>", false)]
    [InlineData("<EFBB41>", false)]
    public void After_a_rebuild_a_date_that_may_be_ciphertext_is_unjudged(string date, bool judged)
    {
        // The rebuild may have lost the trailer that gave /Encrypt: a string with bytes outside printable ASCII — from 0x20
        // to 0x7E — may be ciphertext; words are words, and so is a text string behind its byte order mark.
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /Info 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("endobj\nxref\n", "endobj\n4 0 obj\n<< /CreationDate " + date + " >>\nendobj\nxref\n", StringComparison.Ordinal)
            .Replace("startxref\n{xref:1}", "startxref\n0", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Any(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed).Should().Be(judged);
    }

    [Fact]
    public void Without_a_rebuild_a_date_of_bytes_outside_printable_ascii_is_judged()
    {
        // Only a rebuild may have lost the trailer that gave /Encrypt: an index read whole says the document is unencrypted.
        Validate("<< /CreationDate <8F2A41C3> >>").Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed);
    }

    [Fact]
    public void An_index_rebuilt_at_opening_whose_trailer_gives_an_encrypt_has_its_dates_unjudged()
    {
        // No section is read, and the trailer the rebuild found gives the damaged /Encrypt (#514).
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /Info 4 0 R /Encrypt 42", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("endobj\nxref\n", "endobj\n4 0 obj\n<< /CreationDate (never) >>\nendobj\nxref\n", StringComparison.Ordinal)
            .Replace("startxref\n{xref:1}", "startxref\n0", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed);
    }

    [Fact]
    public void An_update_that_leaves_out_the_encrypt_an_older_trailer_gives_has_its_dates_unjudged()
    {
        // The older section's trailer gives /Encrypt, damaged: the document reads as unencrypted, its strings may not be.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, "<< /CreationDate (never) >>"),
        };
        var original = file.Table(5, rows, "/Size 5 /Root 1 0 R /Info 4 0 R /Encrypt 42");
        file.Table(5, rows, "/Size 5 /Root 1 0 R /Info 4 0 R /Prev " + original.ToString(System.Globalization.CultureInfo.InvariantCulture));

        SecurityRuleTests.Validate(file.Bytes).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed);
    }

    [Fact]
    public void A_key_the_model_also_allows_any_string_for_is_not_judged()
    {
        // A trap network annotation's /M is a date or any string, as the Arlington model types it.
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace(
            "/Resources << >> >>", "/Resources << >> /Annots [<< /Type /Annot /Subtype /TrapNet /Rect [0 0 1 1] /M (yesterday) >>] >>", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed);
    }

    [Fact]
    public void Many_malformed_dates_of_one_kind_are_one_finding_counting_them()
    {
        var annotations = string.Join(" ", Enumerable.Range(0, 3).Select(_ => "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /CreationDate (never) >>"));
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace("/Resources << >> >>", "/Resources << >> /Annots [" + annotations + "] >>", StringComparison.Ordinal));

        SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataDateMalformed).Message.Should().Contain("; 3 objects give /CreationDate such a date, the first");
    }

    [Fact]
    public void A_string_a_rebuild_puts_where_the_walk_typed_an_integer_is_not_judged_as_a_date()
    {
        // The walk types object 4, an integer, from its index; /ACMF asks for an object the index lacks, the index is rebuilt,
        // and object 4 is read again as the string a later definition gives. /Rotate is no date, whatever the string says.
        var template = Template(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /ACME 4 0 R /ACMF 9 0 R /MediaBox [0 0 595 842] /Resources << >> /Rotate 4 0 R >>",
            "90").Replace("/Root 1 0 R", "/Root 1 0 R /Prev 999999", StringComparison.Ordinal) + "4 0 obj\n(x)\nendobj\n";
        using var document = new PdfReader().Open(PdfTemplate.Build(template));

        ArlingtonWalk.Run(document, PageTreeWalk.Run(document)).DatesMalformed.Should().BeEmpty();
    }

    [Fact]
    public void A_cross_reference_stream_left_unread_whose_dictionary_gives_an_encrypt_leaves_the_dates_unjudged()
    {
        // The stream is malformed and not typed /XRef: the rebuild merges nothing of its dictionary, whose /Encrypt only the
        // section's own trailer keeps.
        var body = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n"
            + "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> /Annots [<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /CreationDate (soon) >>] >>\nendobj\n";
        var at = body.Length;
        body += "5 0 obj\n<< /Size 6 /W 8 0 R /Root 1 0 R /Encrypt << /Filter /Standard /V 1 /R 2 /O <00> /U <00> /P -4 >> /Length 4 >>\nstream\nAAAA\nendstream\nendobj\n"
            + "startxref\n" + at.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n";

        SecurityRuleTests.Validate(Encoding.ASCII.GetBytes(body)).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed);
    }

    [Fact]
    public void A_document_opened_encrypted_has_its_dates_unjudged_whatever_its_trailer_now_holds()
    {
        // The caller may take /Encrypt out of the trailer the document hands it: its strings stay ciphertext.
        var template = Template(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << >> /Annots [<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] /CreationDate <8F2A41C3> >>] >>",
            "<< /Filter /Standard /V 1 /R 2 /O <" + new string('0', 64) + "> /U <" + new string('0', 64) + "> /P -4 >>")
            .Replace("/Root 1 0 R", "/Root 1 0 R /Encrypt 4 0 R /ID [<01> <01>]", StringComparison.Ordinal);
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(PdfTemplate.Build(template));
        document.Trailer.RemoveEntry(PdfName.Encrypt);

        new PdfValidator().Validate(document).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleIds.MetadataDateMalformed);
    }

    private static string Template(params string[] bodies)
    {
        var text = new StringBuilder("%PDF-1.7\n");

        for (var index = 0; index < bodies.Length; index++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{index + 1} 0 obj\n{bodies[index]}\nendobj\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"xref\n0 {bodies.Length + 1}\n{{free}}\n");

        for (var index = 0; index < bodies.Length; index++)
        {
            text.Append(CultureInfo.InvariantCulture, $"{{row:{index + 1}}}\n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {bodies.Length + 1} /Root 1 0 R >>\nstartxref\n{{xref:1}}\n%%EOF\n");
        return text.ToString();
    }

    private static PdfValidationReport Validate(string info) =>
        SecurityRuleTests.Validate(PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /Info 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("endobj\nxref\n", "endobj\n4 0 obj\n" + info + "\nendobj\nxref\n", StringComparison.Ordinal)));
}
