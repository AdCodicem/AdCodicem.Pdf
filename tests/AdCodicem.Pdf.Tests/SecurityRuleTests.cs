using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The <c>security</c> family of M02's fifth slice — the encryption dictionary, the permissions and the security handler —
/// and the trailer's <c>/ID</c> of the <c>metadata</c> family: each rule on a file that breaks it, a sound file, and a file
/// that is unusual and legal.
/// </summary>
public class SecurityRuleTests
{
    /// <summary>A file identifier of two byte strings of 16 bytes.</summary>
    internal const string IdEntry = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

    private static readonly string Bytes32 = "<" + new string('A', 64) + ">";
    private static readonly string Bytes48 = "<" + new string('B', 96) + ">";
    private static readonly string Bytes16 = "<" + new string('C', 32) + ">";

    /// <summary>The standard security handler's dictionary, revision 3, RC4 with a 128-bit key.</summary>
    internal static readonly string Rc4 = $"<< /Filter /Standard /V 2 /R 3 /Length 128 /O {Bytes32} /U {Bytes32} /P -1028 >>";

    private static readonly string Rc440 = $"<< /Filter /Standard /V 1 /R 2 /O {Bytes32} /U {Bytes32} /P -4 >>";

    private static readonly string Aes128 =
        $"<< /Filter /Standard /V 4 /R 4 /Length 128 /CF << /StdCF << /Type /CryptFilter /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >> /StmF /StdCF /StrF /StdCF /O {Bytes32} /U {Bytes32} /P -1028 >>";

    private static readonly string Aes256 =
        $"<< /Filter /Standard /V 5 /R 6 /Length 256 /CF << /StdCF << /Type /CryptFilter /CFM /AESV3 /AuthEvent /DocOpen /Length 32 >> >> /StmF /StdCF /StrF /StdCF /O {Bytes48} /U {Bytes48} /OE {Bytes32} /UE {Bytes32} /Perms {Bytes16} /P -1028 >>";

    public static TheoryData<string, string> SoundDictionaries => new()
    {
        { "RC4, 40 bits", Rc440 },
        { "RC4, 128 bits", Rc4 },
        { "AES, 128 bits", Aes128 },
        { "AES, 256 bits, with the /Length Acrobat writes", Aes256 },
        { "/P written unsigned", Rc4.Replace("/P -1028", "/P 4294966268", StringComparison.Ordinal) },
        { "the public-key handler, told by its /SubFilter", "<< /Filter /Adobe.PubSec /SubFilter /adbe.pkcs7.s4 /V 2 /Length 128 /Recipients [<00>] >>" },
        { "the public-key handler, PKCS#7 s3", "<< /Filter /Adobe.PubSec /SubFilter /adbe.pkcs7.s3 /V 2 /Length 128 /Recipients [<00>] >>" },
        { "the public-key handler, PKCS#7 s5, its crypt filter's method left to its default", "<< /Filter /Adobe.PubSec /SubFilter /adbe.pkcs7.s5 /V 4 /CF << /DefaultCryptFilter << /Recipients [<00>] >> >> /StmF /DefaultCryptFilter /StrF /DefaultCryptFilter >>" },
    };

    [Theory]
    [MemberData(nameof(SoundDictionaries))]
    public void A_sound_encryption_dictionary_gives_no_finding(string what, string dictionary)
    {
        Validate(Encrypted(dictionary)).Findings.Should().BeEmpty(what);
    }

    [Theory]
    [InlineData("/Standard", "The trailer's /Encrypt is a name, not an encryption dictionary: the reader reads the document as unencrypted.")]
    [InlineData("[1 2]", "The trailer's /Encrypt is an array, not an encryption dictionary: the reader reads the document as unencrypted.")]
    [InlineData("5 0 R", "The trailer's /Encrypt names object 5, which is a number, not an encryption dictionary: the reader reads the document as unencrypted.")]
    public void An_encrypt_entry_that_is_no_dictionary_is_a_warning(string written, string message)
    {
        // The reader reads the document as unencrypted (trailer.encrypt-invalid); a value other than null gives no key absent
        // (7.3.7) but a value of the wrong type.
        var report = Validate(Encrypted(dictionary: "42", encrypt: written));

        var finding = Single(report, PdfValidationRuleIds.SecurityEncryptionInvalid);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().Be(message);
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("null")]
    [InlineData("9 0 R")]
    public void An_encrypt_entry_that_reads_as_null_is_no_encryption_to_judge(string written)
    {
        // A key whose value is null is absent (7.3.7); a reference to nothing is object.reference-missing's, not the security
        // rules'. No /Encrypt asks for no /ID either.
        var report = Validate(Encrypted(dictionary: "42", encrypt: written, trailer: string.Empty));

        report.Findings.Where(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal) || finding.RuleId.Value.StartsWith("metadata.", StringComparison.Ordinal))
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("/V 2", "/V 0", "gives /V 0, which names no encryption algorithm ISO 32000 defines for use.")]
    [InlineData("/V 2", "/V 6", "gives /V 6, which names no encryption algorithm ISO 32000 defines for use.")]
    [InlineData("/Length 128", "/Length 129", "gives /Length 129, where /V 2 asks for a key length that is a multiple of 8 from 40 to 128 bits.")]
    [InlineData("/Length 128", "/Length 256", "gives /Length 256, where /V 2 asks for a key length that is a multiple of 8 from 40 to 128 bits.")]
    [InlineData("/Length 128", "/Length 32", "gives /Length 32, where /V 2 asks for a key length that is a multiple of 8 from 40 to 128 bits.")]
    [InlineData("/R 3", "/R 1", "gives /R 1, which names no revision of the standard security handler ISO 32000 defines.")]
    [InlineData("/R 3", "/R 7", "gives /R 7, which names no revision of the standard security handler ISO 32000 defines.")]
    [InlineData("/P -1028", "/P -1028 /OE <00>", "gives /OE as a string of 1 bytes, where revision 3 of the standard security handler gives it 32.")]
    public void A_value_iso_32000_does_not_define_is_a_warning_at_the_encryption_dictionary(string sound, string written, string message)
    {
        var finding = Single(Validate(Encrypted(Rc4.Replace(sound, written, StringComparison.Ordinal))), PdfValidationRuleIds.SecurityEncryptionInvalid);

        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(4), "the encryption dictionary is object 4");
        finding.Message.Should().Be("The encryption dictionary, object 4, " + message);
    }

    [Theory]
    [InlineData("/O {48}", "/O <AAAA>", "gives /O as a string of 2 bytes, where revision 6 of the standard security handler gives it 48.")]
    [InlineData("/Perms {16}", "/Perms <CCCC>", "gives /Perms as a string of 2 bytes, where revision 6 of the standard security handler gives it 16.")]
    [InlineData("/CFM /AESV3", "/CFM /AESV9", "gives the crypt filter /StdCF the method /AESV9, which ISO 32000 does not define.")]
    [InlineData("/AuthEvent /DocOpen", "/AuthEvent /PageOpen", "gives the crypt filter /StdCF the /AuthEvent /PageOpen, where ISO 32000 defines /DocOpen and /EFOpen.")]
    public void A_string_or_a_crypt_filter_iso_32000_does_not_define_is_a_warning(string sound, string written, string message)
    {
        var dictionary = Aes256.Replace(Expand(sound), written, StringComparison.Ordinal);

        Single(Validate(Encrypted(dictionary)), PdfValidationRuleIds.SecurityEncryptionInvalid).Message
            .Should().Be("The encryption dictionary, object 4, " + message);
    }

    [Fact]
    public void Version_6_asks_for_revision_7()
    {
        var dictionary = Aes256.Replace("/V 5 /R 6", "/V 6 /R 6", StringComparison.Ordinal).Replace("/AESV3", "/AESV4", StringComparison.Ordinal);

        Single(Validate(Encrypted(dictionary, version: "2.0")), PdfValidationRuleIds.SecurityEncryptionIncoherent).Message.Should().Be(
            "The encryption dictionary, object 4, gives /V 6 and /R 6, where /V 6 asks for revision 7 of the standard security handler.");
    }

    [Fact]
    public void Version_6_and_revision_7_are_iso_32000_s_in_a_pdf_2_0_file()
    {
        // ISO/TS 32003 adds them to ISO 32000-2, with the method /AESV4.
        var dictionary = Aes256.Replace("/V 5 /R 6", "/V 6 /R 7", StringComparison.Ordinal).Replace("/AESV3", "/AESV4", StringComparison.Ordinal);

        Validate(Encrypted(dictionary, version: "2.0")).Findings.Where(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal))
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData(Kind.Rc4, "/V 2 /R 3", "/V 2 /R 2", "gives /V 2 and /R 2, where /V 2 asks for revision 3 of the standard security handler.")]
    [InlineData(Kind.Rc4, "/V 2 /R 3", "/V 4 /R 3", "gives /V 4 and /R 3, where /V 4 asks for revision 4 of the standard security handler.")]
    [InlineData(Kind.Rc440, "/V 1 /R 2", "/V 1 /R 4", "gives /V 1 and /R 4, where /V 1 asks for revision 2 or 3 of the standard security handler.")]
    [InlineData(Kind.Aes256, "/V 5 /R 6", "/V 5 /R 4", "gives /V 5 and /R 4, where /V 5 asks for revision 5 or 6 of the standard security handler.")]
    [InlineData(Kind.Aes128, "/V 4 /R 4", "/V 4 /R 6", "gives /V 4 and /R 6, where /V 4 asks for revision 4 of the standard security handler.")]
    [InlineData(Kind.Rc440, "/V 1 /R 2", "/V 1 /R 2 /Length 128", "gives /V 1, which encrypts with a 40-bit key, and /Length 128.")]
    [InlineData(Kind.Rc4, "/V 2 /R 3", "/V 3 /R 4", "gives /V 3 and /R 4, where /V 3 asks for revision 3 of the standard security handler.")]
    [InlineData(Kind.Aes128, "/CF << /StdCF << /Type /CryptFilter /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >> ", "", "names the crypt filter /StdCF under /StmF, which its /CF does not give.")]
    [InlineData(Kind.Aes128, "/StmF /StdCF", "/StmF /Other", "names the crypt filter /Other under /StmF, which its /CF does not give.")]
    [InlineData(Kind.Aes128, "/CFM /AESV2", "/CFM /AESV3", "gives /V 4 and names under /StmF the crypt filter /StdCF, whose method /AESV3 uses a 256-bit key, which only a /V of 5 or more gives.")]
    [InlineData(Kind.Aes256, "/CFM /AESV3", "/CFM /AESV2", "gives /V 5 and names under /StmF the crypt filter /StdCF, whose method /AESV2 a /V of 5 or more does not use.")]
    [InlineData(Kind.Aes256, "/OE {32}", "", "gives /R 6 and no /OE, which that revision of the standard security handler requires.")]
    public void Values_that_disagree_are_a_warning_at_the_encryption_dictionary(Kind kind, string sound, string written, string message)
    {
        var dictionary = Of(kind);
        dictionary.Should().Contain(Expand(sound));

        var findings = Validate(Encrypted(dictionary.Replace(Expand(sound), written, StringComparison.Ordinal))).Findings
            .Where(finding => finding.RuleId == PdfValidationRuleId.SecurityEncryptionIncoherent).ToList();

        findings.Should().NotBeEmpty();
        findings[0].Severity.Should().Be(PdfValidationSeverity.Warning);
        findings[0].Location.Object.Should().Be(new PdfObjectId(4));
        findings[0].Message.Should().Be("The encryption dictionary, object 4, " + message);
    }

    [Theory]
    [InlineData("/V 1 /R 2", "/P -4", "/P -3392", "gives /R 2 and /P -3392, which clears some of bits 9 to 12: restrictions only revision 3 or later expresses (Table 21).")]
    [InlineData("/V 1 /R 2", "/P -4", "/P -260", "gives /R 2 and /P -260, which clears some of bits 9 to 12: restrictions only revision 3 or later expresses (Table 21).")]
    [InlineData("/V 1 /R 2", "/P -4", "/P -2147483648", "gives /R 2 and /P -2147483648, which clears some of bits 9 to 12: restrictions only revision 3 or later expresses (Table 21).")]
    public void Revision_2_with_restrictions_only_revision_3_expresses_is_incoherent(string sound, string permissions, string written, string message)
    {
        var dictionary = Rc440.Replace(sound, sound, StringComparison.Ordinal).Replace(permissions, written, StringComparison.Ordinal);

        Single(Validate(Encrypted(dictionary)), PdfValidationRuleIds.SecurityEncryptionIncoherent).Message.Should().Be("The encryption dictionary, object 4, " + message);
    }

    [Fact]
    public void Iso_ts_32003_s_method_under_a_version_below_6_says_which_version_uses_it()
    {
        var dictionary = Aes256.Replace("/AESV3", "/AESV4", StringComparison.Ordinal);

        Validate(Encrypted(dictionary, version: "2.0")).Findings.First(finding => finding.RuleId == PdfValidationRuleId.SecurityEncryptionIncoherent).Message.Should().Be(
            "The encryption dictionary, object 4, gives /V 5 and names under /StmF the crypt filter /StdCF, whose method /AESV4 is ISO/TS 32003's, which a /V of 6 uses.");
    }

    [Fact]
    public void Revision_2_with_permissions_no_32_bit_quantity_holds_is_not_incoherent()
    {
        // /P 4294967296 is security.permissions-invalid's: its low 32 bits, all clear, are no restriction the file wrote.
        var dictionary = Rc440.Replace("/P -4", "/P 4294967296", StringComparison.Ordinal);

        Validate(Encrypted(dictionary)).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SecurityEncryptionIncoherent);
    }

    [Fact]
    public void A_revision_6_password_entry_that_names_no_object_is_lacking()
    {
        // A reference to an object the file does not define reads as null (7.3.10): the entry is absent.
        var dictionary = Aes256.Replace("/OE " + Bytes32, "/OE 9 0 R", StringComparison.Ordinal);

        Single(Validate(Encrypted(dictionary)), PdfValidationRuleIds.SecurityEncryptionIncoherent).Message
            .Should().Be("The encryption dictionary, object 4, gives /R 6 and no /OE, which that revision of the standard security handler requires.");
    }

    [Fact]
    public void An_encryption_dictionary_whose_endobj_is_missing_is_not_judged()
    {
        // The object may be one a cut ended: what it gives — /P 0 here — may be what the cut left of it.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
        };
        rows[4] = file.Position;
        file.Raw("4 0 obj\n" + Rc4.Replace("/P -1028", "/P 0", StringComparison.Ordinal) + "\n");
        file.Table(5, rows, "/Size 5 /Root 1 0 R /Encrypt 4 0 R " + IdEntry);

        Validate(file.Bytes).Findings.Should().NotContain(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1.7", "/V 4 /R 4", "/AESV2", "/AESV4", PdfValidationRuleIds.SecurityEncryptionInvalid)]
    [InlineData("2.0", "/V 5 /R 6", "/AESV3", "/AESV4", PdfValidationRuleIds.SecurityEncryptionIncoherent)]
    public void A_method_is_judged_once_and_against_the_version_iso_ts_32003_pairs_it_with(string version, string pair, string sound, string written, string rule)
    {
        // An /AESV4 a PDF 1.7 file gives is undefined, security.encryption-invalid's alone; under a /V of 5 it is ISO/TS
        // 32003's method for a /V of 6.
        var dictionary = (pair == "/V 4 /R 4" ? Aes128 : Aes256).Replace(sound, written, StringComparison.Ordinal);

        Validate(Encrypted(dictionary, version: version)).Findings.Where(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal))
            .Select(finding => finding.RuleId).Distinct().Should().Equal(PdfValidationRuleId.Create(rule));
    }

    [Fact]
    public void An_encryption_dictionary_the_end_of_the_file_cuts_is_not_judged()
    {
        // The dictionary is the file's last object, cut inside /P: what the cut left — /P -1 of /P -1028 — is no value the
        // writer gave.
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
        };
        file.Table(5, rows, "/Size 5 /Root 1 0 R /Encrypt 4 0 R " + IdEntry);
        file.Raw("4 0 obj\n" + Rc4[..(Rc4.IndexOf("/P -1028", StringComparison.Ordinal) + 4)]);

        Validate(file.Bytes).Findings.Should().NotContain(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/CF 7 0 R", "<< /Pad (PAD) /StdCF << /CFM /AESV2 >> >>")]
    [InlineData("/O 7 0 R", "<414243 PAD>")]
    public void A_value_the_dictionary_names_in_an_object_a_limit_cut_is_not_judged(string entry, string seven)
    {
        var pad = new string('4', 400);
        var dictionary = Aes128.Replace("/CF << /StdCF << /Type /CryptFilter /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >>", entry.StartsWith("/CF", StringComparison.Ordinal) ? entry : "/CF << /StdCF << /Type /CryptFilter /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >>", StringComparison.Ordinal);
        dictionary = entry.StartsWith("/O", StringComparison.Ordinal) ? dictionary.Replace("/O " + Bytes32, entry, StringComparison.Ordinal) : dictionary;
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, dictionary),
            [7] = file.Object(7, seven.Replace("PAD", pad, StringComparison.Ordinal)),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R /Encrypt 4 0 R " + IdEntry);

        // Whole, /O is 202 bytes, which is judged; /CF gives /StdCF, which is coherent.
        var whole = Validate(file.Bytes).Findings.Select(finding => finding.RuleId).ToList();
        whole.Contains(PdfValidationRuleId.SecurityEncryptionInvalid).Should().Be(entry.StartsWith("/O", StringComparison.Ordinal));
        whole.Should().NotContain(PdfValidationRuleId.SecurityEncryptionIncoherent);
        Validate(file.Bytes, PdfReaderLimits.Default with { MaxObjectLength = 128 }).Findings
            .Should().NotContain(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Kind.Aes128, "/CF << /StdCF << /Type /CryptFilter /CFM /AESV2 /AuthEvent /DocOpen /Length 16 >> >>", "/CF 7 0 R", "<< /Pad (PAD) /StdCF << /CFM /AESV2 >> >>")]
    [InlineData(Kind.Aes128, "/O {32}", "/O 7 0 R", "<414243 PAD>")]
    [InlineData(Kind.Aes256, "/OE {32}", "/OE 7 0 R", "<414243 PAD>")]
    [InlineData(Kind.Aes256, "/OE {32}", "/OE 7 0 R", "BLANK<414243>")]
    public void A_value_in_an_object_a_limit_cuts_beside_a_whole_encryption_dictionary_is_not_judged(Kind kind, string sound, string entry, string seven)
    {
        // The dictionary fits the limit and the object it names does not: what that object holds past the cut — /StdCF, the
        // rest of a password string, a value the cut left nothing of — is unknown (ADR 34), and is neither judged nor taken
        // for absent.
        var dictionary = Of(kind);
        dictionary.Should().Contain(Expand(sound));
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, dictionary.Replace(Expand(sound), entry, StringComparison.Ordinal)),
            [7] = file.Object(7, seven.Replace("PAD", new string('4', 2000), StringComparison.Ordinal).Replace("BLANK", new string(' ', 2000), StringComparison.Ordinal)),
        };
        file.Table(8, rows, "/Size 8 /Root 1 0 R /Encrypt 4 0 R " + IdEntry);

        Validate(file.Bytes, PdfReaderLimits.Default with { MaxObjectLength = 1024 }).Findings
            .Should().NotContain(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal));
    }

    [Fact]
    public void Identity_and_the_crypt_filters_cf_gives_are_coherent()
    {
        var dictionary = Aes128.Replace("/StrF /StdCF", "/StrF /Identity /EFF /StdCF", StringComparison.Ordinal);

        Validate(Encrypted(dictionary)).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("65516", "gives /P 65516: it clears some of bits 13 to 32, reserved as 1 (Table 22).")]
    [InlineData("-3", "gives /P -3: it sets bit 1 or 2, reserved as 0 (Table 22).")]
    [InlineData("-193", "gives /P -193: it sets bit 1 or 2, reserved as 0, and clears bit 7 or 8, reserved as 1 (Table 22).")]
    [InlineData("0", "gives /P 0: it clears bit 7 or 8, reserved as 1, and clears some of bits 13 to 32, reserved as 1 (Table 22).")]
    [InlineData("4294967295", "gives /P 4294967295: it sets bit 1 or 2, reserved as 0 (Table 22).")]
    [InlineData("-2147483648", "gives /P -2147483648: it clears bit 7 or 8, reserved as 1, and clears some of bits 13 to 32, reserved as 1 (Table 22).")]
    [InlineData("4294967296", "gives /P 4294967296, which no 32-bit quantity holds (7.6.3.2).")]
    [InlineData("-2147483649", "gives /P -2147483649, which no 32-bit quantity holds (7.6.3.2).")]
    public void Permissions_that_break_table_22_are_a_warning_at_the_encryption_dictionary(string permissions, string message)
    {
        // A 16-bit writer, such as Acrobat Distiller 2 in 1996, leaves bits 17 to 32 clear (vendor/us-federal's IRS form).
        var finding = Single(
            Validate(Encrypted(Rc4.Replace("/P -1028", "/P " + permissions, StringComparison.Ordinal))),
            PdfValidationRuleIds.SecurityPermissionsInvalid);

        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        finding.Message.Should().Be("The encryption dictionary, object 4, " + message);
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("-4")]
    [InlineData("4294967292")]
    [InlineData("-3904")]
    [InlineData("4294963392")]
    public void Permissions_that_set_the_reserved_bits_as_table_22_writes_them_are_sound(string permissions)
    {
        // Bits 1 and 2 clear, 7, 8 and 13 to 32 set, written signed or unsigned: -4 is 0xFFFFFFFC, -3904 0xFFFFF0C0, the
        // reserved bits alone.
        Validate(Encrypted(Rc4.Replace("/P -1028", "/P " + permissions, StringComparison.Ordinal))).Findings.Should().BeEmpty();
    }

    [Fact]
    public void An_unknown_handler_is_information_and_its_dictionary_is_judged_by_table_20_alone()
    {
        // /P, /R and the password strings are the standard handler's (Table 21): another handler's dictionary may give them
        // otherwise, and is not judged by them.
        var report = Validate(Encrypted("<< /Filter /AcmeSecure /V 2 /Length 128 /R 99 /P 0 /O <00> >>"));

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.SecurityHandlerUnknown);
        finding.Severity.Should().Be(PdfValidationSeverity.Information);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
        finding.Message.Should().Be(
            "The encryption dictionary, object 4, names the security handler /AcmeSecure, which ISO 32000 does not define: only a reader that has it can decrypt the document.");
        finding.Remedy.Should().BeNull();
    }

    [Fact]
    public void An_unknown_handler_s_dictionary_is_still_held_to_table_20()
    {
        var report = Validate(Encrypted("<< /Filter /AcmeSecure /V 0 >>"));

        report.Findings.Select(finding => finding.RuleId).Should().Equal(
            PdfValidationRuleId.SecurityEncryptionInvalid, PdfValidationRuleId.SecurityHandlerUnknown);
    }

    [Fact]
    public void An_encryption_dictionary_written_in_the_trailer_is_located_at_the_trailer()
    {
        var file = Encrypted(dictionary: "42", encrypt: Rc4.Replace("/P -1028", "/P 0", StringComparison.Ordinal));

        var finding = Single(Validate(file), PdfValidationRuleIds.SecurityPermissionsInvalid);
        finding.Location.Object.Should().BeNull();
        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "trailer"));
        finding.Message.Should().StartWith("The encryption dictionary written in the trailer gives /P 0:");
    }

    [Fact]
    public void An_encryption_dictionary_a_limit_cut_is_not_judged()
    {
        // What the object holds past the cut is unknown, and the reader's limit.object report says so (ADR 34): its /P may
        // lie there, or the values it gives may read otherwise whole.
        var dictionary = Rc4.Replace("/P -1028", "/P 0 /V 0 /Pad (" + new string('x', 2000) + ")", StringComparison.Ordinal);
        var options = new PdfReaderOptions { ThrowOnEncrypted = false, Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } };

        using var document = new PdfReader(options).Open(Encrypted(dictionary));
        var report = new PdfValidator().Validate(document);

        report.Findings.Where(finding => finding.RuleId.Value.StartsWith("security.", StringComparison.Ordinal)).Should().BeEmpty();
    }

    [Fact]
    public void Each_finding_past_the_report_s_room_is_counted_not_written()
    {
        // #168: one finding per value, as many as the dictionary holds crypt filters.
        var filters = string.Concat(Enumerable.Range(0, 6).Select(index => string.Create(CultureInfo.InvariantCulture, $"/F{index} << /CFM /Bad /Length 16 >> ")));
        var dictionary = Aes128.Replace("/StdCF << /Type", filters + "/StdCF << /Type", StringComparison.Ordinal);
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Encrypted(dictionary));

        var report = new PdfValidator(new PdfValidatorOptions { FindingCapacity = 2 }).Validate(document);

        report.Findings.Should().HaveCount(2);
        report.WarningCount.Should().Be(6);
    }

    public enum Kind
    {
        Rc4,
        Rc440,
        Aes128,
        Aes256,
    }

    /// <summary>
    /// Writes a one-page document whose trailer gives <paramref name="encrypt"/> under <c>/Encrypt</c> and
    /// <paramref name="trailer"/> beside it, object 4 holding <paramref name="dictionary"/> and object 5 the integer 42.
    /// </summary>
    internal static byte[] Encrypted(string dictionary, string encrypt = "4 0 R", string trailer = IdEntry, string version = "1.7")
    {
        var file = new HandWrittenFile(version: version);
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"),
            [4] = file.Object(4, dictionary),
            [5] = file.Object(5, "42"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R /Encrypt " + encrypt + " " + trailer);
        return file.Bytes;
    }

    internal static PdfValidationReport Validate(byte[] file, PdfReaderLimits? limits = null)
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false, Limits = limits ?? PdfReaderLimits.Default }).Open(file);
        return new PdfValidator().Validate(document);
    }

    internal static PdfValidationFinding Single(PdfValidationReport report, string ruleId)
    {
        report.Findings.Where(finding => finding.RuleId.Value == ruleId).Should().ContainSingle(
            $"one finding of {ruleId}, among: {string.Join("; ", report.Findings)}");
        return report.Findings.First(finding => finding.RuleId.Value == ruleId);
    }

    /// <summary>Writes the strings a case names by their length: <c>{16}</c>, <c>{32}</c>, <c>{48}</c>.</summary>
    private static string Expand(string text) =>
        text.Replace("{16}", Bytes16, StringComparison.Ordinal).Replace("{32}", Bytes32, StringComparison.Ordinal).Replace("{48}", Bytes48, StringComparison.Ordinal);

    private static string Of(Kind kind) => kind switch
    {
        Kind.Rc4 => Rc4,
        Kind.Rc440 => Rc440,
        Kind.Aes128 => Aes128,
        _ => Aes256,
    };
}
