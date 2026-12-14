using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The trailer's file identifier, <c>/ID</c>, of M02's fifth slice: required of an encrypted document and of a PDF 2.0
/// file (<c>metadata.id-missing</c>), an array of two byte strings, direct in an encrypted document
/// (<c>metadata.id-invalid</c>).
/// </summary>
public class FileIdentifierRuleTests
{
    [Fact]
    public void An_encrypted_document_without_an_id_is_a_warning_at_the_trailer()
    {
        var file = SecurityRuleTests.Encrypted(SecurityRuleTests.Rc4, trailer: string.Empty);

        var finding = SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataIdMissing);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "trailer"));
        finding.Message.Should().Be(
            "The trailer gives /Encrypt and no /ID, which ISO 32000-1 requires of an encrypted document (Table 15): the standard security handler computes the document's key from it.");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("/ID null")]
    [InlineData("/ID 9 0 R")]
    public void An_id_that_reads_as_null_is_none(string id)
    {
        var report = SecurityRuleTests.Validate(SecurityRuleTests.Encrypted(SecurityRuleTests.Rc4, trailer: id));

        SecurityRuleTests.Single(report, PdfValidationRuleIds.MetadataIdMissing);
        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdInvalid);
    }

    [Fact]
    public void An_encrypt_entry_that_is_no_dictionary_still_asks_for_an_id()
    {
        // Table 15 requires /ID "if an Encrypt entry is present", whatever the entry is.
        var report = SecurityRuleTests.Validate(SecurityRuleTests.Encrypted("42", encrypt: "/Standard", trailer: string.Empty));

        report.Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.MetadataIdMissing);
    }

    [Fact]
    public void A_pdf_2_0_file_without_an_id_is_a_warning()
    {
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace("%PDF-1.7", "%PDF-2.0", StringComparison.Ordinal));

        var finding = SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataIdMissing);
        finding.Message.Should().Be("The trailer gives no /ID, which ISO 32000-2 requires of a file that declares PDF 2.0 (Table 15).");
    }

    [Fact]
    public void An_unencrypted_file_before_pdf_2_0_may_go_without_an_id()
    {
        SecurityRuleTests.Validate(PdfTemplate.Build(PdfTemplate.Sound)).Findings.Should().BeEmpty();
    }

    [Fact]
    public void An_update_whose_trailer_leaves_out_the_id_an_older_one_gives_is_a_warning_at_the_newest_trailer()
    {
        // An update's trailer repeats every entry of the one before but /Prev (7.5.6): poppler reads the newest trailer alone,
        // and cannot decrypt without the identifier.
        var file = Updated(olderTrailer: SecurityRuleTests.IdEntry);

        var finding = SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataIdMissing);
        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "trailer", occurrence: 2));
        finding.Message.Should().Be(
            "The newest trailer gives no /ID, which an older trailer gives: ISO 32000-1 has an update's trailer repeat it (7.5.6), and a reader that reads the newest trailer alone has no identifier, from which the standard security handler's revisions before 5 compute the key.");
    }

    [Fact]
    public void An_unencrypted_update_may_leave_the_id_to_an_older_trailer()
    {
        var file = Updated(olderTrailer: SecurityRuleTests.IdEntry, encrypt: string.Empty);

        SecurityRuleTests.Validate(file).Findings.Should().BeEmpty();
    }

    [Fact]
    public void An_update_that_repeats_the_id_is_sound()
    {
        SecurityRuleTests.Validate(Updated(olderTrailer: SecurityRuleTests.IdEntry, newestTrailer: SecurityRuleTests.IdEntry)).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_newest_trailer_whose_table_gave_no_index_is_not_held_to_repeating_the_id()
    {
        // The newest table holds no subsection and its /Prev names nothing: the index is the rebuild's, its /ID merged from the
        // older trailer the rebuild found, and no chain gives a newest trailer a reader would read alone.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, SecurityRuleTests.Rc4),
        };
        file.Table(5, rows, "/Size 5 /Root 1 0 R /Encrypt 4 0 R " + SecurityRuleTests.IdEntry);
        var newest = file.Position.ToString(System.Globalization.CultureInfo.InvariantCulture);
        file.Raw("xref\n0 0\ntrailer\n<< /Size 5 /Root 1 0 R /Encrypt 4 0 R /Prev 99999 >>\nstartxref\n" + newest + "\n%%EOF\n");

        SecurityRuleTests.Validate(file.Bytes).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdMissing);
    }

    [Fact]
    public void A_trailer_a_rebuild_found_at_the_file_s_first_byte_is_judged()
    {
        // The rebuild's trailer lies at offset 0, before the header: it is the file's, and gives no /ID.
        var body = PdfTemplate.Sound.Replace("%PDF-1.7", "%PDF-2.0", StringComparison.Ordinal);
        var file = System.Text.Encoding.ASCII.GetBytes("trailer\n<< /Size 4 /Root 1 0 R >>\n" + body[..body.IndexOf("xref", StringComparison.Ordinal)]);

        var finding = SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataIdMissing);
        finding.Location.Position.Should().Be(0);
    }

    [Fact]
    public void A_trailer_a_rebuild_made_from_none_the_file_holds_is_not_judged()
    {
        // A PDF 2.0 file truncated past its table and trailer: the rebuild's trailer holds what it found, no /ID among it, and
        // the truncation is the fault (file.startxref-missing).
        var whole = PdfTemplate.Build(PdfTemplate.Sound.Replace("%PDF-1.7", "%PDF-2.0", StringComparison.Ordinal)
            .Replace("/Root 1 0 R", "/Root 1 0 R " + SecurityRuleTests.IdEntry, StringComparison.Ordinal));
        var cut = whole.AsSpan(0, (int)PdfTemplate.OffsetOf(whole, "xref")).ToArray();

        SecurityRuleTests.Validate(cut).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdMissing);
    }

    [Fact]
    public void An_id_is_not_asked_for_where_a_limit_kept_a_trailer_unread()
    {
        // The older section the limit leaves unread may give it, as it does in the file above.
        var file = Updated(olderTrailer: string.Empty);

        SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataIdMissing);
        SecurityRuleTests.Validate(file, PdfReaderLimits.Default with { MaxXRefSectionCount = 1 }).Findings
            .Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdMissing);
    }

    [Theory]
    [InlineData("/ID (abc)", "The trailer's /ID is a string, not an array of two byte strings.")]
    [InlineData("/ID [<00>]", "The trailer's /ID is an array of 1 element, not of two byte strings.")]
    [InlineData("/ID [<00> <01> <02>]", "The trailer's /ID is an array of 3 elements, not of two byte strings.")]
    [InlineData("/ID [<00> 5]", "The trailer's /ID holds a number as element 1, not a byte string.")]
    [InlineData("/ID [/A <00>]", "The trailer's /ID holds a name as element 0, not a byte string.")]
    [InlineData("/ID 6 0 R", "The trailer's /ID is written as a reference to object 6, where the trailer gives /Encrypt: ISO 32000-2 then makes the identifier direct, an indirect object's strings being encrypted.")]
    [InlineData("/ID [7 0 R <00>]", "The trailer's /ID writes element 0 as a reference, where the trailer gives /Encrypt: ISO 32000-2 then makes the identifier direct, an indirect object's strings being encrypted.")]
    public void An_id_that_is_not_two_direct_byte_strings_is_a_warning_at_the_trailer(string id, string message)
    {
        var file = WithObjects(SecurityRuleTests.Rc4, id);

        var finding = SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataIdInvalid);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "trailer"));
        finding.Message.Should().Be(message);
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void An_unencrypted_document_may_write_its_id_as_references()
    {
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 4 /Root 1 0 R /ID 3 0 R", StringComparison.Ordinal)
            .Replace("<< /Type /Page /Parent", "[<00> <01>] << /Type /Page /Parent", StringComparison.Ordinal));

        // Object 3 reads as the array, its dictionary a token past its value: object.endobj-missing's, not the identifier's.
        SecurityRuleTests.Validate(file).Findings.Should().NotContain(finding => finding.RuleId.Value.StartsWith("metadata.", StringComparison.Ordinal));
    }

    [Fact]
    public void An_id_written_in_a_trailer_a_limit_cut_is_not_judged()
    {
        // The trailer, longer than the window its table was read through, is cut inside /ID: what the array holds past the
        // cut is unknown (ADR 34). Read whole, it holds three elements.
        var file = SecurityRuleTests.Encrypted(SecurityRuleTests.Rc4, trailer: "/ID [<00> (" + new string('x', 400) + ") <01>]");

        SecurityRuleTests.Single(SecurityRuleTests.Validate(file), PdfValidationRuleIds.MetadataIdInvalid);
        SecurityRuleTests.Validate(file, PdfReaderLimits.Default with { MaxTrailerLength = 300, MaxXRefSectionLength = 160 }).Findings
            .Should().NotContain(finding => finding.RuleId.Value.StartsWith("metadata.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/ID [(", ") <01> <02>]", "metadata.id-invalid")]
    [InlineData("/Encrypt << /Filter /Standard /V 2 /R 3 /Length 128 /P 0 /Pad (", ") >> " + SecurityRuleTests.IdEntry, "security.permissions-invalid")]
    [InlineData("/Pad (", ")", "metadata.id-missing")]
    public void A_value_a_trailer_limit_cut_is_not_judged_nor_is_what_the_cut_trailer_lacks(string written, string after, string judgedWhole)
    {
        // MaxTrailerLength cuts the trailer inside the value written in it: what lies past the cut — the rest of /ID, the
        // encryption dictionary's other values, an /ID after the padding — is unknown (ADR 34). Read whole, each is judged.
        // Cut, /ID keeps one element, a string, which read as written would be faulted for its length.
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace("%PDF-1.7", "%PDF-2.0", StringComparison.Ordinal).Replace(
            "<< /Size 4 /Root 1 0 R >>", $"<< /Size 4 /Root 1 0 R {written}{new string('x', 400)}{after} >>", StringComparison.Ordinal));
        var limits = PdfReaderLimits.Default with { MaxTrailerLength = 300, MaxXRefSectionLength = 128 };

        SecurityRuleTests.Validate(file).Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.Create(judgedWhole));
        SecurityRuleTests.Validate(file, limits).Findings.Select(finding => finding.RuleId).Should().NotContain(PdfValidationRuleId.Create(judgedWhole));
    }

    [Fact]
    public void An_id_is_not_asked_for_where_a_limit_cut_the_trailer_of_a_table_read_in_a_stream_s_place()
    {
        // The table's /XRefStm names a classic table, read in the stream's place, whose trailer MaxTrailerLength cuts: it may
        // give the /ID past the cut.
        var file = new HandWrittenFile(version: "2.0");
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
        };
        var named = file.Table(4, rows, "/Size 4 /Pad (" + new string('x', 400) + ")");
        file.Table(4, rows, "/Size 4 /Root 1 0 R /XRefStm " + named.ToString(System.Globalization.CultureInfo.InvariantCulture));

        SecurityRuleTests.Validate(file.Bytes).Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.MetadataIdMissing);
        SecurityRuleTests.Validate(file.Bytes, PdfReaderLimits.Default with { MaxTrailerLength = 300, MaxXRefSectionLength = 160 }).Findings
            .Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdMissing);
    }

    [Fact]
    public void An_id_naming_an_object_a_limit_cut_is_not_judged()
    {
        // Object 4 holds three elements whole, and MaxObjectLength cuts it inside the first: what follows is unknown.
        var padded = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /ID 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("xref\n", "4 0 obj\n[(" + new string('x', 400) + ") <01> <02>]\nendobj\nxref\n", StringComparison.Ordinal));

        SecurityRuleTests.Single(SecurityRuleTests.Validate(padded), PdfValidationRuleIds.MetadataIdInvalid);
        SecurityRuleTests.Validate(padded, PdfReaderLimits.Default with { MaxObjectLength = 128 }).Findings
            .Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdInvalid);
    }

    [Theory]
    [InlineData("/ID 4 0 R", "[<00> <01>]")]
    [InlineData("/ID [4 0 R <01>]", "<00>")]
    public void An_id_naming_an_object_a_limit_cut_before_its_value_is_neither_missing_nor_invalid(string id, string value)
    {
        // MaxObjectLength cuts object 4 before its value, which reads as null: what lies past the cut may be the identifier.
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace("%PDF-1.7", "%PDF-2.0", StringComparison.Ordinal)
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R " + id, StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("endobj\nxref\n", "endobj\n4 0 obj\n" + new string(' ', 2000) + value + "\nendobj\nxref\n", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Should().NotContain(finding => finding.RuleId.Value.StartsWith("metadata.id-", StringComparison.Ordinal));
        SecurityRuleTests.Validate(file, PdfReaderLimits.Default with { MaxObjectLength = 1024 }).Findings
            .Should().NotContain(finding => finding.RuleId.Value.StartsWith("metadata.id-", StringComparison.Ordinal));
    }

    [Fact]
    public void An_id_is_not_asked_for_where_a_limit_left_objects_out_of_an_index_rebuilt_at_opening()
    {
        // startxref names the header, so the index is rebuilt as the document opens; MaxIndexEntries leaves objects out of
        // it, and a cross-reference stream among them may give the /ID.
        var file = PdfTemplate.Build(PdfTemplate.Sound.Replace("%PDF-1.7", "%PDF-2.0", StringComparison.Ordinal)
            .Replace("startxref\n{xref:1}", "startxref\n0", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Select(finding => finding.RuleId).Should().Contain(PdfValidationRuleId.MetadataIdMissing);
        SecurityRuleTests.Validate(file, PdfReaderLimits.Default with { MaxIndexEntries = 2 }).Findings
            .Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdMissing);
    }

    /// <summary>
    /// Writes an encrypted document whose trailer gives <paramref name="id"/>, object 6 holding an array of two strings and
    /// object 7 a string.
    /// </summary>
    [Fact]
    public void A_pdf_2_0_file_whose_trailer_is_no_dictionary_gives_no_id()
    {
        // The chain reads its section, whose trailer is not one: no trailer stands, and a PDF 2.0 file lacks its /ID.
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("%PDF-1.7", "%PDF-2.0", StringComparison.Ordinal)
            .Replace("trailer\n<< /Size 4 /Root 1 0 R >>", "trailer\n42", StringComparison.Ordinal));

        SecurityRuleTests.Validate(file).Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.MetadataIdMissing);
    }

    private static byte[] WithObjects(string dictionary, string id)
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, dictionary),
            [6] = file.Object(6, "[<00> <01>]"),
            [7] = file.Object(7, "<00>"),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R /Encrypt 4 0 R " + id);
        return file.Bytes;
    }

    /// <summary>
    /// Writes an encrypted document and an incremental update of it whose trailer gives <paramref name="newestTrailer"/>, no
    /// <c>/ID</c> by default, the original's trailer giving <paramref name="olderTrailer"/>.
    /// </summary>
    private static byte[] Updated(string olderTrailer, string encrypt = "/Encrypt 4 0 R", string newestTrailer = "")
    {
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, SecurityRuleTests.Rc4),
        };
        var original = file.Table(5, rows, "/Size 5 /Root 1 0 R " + encrypt + " " + olderTrailer);
        rows[3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>");
        file.Table(5, rows, "/Size 5 /Root 1 0 R " + encrypt + " " + newestTrailer + " /Prev " + original.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return file.Bytes;
    }
}
