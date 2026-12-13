using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The <c>object</c> family of M02's third slice — references to objects the file lacks, objects without
/// <c>endobj</c>, names with a null character —, and the object stream that needs itself to be read (#51): each rule on
/// a file that breaks it, a sound file, and a file that is unusual and legal.
/// </summary>
public class ObjectRuleTests
{
    [Fact]
    public void A_reference_to_an_object_the_file_lacks_is_a_warning_at_the_object_holding_it()
    {
        var report = Validate(PdfTemplate.SoundWith("/Resources << >>", "/Resources << /XObject << /Im0 9 0 R >> >>"));

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectReferenceMissing);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning, "the reference reads as null, as the specification says (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(3));
        finding.Location.PageIndex.Should().Be((PdfPageIndex)0, "the object holding it is the first page");
        finding.Message.Should().Be(
            "Object 3 refers to object 9 0 under /Resources/XObject/Im0, which the file lacks: the reference reads as null.");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Several_references_to_nothing_in_one_object_are_one_finding_naming_the_first()
    {
        var report = Validate(PdfTemplate.SoundWith("/Resources << >>", "/Resources << >> /Annots [5 0 R 3 0 R 7 0 R] /Thumb 8 0 R"));

        Single(report, PdfValidationRuleIds.ObjectReferenceMissing).Message.Should().Be(
            "Object 3 holds 3 references to objects the file lacks, which read as null; the first refers to object 5 0 under /Annots[0].");
    }

    [Fact]
    public void After_a_rebuild_an_encrypted_document_s_references_to_what_it_could_not_decode_are_left_unjudged()
    {
        // #359: the rebuild cannot decode the encrypted object stream, so the rebuilt index lacks its members; the trailer's
        // /Info and the catalog's /PageLabels may name two of them, and are left unjudged, xref.checked-in-part saying so.
        var report = SecurityRuleTests.Validate(Unrebuildable(encrypted: true, decodable: false));

        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing);
        var finding = report.Findings.Should().ContainSingle(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart).Which;
        finding.Severity.Should().Be(PdfValidationSeverity.Information);
        finding.Location.IsDocument.Should().BeTrue();
        finding.Message.Should().Be(
            "The document is encrypted: 2 references reachable from the trailer name objects the index the reader rebuilt lacks, which the object streams the rebuild could not decode may hold, those streams being readable only once decrypted; they were not judged.");
    }

    [Fact]
    public void One_reference_left_unjudged_is_said_so()
    {
        var report = SecurityRuleTests.Validate(Unrebuildable(encrypted: true, decodable: false, pageLabels: false));

        SecurityRuleTests.Single(report, PdfValidationRuleIds.XRefCheckedInPart).Message.Should().Be(
            "The document is encrypted: 1 reference reachable from the trailer names an object the index the reader rebuilt lacks, which an object stream the rebuild could not decode may hold, that stream being readable only once decrypted; it was not judged.");
    }

    [Fact]
    public void A_kid_left_unjudged_is_the_page_tree_s_and_not_counted_among_the_references()
    {
        // A kid is page-tree.kid-invalid's to judge, as a kid naming nothing is: the count holds the trailer's /Info and the
        // catalog's /PageLabels alone.
        var file = Unrebuildable(encrypted: true, decodable: false);
        var text = System.Text.Encoding.Latin1.GetString(file).Replace("/Kids [3 0 R] /Count 1", "/Kids [3 0 R 9 0 R] /Count 1", StringComparison.Ordinal);

        SecurityRuleTests.Single(SecurityRuleTests.Validate(System.Text.Encoding.Latin1.GetBytes(text)), PdfValidationRuleIds.XRefCheckedInPart)
            .Message.Should().StartWith("The document is encrypted: 2 references");
    }

    [Fact]
    public void An_undecodable_object_stream_that_lists_no_member_leaves_nothing_unjudged()
    {
        // /N 0: the stream holds no object the rebuilt index could lack, and the references to what it lacks are judged.
        var text = Encoding.Latin1.GetString(Unrebuildable(encrypted: true, decodable: false)).Replace("/N 1 /First 4", "/N 0 /First 4", StringComparison.Ordinal);

        var report = SecurityRuleTests.Validate(Encoding.Latin1.GetBytes(text));

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Should().HaveCount(2);
        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.XRefCheckedInPart);
    }

    [Theory]
    [InlineData("/Encrypt 5 0 R", false)]
    [InlineData("/Encrypt 42", true)]
    public void After_a_rebuild_after_opening_references_are_left_unjudged_only_where_the_encryption_it_found_is_a_dictionary(string encrypt, bool judged)
    {
        // The newer cross-reference stream gives no /Encrypt and places object 9 past the end of the file: the validation's
        // settling rebuilds the index, which merges the older stream's /Encrypt and cannot decode object stream 6. A
        // dictionary may encrypt that stream, which may hold the /PageLabels the index lacks; 42 encrypts nothing.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels 12 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"), 0),
            [3] = (1, file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>"), 0),
            [5] = (1, file.Object(5, SecurityRuleTests.Rc4), 0),
            [6] = (1, file.Object(6, "<< /Type /ObjStm /N 1 /First 4 /Filter /FlateDecode /Length 16 >>\nstream\n\u00ff\u00fe\u00fd\u00fc\u00fb\u00fa\u00f9\u00f8\u00f7\u00f6\u00f5\u00f4\u00f3\u00f2\u00f1\u00f0\nendstream"), 0),
        };
        file.CrossReferenceStream(7, 8, rows, "/Root 1 0 R " + encrypt + " " + SecurityRuleTests.IdEntry);
        rows.Remove(5);
        rows[9] = (1, 999_999, 0);
        file.CrossReferenceStream(10, 11, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        var report = new PdfValidator().Validate(document);

        document.Reader.EncryptFoundAfterOpening.Should().BeTrue();
        report.Findings.Any(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Should().Be(judged);
    }

    [Fact]
    public void A_stream_a_stale_round_of_the_expansion_could_not_decode_leaves_nothing_unjudged()
    {
        // Object stream 5 takes its /N from a member of stream 9, written before it: the first round of the rebuild's expansion
        // decodes 5 before it holds that member, and cannot; the round is stale, and the next decodes both. Objects 6 and 7
        // are lacked, as the file lacks them (#359).
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R /PageLabels 7 0 R >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        file.Object(4, SecurityRuleTests.Rc4);
        file.ObjectStream(9, [(8, "1")]);
        file.Object(5, "<< /Type /ObjStm /N 8 0 R /First 5 /Length 15 >>\nstream\n11 0 (eleven)\nendstream");
        file.Raw("trailer\n<< /Size 12 /Root 1 0 R /Info 6 0 R /Encrypt 4 0 R " + SecurityRuleTests.IdEntry + " >>\nstartxref\n0\n%%EOF\n");

        var report = SecurityRuleTests.Validate(file.Bytes);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Should().HaveCount(2);
        report.Findings.Should().NotContain(finding => finding.Message.Contains("were not judged", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_rebuilt_index_still_lacks_what_no_undecodable_stream_of_an_encrypted_document_may_hold(bool encrypted, bool decodable)
    {
        // Unencrypted, the stream that cannot be decoded is broken, and what it would hold is lost; encrypted, a stream the
        // rebuild decoded gave every member it holds.
        var report = SecurityRuleTests.Validate(Unrebuildable(encrypted, decodable));

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Should().HaveCount(2);
        report.Findings.Should().NotContain(finding => finding.Message.Contains("were not judged", StringComparison.Ordinal));
    }

    /// <summary>
    /// Writes a document whose <c>startxref</c> names its header, so that the index is rebuilt as it opens, with object stream
    /// 5 — whose Flate data cannot be decoded unless <paramref name="decodable"/> — and a trailer that names objects 6 under
    /// <c>/Info</c>, and the catalog object 7 under <c>/PageLabels</c>, which no object of the file defines.
    /// </summary>
    private static byte[] Unrebuildable(bool encrypted, bool decodable, bool pageLabels = true)
    {
        var file = new HandWrittenFile();
        file.Object(1, "<< /Type /Catalog /Pages 2 0 R" + (pageLabels ? " /PageLabels 7 0 R" : string.Empty) + " >>");
        file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << >> >>");
        file.Object(4, SecurityRuleTests.Rc4);

        if (decodable)
        {
            file.ObjectStream(5, [(8, "(eight)")]);
        }
        else
        {
            file.Object(5, "<< /Type /ObjStm /N 1 /First 4 /Filter /FlateDecode /Length 16 >>\nstream\n\u00ff\u00fe\u00fd\u00fc\u00fb\u00fa\u00f9\u00f8\u00f7\u00f6\u00f5\u00f4\u00f3\u00f2\u00f1\u00f0\nendstream");
        }

        file.Raw("trailer\n<< /Size 9 /Root 1 0 R /Info 6 0 R " + (encrypted ? "/Encrypt 4 0 R " : string.Empty) + SecurityRuleTests.IdEntry + " >>\nstartxref\n0\n%%EOF\n");
        return file.Bytes;
    }

    [Theory]
    [InlineData("/Annots [1 1 R]", "Object 3 refers to object 1 1 under /Annots[0], which the file lacks: the object numbered 1 carries generation 0, and the reference reads as null.")]
    [InlineData("/Annots [2 1 R 2 1 R 2 3 R]", "Object 3 holds 3 references to objects the file lacks, which read as null; the first refers to object 2 1 under /Annots[0], the object numbered 2 carrying generation 0.")]
    [InlineData("/Annots [9 0 R 2 1 R]", "Object 3 holds 2 references to objects the file lacks, which read as null; the first refers to object 9 0 under /Annots[0].")]
    public void A_reference_under_a_generation_its_object_does_not_carry_names_an_object_the_file_lacks(string annots, string message)
    {
        // An object is named by its number and its generation together (ISO 32000-1, 7.3.10): the catalog and the page tree's
        // root are written under generation 0, and a reference naming either under another names an object the file does not
        // define, which reads as null. The message names the generation the file defines it under (#185).
        Single(Validate(PdfTemplate.SoundWith("/Resources << >>", "/Resources << >> " + annots)), PdfValidationRuleIds.ObjectReferenceMissing)
            .Message.Should().Be(message);
    }

    [Theory]
    [InlineData("/A 5 0 R", "5 0 R", "Object 1 refers to object 5 0 under /A, whose chain of references loops back to object 5 0: the reference reads as null.")]
    [InlineData("/A 5 0 R", "6 0 R", "Object 1 refers to object 5 0 under /A, whose chain of references loops back to object 5 0: the reference reads as null.")]
    [InlineData("/A [5 0 R 5 0 R] /B 6 0 R", "5 0 R", "Object 1 holds 3 references whose chains of references reach no value, which read as null; the first refers to object 5 0 under /A[0], whose chain of references loops back to object 5 0.")]
    [InlineData("/A 10 0 R", "5 0 R", "Object 1 refers to object 10 0 under /A, whose chain of references leads from reference to reference past the 32 a resolution follows: the reference reads as null.")]
    public void A_reference_to_a_chain_of_references_that_reaches_no_value_is_an_error_at_the_object_holding_it(string entries, string five, string message)
    {
        // Object 5 holds `five`, object 6 the reference 5 0 R, and objects 10 to 41 each a reference to the next, the last to
        // object 42, a string: a chain of 32 references to references. A reference that leads to one that loops, or runs past
        // the 32 references a resolution follows, reads as null: one finding at the object that holds it, none at an object
        // of the chain (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R " + entries + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, five),
            [6] = file.Object(6, "5 0 R"),
        };

        for (var number = 10; number <= 41; number++)
        {
            rows[number] = file.Object(number, string.Create(CultureInfo.InvariantCulture, $"{number + 1} 0 R"));
        }

        rows[42] = file.Object(42, "(value)");
        file.Table(43, rows, "/Size 43 /Root 1 0 R");

        var report = Validate(file.Bytes);

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectReferenceChainUnresolved);
        finding.Severity.Should().Be(PdfValidationSeverity.Error, "the value the reference was to give is lost (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(1));
        finding.Message.Should().Be(message);
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("/A 5 0 R /B 6 0 R")]
    [InlineData("/B 6 0 R /A 5 0 R")]
    [InlineData("/A 5 0 R /B 6 0 R /C 5 0 R")]
    public void Each_object_that_refers_to_a_chain_that_reaches_no_value_is_a_finding_whenever_the_walk_reads_the_chain(string entries)
    {
        // Object 5 names itself; object 6 refers to it, read before object 5 or after it, as the walk takes them from the catalog:
        // each holder is one finding, the references met while object 5 waited and those met once it was read alike (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R " + entries + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "5 0 R"),
            [6] = file.Object(6, "<< /D 5 0 R >>"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R");

        var findings = Validate(file.Bytes).Findings;

        findings.Should().OnlyContain(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceChainUnresolved);
        findings.Select(finding => finding.Location.Object).Should().BeEquivalentTo([new PdfObjectId(1), new PdfObjectId(6)]);
        findings.Single(finding => finding.Location.Object == new PdfObjectId(1)).Message.Should().StartWith(
            entries.EndsWith("/C 5 0 R", StringComparison.Ordinal) ? "Object 1 holds 2 references" : "Object 1 refers to object 5 0 under /A");
    }

    [Theory]
    [InlineData("/A 5 0 R /B 5 0 R /C 5 1 R", "/A", "/C")]
    [InlineData("/A 5 1 R /B 5 0 R /C 5 0 R", "/B", "/A")]
    public void References_to_a_chain_met_while_it_waits_are_counted_whatever_reference_had_it_read_first(string entries, string first, string missing)
    {
        // Object 5 names itself; the catalog names it under generation 0 twice and under generation 1, which has it read before
        // the walk reaches it: references under 0 met while it waited, counted by holder, and those met once it was read,
        // under a claim of generation 1, are each counted as references to a chain that reaches no value (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R " + entries + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "5 0 R"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R");

        var report = Validate(file.Bytes);

        Single(report, PdfValidationRuleIds.ObjectReferenceChainUnresolved).Message.Should().Be(
            $"Object 1 holds 2 references whose chains of references reach no value, which read as null; the first refers to object 5 0 under {first}, whose chain of references loops back to object 5 0.");
        Single(report, PdfValidationRuleIds.ObjectReferenceMissing).Message.Should().StartWith($"Object 1 refers to object 5 1 under {missing}");
    }

    [Fact]
    public void A_reference_under_another_generation_met_while_its_object_waits_is_no_reference_to_its_chain()
    {
        // The catalog names object 5 under generation 1, and object 3 names it so while it waits; object 4, which the walk
        // reads, names object 5 under generation 0, and object 5's chain loops through object 6, which 4's chain reads before
        // the walk reaches 5: object 3 refers to an object the file lacks, and is no holder of a reference to the chain — the
        // catalog is, through object 4 (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /X 5 1 R /S 4 0 R /H 3 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [3] = file.Object(3, "<< /R 5 1 R >>"),
            [4] = file.Object(4, "5 0 R"),
            [5] = file.Object(5, "6 0 R"),
            [6] = file.Object(6, "5 0 R"),
        };
        file.Table(7, rows, "/Size 7 /Root 1 0 R");

        var findings = Validate(file.Bytes).Findings;

        findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceChainUnresolved).Select(finding => finding.Location.Object)
            .Should().Equal(new PdfObjectId(1));
        findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Select(finding => finding.Location.Object)
            .Should().BeEquivalentTo([new PdfObjectId(1), new PdfObjectId(3)]);
    }

    [Fact]
    public void An_object_read_before_the_walk_reaches_it_is_asked_once_whether_it_holds_a_reference()
    {
        // Object 5, which repeats a key, is read through a reference under generation 1 before the walk reaches it; objects 7
        // and 8 name it under generation 0 while it waits, between 160 objects the cache, kept to 64, lets it go for. Asked once
        // whether it holds a reference, it is not read again for object 8's reference — read again, its repeated key, met
        // anew with the record of diagnostics full, would be counted once more (#173). Nor is the reference under generation 1
        // read again once object 5 is known to carry 0: each reading of it, with the record full, counts a drop (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Z 5 0 R /B 5 1 R /First 7 0 R /Many 9 0 R /Second 8 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "<< /A 1 /A 2 >>"),
            [8] = file.Object(8, "<< /R 5 0 R >>"),
            [7] = file.Object(7, "<< /R 5 0 R /More 90 0 R >>"),
        };
        var many = new StringBuilder("[");
        var more = new StringBuilder("[");

        for (var number = 10; number < 90; number++)
        {
            many.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
            rows[number] = file.Object(number, "<< >>");
        }

        for (var number = 91; number < 171; number++)
        {
            more.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
            rows[number] = file.Object(number, "<< >>");
        }

        rows[9] = file.Object(9, many.Append(']').ToString());
        rows[90] = file.Object(90, more.Append(']').ToString());
        file.Table(171, rows, "/Size 171 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = 0, ObjectCacheCapacity = 0 }).Open(file.Bytes);

        _ = new PdfValidator().Validate(document);

        document.Diagnostics.SuppressedCount.Should().Be(3);
    }

    [Theory]
    [InlineData("10 0 R", "11 0 R", "<< /Type /Pages /Kids [] /Count 0 >>", null)]
    [InlineData("10 0 R", "11 0 R", "(pages)", PdfValidationRuleIds.ObjectValueTypeWrong)]
    [InlineData("10 0 R", "10 0 R", "(unused)", PdfValidationRuleIds.ObjectReferenceChainUnresolved)]
    public void A_value_reached_through_a_chain_of_references_is_judged_as_the_value_the_chain_leads_to(string outlines, string ten, string eleven, string? rule)
    {
        // The catalog's /Outlines names object 10, which names object 11 — or itself —: the Arlington walk judges the value the
        // chain leads to, as the reader reads it, not the reference object 10 holds, which it took for null, and so for a key
        // the catalog lacks; a chain that reaches no value is judged by no rule of the model, its own finding aside (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Outlines " + outlines + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [10] = file.Object(10, ten),
            [11] = file.Object(11, eleven.StartsWith("<<", StringComparison.Ordinal) ? "<< /Type /Outlines /Count 0 >>" : eleven),
        };
        file.Table(12, rows, "/Size 12 /Root 1 0 R");

        var report = Validate(file.Bytes);

        report.Findings.Select(finding => finding.RuleId).Should().Equal(rule is null ? [] : [PdfValidationRuleId.Create(rule)], string.Join("; ", report.Findings));
    }

    [Fact]
    public void A_trailer_that_refers_to_a_chain_of_references_that_reaches_no_value_is_the_holder()
    {
        // The trailer's /Info names object 5, which names itself: the trailer holds the reference, and the finding is
        // located there (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "5 0 R"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R /Info 5 0 R");

        Single(Validate(file.Bytes), PdfValidationRuleIds.ObjectReferenceChainUnresolved).Message.Should().Be(
            "The trailer refers to object 5 0 under /Info, whose chain of references loops back to object 5 0: the reference reads as null.");
    }

    [Fact]
    public void A_required_key_whose_chain_of_references_reaches_no_value_is_not_missing()
    {
        // The catalog's /Pages names object 5, which names itself: the key is present, its value lost, which the chain's finding
        // says, not object.key-missing, which said the catalog lacked /Pages (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 5 0 R >>"),
            [5] = file.Object(5, "5 0 R"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R");

        var report = Validate(file.Bytes);

        report.Contains(PdfValidationRuleId.ObjectKeyMissing).Should().BeFalse(string.Join("; ", report.Findings));
        Single(report, PdfValidationRuleIds.ObjectReferenceChainUnresolved).Message.Should().Be(
            "Object 1 refers to object 5 0 under /Pages, whose chain of references loops back to object 5 0: the reference reads as null.");
    }

    [Fact]
    public void A_root_whose_chain_of_references_reaches_no_value_is_the_root_rule_s()
    {
        // The trailer's /Root names object 1, which names object 5, which names object 1: file.root-invalid says how the chain
        // ends, and the chain's own rule leaves the trailer's /Root to it, as object.reference-missing does (#173).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "5 0 R"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "1 0 R"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R");

        var report = Validate(file.Bytes);

        report.Contains(PdfValidationRuleId.ObjectReferenceChainUnresolved).Should().BeFalse(string.Join("; ", report.Findings));
        Single(report, PdfValidationRuleIds.FileRootInvalid).Message.Should().StartWith(
            "The trailer's /Root names object 1 0, which read as null: its chain of references loops back to object 1 0.");
    }

    [Theory]
    [InlineData("/A [5 1 R 5 0 R 5 1 R]", "Object 1 holds 2 references to objects the file lacks, which read as null; the first refers to object 5 1 under /A[0], the object numbered 5 carrying generation 0.", true)]
    [InlineData("/B 6 0 R /A 5 1 R", "Object 1 refers to object 5 1 under /A, which the file lacks: the object numbered 5 carries generation 0, and the reference reads as null.", true)]
    [InlineData("/A 5 1 R", "Object 1 refers to object 5 1 under /A, which the file lacks: the object numbered 5 carries generation 0, and the reference reads as null.", false)]
    [InlineData("/A [5 1 R 5 1 R]", "Object 1 holds 2 references to objects the file lacks, which read as null; the first refers to object 5 1 under /A[0], the object numbered 5 carrying generation 0.", false)]
    [InlineData("/A [5 1 R 5 1 R 5 0 R]", "Object 1 holds 2 references to objects the file lacks, which read as null; the first refers to object 5 1 under /A[0], the object numbered 5 carrying generation 0.", true)]
    public void An_object_named_under_another_generation_is_walked_only_through_a_reference_naming_its_own(string entries, string message, bool walked)
    {
        // Object 5, written under generation 0, refers to object 99, which the file lacks, and lacks its endobj. The catalog
        // names it under generation 1 before it is read, with its own generation while it waits or once it is read — object 6
        // naming it, read first —, or only under 1: the walk counts each reference under 1 at the catalog, and reads object 5,
        // and judges it, only where a reference names it as it is written (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R " + entries + " >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [6] = file.Object(6, "<< /C 5 0 R >>"),
        };
        rows[5] = file.Position;
        file.Raw("5 0 obj\n<< /M 99 0 R >>\n6 1 obj (six) endobj\n");
        file.Table(7, rows, "/Size 7 /Root 1 0 R");
        var report = Validate(file.Bytes);

        var missing = report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).ToList();
        missing.Should().Contain(finding => finding.Location.Object == new PdfObjectId(1)).Which.Message.Should().Be(message);
        missing.Any(finding => finding.Location.Object == new PdfObjectId(5)).Should().Be(walked);
        report.Findings.Any(finding => finding.RuleId == PdfValidationRuleId.ObjectEndObjMissing).Should().Be(walked);
    }

    [Fact]
    public void A_reference_read_to_tell_its_generation_is_read_once()
    {
        // The catalog names object 5 under generations 0 to 3; object 5 is written under 0, and nothing reads it before the
        // walk. Each reference met under another generation than the claim's has the object read for it, which reads the
        // reference: it read it again, a second read the full record counted with what it drops (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /A [5 0 R 5 1 R 5 2 R 5 3 R] >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = 0 }).Open(file.Bytes);

        _ = new PdfValidator().Validate(document);

        document.Diagnostics.SuppressedCount.Should().Be(3);
    }

    [Fact]
    public void A_reference_under_the_claim_s_generation_met_once_its_object_is_read_is_told_when_met()
    {
        // The catalog names object 5 under generation 1, then 0, which has it read, then 1 again; object 5 is written under
        // 0, and nothing reads it before the walk. Read, the third reference is told when it is met — read, as resolving it
        // reads it —, rather than kept to be told with the first, a read the full record counts with what it drops (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /A [5 1 R 5 0 R 5 1 R] >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(5, "(five)"),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = 0 }).Open(file.Bytes);

        var report = new PdfValidator().Validate(document);

        document.Diagnostics.SuppressedCount.Should().Be(2);
        report.Findings.Single(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Message.Should().StartWith("Object 1 holds 2 references");
    }

    [Fact]
    public void References_from_many_holders_to_objects_waiting_to_be_read_are_counted_within_the_walk_s_bound()
    {
        // The catalog names 200 objects, then 100 holders, each naming all 200: read last claimed first, the holders are walked
        // while the 200 wait, 20,000 pairs of holder and object. The walk keeps no more counts than its bound at once, reads an
        // object early only once it keeps that many, lets go of an object's counts when it reads it so, and keeps none once
        // done (#185).
        const int Objects = 200;
        var objects = string.Join(' ', Enumerable.Range(10, Objects).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var holders = string.Join(' ', Enumerable.Range(1_000, 100).Select(number => string.Create(CultureInfo.InvariantCulture, $"{number} 0 R")));
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /W [" + objects + "] /H [" + holders + "] >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var k = 0; k < Objects; k++)
        {
            builder.WithObject(10 + k, "(object)");
        }

        for (var k = 0; k < 100; k++)
        {
            builder.WithObject(1_000 + k, "[" + objects + "]");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        document.Reader.SettleIndex();

        var graph = ObjectGraph.Run(document, PageTreeWalk.Run(document));

        graph.MissingReferences.Total.Should().Be(0);
        graph.MostWaitingCounts.Should().Be(ObjectGraph.MaxWaitingCounts);
        graph.ReadEarly.Should().Be(37);
        graph.WaitingCountsLeft.Should().Be(0);
    }

    [Fact]
    public void A_reference_another_rule_judges_met_to_an_object_the_walk_has_yet_to_read_is_not_counted()
    {
        // A caller puts in the trailer /A and /Root, both naming object 4 under generation 1, which it carries 0 — /Root with
        // no source, so that the page tree walk does not read object 4 through it. The walk meets /Root, a reference another
        // rule judges, while object 4 waits, and counts /A alone (#185).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>"),
            [4] = file.Object(4, "<< /X 1 >>"),
        };
        file.Table(5, rows, "/Size 5 /Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        var trailer = document.Trailer;
        trailer.RemoveEntry(PdfName.Root);
        trailer.SetEntry(PdfName.Get("A"), new PdfReference(new PdfObjectId(4, 1)));
        trailer.SetEntry(PdfName.Root, new PdfReference(new PdfObjectId(4, 1)));

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.ObjectReferenceMissing).Message.Should().Be(
            "The trailer refers to object 4 1 under /A, which the file lacks: the object numbered 4 carries generation 0, and the reference reads as null.");
    }

    [Fact]
    public void A_reference_to_a_free_entry_names_an_object_the_file_lacks()
    {
        var template = PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n0000000000 00001 f \n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal);

        Single(Validate(PdfTemplate.Build(template)), PdfValidationRuleIds.ObjectReferenceMissing).Message.Should().Be(
            "Object 1 refers to object 4 0 under /Outlines, which the file lacks: the reference reads as null.");

        // Named under a generation other than 0, a free entry still defines nothing, and carries no generation (#185).
        using var document = new PdfReader().Open(PdfTemplate.Build(template.Replace("/Outlines 4 0 R", "/Outlines 4 1 R", StringComparison.Ordinal)));
        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.ObjectReferenceMissing).Message.Should().Be(
            "Object 1 refers to object 4 1 under /Outlines, which the file lacks: the reference reads as null.");
        document.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.ObjectGenerationMismatch);
    }

    [Fact]
    public void A_reference_to_object_0_names_an_object_the_file_lacks_where_it_lies()
    {
        // Object 0 heads the free list and is never in use (ISO 32000-1, 7.5.4); jhove-hul-28's page writes one in its
        // /Contents.
        var report = Validate(PdfTemplate.SoundWith("/Resources << >>", "/Resources << >> /Annots [0 0 R 5 0 R]"));

        var finding = Single(report, PdfValidationRuleIds.ObjectReferenceMissing);
        finding.Location.Object.Should().Be(new PdfObjectId(3));
        finding.Message.Should().Be(
            "Object 3 holds 2 references to objects the file lacks, which read as null; the first refers to object 0 0 under /Annots[0].");

        Single(Validate(PdfTemplate.SoundWith("/Resources << >>", "/Resources << >> /Annots [0 0 R]")), PdfValidationRuleIds.ObjectReferenceMissing)
            .Message.Should().Be("Object 3 refers to object 0 0 under /Annots[0], which the file lacks: the reference reads as null.");
    }

    [Fact]
    public void A_reference_to_object_0_names_an_object_the_file_lacks_though_the_table_holds_entry_0_in_use()
    {
        // A table that writes its first row in use still holds no object 0: the reader never reads one.
        var template = PdfTemplate.Sound
            .Replace("{free}\n", "{row:1}\n", StringComparison.Ordinal)
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 0 0 R", StringComparison.Ordinal);

        using var document = new PdfReader().Open(PdfTemplate.Build(template));
        document.GetObject(new PdfObjectId(0)).Should().BeSameAs(PdfNull.Instance);

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.ObjectReferenceMissing).Message.Should().Be(
            "Object 1 refers to object 0 0 under /Outlines, which the file lacks: the reference reads as null.");
    }

    [Theory]
    [InlineData("/DecodeParms 0 0 R")]
    [InlineData("/N 0 0 R")]
    [InlineData("/N 3 0 R")]
    [InlineData("/Type 3 0 R")]
    public void A_reference_to_object_0_under_an_object_stream_s_keys_needs_nothing_though_the_table_places_object_0_in_it(string entries)
    {
        // The cross-reference stream's first row is rewritten to place object 0 at index 0 of object stream 7, whose
        // parameters, count or type name object 0, directly or through object 3, a reference to it: the reader still never
        // reads object 0, so the stream does not need itself.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "0 0 R")
            .WithObject(5, "<< /Predictor 1 >>")
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: true, objectStreamEntries: entries);
        var text = Encoding.Latin1.GetString(file);
        var rows = text.IndexOf("stream\n", text.IndexOf("/Type /XRef", StringComparison.Ordinal), StringComparison.Ordinal) + "stream\n".Length;
        file[rows] = 2;
        file[rows + 4] = 7;
        file[rows + 5] = 0;
        file[rows + 6] = 0;

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(6));
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().NotContain(PdfDiagnosticCode.StreamSelfReference);

        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
    }

    [Fact]
    public void A_reference_in_the_trailer_is_located_at_the_trailer()
    {
        var file = PdfTemplate.SoundWith("/Size 4 /Root 1 0 R", "/Size 4 /Root 1 0 R /Info 9 0 R");

        var finding = Single(Validate(file), PdfValidationRuleIds.ObjectReferenceMissing);

        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "trailer"));
        finding.Message.Should().Be("The trailer refers to object 9 0 under /Info, which the file lacks: the reference reads as null.");
    }

    [Fact]
    public void An_object_whose_whole_value_is_a_reference_to_nothing_is_reported_under_its_value()
    {
        var template = PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 4 0 R", StringComparison.Ordinal)
            .Replace("xref\n0 4\n", "4 0 obj\n9 0 R\nendobj\nxref\n0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal);

        var finding = Single(Validate(PdfTemplate.Build(template)), PdfValidationRuleIds.ObjectReferenceMissing);

        finding.Location.Object.Should().Be(new PdfObjectId(4));
        finding.Message.Should().Be("Object 4 refers to object 9 0 under its value, which the file lacks: the reference reads as null.");
    }

    [Fact]
    public void A_root_naming_nothing_is_the_file_rule_s_alone()
    {
        var report = Validate(PdfTemplate.SoundWith("/Root 1 0 R", "/Root 9 0 R"));

        report.Contains(PdfValidationRuleId.FileRootInvalid).Should().BeTrue();
        report.Contains(PdfValidationRuleId.ObjectReferenceMissing).Should().BeFalse("/Root is file.root-invalid's");
    }

    [Fact]
    public void A_root_naming_nothing_in_a_file_with_no_catalog_is_the_file_rule_s_alone()
    {
        // With a catalog in the file, the reader takes it and the trailer's /Root names it: the graph never met the reference
        // to nothing. With none, the trailer keeps /Root 9 0 R, and the graph walks it.
        var report = Validate(PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Root 1 0 R", "/Root 9 0 R", StringComparison.Ordinal)
            .Replace("/Type /Catalog", "/Type /Outlines", StringComparison.Ordinal)));

        report.Contains(PdfValidationRuleId.FileRootInvalid).Should().BeTrue();
        report.Contains(PdfValidationRuleId.ObjectReferenceMissing).Should().BeFalse("/Root is file.root-invalid's");
    }

    [Fact]
    public void A_reference_to_nothing_in_a_kid_written_in_its_node_is_described_where_it_lies()
    {
        // The kids a node lists are page-tree.kid-invalid's, which reports a dictionary written there; the references that
        // dictionary holds are this rule's. Describing them once passed over the node's whole /Kids, and found nothing.
        var finding = Single(
            Validate(PdfTemplate.SoundWith("/Kids [3 0 R]", "/Kids [3 0 R << /A 9 0 R >>]")),
            PdfValidationRuleIds.ObjectReferenceMissing);

        finding.Message.Should().Be("Object 2 refers to object 9 0 under /Kids[1]/A, which the file lacks: the reference reads as null.");
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void A_reference_to_nothing_after_a_kid_to_nothing_is_the_one_described(int foo)
    {
        // A kid naming nothing is page-tree.kid-invalid's, and the walk does not count it: describing the node's one counted
        // reference passes over it, to /Foo. One that names the object the kid names, which the walk met first, through the
        // kid, is counted where it is written all the same.
        var finding = Single(
            Validate(PdfTemplate.SoundWith("/Kids [3 0 R]", $"/Kids [9 0 R 3 0 R] /Foo {foo} 0 R")),
            PdfValidationRuleIds.ObjectReferenceMissing);

        finding.Message.Should().Be($"Object 2 refers to object {foo} 0 under /Foo, which the file lacks: the reference reads as null.");
    }

    [Fact]
    public void References_to_one_object_the_file_lacks_are_counted_wherever_they_are_written_whichever_was_met_first()
    {
        // The catalog names object 9 first; the page names it three times after. Each reference is counted where it is
        // written, in the object that holds it, whatever reference the walk met it through first.
        var report = Validate(PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 9 0 R", StringComparison.Ordinal)
            .Replace("/Resources << >> >>", "/Resources << >> /Annots [9 0 R 9 0 R] /Thumb 9 0 R >>", StringComparison.Ordinal)));

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.ObjectReferenceMissing).Select(finding => finding.Message).Should().Equal(
            "Object 1 refers to object 9 0 under /Outlines, which the file lacks: the reference reads as null.",
            "Object 3 holds 3 references to objects the file lacks, which read as null; the first refers to object 9 0 under /Annots[0].");
    }

    [Fact]
    public void An_object_the_index_lacks_until_a_load_rebuilds_it_is_walked_where_the_walk_runs_on_an_unsettled_index()
    {
        // Validation settles the index first, and the graph tells an object the file lacks by the index alone. Run on an index
        // a load can still rebuild — object 4 written in the file, its row lost with the section /Prev names —, the graph
        // asks for the object all the same, as resolving the reference does: the load rebuilds the index and finds it, and
        // the graph walks it, to the reference to nothing it holds.
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Foo 4 0 R", StringComparison.Ordinal)
            .Replace("xref\n0 4\n", "4 0 obj\n<< /A 9 0 R >>\nendobj\nxref\n0 4\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 4 /Prev 9999999", StringComparison.Ordinal));
        using var document = new PdfReader().Open(file);
        var pages = PageTreeWalk.Run(document);
        document.Reader.GetPresence(4).Should().Be(ObjectPresence.Missing, "the index the chain gave lacks it");

        var graph = ObjectGraph.Run(document, pages);

        document.WasRepaired.Should().BeTrue();
        graph.MissingReferences.Select(finding => finding.Message).Should().Equal(
            "Object 4 refers to object 9 0 under /A, which the file lacks: the reference reads as null.");
    }

    [Fact]
    public void An_object_a_rebuild_finds_lacking_after_the_walk_claimed_it_is_counted_for_the_reference_that_claimed_it()
    {
        // The update's trailer runs past MaxTrailerLength before its /Prev, so that an object only the original section could
        // index — the page tree, 2, and object 9, which no section indexes — is unknown rather than missing, and claimed
        // when the catalog names it. The catalog names object 5 last, which the update's table places where it is not:
        // reading it first rebuilds the index, which finds 2 and not 9, missing now. Run on an index a load can still
        // rebuild, the walk counts 9 when it reads it, for the catalog that claimed it, and each reference met after, as
        // the page tree's.
        var original = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 /Foo 9 0 R >>")
            .BuildClassic(rootNumber: 1);
        var text = Encoding.Latin1.GetString(TestPdfBuilder.AppendIncrementalUpdate(
            original,
            rootNumber: 1,
            [(1, $"<< /Type /Catalog /Pages 2 0 R /Foo 9 0 R /Bar 5 0 R /Note ({new string('x', 2000)}) >>"), (5, "<< /Five 5 >>")]));
        var five = string.Create(CultureInfo.InvariantCulture, $"{text.LastIndexOf("5 0 obj", StringComparison.Ordinal):D10} 00000 n");
        var trailer = text.LastIndexOf("/Root 1 0 R /Prev", StringComparison.Ordinal);
        var file = Encoding.Latin1.GetBytes(text
            .Insert(trailer + "/Root 1 0 R".Length, $" /Pad ({new string('x', 70 * 1024)})")
            .Replace(five, "0000000010 00000 n", StringComparison.Ordinal));
        using var document = new PdfReader().Open(file);
        var pages = PageTreeWalk.Run(document);
        document.Reader.GetPresence(9).Should().Be(ObjectPresence.Unindexed, "a guard left part of the chain unread");

        var graph = ObjectGraph.Run(document, pages);

        document.WasRepaired.Should().BeTrue();
        document.Reader.GetPresence(9).Should().Be(ObjectPresence.Missing, "the rebuild read the whole file");
        graph.MissingReferences.Select(finding => finding.Message).Should().Equal(
            "Object 1 refers to object 9 0 under /Foo, which the file lacks: the reference reads as null.",
            "Object 2 refers to object 9 0 under /Foo, which the file lacks: the reference reads as null.");
    }

    [Fact]
    public void A_reference_to_a_literal_null_is_sound()
    {
        var template = PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 4 0 R", StringComparison.Ordinal)
            .Replace("xref\n0 4\n", "4 0 obj\nnull\nendobj\nxref\n0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal);

        Validate(PdfTemplate.Build(template)).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_reference_nothing_reachable_holds_is_not_judged()
    {
        var file = PdfTemplate.Build(PdfTemplate.Spread.Replace("(" + new string('x', 1200) + ")", "[9 0 R]", StringComparison.Ordinal));

        Validate(file).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_reference_to_an_object_whose_entry_leads_nowhere_is_the_entry_s_finding()
    {
        var file = PdfTemplate.Build(PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n0000000009 00000 n \n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal));

        var report = Validate(file);

        report.Contains(PdfValidationRuleId.XRefEntryBroken).Should().BeTrue();
        report.Contains(PdfValidationRuleId.ObjectReferenceMissing).Should().BeFalse("the index holds the object; its entry is the fault");
    }

    [Fact]
    public void An_object_without_endobj_is_a_warning_at_the_object()
    {
        var file = PdfTemplate.SoundWith("<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");

        var finding = Validate(file).Findings.Should().ContainSingle().Which;

        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectEndObjMissing);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning, "the reader reads the value as far as it goes (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(2));
        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "2 0 obj"));
        finding.Message.Should().Be("Object 2 does not end with endobj: what follows its value is something else, or the end of the file.");
    }

    [Fact]
    public void An_object_the_file_ends_in_does_not_end_with_endobj()
    {
        var template = PdfTemplate.Sound
            .Replace("/Size 4 /Root 1 0 R", "/Size 5 /Root 1 0 R /Info 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            + "4 0 obj\n<< /Title (cut) >>\n";

        var finding = Validate(PdfTemplate.Build(template)).Findings.Should().ContainSingle().Which;

        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectEndObjMissing);
        finding.Location.Object.Should().Be(new PdfObjectId(4));
    }

    [Fact]
    public void A_stream_without_endstream_leaves_where_its_object_ends_unjudged()
    {
        // The reader finds no endstream, and takes the stream to run to the end of the file: the endobj after its
        // data is not one it can see, and the missing endstream is the stream rules' to report.
        var template = PdfTemplate.Sound
            .Replace("/Resources << >>", "/Resources << >> /Contents 4 0 R", StringComparison.Ordinal)
            .Replace("xref\n0 4\n", "4 0 obj\n<< /Length 5 >>\nstream\nq Q\n\nendobj\nxref\n0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal);

        Validate(PdfTemplate.Build(template)).Contains(PdfValidationRuleId.ObjectEndObjMissing).Should().BeFalse();
    }

    [Fact]
    public void A_stream_the_file_ends_in_does_not_end_with_endobj()
    {
        var template = PdfTemplate.Sound
            .Replace("/Resources << >>", "/Resources << >> /Contents 4 0 R", StringComparison.Ordinal)
            .Replace("0 4\n", "0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal)
            + "4 0 obj\n<< /Length 500 >>\nstream\nq Q\n";

        Single(Validate(PdfTemplate.Build(template)), PdfValidationRuleIds.ObjectEndObjMissing).Location.Object
            .Should().Be(new PdfObjectId(4));
    }

    [Fact]
    public void An_empty_object_has_its_endobj()
    {
        var template = PdfTemplate.Sound
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /Outlines 4 0 R", StringComparison.Ordinal)
            .Replace("xref\n0 4\n", "4 0 obj endobj\nxref\n0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal);

        Validate(PdfTemplate.Build(template)).Contains(PdfValidationRuleId.ObjectEndObjMissing).Should().BeFalse();
    }

    [Fact]
    public void Endobj_on_the_value_s_own_line_is_sound()
    {
        Validate(PdfTemplate.SoundWith("<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>endobj"))
            .Findings.Should().BeEmpty();
    }

    [Fact]
    public void An_object_nothing_reachable_holds_is_not_judged_for_its_endobj()
    {
        var file = PdfTemplate.Build(PdfTemplate.Spread.Replace(")\nendobj\n3 0 obj", ")\n3 0 obj", StringComparison.Ordinal));

        Validate(file).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/PageMode /Use#00Outlines", "Object 1 holds the name /Use#00Outlines, under /PageMode, and a name cannot contain a null character.")]
    [InlineData("/Us#00er 1", "Object 1 holds the name /Us#00er, as a key of its dictionary, and a name cannot contain a null character.")]
    public void A_name_with_a_null_character_is_a_warning(string entry, string message)
    {
        var finding = Validate(PdfTemplate.SoundWith("/Type /Catalog", "/Type /Catalog " + entry)).Findings.Should().ContainSingle().Which;

        finding.RuleId.Should().Be(PdfValidationRuleId.ObjectNameNullCharacter);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning, "the reader keeps the name as written (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(1));
        finding.Message.Should().Be(message);
    }

    [Fact]
    public void A_rebuilt_object_is_located_under_the_generation_its_header_gives()
    {
        // #118: the rebuilt index recorded every object at generation 0, so the findings on page 3 1 and on object 4 2 named
        // objects 3 0 and 4 0, which the file does not write — while the page tree's findings, from the references, said 3 1.
        const string Objects = """
            1 0 obj
            << /Type /Catalog /Pages 2 0 R >>
            endobj
            2 0 obj
            << /Type /Pages /Kids [3 1 R] /Count 1 >>
            endobj
            3 1 obj
            << /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Annots [9 0 R] /PieceInfo 4 2 R >>
            endobj
            4 2 obj
            << /Bad#00Name 1 >>
            endobj
            %%EOF

            """;
        var report = Validate(Encoding.ASCII.GetBytes("%PDF-1.7\n" + Objects.Replace("\r\n", "\n", StringComparison.Ordinal)));

        Single(report, PdfValidationRuleIds.ObjectReferenceMissing).Location.Object.Should().Be(new PdfObjectId(3, 1));
        Single(report, PdfValidationRuleIds.ObjectNameNullCharacter).Location.Object.Should().Be(new PdfObjectId(4, 2));
    }

    [Theory]
    [InlineData("row")]
    [InlineData("shifted")]
    [InlineData("rebuilt")]
    public void A_catalog_found_by_its_type_is_named_one_way_throughout_a_report(string layout)
    {
        // #118: /Root names nothing, and the reader finds the catalog, written 1 1 obj, among the indexed objects. The graph
        // named it from its entry, 1 1, and the Arlington walk from the reference the reader put in the trailer, 1 0.
        var report = Validate(DocumentReaderTests.CatalogWrittenUnderGeneration1(
            layout, "/Type /Catalog /Pages 2 0 R /Outlines 8 0 R /PageMode 5"));

        Single(report, PdfValidationRuleIds.ObjectReferenceMissing).Location.Object.Should().Be(new PdfObjectId(1, 1));
        Single(report, PdfValidationRuleIds.ObjectValueTypeWrong).Location.Object.Should().Be(new PdfObjectId(1, 1));
    }

    [Fact]
    public void An_object_only_a_rebuild_after_the_chain_finds_is_located_under_the_generation_its_header_gives()
    {
        // #118: the chain is read, and the catalog's row, which leads outside the file, rebuilds the index as the document
        // opens. Object 5, written 5 1 obj, has no row: only the rebuild finds it, and the graph names it from the index the
        // reader reads with, not from the chain's copy, which lacks it.
        var template = PdfTemplate.Sound
            .Replace("{row:1}", "{row:1:0:3000}", StringComparison.Ordinal)
            .Replace("/Type /Catalog /Pages 2 0 R", "/Type /Catalog /Pages 2 0 R /PieceInfo 5 1 R", StringComparison.Ordinal)
            .Replace("endobj\nxref", "endobj\n5 1 obj\n<< /Missing 9 0 R >>\nendobj\nxref", StringComparison.Ordinal);
        using var document = new PdfReader().Open(PdfTemplate.Build(template));
        var report = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        document.Reader.Structure.ChainRead.Should().BeTrue();
        Single(report, PdfValidationRuleIds.ObjectReferenceMissing).Location.Object.Should().Be(new PdfObjectId(5, 1));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void A_relocated_object_is_located_under_its_header_s_generation_beside_the_row_s_mismatch(int row)
    {
        // #118, decision of 2026-10-03: the page's row gives another generation than its header, 3 1 obj, 4 bytes after
        // it. The cross-reference rules name the object as the row does, and the graph as the relocated entry, its header.
        var template = PdfTemplate.Sound
            .Replace("3 0 obj", "3 1 obj", StringComparison.Ordinal)
            .Replace("/Kids [3 0 R]", "/Kids [3 1 R]", StringComparison.Ordinal)
            .Replace("/Resources << >>", "/Resources << >> /Annots [9 0 R]", StringComparison.Ordinal)
            .Replace("{row:3}", string.Create(CultureInfo.InvariantCulture, $"{{row:3:{row}:4}}"), StringComparison.Ordinal);
        var report = Validate(PdfTemplate.Build(template));

        Single(report, PdfValidationRuleIds.XRefGenerationMismatch).Location.Object.Should().Be(new PdfObjectId(3, row));
        Single(report, PdfValidationRuleIds.ObjectReferenceMissing).Location.Object.Should().Be(new PdfObjectId(3, 1));
    }



    [Fact]
    public void Several_names_with_a_null_character_in_one_object_are_one_finding()
    {
        var report = Validate(PdfTemplate.SoundWith("/Type /Catalog", "/Type /Catalog /A#00 /B#00 /C [/D#00]"));

        Single(report, PdfValidationRuleIds.ObjectNameNullCharacter).Message.Should().Be(
            "Object 1 holds 3 names with a null character, which a name cannot contain; the first is /A#00, as a key of its dictionary.");
    }

    [Fact]
    public void Other_escaped_characters_in_a_name_are_sound()
    {
        Validate(PdfTemplate.SoundWith("/Type /Catalog", "/Type /Catalog /PageLabel#20Name /A#23B")).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData("/DecodeParms 5 0 R", "<< /Predictor 1 >>", "/DecodeParms")]
    [InlineData("/DecodeParms << /Predictor 5 0 R >>", "1", "/DecodeParms")]
    public void An_object_stream_that_needs_an_object_it_holds_is_an_error(string entries, string parameter, string key)
    {
        var file = ObjectStream(entries, parameter);

        using var document = new PdfReader().Open(file);
        var report = new PdfValidator().Validate(document);

        var finding = report.Findings.Should().ContainSingle().Which;
        finding.RuleId.Should().Be(PdfValidationRuleId.XRefObjectStreamCircular);
        finding.Severity.Should().Be(PdfValidationSeverity.Error, "the stream is read without a value it needs (ADR 45)");
        finding.Location.Object.Should().Be(new PdfObjectId(7));
        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "7 0 obj"));
        finding.Message.Should().Be(
            $"Object stream 7 needs object 5, which it holds, to be read: its {key} names it, and the object cannot be read before the stream is.");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamSelfReference);
    }

    [Fact]
    public void An_object_stream_that_needs_object_1_which_it_holds_is_circular()
    {
        // Object 0 heads the free list, and no stream needs it; object 1 is in use as any other. Stream 7 takes its
        // parameters from object 1, which it holds, the catalog being object 3.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [3] = (1, file.Object(3, "<< /Type /Catalog /Pages 4 0 R >>"), 0),
            [4] = (1, file.Object(4, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, FlateObjectStream(file, 7, [(1, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")], "/DecodeParms 1 0 R"), 0),
            [1] = (2, 7, 0),
            [6] = (2, 7, 1),
        };
        file.CrossReferenceStream(200, 201, rows, "/Root 3 0 R");

        Single(Validate(file.Bytes), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 7 needs object 1, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
        ReaderNeeds(file.Bytes).Should().Be(1);
    }

    [Fact]
    public void An_object_stream_that_needs_itself_through_an_object_written_in_the_file_is_circular()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Predictor 5 0 R >>")
            .WithObject(5, "1")
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: true, objectStreamEntries: "/DecodeParms 3 0 R");

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 7 needs object 5, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
    }

    [Theory]
    [InlineData("<< /Predictor 5 0 R >>", "/DecodeParms 3 0 R", "/DecodeParms")]
    [InlineData("[5 0 R]", "/Filter 3 0 R", "/Filter")]
    public void A_length_that_names_what_a_filter_or_its_parameters_names_hides_no_loop_through_them(string three, string key, string named)
    {
        // Stream 7's /Length names object 3, as its /DecodeParms, or its /Filter, does: a length reads nothing inside 3, a
        // dictionary or an array, while the filter or its parameters read 5, which 7 holds. Following the length to 3 first
        // must not keep the walk from following the filter or its parameters through it.
        var five = named == "/Filter" ? "/FlateDecode" : "1";
        var header = string.Create(CultureInfo.InvariantCulture, $"5 0 6 {five.Length + 1} ");
        var data = Deflate(header + five + "\n(six)\n");
        var filter = named == "/Filter" ? string.Empty : " /Filter /FlateDecode";
        var written = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, written.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, written.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [3] = (1, written.Object(3, three), 0),
            [7] = (1, written.Object(7, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 2 /First {header.Length} {key}{filter} /Length 3 0 R >>\nstream\n{data}\nendstream")), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
        };
        written.CrossReferenceStream(12, 13, rows, "/Root 1 0 R");

        Single(Validate(written.Bytes), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            $"Object stream 7 needs object 5, which it holds, to be read: its {named} names it, and the object cannot be read before the stream is.");
    }

    [Theory]
    [InlineData("/N", 31, true)]
    [InlineData("/N", 32, false)]
    [InlineData("/Length", 31, true)]
    [InlineData("/Length", 32, false)]
    public void A_chain_of_references_is_followed_as_far_as_a_reference_resolves(string key, int links, bool circular)
    {
        // Stream 7's /N, or /Length, names object 100, the first of a chain of objects each naming the next, the last naming
        // 5, which 7 holds. A reference resolution reads the 32 objects of a chain at most, a /Length's counting the one it
        // names, which the parse reads before it resolves what it gives (#173): past that, the reader never reads 5, and needs
        // nothing.
        const string Data = "5 0 6 2 2 (six) ";
        var written = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, written.Object(1, "<< /Type /Catalog /Pages 2 0 R /Foo 6 0 R >>"), 0),
            [2] = (1, written.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        for (var link = 0; link < links; link++)
        {
            rows[100 + link] = (1, written.Object(100 + link, (link + 1 < links ? 101 + link : 5).ToString(CultureInfo.InvariantCulture) + " 0 R"), 0);
        }

        var count = key == "/N" ? "100 0 R" : "2";
        var length = key == "/Length" ? "100 0 R" : Data.Length.ToString(CultureInfo.InvariantCulture);
        rows[7] = (1, written.Object(7, $"<< /Type /ObjStm /N {count} /First 8 /Length {length} >>\nstream\n{Data}\nendstream"), 0);
        rows[5] = (2, 7, 0);
        rows[6] = (2, 7, 1);
        written.CrossReferenceStream(12, 100 + links, rows, "/Root 1 0 R");

        Validate(written.Bytes).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().Be(circular);

        using var document = new PdfReader().Open(written.Bytes);
        document.GetObject(new PdfObjectId(6));
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Contains(PdfDiagnosticCode.StreamSelfReference).Should().Be(circular);
    }

    [Fact]
    public void Of_two_objects_an_object_stream_holds_and_needs_the_one_the_reader_needs_first_is_named()
    {
        // Object 3, which the stream's /DecodeParms names, is an array of 5 and 6, both in the stream. The one Flate step
        // reads the element at its place, 5, and nothing else of the array: 5 is the object the reader needs, and names
        // (#277). The walk took the last value it met first, and named 6.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "[5 0 R 6 0 R]")
            .WithObject(5, "1")
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: true, objectStreamEntries: "/DecodeParms 3 0 R");

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 7 needs object 5, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
        ReaderNeeds(file).Should().Be(5);
    }

    [Fact]
    public void An_object_stream_whose_count_it_holds_is_circular_and_not_also_broken()
    {
        var file = ObjectStream("/N 5 0 R", "2", compress: false);

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 7 needs object 5, which it holds, to be read: its /N names it, and the object cannot be read before the stream is.");
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeFalse("the loop is the fault, reported once");
    }

    [Theory]
    [InlineData("/Type 5 0 R  ", false)]
    [InlineData("/Type 4 0 R  ", true)]
    public void An_object_stream_whose_type_it_holds_is_circular_and_not_also_broken(string type, bool throughAReference)
    {
        // Stream 7's /Type names object 5, /ObjStm, which the stream holds — directly, or through object 4, written in the
        // file, whose value is a reference to 5: the reader resolves /Type as it decides whether 7 is an object stream
        // (#274), and cannot read 5 before 7. The loop is the fault, as one through /N is.
        var written = Encoding.Latin1.GetString(ObjectStreamWith(throughAReference ? "5 0 R" : "(four)"));
        var file = Encoding.Latin1.GetBytes(written.Replace("/Type /ObjStm", type, StringComparison.Ordinal));

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 7 needs object 5, which it holds, to be read: its /Type names it, and the object cannot be read before the stream is.");
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeFalse("the loop is the fault, reported once");
    }

    [Theory]
    [InlineData("/Type [5 0 R]", "(four)")]
    [InlineData("/Type 4 0 R  ", "<< /X 5 0 R >>")]
    public void An_object_stream_whose_type_holds_a_reference_inside_a_value_is_broken_not_circular(string type, string four)
    {
        // Stream 7's /Type is an array holding a reference to 5, or names object 4, a dictionary that does: the reader
        // resolves a /Type as a reference resolves — the object it names, while that is a reference in turn — and reads
        // nothing inside an array or a dictionary, so 5 is never needed. No /Type /ObjStm: the stream is broken.
        var written = Encoding.Latin1.GetString(ObjectStreamWith(four));
        var file = Encoding.Latin1.GetBytes(written.Replace("/Type /ObjStm", type, StringComparison.Ordinal));

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamBroken).Message.Should().EndWith("is a stream that is not of /Type /ObjStm.");
        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
    }

    [Fact]
    public void An_object_stream_whose_count_is_an_array_holding_a_reference_it_holds_is_broken_not_circular()
    {
        // Stream 7's /N is an array that holds a reference to 5, which the stream holds: the reader reads no count from an
        // array, and needs nothing inside it; the stream has no /N, and is broken.
        var report = Validate(ObjectStream("/N [5 0 R]", "2", compress: false));

        Single(report, PdfValidationRuleIds.XRefObjectStreamBroken).Message.Should().EndWith("cannot be read: it has no /N that gives a count of objects.");
        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
    }

    [Fact]
    public void A_stream_of_another_type_whose_length_it_holds_is_broken_not_circular()
    {
        // Stream 7 is not of /Type /ObjStm, and its /Length names object 5, which it would hold. The reader resolves the
        // /Length as it parses the stream, and reports that it needs 5; it then reads the stream's type, and nothing more.
        // The loop is not why its objects are lost — its type is —: the stream is broken, not circular.
        const string Data = "5 0 6 3 17 (six) ";
        var written = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, written.Object(1, "<< /Type /Catalog /Pages 2 0 R /Foo 6 0 R >>"), 0),
            [2] = (1, written.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, written.Object(7, "<< /Type /XObject /N 2 /First 8 /Length 5 0 R >>\nstream\n" + Data + "\nendstream"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
        };
        written.CrossReferenceStream(12, 13, rows, "/Root 1 0 R");
        var file = written.Bytes;

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamBroken).Message.Should().EndWith("is a stream that is not of /Type /ObjStm.");
        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(6)).Should().BeSameAs(PdfNull.Instance);
        document.Diagnostics.Select(diagnostic => diagnostic.Code).Should().Contain(PdfDiagnosticCode.StreamSelfReference)
            .And.Contain(PdfDiagnosticCode.ObjectStreamUnreadable);
    }

    [Fact]
    public void An_object_stream_whose_parameters_are_written_in_the_file_is_sound()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(3, "<< /Predictor 1 >>")
            .WithObject(5, "<< /Title (five) >>")
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: true, objectStreamEntries: "/DecodeParms 3 0 R");

        Validate(file).Findings.Should().BeEmpty();
    }

    [Theory]
    [InlineData(6, 5)]
    [InlineData(5, 6)]
    public void An_object_an_object_stream_needs_is_read_once_the_stream_is_whichever_is_asked_first(int first, int second)
    {
        // #51: the null read while the stream was decoded is not kept.
        using var document = new PdfReader().Open(ObjectStream("/DecodeParms 5 0 R", "<< /Predictor 1 >>"));

        document.GetObject(new PdfObjectId(first)).Should().NotBeOfType<PdfNull>();
        document.GetObject(new PdfObjectId(second)).Should().NotBeOfType<PdfNull>();
        document.GetObject(new PdfObjectId(5)).AsDictionary()!.GetInteger(PdfName.Get("Predictor")).Should().Be(1);
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamSelfReference)
            .Which.Message.Should().Be(
                "Object stream 7 needs object 5, which it holds, to be read: the object reads as null while the stream is decoded, and the stream is decoded without it.");
    }

    [Fact]
    public void An_object_stream_that_can_never_be_read_loses_its_objects_and_says_so_once()
    {
        using var document = new PdfReader().Open(ObjectStream("/N 5 0 R", "2", compress: false));

        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfNull>();
        document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfNull>();
        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamSelfReference).Should().ContainSingle();
    }

    [Fact]
    public void An_object_stream_whose_length_it_holds_is_read_once_its_dictionary_is()
    {
        // The stream's /Length names object 5, which the stream holds: it can only be found by looking for endstream.
        var file = ObjectStream("/Pad (0123456789)", "0", compress: false);
        var text = Encoding.Latin1.GetString(file);
        var dictionary = text.IndexOf("/Pad (0123456789) /Length ", StringComparison.Ordinal);
        var end = text.IndexOf(" >>", dictionary, StringComparison.Ordinal);
        var replaced = "/Length 5 0 R";
        text = text[..dictionary] + replaced.PadRight(end - dictionary) + text[end..];

        using var document = new PdfReader().Open(Encoding.Latin1.GetBytes(text));

        document.GetObject(new PdfObjectId(6)).AsDictionary()!.GetText(PdfName.Get("Title")).Should().Be("six");
        document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfInteger>("the null read while the stream's dictionary was read is not kept");
        document.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamSelfReference);
        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 7 needs object 5, which it holds, to be read: its /Length names it, and the object cannot be read before the stream is.");

        // Asked for first, the stream is read without its length, and still serves its objects afterwards.
        using var streamFirst = new PdfReader().Open(Encoding.Latin1.GetBytes(text));
        streamFirst.GetObject(new PdfObjectId(7)).Should().BeOfType<PdfStream>();
        streamFirst.GetObject(new PdfObjectId(6)).AsDictionary()!.GetText(PdfName.Get("Title")).Should().Be("six");
        streamFirst.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfInteger>();
    }

    [Fact]
    public void An_object_stream_that_needs_two_objects_it_holds_is_reported_once()
    {
        using var document = new PdfReader().Open(ObjectStream("/N 5 0 R /First 6 0 R", "2", compress: true));

        document.GetObject(new PdfObjectId(5));
        document.GetObject(new PdfObjectId(6));

        document.Diagnostics.Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.StreamSelfReference).Should().ContainSingle();
    }

    [Fact]
    public void An_object_stream_stored_in_another_that_needs_an_object_it_holds_is_reported_without_a_position()
    {
        // Object stream 10 is stored in object stream 11, whose /DecodeParms names object 5, which the index places in
        // 10: reading 5 decodes 11, which needs 5. Stream 10 has no offset of its own to report.
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(10, "<< /Type /ObjStm /N 1 /First 4 >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [10], compressObjectStream: true, objectStreamEntries: "/DecodeParms 5 0 R");

        // The index's row for object 5, free as written, places it at index 0 of object stream 10.
        var text = Encoding.Latin1.GetString(file);
        var rows = text.IndexOf("stream\n", text.IndexOf("/Type /XRef", StringComparison.Ordinal), StringComparison.Ordinal) + "stream\n".Length;
        file[rows + (5 * 7)] = 2;
        file[rows + (5 * 7) + 4] = 10;

        using var document = new PdfReader().Open(file);

        document.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance);
        var diagnostic = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.StreamSelfReference).Which;
        diagnostic.Message.Should().Be(
            "Object stream 10 needs object 5, which it holds, to be read: the object reads as null while the stream is decoded, and the stream is decoded without it.");
        diagnostic.Position.Should().Be(-1);
    }

    [Theory]
    [InlineData("free")]
    [InlineData("in object stream 9")]
    public void An_object_stream_the_index_does_not_place_in_the_file_needs_nothing_though_the_file_writes_a_stream_of_its_number(string row)
    {
        // The index places objects 5 and 6 in object stream 7, and lists 7 itself free, or places it in object stream 9:
        // the reader reads 7 from nowhere in the file, decodes nothing of it, and serves 5 and 6 as null. The file writes a
        // stream 7 all the same, first, where a search for its header from the start of the file finds it, and its
        // /DecodeParms names 5. Nothing needs what the reader never decodes: the walk takes a stream only where its row
        // places it in the file.
        var file = new HandWrittenFile(version: "1.5");
        FlateObjectStream(file, 7, [(5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")], "/DecodeParms 5 0 R");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
        };

        if (row == "in object stream 9")
        {
            rows[7] = (2, 9, 0);
            rows[9] = (1, file.ObjectStream(9, [(7, "<< /Title (seven) >>")]), 0);
        }

        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");

        using (var read = new PdfReader().Open(file.Bytes))
        {
            read.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance, "the reader decodes nothing of stream 7");
        }

        using var document = new PdfReader().Open(file.Bytes);
        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
        Validate(file.Bytes).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        ReaderNeeds(file.Bytes).Should().BeNull();
    }

    [Fact]
    public void A_parameter_array_naming_an_object_the_stream_holds_is_circular()
    {
        Single(Validate(ObjectStream("/DecodeParms [5 0 R]", "<< /Predictor 1 >>")), PdfValidationRuleIds.XRefObjectStreamCircular)
            .Message.Should().Be(
                "Object stream 7 needs object 5, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
    }

    [Fact]
    public void Two_object_streams_that_each_need_an_object_of_the_other_are_both_circular()
    {
        var report = Validate(TwoObjectStreams("/DecodeParms 6 0 R", "/DecodeParms 5 0 R"));

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Message).Should().Equal(
                "Object stream 10 needs object 6, which object stream 11 holds, to be read: its /DecodeParms names it, and reading object stream 11 needs object stream 10 in turn.",
                "Object stream 11 needs object 5, which object stream 10 holds, to be read: its /DecodeParms names it, and reading object stream 10 needs object stream 11 in turn.");
    }

    [Fact]
    public void An_object_stream_that_needs_another_which_needs_nothing_is_sound()
    {
        Validate(TwoObjectStreams("/DecodeParms 6 0 R", string.Empty)).Findings.Should().BeEmpty();
    }

    [Fact]
    public void A_chain_of_object_streams_that_leads_elsewhere_is_not_circular()
    {
        // Stream 11 needs object 7, which the index places in an object stream the file lacks: the chain ends there.
        var report = Validate(TwoObjectStreams("/DecodeParms 6 0 R", "/DecodeParms 7 0 R", elsewhere: true));

        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeTrue("object 7's stream is not in the file");
    }

    [Fact]
    public void Object_streams_on_a_loop_are_circular_each_naming_its_first_need_that_leads_back_and_the_tail_into_the_loop_is_not()
    {
        // Stream 10 needs 20, which needs 50 and then 30; 30 needs 40, which needs 20; 50 needs nothing. 20, 30 and 40 lead
        // to one another, and each names its need on the next: 20 not its first, on 50, which leads nowhere. 10 leads into
        // the loop, which does not lead back to it.
        var circular = Validate(NeedingStreams([1, 1, 1, 1, 1], [[21], [51, 31], [41], [21], []]))
            .Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => (finding.Location.Object, finding.Message));

        circular.Should().Equal(
            (new PdfObjectId(20), "Object stream 20 needs object 31, which object stream 30 holds, to be read: its /DecodeParms names it, and reading object stream 30 needs object stream 20 in turn."),
            (new PdfObjectId(30), "Object stream 30 needs object 41, which object stream 40 holds, to be read: its /DecodeParms names it, and reading object stream 40 needs object stream 30 in turn."),
            (new PdfObjectId(40), "Object stream 40 needs object 21, which object stream 20 holds, to be read: its /DecodeParms names it, and reading object stream 20 needs object stream 40 in turn."));
    }

    [Fact]
    public void Whatever_graph_object_streams_make_by_needing_one_another_the_circular_ones_and_what_each_names_are_those_a_search_from_each_need_finds()
    {
        // The walk looked for a way back to each stream with a search from each of its needs, in the order the reader needs
        // them, which cost the square of a chain's length (#168). It finds the streams that lead to one another at once, and
        // a stream is circular, naming the first of its needs that leads back, exactly as the search found. Over graphs of
        // up to eight object streams, each holding up to three objects and needing up to four, any of them its own.
        var graphs =
            from count in Gen.Choose(1, 8)
            from holds in Gen.ArrayOf(Gen.Choose(1, 3), count)
            from lengths in Gen.ArrayOf(Gen.Choose(0, 4), count)
            from picks in Gen.ArrayOf(Gen.Choose(0, holds.Sum() - 1), 4 * count)
            select (holds, lengths, picks);

        Check.One(PropertySettings, Prop.ForAll(graphs.ToArbitrary(), drawn =>
        {
            var (holds, lengths, picks) = drawn;
            var members = new List<(int Stream, int Object)>();

            for (var k = 0; k < holds.Length; k++)
            {
                for (var member = 1; member <= holds[k]; member++)
                {
                    members.Add((k, (10 * (k + 1)) + member));
                }
            }

            var needs = new int[holds.Length][];

            for (var k = 0; k < holds.Length; k++)
            {
                needs[k] = [.. picks.Skip(4 * k).Take(lengths[k]).Select(pick => members[pick].Object)];
            }

            using var document = new PdfReader().Open(NeedingStreams(holds, needs));
            var walk = ObjectStreamDependencies.Run(document);
            var expected = SearchedWayBack(needs, members);

            return walk.CircularStreams.SetEquals(expected.Select(found => found.Stream)) &&
                walk.Circular.Select(finding => finding.Message).SequenceEqual(expected.Select(found => found.Message));
        }));
    }

    [Theory]
    [MemberData(nameof(ValuesDecodingDoesNotRead))]
    public void A_value_decoding_does_not_read_is_needed_by_neither_the_reader_nor_the_walk(string shape)
    {
        // #277's table, and the shapes like it the walk took for loops: decoding reads a filter's names up to the first that
        // ends the chain, of /DecodeParms only what a Flate, LZW or /Crypt step reads — the element at its place,
        // /EarlyChange, /Predictor, and the rest only past a predictor of 1, and the crypt filter's /Name —, and nothing
        // else. The walk followed both keys whole, and found a loop through what the reader never reads.
        var file = DecodingShapes[shape].Build();

        Validate(file).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        ReaderNeeds(file).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(ValuesDecodingReads))]
    public void A_value_decoding_reads_that_leads_to_an_object_the_stream_holds_is_circular_as_the_reader_finds(string shape, string key)
    {
        // What decoding reads, followed as decoding follows it: through objects written in the file, a parameter written as a
        // stream — outside Table 5 of ISO 32000-1 —, whose /Length its parse resolves, and an object another object stream
        // holds, whose value the reader reads on from. The walk stopped at a stream and at a member (#277).
        var file = DecodingShapes[shape].Build();

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive(key));
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeFalse("the loop is the fault, reported once");
        ReaderNeeds(file).Should().Be(5);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void Broken_object_streams_are_kept_whatever_the_room_for_their_rule_to_pass_over_the_circular_ones(int capacity)
    {
        // #168: streams 10, 20 and 30 need, for their /N, the object each holds: circular, and unreadable to the probe; the
        // index places objects in streams 71 to 73, which it lacks. The probe cannot tell the circular ones, which a walk
        // made later finds: it keeps a record of every broken stream, whatever the room, and the rule writes the findings of
        // the others while the report has room for them. Each is counted once, as circular or as broken.
        var file = ValidatorTests.ObjectStreamFaults();
        using var document = new PdfReader().Open(file);
        document.Reader.SettleIndex();

        CrossReferenceProbe.Run(document, room: 0).BrokenObjectStreams.Select(broken => (broken.Stream, broken.Kind)).Should().Equal(
            (10, BrokenObjectStreamKind.Unreadable),
            (20, BrokenObjectStreamKind.Unreadable),
            (30, BrokenObjectStreamKind.Unreadable),
            (71, BrokenObjectStreamKind.NotHeld),
            (72, BrokenObjectStreamKind.NotHeld),
            (73, BrokenObjectStreamKind.NotHeld));

        var report = new PdfValidator(new PdfValidatorOptions { FindingCapacity = capacity }).Validate(document);

        report.ErrorCount.Should().Be(6, "three streams circular and three broken");
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeTrue();
        report.Findings.Select(finding => finding.Location.Object?.Number).Should().Equal(new int?[] { 10, 20, 30, 71 }.Take(capacity));
    }

    [Fact]
    public void Objects_referring_to_nothing_past_the_report_s_room_are_counted_and_not_read_again()
    {
        // #168: the graph read each object that refers to nothing again, once the walk was over, to say where in it the first
        // such reference lies, whatever the report's room. Two hundred such objects, under the smallest cache, 64 objects:
        // the walk reads them from the last to the first, which the cache keeps, and the graph describes them from the
        // first. It reads again those it describes, as many as the report has room for, of which those the cache let go
        // are read from the file: none of the first 64, and of a hundred less than half of what describing every one reads.
        const int Objects = 200;
        var file = HostileInputTests.ObjectsHolding(Objects, "/M 9999 0 R");

        var (none, unread) = Walk(room: 0);
        var (hundred, described) = Walk(room: 100);
        var (every, _) = Walk(room: int.MaxValue);

        unread.MissingReferences.Total.Should().Be(Objects);
        unread.MissingReferences.Kept.Should().Be(0);
        described.MissingReferences.Total.Should().Be(Objects);
        described.MissingReferences.Select(finding => finding.Location.Object?.Number).Should().Equal(Enumerable.Range(3, 100).Select(number => (int?)number));
        (hundred - none).Should().BePositive("the objects described the cache let go are read again");
        (hundred - none).Should().BeLessThan((every - none) / 2, "a hundred objects are described, not two hundred");

        (long Read, ObjectGraph Graph) Walk(int room)
        {
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            var pages = PageTreeWalk.Run(document);
            var before = source.BytesRead;
            var graph = ObjectGraph.Run(document, pages, room);
            return (source.BytesRead - before, graph);
        }
    }

    [Fact]
    public void The_walk_keeps_as_many_objects_as_the_reader_caches_and_reads_again_one_it_let_go()
    {
        // A hundred Flate object streams take their parameters each from an object of its own, written in the file, whose
        // predictor is object 4, shared; the last stream's predictor is the object it holds. Opened with a cache of 64
        // objects, the walk keeps 64 of what it read, lets go of object 4 long before the last stream, and reads it again
        // for the streams after: the last stream alone is circular, and the walk reads more of the file than under a cache
        // of a thousand objects, which keeps all it read. A walk that let nothing go read the same under both (#201).
        const int Streams = 100;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [4] = (1, file.Object(4, "1"), 0),
        };

        for (var k = 0; k < Streams; k++)
        {
            var (stream, member) = (2000 + (2 * k), 2001 + (2 * k));
            var predictor = k + 1 < Streams ? "4 0 R" : string.Create(CultureInfo.InvariantCulture, $"{member} 0 R");
            rows[1000 + k] = (1, file.Object(1000 + k, $"<< /Predictor {predictor} >>"), 0);
            rows[stream] = (1, FlateObjectStream(file, stream, [(member, "1")], string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {1000 + k} 0 R")), 0);
            rows[member] = (2, stream, 0);
        }

        file.CrossReferenceStream(3000, 3001, rows, "/Root 1 0 R");

        var (letGo, found) = Walk(64);
        var (keptAll, _) = Walk(1000);

        found.Circular.Select(finding => finding.Message).Should().Equal(
            "Object stream 2198 needs object 2199, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
        letGo.Should().BeGreaterThan(keptAll, "the walk reads object 4 again once it let go of it");

        (long Read, ObjectStreamDependencies Found) Walk(int cache)
        {
            using var source = new StrictCountingSource(file.Bytes);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = cache }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            var dependencies = ObjectStreamDependencies.Run(document);
            return (source.BytesRead - before, dependencies);
        }
    }

    [Fact]
    public void The_walk_lets_go_of_the_oldest_object_it_kept_when_it_keeps_one_past_as_many_as_the_reader_caches()
    {
        // As above, 65 streams, none circular. The walk keeps, in order, the first stream's parameters, object 4, then each
        // next stream's parameters. Under a cache of 64 objects, keeping the 65th stream's parameters lets go of object 4,
        // which that stream reads again next; under a cache of 65, it lets go of the first stream's parameters alone, and
        // reads no object twice, as under a cache that keeps all.
        const int Streams = 65;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [4] = (1, file.Object(4, "1"), 0),
        };

        for (var k = 0; k < Streams; k++)
        {
            var (stream, member) = (2000 + (2 * k), 2001 + (2 * k));
            rows[1000 + k] = (1, file.Object(1000 + k, "<< /Predictor 4 0 R >>"), 0);
            rows[stream] = (1, FlateObjectStream(file, stream, [(member, "1")], string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {1000 + k} 0 R")), 0);
            rows[member] = (2, stream, 0);
        }

        file.CrossReferenceStream(3000, 3001, rows, "/Root 1 0 R");

        var keptAll = Walk(1000);

        Walk(65).Should().Be(keptAll, "a cache of 65 keeps every object the walk reads again");
        Walk(64).Should().BeGreaterThan(keptAll, "a cache of 64 lets go of object 4 before the last stream reads it");

        long Walk(int cache)
        {
            using var source = new StrictCountingSource(file.Bytes);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = cache }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return source.BytesRead - before;
        }
    }

    [Fact]
    public void An_object_a_run_of_links_ends_at_that_the_walk_keeps_already_is_not_kept_again()
    {
        // As above, 70 streams under a cache of 64, each taking its predictor from object 4 but the second, whose predictor
        // is 3, which names 8, which names 4: the run of 3 and 8 ends at 4, which the first stream's walk kept. Kept once, 4
        // is let go when the 64th stream's parameters are kept, read again by that stream, and kept to the end: the walk
        // reads it twice. Kept again where the run ends, it would be let go a second time, and read a third.
        const int Streams = 70;
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [3] = (1, file.Object(3, "8 0 R"), 0),
            [4] = (1, file.Object(4, "1"), 0),
            [8] = (1, file.Object(8, "4 0 R"), 0),
        };

        for (var k = 0; k < Streams; k++)
        {
            var (stream, member) = (2000 + (2 * k), 2001 + (2 * k));
            rows[1000 + k] = (1, file.Object(1000 + k, k == 1 ? "<< /Predictor 3 0 R >>" : "<< /Predictor 4 0 R >>"), 0);
            rows[stream] = (1, FlateObjectStream(file, stream, [(member, "1")], string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {1000 + k} 0 R")), 0);
            rows[member] = (2, stream, 0);
        }

        file.CrossReferenceStream(3000, 3001, rows, "/Root 1 0 R");

        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, rows[4].Field2).Should().Be(2, "the walk keeps object 4 once, lets go of it once, and reads it again once");
    }

    [Theory]
    [InlineData("50, which the index lists free")]
    [InlineData("70, which object stream 9, known not to decode alike, holds")]
    public void A_run_of_links_ending_where_every_walk_reads_alike_is_worked_out_once_for_the_streams_whose_chains_share_it(string end)
    {
        // Streams 20 and 22 take their parameters from 12, << /Predictor 3 0 R >>, written in the file, as 3 names 8 and 8
        // names the chain's end: 50, or 70, which object stream 9 holds, its /Length being 70 itself, so that 9 does not
        // decode alike — stream 10, which takes its parameters from 70, has the walk find it out before 20 is walked. Either
        // end reads alike for every walk: the run of 3 and 8 is kept once 20's walk worked it out, and 22's takes it, so that
        // the walk reads 8, which the run passes over, once.
        var file = new HandWrittenFile(version: "1.5");
        var member = end.StartsWith("70", StringComparison.Ordinal);
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [3] = (1, file.Object(3, "8 0 R"), 0),
            [8] = (1, file.Object(8, member ? "70 0 R" : "50 0 R"), 0),
            [12] = (1, file.Object(12, "<< /Predictor 3 0 R >>"), 0),
        };

        if (member)
        {
            rows[9] = (1, file.Object(9, "<< /Type /ObjStm /N 1 /First 5 /Length 70 0 R >>\nstream\n70 0 << /Predictor 1 >> \nendstream"), 0);
            rows[70] = (2, 9, 0);
            rows[10] = (1, FlateObjectStream(file, 10, [(11, "1")], "/DecodeParms 70 0 R"), 0);
            rows[11] = (2, 10, 0);
        }

        rows[20] = (1, FlateObjectStream(file, 20, [(21, "1")], "/DecodeParms 12 0 R"), 0);
        rows[21] = (2, 20, 0);
        rows[22] = (1, FlateObjectStream(file, 22, [(23, "1")], "/DecodeParms 12 0 R"), 0);
        rows[23] = (2, 22, 0);
        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");

        using var source = new OffsetCountingSource(file.Bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().Equal(member ? [9] : []);

        ReadsAt(source.Reads, rows[3].Field2).Should().Be(1, "the walk reads the run's first object once");
        ReadsAt(source.Reads, rows[8].Field2).Should().Be(1, "the walk works the run out once, and keeps it");
    }

    [Theory]
    [InlineData("3 0 R", "3 = 8 0 R, 8 = 12 0 R", new[] { 3, 8, 12 }, new[] { 3, 12 })]
    [InlineData("1 0 R", "1 = 8 0 R, 8 = 12 0 R", new[] { 1, 8, 12 }, new[] { 1, 12 })]
    [InlineData("3 0 R", "3 = 1 0 R, 1 = 12 0 R", new[] { 3, 1, 12 }, new[] { 3, 12 })]
    [InlineData("3 0 R", "3 = 0 0 R, which the index places in the file", new[] { 3 }, new[] { 3 })]
    public void The_walk_reads_each_object_of_a_chain_of_links_once_and_keeps_only_the_one_it_starts_from_and_the_one_it_ends_at(string predictor, string chain, int[] read, int[] kept)
    {
        // As above, the second stream's predictor names a chain of links, which ends at object 12, the integer 1, or at
        // object 0, which the reader never reads though the index places it in the file, written there as 12 0 R; the
        // catalog is object 10. The walk reads each object of the chain once, none at all of object 0, and keeps the
        // chain's first object and the one it ends at besides the stream's parameters — none it passes over, nor object 0
        // — so that the smallest cache that lets go of nothing the last stream reads keeps as many objects as there are
        // streams and those kept of the chain: one fewer lets go of object 4.
        const int Streams = 64;
        var file = new HandWrittenFile(version: "1.5");
        var zero = chain.Contains("0 0 R", StringComparison.Ordinal) ? file.Object(0, "12 0 R") : -1;
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [10] = (1, file.Object(10, "<< /Type /Catalog /Pages 11 0 R >>"), 0),
            [11] = (1, file.Object(11, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [4] = (1, file.Object(4, "1"), 0),
            [12] = (1, file.Object(12, "1"), 0),
        };

        foreach (var link in chain.Split(", ", StringSplitOptions.None))
        {
            if (link.Contains(" = ", StringComparison.Ordinal))
            {
                var number = int.Parse(link.AsSpan(0, link.IndexOf(' ', StringComparison.Ordinal)), CultureInfo.InvariantCulture);
                rows[number] = (1, file.Object(number, link[(link.IndexOf('=', StringComparison.Ordinal) + 2)..]), 0);
            }
        }

        for (var k = 0; k < Streams; k++)
        {
            var (stream, member) = (2000 + (2 * k), 2001 + (2 * k));
            rows[1000 + k] = (1, file.Object(1000 + k, $"<< /Predictor {(k == 1 ? predictor : "4 0 R")} >>"), 0);
            rows[stream] = (1, FlateObjectStream(file, stream, [(member, "1")], string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {1000 + k} 0 R")), 0);
            rows[member] = (2, stream, 0);
        }

        file.CrossReferenceStream(3000, 3001, rows, "/Root 10 0 R");
        var bytes = file.Bytes;

        if (zero >= 0)
        {
            var text = Encoding.Latin1.GetString(bytes);
            var row = text.IndexOf("stream\n", text.IndexOf("/Type /XRef", StringComparison.Ordinal), StringComparison.Ordinal) + "stream\n".Length;
            bytes[row] = 1;
            BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(row + 1, 4), (int)zero);
            BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(row + 5, 2), 0);
        }

        var (keptAll, reads) = Walk(1000);
        var cache = Streams + kept.Length;

        foreach (var number in read)
        {
            ReadsAt(reads, rows[number].Field2).Should().Be(1, $"the walk reads object {number} of the chain once");
        }

        if (zero >= 0)
        {
            ReadsAt(reads, zero).Should().Be(0, "the walk never reads object 0");
        }

        Walk(cache).Read.Should().Be(keptAll, $"a cache of {cache} keeps every object the walk reads again");
        Walk(cache - 1).Read.Should().BeGreaterThan(keptAll, $"a cache of {cache - 1} lets go of object 4 before the last stream reads it");

        (long Read, Dictionary<long, int> Reads) Walk(int capacity)
        {
            using var source = new OffsetCountingSource(bytes);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = capacity }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            source.Reads.Clear();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return (source.BytesRead - before, new Dictionary<long, int>(source.Reads));
        }
    }

    [Theory]
    [InlineData("met a level lower first, then higher up")]
    [InlineData("taken a level lower, as far as the reader's nesting reaches")]
    [InlineData("taken a level lower, short of the first stream past the reader's nesting")]
    [InlineData("taken flattened a level lower, short of the first stream past the reader's nesting")]
    [InlineData("taken, its streams parsed")]
    [InlineData("taken up to a stream the walk parsed already")]
    [InlineData("taken flattened up to a stream the walk parsed already")]
    [InlineData("taken short inside a parse, which gives no nest")]
    [InlineData("taken where the reader's nesting cut it, inside a parse")]
    [InlineData("met past a stream the walk parsed already")]
    [InlineData("met past an object of an object stream")]
    [InlineData("met past a run through objects of object streams")]
    [InlineData("taken by a walk of a standing, ending at an object written in the file")]
    [InlineData("taken by a walk of a standing, looping back below its head")]
    [InlineData("taken flattened by a walk of a standing, leading back to it at the reader's nesting")]
    [InlineData("met past a run through objects of object streams, too deep for the run")]
    public void A_nest_the_walk_keeps_is_taken_only_where_the_parse_it_stands_for_would_find_what_it_found(string shape)
    {
        // The parse of a stream met on a chain parses the stream its /Length loads, a level deeper, and so on to the reader's
        // deepest load (#201). The walk keeps the chain of each stream's /Length as that stream's link, and the nest a
        // stream's links lead through flattened (#181). A link that met nothing its own state answers — no object of an
        // object stream — is taken at once to the stream it ends at, a level deeper, as the parse would go: up to a stream
        // parsed already, and as far as the reader's nesting lets the parse reach from where the stream is met, a link whose
        // first load the nesting cut followed again from higher up. Each shape tells links taken from a parse followed where
        // either finds an object stream circular and the other does not: met higher up, a parse reaches a stream further,
        // whose /Length names an object of the stream walked; a stream parsed is not parsed again, from higher up either. The
        // verdict is the one the walk gives with nothing kept.
        var (file, circular) = NestShapes[shape];
        using var document = new PdfReader().Open(file());

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEquivalentTo(circular);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_nest_whose_parse_ended_where_its_chains_do_is_taken_from_higher_up(bool holdingOneTaken)
    {
        // Object stream 10 meets stream 400 under its /Length, at the third level, and 12 meets 500 under its /N, at the
        // second; each heads a nest of twenty streams leading into a nest of eight, of 100 and of 600, whose last takes its
        // /Length from a direct 2 — nests 6 met first, at the second level, when 400's holds a nest taken whole. 14 meets ten
        // other such nests of eight, which, under the smallest cache, 64 objects, let go of every stream of 400's and 500's,
        // the reader as well, and of none of their links, which the walk keeps for 62 times as many streams (#181). 16 meets
        // 400, or 500, at the second level: 400's links met nothing the walk's state answers, and its parse ended where its
        // chains do, short of the reader's nesting, so that from higher up it goes through the same streams; its links are
        // taken at once, as 500's are, and none of their streams is read again (#201). Followed, as when 16 is the first to
        // meet 400, 10's /Length written directly, the parse reads its 28 streams: 390 to 470 KB.
        const int Heads = 10;
        var written = Merged(StreamChain(100, 9, "2"), StreamChain(600, 9, "2"));
        written = Merged(written, Merged(StreamChain(400, 20, "100 0 R"), StreamChain(500, 20, "600 0 R")));
        var heads = new StringBuilder();

        for (var head = 0; head < Heads; head++)
        {
            written = Merged(written, StreamChain(200 + (10 * head), 9, "2"));
            heads.Append(CultureInfo.InvariantCulture, $"{200 + (10 * head)} 0 R ");
        }

        var none = Walk("<< >>");
        var lowerFirst = Walk("400 0 R");
        var higherFirst = Walk("500 0 R");
        var noneFollowed = Walk("<< >>", tenLength: null);
        var followed = Walk("400 0 R", tenLength: null);

        (lowerFirst - none).Should().BeLessThan((higherFirst - none) * 5 / 4, "the nest is taken at once, as one found at the second level is");
        (lowerFirst - none).Should().BeLessThan((followed - noneFollowed) * 3 / 4, "the nest is taken rather than its parse followed again");

        long Walk(string parameters, string? tenLength = "400 0 R")
        {
            var file = PlainObjectStreams(
                written,
                new(6, holdingOneTaken ? "/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 600 0 R]" : string.Empty, [(7, "<< >>")]),
                new(10, string.Empty, [(11, "<< >>")], Length: tenLength),
                new(12, string.Empty, [(13, "<< >>")], Count: "500 0 R"),
                new(14, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", Heads))}] /DecodeParms [{heads}]", [(15, "<< >>")]),
                new(16, $"/Filter /FlateDecode /DecodeParms {parameters}", [(17, "<< >>")]));
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return source.BytesRead - before;
        }
    }

    [Fact]
    public void A_nest_found_again_from_higher_up_lets_go_of_no_other_nest()
    {
        // Object stream 10 meets stream 100 under its /DecodeParms; 12 meets 200 under its /Length, at the third level, and 62
        // more under its /DecodeParms, each heading a nest of eight streams; 200 heads a nest of 62 streams, which its parse
        // from the third level follows to the reader's deepest load, where it is cut. Opened with the smallest cache, 64
        // objects, the walk keeps the links of every stream of the 64 nests. 14 meets 200 at the second level, where its parse
        // reaches further: the link the cut left is followed again and kept in its place, and the walk lets go of no other
        // — 16 meets 100, or the first of the 62, and takes either nest's links at once, reading none of its streams again
        // (#201, #181).
        const int Heads = 62;
        var written = Merged(StreamChain(100, 9, "2"), StreamChain(200, 63, "2"));
        var heads = new StringBuilder();

        for (var head = 0; head < Heads; head++)
        {
            written = Merged(written, StreamChain(1000 + (10 * head), 9, "2"));
            heads.Append(CultureInfo.InvariantCulture, $"{1000 + (10 * head)} 0 R ");
        }

        var none = Walk("<< >>");
        var first = Walk("100 0 R");
        var later = Walk("1000 0 R");

        first.Should().Be(none, "the walk keeps the links of the first nest it found");
        later.Should().Be(none, "the walk keeps the links of the later nests");

        long Walk(string parameters)
        {
            var file = PlainObjectStreams(
                written,
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", Heads))}] /DecodeParms [{heads}]", [(13, "<< >>")], Length: "200 0 R"),
                new(14, "/Filter /FlateDecode /DecodeParms 200 0 R", [(15, "<< >>")]),
                new(16, $"/Filter /FlateDecode /DecodeParms {parameters}", [(17, "<< >>")]));
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return source.BytesRead - before;
        }
    }

    [Fact]
    public void A_nest_found_again_from_higher_up_takes_the_place_of_the_one_kept()
    {
        // Object stream 10 meets stream 100, heading a nest of eight; 12 meets 200 under its /Length, at the third level, and
        // two streams heading nests of eight; 200 heads a nest of 62 streams, each taking its /Length from the object after
        // it, which names the next, and its parse from the third level follows the nest to the reader's deepest load, where
        // the nesting cuts the last chain at its first object, 323: the walk keeps the link of each stream it reached, the
        // last saying the nesting cut its chain (#181). 14 meets 200 at the second level, where its parse reaches further:
        // that chain is followed again from higher up, 323 read, its link kept in place of the one the cut left, and the
        // nest kept flattened. Then, four times, a stream meets two chains of 40 streams, which under the smallest cache, 64
        // objects, let go of every object of 200's nest, the reader as well, and of none of its links, and the next stream
        // meets 200 at the second level, or 100, which no cut left short: it takes 200's nest at once, as it takes 100's,
        // reading nothing. Had the link the cut left stayed, each meeting followed that chain again from the cut, and read
        // 323 again, 32 KB in all (#201).
        const int Meetings = 4;

        Walk(meets: 200).Should().Be(Walk(meets: 100), "each meeting takes the nest found from higher up as one no cut left short");

        // Each meeting after 14, past two chains of 40 streams, meets `meets`: 200, or 100.
        long Walk(int meets)
        {
            var written = Merged(Merged(StreamChain(100, 9, "2"), LinkedStreamChain(200, 63, "2")), Merged(StreamChain(1000, 9, "2"), StreamChain(1010, 9, "2")));
            var streams = new List<PlainObjectStream>
            {
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [1000 0 R 1010 0 R]", [(13, "<< >>")], Length: "200 0 R"),
                new(14, "/Filter /FlateDecode /DecodeParms 200 0 R", [(15, "<< >>")]),
            };

            for (var meeting = 0; meeting < Meetings; meeting++)
            {
                var spacers = 10_000 + (1_000 * meeting);
                written = Merged(written, Merged(StreamChain(spacers, 40, "2"), StreamChain(spacers + 100, 40, "2")));
                streams.Add(new(20 + (4 * meeting), string.Create(CultureInfo.InvariantCulture, $"/Filter [/FlateDecode /FlateDecode] /DecodeParms [{spacers} 0 R {spacers + 100} 0 R]"), [(21 + (4 * meeting), "<< >>")]));
                streams.Add(new(22 + (4 * meeting), string.Create(CultureInfo.InvariantCulture, $"/Filter /FlateDecode /DecodeParms {meets} 0 R"), [(23 + (4 * meeting), "<< >>")]));
            }

            using var source = new StrictCountingSource(PlainObjectStreams(written, [.. streams]));
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return source.BytesRead - before;
        }
    }

    [Fact]
    public void The_walk_keeps_the_links_of_62_times_as_many_streams_as_the_reader_caches_objects_and_follows_again_one_it_let_go()
    {
        // Object streams 10 to 24, eight of them, each take 64 Flate steps' parameters from 64 streams, each heading a nest of
        // eight streams, each taking its /Length from an object naming the next, the last from a direct 2: 4,608 streams
        // whose /Length the walk follows. Opened with the smallest cache, 64 objects, the walk keeps the links of 3,968 of
        // them, the first noted first let go: the first 71 heads' and the last stream of the 72nd's, as it finds the last
        // (#181). 26 meets the first head, whose nest it follows again, reading every object of it; the 72nd, whose links it
        // takes but the last, reading that stream alone; or the 257th, whose links it takes, reading nothing: a link holds
        // what the walk reads of its stream, and says whether the stream gives parameters, which these do not. A store of as
        // many nests as the reader caches objects kept the last 64 heads' alone, and the walk read the 72nd's nest and the
        // 257th's again.
        const int Streams = 8;
        const int Heads = 64 * Streams;
        var written = new Dictionary<int, string>();
        var parameters = new StringBuilder[Streams];

        for (var head = 0; head < Heads; head++)
        {
            written = Merged(written, LinkedStreamChain(100 + (20 * head), 9, "2"));
            (parameters[head / 64] ??= new StringBuilder()).Append(CultureInfo.InvariantCulture, $"{100 + (20 * head)} 0 R ");
        }

        var none = Walk("<< >>");
        var letGo = Walk("100 0 R");
        var partly = Walk(string.Create(CultureInfo.InvariantCulture, $"{100 + (20 * 71)} 0 R"));
        var kept = Walk(string.Create(CultureInfo.InvariantCulture, $"{100 + (20 * 256)} 0 R"));

        kept.Should().Be(none, "a nest whose links are kept is taken without reading any of its streams again");
        (letGo - none).Should().BeGreaterThan(9 * 64, "a nest whose links were let go is followed again, its objects read again");
        (partly - none).Should().BeInRange(1, (letGo - none) / 4, "a nest whose last link alone was let go reads its last stream alone again");

        long Walk(string meets)
        {
            var streams = new List<PlainObjectStream>();

            for (var stream = 0; stream < Streams; stream++)
            {
                streams.Add(new(10 + (2 * stream), $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [{parameters[stream]}]", [(11 + (2 * stream), "<< >>")]));
            }

            streams.Add(new(26, $"/Filter /FlateDecode /DecodeParms {meets}", [(27, "<< >>")]));
            using var source = new StrictCountingSource(PlainObjectStreams(written, [.. streams]));
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return source.BytesRead - before;
        }
    }

    [Fact]
    public void A_stream_a_link_leads_to_whose_own_link_was_let_go_keeps_the_parameters_it_gives_as_it_is_read_again()
    {
        // Object stream 6 takes its parameters from stream 100, whose /Length names stream 101, which gives a predictor of 12
        // whose /Colors is 15, which object stream 14 holds: the walk keeps 101's link first, then 100's (#181). Object
        // streams 10 and 12 then meet 128 nests of 31 streams by /Length, the last of 30, whose 3,967 links, under the
        // smallest cache, 64 objects, let go of 101's link alone. 14 takes its first Flate step's parameters from 100, whose
        // link leads to 101, which is read again, and whose link, kept again, says it gives parameters, kept with it; and
        // its second step's from 101, which gives them: decoding reads 15, which 14 holds, and 14 is circular.
        var written = Merged(
            new() { [100] = "<< /Length 101 0 R >>\nstream\nab\nendstream", [101] = "<< /Predictor 12 /Colors 15 0 R /Length 2 >>\nstream\nab\nendstream" },
            StreamChain(1000 + (40 * 127), 30, "2"));
        var heads = new StringBuilder[2];

        for (var head = 0; head < 127; head++)
        {
            written = Merged(written, StreamChain(1000 + (40 * head), 31, "2"));
            (heads[head / 64] ??= new StringBuilder()).Append(CultureInfo.InvariantCulture, $"{1000 + (40 * head)} 0 R ");
        }

        heads[1].Append(CultureInfo.InvariantCulture, $"{1000 + (40 * 127)} 0 R");
        var steps = $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms";
        var file = PlainObjectStreams(
            written,
            new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
            new(10, $"{steps} [{heads[0]}]", [(11, "<< >>")]),
            new(12, $"{steps} [{heads[1]}]", [(13, "<< >>")]),
            new(14, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 101 0 R]", [(15, "<< >>")]));
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(file);

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEquivalentTo([14]);
    }

    [Fact]
    public void A_stream_whose_link_is_followed_again_keeps_the_parameters_it_gives_though_following_its_length_let_them_go()
    {
        // Object streams 30, 34 and 36 take their parameters from stream 10, which gives /Predictor 1 and takes its /Length
        // from 41, which object stream 40 holds, 11 0 R: stream 11, which gives /Predictor 1 as well. The walk keeps 11's
        // link and parameters, then 10's (#181); 10's link met an object of an object stream, and is followed again at each
        // meeting. Object stream 32 takes 63 Flate steps' parameters from 63 streams giving /Predictor 1, which, under the
        // smallest cache, 64 objects, let go of 11's parameters. 34 meets 10, whose parameters are kept, and follows its link
        // again to 11, which is read again, and whose parameters, kept again, let go of 10's: 10's are kept again with its
        // link, and 36 takes them, reading 10 no more. 10 is read once, as 30's walk first meets it.
        var written = new Dictionary<int, string>
        {
            [10] = "<< /Predictor 1 /Length 41 0 R >>\nstream\nab\nendstream",
            [11] = "<< /Predictor 1 /Length 2 >>\nstream\nab\nendstream",
        };
        var parameters = new StringBuilder();

        for (var k = 0; k < 63; k++)
        {
            written[100 + k] = "<< /Predictor 1 /Length 2 >>\nstream\nab\nendstream";
            parameters.Append(CultureInfo.InvariantCulture, $"{100 + k} 0 R ");
        }

        var file = PlainObjectStreams(
            written,
            new(30, "/Filter /FlateDecode /DecodeParms 10 0 R", [(31, "<< >>")]),
            new(32, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 63))}] /DecodeParms [{parameters}]", [(33, "<< >>")]),
            new(34, "/Filter /FlateDecode /DecodeParms 10 0 R", [(35, "<< >>")]),
            new(36, "/Filter /FlateDecode /DecodeParms 10 0 R", [(37, "<< >>")]),
            new(40, string.Empty, [(41, "11 0 R")]));
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, 10)).Should().Be(1, "a stream whose link is followed again keeps its parameters with its link, whatever the follow let go");
    }

    [Theory]
    [InlineData(300, 301, 2)]
    [InlineData(100, 200, 3)]
    public void A_link_is_clean_by_its_own_chain_whatever_the_chain_it_was_met_on_met(int meets, int row, int reads)
    {
        // Object stream 6 takes its parameters from stream 100, whose /Length names 200, written in the file, which names 21,
        // which object stream 20 holds as 300 0 R: stream 300, whose /Length names 301, which names stream 302, and so on to
        // 306. 100's chain met an object of an object stream, and its link is followed again at each meeting; 300's met
        // none, and is taken at once, as each link below it is (#181). Object stream 8 then reads 64 dictionaries, which, under
        // the smallest cache, 64 objects, let go of what the walk read of the chains, and 10 meets 300, or 100. 301 is read as
        // 6's walk follows 300's /Length, and as the reader resolves it; 300's link taken, 10's walk reads it no more. 200 is
        // read as 6's walk follows 100's /Length, and as the reader resolves it; 100's link followed again, 10's walk reads it
        // once more. Had 300's link taken what 100's chain met before it, or 100's what 300's met, 10's walk read 301 again,
        // or 200 no more.
        var written = Merged(
            new() { [100] = "<< /Length 200 0 R >>\nstream\nab\nendstream", [200] = "21 0 R" },
            LinkedStreamChain(300, 4, "2"));
        var after = new StringBuilder();

        for (var k = 0; k < 64; k++)
        {
            written[1000 + k] = "<< /Predictor 1 >>";
            after.Append(CultureInfo.InvariantCulture, $"{1000 + k} 0 R ");
        }

        var file = PlainObjectStreams(
            written,
            new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
            new(8, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [{after}]", [(9, "<< >>")]),
            new(10, string.Create(CultureInfo.InvariantCulture, $"/Filter /FlateDecode /DecodeParms {meets} 0 R"), [(11, "<< >>")]),
            new(20, string.Empty, [(21, "300 0 R")]));
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, row)).Should().Be(reads, "a link that met an object of an object stream is followed again, and one that met none taken at once");
    }

    [Theory]
    [InlineData(false, 1, 3)]
    [InlineData(true, 69, 3)]
    public void Only_the_link_the_reader_s_nesting_cut_is_followed_again_from_higher_up(bool deeper, int row, int reads)
    {
        // Object stream 6 takes its parameters from stream 100, which heads 63 streams, or 40, each taking its /Length
        // from the object after it, which names the next, the last from 70, written in the file: the walk keeps their
        // links (#181). Of 63, the last is met at the 64th load, and its chain, a level deeper, cut by the reader's
        // nesting: its link alone says so. Of 40, object stream 8 meets 500, which heads 28 streams by /Length, the
        // last naming 100, met at the 30th level: its links, taken at once, reach the 35th stream at the 64th, where
        // the reader's nesting cuts its chain, and the walk keeps that stream's link as it found it from higher up. 8
        // then reads 64 dictionaries, 63 past 500, which, under the smallest cache, 64 objects, let go of what the
        // walks read of the chains, and 10 meets 100 at the second level, and takes its links at once. The object after
        // the head, or after the 35th stream, is read by 6's walk alone, as it follows the nest and as the reader
        // resolves the /Length of the streams it reads, the reader keeping what it read of the 35th from each depth apart
        // (#163). Had a cut below a link been taken for its own, or a link cut from a deeper meeting been kept cut, 10's
        // walk followed the nest again from there.
        var written = Merged(LinkedStreamChain(100, deeper ? 40 : 63, "70 0 R"), new() { [70] = "2" });
        written = Merged(written, StreamChain(500, 28, "100 0 R"));
        var after = new StringBuilder();

        for (var k = 0; k < 64; k++)
        {
            written[1000 + k] = "<< /Predictor 1 >>";
            after.Append(CultureInfo.InvariantCulture, $"{1000 + k} 0 R ");
        }

        var file = PlainObjectStreams(
            written,
            new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
            new(8, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [{(deeper ? "500 0 R " : string.Empty)}{after}]", [(9, "<< >>")]),
            new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]));
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, 100 + row)).Should().Be(reads, "10's walk takes the links 6's kept, none of which the reader's nesting cut from higher up");
    }

    [Theory]
    [InlineData(3, "100 0 R", false, false, 101, 3)]
    [InlineData(16, "108 0 R 100 0 R", false, false, 107, 3)]
    [InlineData(16, "100 0 R", true, false, 107, 3)]
    [InlineData(6, "100 0 R 101 0 R", false, true, 102, 3)]
    public void A_nest_kept_flattened_is_taken_as_its_links_would_be_however_short(int streams, string meets, bool singles, bool extended, int row, int reads)
    {
        // Object streams 6 and 8 take their parameters from stream 100, which heads a nest of 3, 6 or 16 streams by
        // /Length, the last giving a direct 2: the walk keeps their links, and 8's walk takes them, keeping the nest
        // flattened, however short (#181). When `extended` says so, 8 meets the 4th stream first, then 100, whose links
        // stop at it, parsed already, and keeps the nest flattened short of it; 16 meets 100, takes the nest flattened,
        // and on past it through the links, and keeps the whole nest flattened in its place. When `singles` says so,
        // object streams 20 and 22 each take 64 Flate steps' parameters from the same 64 streams, each heading a nest
        // of 2: 22's walk takes each through its one link, and keeps none flattened. Object streams 30 and 32 meet 128
        // nests of 32 streams, whose 4,096 links, under the smallest cache, 64 objects, let go of those of 100's nest.
        // 34 then meets 100, which it takes flattened; or meets the 9th stream of its nest first, then 100, whose nest
        // it takes flattened as far as that stream, parsed already; or meets 100, then its 2nd stream, parsed already.
        // The 2nd stream, the 3rd or the 8th, is read by 6's walk, and as the reader resolves the /Length of the
        // streams above it, as 6's walk reads 100 and as 34's reads 100 again, its link let go — but by 34's walk,
        // which takes it flattened, parsing each stream of the nest, and goes no further.
        var written = StreamChain(100, streams, "2");
        var heads = new StringBuilder[2];
        var pairs = new StringBuilder();

        for (var head = 0; head < 128; head++)
        {
            written = Merged(written, StreamChain(1000 + (40 * head), 32, "2"));
            (heads[head / 64] ??= new StringBuilder()).Append(CultureInfo.InvariantCulture, $"{1000 + (40 * head)} 0 R ");
        }

        for (var pair = 0; pair < 64; pair++)
        {
            written = Merged(written, StreamChain(10_000 + (2 * pair), 2, "2"));
            pairs.Append(CultureInfo.InvariantCulture, $"{10_000 + (2 * pair)} 0 R ");
        }

        var steps = $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms";
        var file = PlainObjectStreams(
            written,
            new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
            new(8, extended ? "/Filter [/FlateDecode /FlateDecode] /DecodeParms [103 0 R 100 0 R]" : "/Filter /FlateDecode /DecodeParms 100 0 R", [(9, "<< >>")]),
            new(16, extended ? "/Filter /FlateDecode /DecodeParms 100 0 R" : string.Empty, [(17, "<< >>")]),
            new(20, singles ? $"{steps} [{pairs}]" : string.Empty, [(21, "<< >>")]),
            new(22, singles ? $"{steps} [{pairs}]" : string.Empty, [(23, "<< >>")]),
            new(30, $"{steps} [{heads[0]}]", [(31, "<< >>")]),
            new(32, $"{steps} [{heads[1]}]", [(33, "<< >>")]),
            new(34, $"/Filter [/FlateDecode /FlateDecode] /DecodeParms [{meets}]", [(35, "<< >>")]));
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, row)).Should().Be(reads, "34's walk takes the nest flattened, and goes no further than its links would");
    }

    [Theory]
    [InlineData("a nest flattened through links the rebuilt index places otherwise", new int[0])]
    [InlineData("a nest flattened short through links the rebuilt index places otherwise, taken on through links it places alike", new int[0])]
    [InlineData("a stream a walk of a standing met the rebuilt index placing otherwise what its /Length loads", new[] { 8, 60 })]
    public void After_a_rebuild_a_walk_of_a_standing_takes_only_the_links_and_nests_the_reader_s_index_places_as_the_chain_s(string shape, int[] circular)
    {
        // A row leading nowhere makes the validation rebuild the index, which places each object written twice at its
        // second copy, where the chain's row places its first. Stream 100, written once, heads a nest of streams by
        // /Length written twice; the walks that judge keep their links, which the rebuilt index places otherwise, and
        // take them, keeping the nest flattened (#181). The walk of the standing of object stream 60, which takes its
        // parameters from 100 and holds an object that leads 8, or 10, to an object it holds, follows the decoding the
        // reader makes through its own index (#312): it takes no link and no nest the rebuilt index places otherwise,
        // and meets the first stream written twice, which tells it 60 does not decode alike — the nest kept flattened
        // short of 104 by 6, as 104 was parsed first, then taken on by 8 through the links of 104 and 105, written
        // once, as well. 60's object is a need of the stream that read it, and none is circular. Where 100's /Length
        // names 101, written twice, 9 0 R, the walk of 60's standing meets 101 and keeps no link of 100, so that the
        // walk that judges 8 follows 100's /Length through the chain's index to 9, which 8 holds: 8 and 60 need each
        // other.
        var (written, twice, streams) = shape switch
        {
            "a nest flattened through links the rebuilt index places otherwise" => (
                Merged(new() { [100] = "<< /Length 101 0 R >>\nstream\nab\nendstream" }, StreamChain(101, 4, "2")),
                new HashSet<int> { 101, 102, 103, 104 },
                new PlainObjectStream[]
                {
                    new(4, "/Filter /FlateDecode /DecodeParms 100 0 R", [(5, "<< >>")]),
                    new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
                    new(8, "/Filter /FlateDecode /DecodeParms 61 0 R", [(9, "<< >>")]),
                    new(60, "/Filter /FlateDecode /DecodeParms 100 0 R", [(61, "9 0 R")]),
                }),
            "a nest flattened short through links the rebuilt index places otherwise, taken on through links it places alike" => (
                Merged(new() { [100] = "<< /Length 101 0 R >>\nstream\nab\nendstream" }, StreamChain(101, 5, "2")),
                new HashSet<int> { 101, 102, 103 },
                new PlainObjectStream[]
                {
                    new(4, "/Filter /FlateDecode /DecodeParms 100 0 R", [(5, "<< >>")]),
                    new(6, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [104 0 R 100 0 R]", [(7, "<< >>")]),
                    new(8, "/Filter /FlateDecode /DecodeParms 100 0 R", [(9, "<< >>")]),
                    new(10, "/Filter /FlateDecode /DecodeParms 61 0 R", [(11, "<< >>")]),
                    new(60, "/Filter /FlateDecode /DecodeParms 100 0 R", [(61, "11 0 R")]),
                }),
            _ => (
                new Dictionary<int, string> { [100] = "<< /Length 101 0 R >>\nstream\nab\nendstream", [101] = "9 0 R" },
                new HashSet<int> { 101 },
                new PlainObjectStream[]
                {
                    new(8, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [61 0 R 100 0 R]", [(9, "<< >>")]),
                    new(60, "/Filter /FlateDecode /DecodeParms 100 0 R", [(61, "<< >>")]),
                }),
        };

        using var document = new PdfReader().Open(RebuiltObjectStreams(written, twice, streams));
        document.Reader.SettleIndex();
        document.WasRepaired.Should().BeTrue();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEquivalentTo(circular);
    }

    [Theory]
    [InlineData("links the rebuilt index places otherwise, taken by the walk that judges", 101, 1)]
    [InlineData("a link the rebuilt index places alike, met past an object it places otherwise, taken by a walk of a standing", 301, 1)]
    [InlineData("a nest flattened through links the rebuilt index places otherwise, taken by the walk that judges once its links were let go", 108, 1)]
    public void After_a_rebuild_the_links_and_nests_a_walk_may_take_are_taken_reading_nothing_again(string shape, int row, int reads)
    {
        // A row leading nowhere makes the validation rebuild the index, which places each object written twice at its
        // second copy, where the chain's row places its first. Object stream 6 takes its parameters from stream 100,
        // which heads 4 streams each taking its /Length from the object after it, written twice, which names the next;
        // or whose /Length names 200, written twice, which names stream 300, which heads 3 streams by objects written
        // once; and 8 reads 64 dictionaries, which, under the smallest cache, 64 objects, let go of what the walk read
        // of the chains. 10 meets 100, and takes its links, which the walk that judges takes whatever the reader's
        // index; or meets 61, which object stream 60 holds, and 60's standing walk takes 300's links, whose own chain
        // the rebuilt index places as the chain's does, whatever 100's met (#181, #312). Or 4 and 6 take their
        // parameters from 100, which heads 15 streams by /Length written twice, which 6's walk keeps flattened; object
        // streams 20 and 22 meet 128 nests of 32 streams, whose 4,096 links let go of those of 100's nest; and 30 meets
        // 100, and takes the nest flattened, which the walk that judges takes whatever the reader's index. The object
        // after 100, 300's, or the 8th stream, is read once, as the chain's index places it, before the last walk,
        // which reads it no more.
        var after = new StringBuilder();
        var heads = new StringBuilder[2];
        var filler = new Dictionary<int, string>();

        for (var k = 0; k < 64; k++)
        {
            filler[1000 + k] = "<< /Predictor 1 >>";
            after.Append(CultureInfo.InvariantCulture, $"{1000 + k} 0 R ");
        }

        for (var head = 0; head < 128; head++)
        {
            filler = Merged(filler, StreamChain(2000 + (40 * head), 32, "2"));
            (heads[head / 64] ??= new StringBuilder()).Append(CultureInfo.InvariantCulture, $"{2000 + (40 * head)} 0 R ");
        }

        var steps = $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms";
        var (written, twice, streams) = shape switch
        {
            "links the rebuilt index places otherwise, taken by the walk that judges" => (
                Merged(LinkedStreamChain(100, 4, "2"), filler),
                new HashSet<int> { 101, 103, 105 },
                new PlainObjectStream[]
                {
                    new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
                    new(8, $"{steps} [{after}]", [(9, "<< >>")]),
                    new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                }),
            "a link the rebuilt index places alike, met past an object it places otherwise, taken by a walk of a standing" => (
                Merged(Merged(new() { [100] = "<< /Length 200 0 R >>\nstream\nab\nendstream", [200] = "300 0 R" }, LinkedStreamChain(300, 3, "2")), filler),
                new HashSet<int> { 200 },
                new PlainObjectStream[]
                {
                    new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
                    new(8, $"{steps} [{after}]", [(9, "<< >>")]),
                    new(10, "/Filter /FlateDecode /DecodeParms 61 0 R", [(11, "<< >>")]),
                    new(60, "/Filter /FlateDecode /DecodeParms 300 0 R", [(61, "<< >>")]),
                }),
            _ => (
                Merged(Merged(new() { [100] = "<< /Length 101 0 R >>\nstream\nab\nendstream" }, StreamChain(101, 15, "2")), filler),
                new HashSet<int>(Enumerable.Range(101, 15)),
                new PlainObjectStream[]
                {
                    new(4, "/Filter /FlateDecode /DecodeParms 100 0 R", [(5, "<< >>")]),
                    new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
                    new(20, $"{steps} [{heads[0]}]", [(21, "<< >>")]),
                    new(22, $"{steps} [{heads[1]}]", [(23, "<< >>")]),
                    new(30, "/Filter /FlateDecode /DecodeParms 100 0 R", [(31, "<< >>")]),
                }),
        };

        var file = RebuiltObjectStreams(written, twice, streams);
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        document.WasRepaired.Should().BeTrue();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, row)).Should().Be(reads, "the last walk takes the links and the nest a walk may take after a rebuild, reading nothing again");
    }

    [Fact]
    public void The_parameters_the_walk_keeps_are_let_go_in_the_order_their_streams_links_were_kept()
    {
        // Object stream 10 takes its parameters from stream 5, whose /Length names stream 6; both give /Predictor 1. The walk
        // parses 5, and 6 inside 5's parse, and keeps 6's link first, then 5's, each with its stream's parameters (#181). 12
        // then takes 63 Flate steps' parameters from 63 more streams that give some, which, under the smallest cache, 64
        // objects, let go of the parameters kept first, 6's, and of 5 among the objects the walk keeps; 14 meets 5, and
        // takes it from its link and its parameters kept, reading it no more, and 16 meets 6, whose parameters were let go,
        // and reads it again. Parameters kept as their streams are first read, before their parse, let go of 5's instead.
        var written = new Dictionary<int, string>
        {
            [5] = "<< /Predictor 1 /Length 6 0 R >>\nstream\nab\nendstream",
            [6] = "<< /Predictor 1 /Length 2 >>\nstream\nab\nendstream",
        };
        var parameters = new StringBuilder();

        for (var k = 0; k < 63; k++)
        {
            written[100 + k] = "<< /Predictor 1 /Length 2 >>\nstream\nab\nendstream";
            parameters.Append(CultureInfo.InvariantCulture, $"{100 + k} 0 R ");
        }

        var file = PlainObjectStreams(
            written,
            new(10, "/Filter /FlateDecode /DecodeParms 5 0 R", [(11, "<< >>")]),
            new(12, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 63))}] /DecodeParms [{parameters}]", [(13, "<< >>")]),
            new(14, "/Filter /FlateDecode /DecodeParms 5 0 R", [(15, "<< >>")]),
            new(16, "/Filter /FlateDecode /DecodeParms 6 0 R", [(17, "<< >>")]));
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, 5)).Should().Be(1, "5's parameters, kept after 6's, are kept still");
        ReadsAt(source.Reads, RowOf(file, 6)).Should().Be(2, "6's parameters, kept first, were let go first");
    }

    [Fact]
    public void Links_the_walk_follows_again_take_one_place_each_among_the_links_it_keeps()
    {
        // Object streams 10, 12 and 14 each take 64 Flate steps' parameters from the same 64 streams, each taking its /Length
        // from object 31, which object stream 30 holds: their links met an object of an object stream, and are followed
        // again, and kept again, at each meeting (#181). Object streams 16 and 18 then each take 64 steps' parameters from 64
        // streams, each heading a nest of 32 streams by /Length, the last giving a direct 2: 4,096 more links, past the
        // 3,968 the walk keeps under the smallest cache, 64 objects. The links followed again kept their first place, and
        // went first; the 128 that came next after them, the first four nests', were let go: 20 meets the first nest, and
        // follows it again, reading its streams. Had each meeting of a link followed again taken a place of its own, the
        // places it left let go of no link, and the walk kept more links than its bound, the first nest's among them.
        const int Heads = 128;
        const int Again = 64;
        var written = new Dictionary<int, string>();
        var heads = new StringBuilder[Heads / 64];
        var again = new StringBuilder();

        for (var k = 0; k < Again; k++)
        {
            written[10_000 + k] = "<< /Length 31 0 R >>\nstream\nab\nendstream";
            again.Append(CultureInfo.InvariantCulture, $"{10_000 + k} 0 R ");
        }

        for (var head = 0; head < Heads; head++)
        {
            written = Merged(written, StreamChain(1000 + (40 * head), 32, "2"));
            (heads[head / 64] ??= new StringBuilder()).Append(CultureInfo.InvariantCulture, $"{1000 + (40 * head)} 0 R ");
        }

        var none = Walk("<< >>");

        (Walk("1000 0 R") - none).Should().BeGreaterThan(32 * 32, "the first nest's links were let go, and it is followed again");
        Walk(string.Create(CultureInfo.InvariantCulture, $"{1000 + (40 * 4)} 0 R")).Should().Be(none, "the fifth nest's links are kept");

        long Walk(string meets)
        {
            var steps = $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms";
            var file = PlainObjectStreams(
                written,
                new(10, $"{steps} [{again}]", [(11, "<< >>")]),
                new(12, $"{steps} [{again}]", [(13, "<< >>")]),
                new(14, $"{steps} [{again}]", [(15, "<< >>")]),
                new(16, $"{steps} [{heads[0]}]", [(17, "<< >>")]),
                new(18, $"{steps} [{heads[1]}]", [(19, "<< >>")]),
                new(20, $"/Filter /FlateDecode /DecodeParms {meets}", [(21, "<< >>")]),
                new(30, string.Empty, [(31, "2")]));
            using var source = new StrictCountingSource(file);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return source.BytesRead - before;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_walk_keeps_as_many_nests_flattened_as_the_reader_caches_objects_and_takes_one_kept_whose_links_it_let_go(bool standing)
    {
        // Object streams 10 and 12 take Flate steps' parameters from 65 streams, each heading a nest of 16 streams by /Length,
        // the last giving a direct 2: the walk keeps their links (#181). 14 meets the first 64 again, and takes each nest
        // through its links, keeping it flattened; 16 meets the last stream of the 65th nest, then its head, whose links
        // stop at that stream, parsed already, so that it keeps the nest flattened short of it, letting go of the first
        // nest flattened under the smallest cache, 64 objects; 18 meets the 65th head again, and takes its nest past the
        // stream flattened last, keeping it in place of the short one. Object streams 20 and 22 then meet 128 nests of 32
        // streams, each taking its /Length from the object after it, which names the next: their 4,096 links let go of those
        // of the 65 nests. 24 meets a head, or meets 31, which object stream 30 holds, and 30 takes its first Flate step's
        // parameters from the head and its second's from 31: the walk of 30's standing meets the head, then 31, which tells
        // it 30 does not decode alike, so that the reader does not decode 30 for 24 (#312), and 30 is circular. The first
        // head's nest is followed again, each of its streams read;
        // the second's is taken flattened, only the head read again, whose /Length the reader resolves through the nest as it
        // reads any stream, and the last stream, whose links were let go: about half as much. The 65th of the later nests,
        // whose links are kept, is taken through them, reading nothing. Kept for more nests than the bound, or with a place
        // each time one is kept again, the nests flattened let go of the first head's nest too late, or of the second's.
        const int Heads = 65;
        const int Later = 128;
        var written = new Dictionary<int, string>();
        var first = new StringBuilder();
        var later = new StringBuilder[Later / 64];

        for (var head = 0; head < Heads; head++)
        {
            written = Merged(written, StreamChain(1000 + (20 * head), 16, "2"));

            if (head < 64)
            {
                first.Append(CultureInfo.InvariantCulture, $"{1000 + (20 * head)} 0 R ");
            }
        }

        for (var head = 0; head < Later; head++)
        {
            written = Merged(written, LinkedStreamChain(10_000 + (70 * head), 32, "2"));
            (later[head / 64] ??= new StringBuilder()).Append(CultureInfo.InvariantCulture, $"{10_000 + (70 * head)} 0 R ");
        }

        var (last, lastTail) = (1000 + (20 * (Heads - 1)), 1000 + (20 * (Heads - 1)) + 15);
        var none = Walk("<< >>");
        var firstHead = Walk("1000 0 R") - none;
        var secondHead = Walk("1020 0 R") - none;

        secondHead.Should().BePositive("the second head and its last stream, whose links were let go, are read again");
        firstHead.Should().BeGreaterThan(secondHead * 3 / 2, "the first nest flattened was let go, and is followed again, where the second is taken flattened");
        Walk(string.Create(CultureInfo.InvariantCulture, $"{10_000 + (70 * 64)} 0 R")).Should().Be(none, "a nest whose links are kept is taken through them");

        long Walk(string meets)
        {
            var steps = $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms";
            var streams = new List<PlainObjectStream>
            {
                new(10, $"{steps} [{first}]", [(11, "<< >>")]),
                new(12, string.Create(CultureInfo.InvariantCulture, $"/Filter /FlateDecode /DecodeParms {last} 0 R"), [(13, "<< >>")]),
                new(14, $"{steps} [{first}]", [(15, "<< >>")]),
                new(16, string.Create(CultureInfo.InvariantCulture, $"/Filter [/FlateDecode /FlateDecode] /DecodeParms [{lastTail} 0 R {last} 0 R]"), [(17, "<< >>")]),
                new(18, string.Create(CultureInfo.InvariantCulture, $"/Filter /FlateDecode /DecodeParms {last} 0 R"), [(19, "<< >>")]),
                new(20, $"{steps} [{later[0]}]", [(21, "<< >>")]),
                new(22, $"{steps} [{later[1]}]", [(23, "<< >>")]),
                new(24, $"/Filter /FlateDecode /DecodeParms {(standing ? "31 0 R" : meets)}", [(25, "<< >>")]),
            };

            if (standing)
            {
                streams.Add(new(30, $"/Filter [/FlateDecode /FlateDecode] /DecodeParms [{meets} 31 0 R]", [(31, "<< >>")]));
            }

            using var source = new StrictCountingSource(PlainObjectStreams(written, [.. streams]));
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            var before = source.BytesRead;
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEquivalentTo(standing ? [30] : Array.Empty<int>());
            return source.BytesRead - before;
        }
    }

    [Theory]
    [InlineData(40, null, 5, 3)]
    [InlineData(24, null, 4, 3)]
    [InlineData(64, null, 5, 3)]
    [InlineData(64, "70 0 R", 4, null)]
    public void Object_streams_whose_standings_wait_keep_what_their_walks_followed_for_as_many_values_as_the_reader_caches_objects(int values, string? count, int firstReads, int? secondReads)
    {
        // Object stream 8 takes its first Flate step's parameters from 51, which object stream 50 holds, and 63 more from
        // dictionaries written in the file, which let go of what the walks of standings read: the walk works out 50's
        // standing as it meets 51 (#312). 50 takes 40 Flate steps' parameters from dictionaries written in the file, a 41st
        // from 61, which object stream 60 holds, and its /Length from 101, the first of a chain of objects each held by an
        // object stream of its own, which, past 28 of them, goes through 81, which object stream 80 holds. 60 and 80 take
        // their /Length from chains of 30 holders as well, and Flate steps' parameters from dictionaries of their own,
        // `values` of 60's and 40 of 80's; 60 takes its /N directly, or from 70. Each walk of a standing meets one more holder
        // not known yet behind its /Length, reads it as null, and is made again once it is known, a walk of each holder
        // between, which reads its /N, and lets go of an object the walks read before, under the smallest cache, 64 objects.
        // What a walk followed without reading such an object as null is kept for the next walk of its stream, which takes it
        // at once (#315), for as many values in all as the reader caches objects, the stream kept first let go first. 50's
        // first walk keeps its 40, and waits on 60, whose walks keep 40, or 64, letting go of 50's — 24 fit beside them, and
        // 65 do not fit alone: 60 then keeps none, and is walked whole each time. Once 60 is known, 50 is walked again, whole
        // where its own were let go, and keeps 41 until its walk meets 81: 80's 40 then let go of 50's, which is walked whole
        // once more once 80 is known. 50's first parameters are read by each walk of it made whole, as the reader decodes 50
        // to serve 51 to 8, and by the walk that judges 50; 60's by its first walk, as the reader decodes 60 to serve 61 to
        // 50, and by the walk that judges 60.
        const int Holders = 30;
        var written = new Dictionary<int, string> { [70] = "1" };
        var first = new StringBuilder();
        var second = new StringBuilder();

        for (var k = 0; k < 40; k++)
        {
            written[1000 + k] = "<< /Predictor 1 >>";
            first.Append(CultureInfo.InvariantCulture, $"{1000 + k} 0 R ");
        }

        for (var k = 0; k < values; k++)
        {
            written[2000 + k] = "<< /Predictor 1 >>";
            second.Append(CultureInfo.InvariantCulture, $"{2000 + k} 0 R ");
        }

        // 8's other 63 parameters, read once 51 is, let go of every object the walks of standings read.
        var after = new StringBuilder();

        for (var k = 0; k < 63; k++)
        {
            written[4000 + k] = "<< /Predictor 1 >>";
            after.Append(CultureInfo.InvariantCulture, $"{4000 + k} 0 R ");
        }

        var streams = new List<PlainObjectStream>
        {
            new(8, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [51 0 R {after}]", [(9, "<< >>")]),
            new(50, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 41))}] /DecodeParms [{first}61 0 R]", [(51, "<< >>")], Length: "101 0 R"),
            new(60, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", values))}] /DecodeParms [{second}]", [(61, "<< >>")], Length: "201 0 R", Count: count),
        };
        streams.AddRange(PlainHolderChain(100, Holders, "2"));
        streams.AddRange(PlainHolderChain(200, Holders, "2"));
        streams.AddRange(PlainHolderChain(300, Holders, "2"));

        // Past 28 holders, 50's /Length goes through 81, which object stream 80 holds, and on to 157: 80 takes its /Length
        // from a chain of 30 more holders, and 40 Flate steps' parameters from dictionaries of its own.
        var third = new StringBuilder();

        for (var k = 0; k < 40; k++)
        {
            written[3000 + k] = "<< /Predictor 1 >>";
            third.Append(CultureInfo.InvariantCulture, $"{3000 + k} 0 R ");
        }

        streams[streams.FindIndex(stream => stream.Number == 154)] = new(154, string.Empty, [(155, "81 0 R")]);
        streams.Add(new(80, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 40))}] /DecodeParms [{third}]", [(81, "157 0 R")], Length: "301 0 R"));

        // Each holder takes its /N from an object written in the file: its walk reads it, which lets go of what the walks
        // read before, an object a holder.
        for (var index = 0; index < streams.Count; index++)
        {
            if (streams[index].Number >= 100)
            {
                written[10_000 + streams[index].Number] = "1";
                streams[index] = streams[index] with { Count = string.Create(CultureInfo.InvariantCulture, $"{10_000 + streams[index].Number} 0 R") };
            }
        }

        var file = PlainObjectStreams(written, [.. streams]);
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, 1000)).Should().Be(firstReads, "50's first parameters are followed again by a walk made whole where what its last walk kept was let go");

        if (secondReads is { } reads)
        {
            ReadsAt(source.Reads, RowOf(file, 2000)).Should().Be(reads, "60's walks made again take what its last walk kept, and follow none of its parameters again");
        }
    }

    [Fact]
    public void An_object_stream_found_not_to_decode_alike_keeps_none_of_what_its_walks_followed()
    {
        // Object stream 8 takes its first Flate step's parameters from 51, which object stream 50 holds, and 63 more from
        // dictionaries written in the file. 50 takes 40 Flate steps' parameters from dictionaries written in the file, then
        // two more from 61 and 71, which object streams 60 and 70 hold: its first walk keeps the 40 for its next (#315), and
        // waits on 60, then 70. 60 takes 10 Flate steps' parameters from dictionaries of its own and its /Length from 101,
        // which object stream 100 holds as 61 0 R: its first walk keeps its 10, and once 100 is known, its next meets 61, its
        // own object, and 60 does not decode alike. 70 takes 20 Flate steps' parameters from dictionaries of its own and its
        // /Length from 111, which 110 holds as 2: its first walk keeps its 20, beside 50's 40, under the smallest cache, 64
        // objects — 60's 10 went with its standing. Once 70 is known, 50's next walk takes its 40 at once, reading none of
        // its parameters again, and meets 61, of 60, which does not decode alike: 50 does not either. 50's first parameters
        // are read by its first walk and by the walk that judges 50. Kept past 60's standing, 60's 10 let go of 50's 40, and
        // 50's walk made whole read them again.
        var written = new Dictionary<int, string>();
        var own = new StringBuilder();
        var sixty = new StringBuilder();
        var seventy = new StringBuilder();
        var after = new StringBuilder();

        for (var k = 0; k < 40; k++)
        {
            written[1000 + k] = "<< /Predictor 1 >>";
            own.Append(CultureInfo.InvariantCulture, $"{1000 + k} 0 R ");
        }

        for (var k = 0; k < 10; k++)
        {
            written[2000 + k] = "<< /Predictor 1 >>";
            sixty.Append(CultureInfo.InvariantCulture, $"{2000 + k} 0 R ");
        }

        for (var k = 0; k < 20; k++)
        {
            written[3000 + k] = "<< /Predictor 1 >>";
            seventy.Append(CultureInfo.InvariantCulture, $"{3000 + k} 0 R ");
        }

        for (var k = 0; k < 63; k++)
        {
            written[4000 + k] = "<< /Predictor 1 >>";
            after.Append(CultureInfo.InvariantCulture, $"{4000 + k} 0 R ");
        }

        var file = PlainObjectStreams(
            written,
            new(8, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [51 0 R {after}]", [(9, "<< >>")]),
            new(50, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 42))}] /DecodeParms [{own}61 0 R 71 0 R]", [(51, "<< >>")]),
            new(60, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 10))}] /DecodeParms [{sixty}]", [(61, "<< >>")], Length: "101 0 R"),
            new(70, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 20))}] /DecodeParms [{seventy}]", [(71, "<< >>")], Length: "111 0 R"),
            new(100, string.Empty, [(101, "61 0 R")]),
            new(110, string.Empty, [(111, "2")]));
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document);

        ReadsAt(source.Reads, RowOf(file, 1000)).Should().Be(2, "50's walk made again takes what its first kept, 60's let go with its standing");
    }

    [Theory]
    [InlineData(40, "70 0 R", null, false, 5, 3)]
    [InlineData(61, "70 0 R", null, true, 6, 4)]
    [InlineData(63, null, "72 0 R", false, 0, 3)]
    public void An_object_stream_whose_standing_waits_follows_its_length_again_only_where_a_walk_kept_none_of_what_it_followed(int values, string? length, string? count, bool predicted, int lengthReads, int firstReads)
    {
        // Object stream 8 takes its first Flate step's parameters from 51, which object stream 50 holds, and 63 more from
        // dictionaries written in the file, which let go of what the walks of standings read: the walk works out 50's
        // standing as it meets 51 (#312). 50 takes its /Length from 70, written in the file, or directly; its /N directly, or
        // from 72; and `values` Flate steps' parameters from dictionaries written in the file, then one more from 101, the
        // first of a chain of 30 objects each held by an object stream of its own, the last << /Predictor 1 >>, or a
        // predictor of 12 whose /Colors is 81, which object stream 80 holds, and whose /BitsPerComponent and /Columns are 71
        // and 72, written in the file. Each walk of 50 meets one more holder not known
        // yet, reads it as null, and is made again once it is known, a walk of each holder between, which reads its /N, and
        // lets go of an object the walks read before, under the smallest cache, 64 objects. What a walk followed without
        // reading such an object as null is kept for the next walk of 50, which takes it at once (#315): its parameters, and
        // how deep its /Length loads, for as many values in all as the reader caches objects — a /Length written directly
        // loads nothing, and takes no place. 50's walks keep 41 values, or 61 and its /Length, or 63 and its /N, which fit,
        // until the walk that reads the predictor of 12 keeps 65, which do not: none is kept, and once 80 is known 50 is
        // walked whole. 70 is read as the reader reads 50's dictionary, as a walk of its standing first reads it, as the
        // reader decodes 50 to serve 51 to 8, and as the walk that judges 50 reads it; and as the walks follow 50's /Length:
        // the first walk of its standing, the walk that judges it, and a walk made whole. 50's first parameters are read by
        // the first walk of its standing, as the reader decodes 50, by the walk that judges it, and by a walk made whole.
        const int Holders = 30;
        var written = new Dictionary<int, string> { [70] = "2", [71] = "8", [72] = "1" };
        var own = new StringBuilder();
        var after = new StringBuilder();

        for (var k = 0; k < values; k++)
        {
            written[1000 + k] = "<< /Predictor 1 >>";
            own.Append(CultureInfo.InvariantCulture, $"{1000 + k} 0 R ");
        }

        for (var k = 0; k < 63; k++)
        {
            written[4000 + k] = "<< /Predictor 1 >>";
            after.Append(CultureInfo.InvariantCulture, $"{4000 + k} 0 R ");
        }

        var streams = new List<PlainObjectStream>
        {
            new(8, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [51 0 R {after}]", [(9, "<< >>")]),
            new(50, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", values + 1))}] /DecodeParms [{own}101 0 R]", [(51, "<< >>")], Length: length, Count: count),
            new(80, string.Empty, [(81, "1")]),
        };
        streams.AddRange(PlainHolderChain(100, Holders, predicted ? "<< /Predictor 12 /Colors 81 0 R /BitsPerComponent 71 0 R /Columns 72 0 R >>" : "<< /Predictor 1 >>"));

        for (var index = 0; index < streams.Count; index++)
        {
            if (streams[index].Number >= 100)
            {
                written[10_000 + streams[index].Number] = "1";
                streams[index] = streams[index] with { Count = string.Create(CultureInfo.InvariantCulture, $"{10_000 + streams[index].Number} 0 R") };
            }
        }

        var file = PlainObjectStreams(written, [.. streams]);
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, 70)).Should().Be(lengthReads, "50's /Length is followed again only by a walk made whole");
        ReadsAt(source.Reads, RowOf(file, 1000)).Should().Be(firstReads, "50's first parameters are followed again only by a walk made whole");
    }

    [Fact]
    public void A_value_a_waiting_object_stream_s_walk_keeps_reaches_as_deep_as_its_own_follow_whatever_the_walk_followed_before_it()
    {
        // Object streams 20 to 50, 31 of them, each take their /Length from the object the one before holds, 20's written
        // directly: the last, which holds 91 and 92, a predictor 12 0 R, is decoded past the 60th load. Object stream 93
        // takes its /N from 91, which has the walk work out 50's standing first. Object stream 95 takes its /Length from 100,
        // which object stream 99 holds; 99 takes its two Flate steps' parameters from 102, which object stream 101 holds, a
        // predictor 12 0 R whose /Colors is 13, written in the file past MaxObjectLength lowered to 1,024 bytes, and from 92.
        // 99's first walk reads 102 as null, 101 not known yet, follows 92 as deep as 50 decodes, then 12, written in the
        // file, and keeps what it followed for its next walk (#315). Once 101 is known, that walk takes 12 at once as 102's
        // predictor and ends at 13, which the guard cut, short of 92: 99 decodes alike a few loads deep, and so does 95, whose
        // /Length is read through it. Object stream 97 takes its /N from 96, which 95 holds, 98 0 R: 97 holds 98, and is
        // circular. Had 12 been kept as deep as 99's walk had reached before it, 99 would have reached past the reader's
        // nesting where 95 reads it, 95 would not have decoded alike, and 97 would not have been found circular.
        const int Holders = 31;
        var written = new Dictionary<int, string> { [12] = "12", [13] = "(" + new string('x', 3000) + ")" };
        var streams = new List<PlainObjectStream>();
        (int Number, string Body)[] members = [(91, "1"), (92, "<< /Predictor 12 0 R >>")];

        for (var holder = Holders - 1; holder >= 0; holder--)
        {
            streams.Add(new(20 + holder, string.Empty, members, Length: holder == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"{59 + holder} 0 R")));
            members = [(59 + holder, LengthOf(members))];
        }

        streams.Add(new(93, string.Empty, [(94, "1")], Count: "91 0 R"));
        streams.Add(new(95, string.Empty, [(96, "98 0 R")], Length: "100 0 R"));
        streams.Add(new(97, string.Empty, [(98, "1")], Count: "96 0 R"));
        streams.Add(new(99, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [102 0 R 92 0 R]", [(100, LengthOf([(96, "98 0 R")]))]));
        streams.Add(new(101, string.Empty, [(102, "<< /Predictor 12 0 R /Colors 13 0 R >>")]));
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(PlainObjectStreams(written, [.. streams]));

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 97 needs object 98, which it holds, to be read: its /N names it, and the object cannot be read before the stream is.");

        // The length of the data PlainObjectStreams writes of an object stream holding these members.
        static string LengthOf((int Number, string Body)[] held)
        {
            var (header, contents) = (0, 0);

            foreach (var (number, body) in held)
            {
                header += string.Create(CultureInfo.InvariantCulture, $"{number} {contents} ").Length;
                contents += body.Length + 1;
            }

            return (header + contents).ToString(CultureInfo.InvariantCulture);
        }
    }

    [Theory]
    [InlineData("that gives parameters the walk keeps", false)]
    [InlineData("that gives parameters the walk let go", true)]
    [InlineData("that gives parameters the walk let go last", true)]
    [InlineData("that gives none, met before as many streams giving some", false)]
    [InlineData("that gives parameters the walk keeps, its link followed again", false)]
    public void A_stream_whose_link_the_walk_keeps_is_read_again_only_where_the_parameters_it_gives_were_let_go(string stream, bool readAgain)
    {
        // Object stream 8 takes its parameters from stream 5, which gives none; 10 to 16, four of them, each take 64 Flate
        // steps' parameters from 64 streams, each giving /Predictor 1 and its /Length directly; 18 from stream 6, giving
        // /Predictor 1 and its /Length from 31, which object stream 30 holds. Opened with the smallest cache, 64 objects,
        // the walk keeps the link of each of those 258 streams, and what a filter's step reads of the dictionaries of the
        // last 64 noted that give some (#181). 20 meets the last of the 256, whose parameters are kept, and reads it no
        // more; the first, or the 193rd, noted just before the 64 kept, whose parameters were let go, and reads it again,
        // its /Length known from its link, and keeps them again; 5, whose link says it gives none, and reads it no more; or
        // 6, whose link met an object of an object stream, and is followed again, and kept again, its parameters kept, and
        // reads it no more. 24 meets the same stream again, past 64 dictionaries 22 reads, which let go of it among the
        // objects the walk keeps, and reads it no more: its parameters are kept. A link that held its stream's parameters
        // itself, whatever the file wrote in them, read none of these streams again.
        const int Streams = 4;
        var written = new Dictionary<int, string>
        {
            [5] = "<< /Length 2 >>\nstream\nab\nendstream",
            [6] = "<< /Predictor 1 /Length 31 0 R >>\nstream\nab\nendstream",
        };
        var parameters = new StringBuilder[Streams];

        for (var k = 0; k < 64 * Streams; k++)
        {
            written[100 + k] = "<< /Predictor 1 /Length 2 >>\nstream\nab\nendstream";
            (parameters[k / 64] ??= new StringBuilder()).Append(CultureInfo.InvariantCulture, $"{100 + k} 0 R ");
        }

        var between = new StringBuilder();

        for (var k = 0; k < 64; k++)
        {
            written[1000 + k] = "<< /Predictor 1 >>";
            between.Append(CultureInfo.InvariantCulture, $"{1000 + k} 0 R ");
        }

        var met = stream switch
        {
            "that gives parameters the walk keeps" => 100 + (64 * Streams) - 1,
            "that gives parameters the walk let go" => 100,
            "that gives parameters the walk let go last" => 100 + (64 * Streams) - 64,
            "that gives none, met before as many streams giving some" => 5,
            _ => 6,
        };

        var (file, before) = Walk("<< >>");
        var (_, meeting) = Walk(string.Create(CultureInfo.InvariantCulture, $"{met} 0 R"));
        var row = RowOf(file, met);

        ReadsAt(before, row).Should().Be(1, "the walk reads the stream once as it first meets it");
        (ReadsAt(meeting, row) - ReadsAt(before, row)).Should().Be(readAgain ? 1 : 0, readAgain ? "a stream whose parameters were let go is read again, once, and its parameters kept again" : "a stream whose link is kept, and whose parameters are kept or none, is not read again");

        (byte[] File, Dictionary<long, int> Reads) Walk(string meets)
        {
            var streams = new List<PlainObjectStream> { new(8, "/Filter /FlateDecode /DecodeParms 5 0 R", [(9, "<< >>")]) };

            for (var k = 0; k < Streams; k++)
            {
                streams.Add(new(10 + (2 * k), $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [{parameters[k]}]", [(11 + (2 * k), "<< >>")]));
            }

            streams.Add(new(18, "/Filter /FlateDecode /DecodeParms 6 0 R", [(19, "<< >>")]));
            streams.Add(new(20, $"/Filter /FlateDecode /DecodeParms {meets}", [(21, "<< >>")]));
            streams.Add(new(22, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [{between}]", [(23, "<< >>")]));
            streams.Add(new(24, $"/Filter /FlateDecode /DecodeParms {meets}", [(25, "<< >>")]));
            streams.Add(new(30, string.Empty, [(31, "2")]));
            var bytes = PlainObjectStreams(written, [.. streams]);
            using var source = new OffsetCountingSource(bytes);
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            document.Reader.SettleIndex();
            source.Reads.Clear();
            ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
            return (bytes, new Dictionary<long, int>(source.Reads));
        }
    }

    [Theory]
    [InlineData("directly")]
    [InlineData("through a run of two links")]
    public void A_stream_whose_link_the_walk_keeps_is_read_once_however_many_walks_meet_it(string reached)
    {
        // Object stream 8 takes its parameters from stream 5, whose link the walk keeps; 10 to 16, four of them, then take 65
        // Flate steps' parameters: the first from 5, directly or through 7, which names 6, which names 5, a run of links the
        // walk takes at once; the other 64 from dictionaries written in the file, 64 of each stream's own, which under the
        // smallest cache, 64 objects, let go of 5, 6 and 7 before the next stream meets them. Each walk works out the run
        // from 7 again, which ends at 5: a stream, whose link says where its /Length leads without reading it. Worked out
        // with a read of the stream that ends it, the run read 5 again for each object stream (#181).
        const int Streams = 4;
        var written = new Dictionary<int, string>
        {
            [5] = "<< /Length 2 >>\nstream\nab\nendstream",
            [6] = "5 0 R",
            [7] = "6 0 R",
        };
        var streams = new List<PlainObjectStream> { new(8, "/Filter /FlateDecode /DecodeParms 5 0 R", [(9, "<< >>")]) };

        for (var k = 0; k < Streams; k++)
        {
            var own = new StringBuilder(reached == "directly" ? "5 0 R " : "7 0 R ");

            for (var value = 0; value < 64; value++)
            {
                var number = 1000 + (100 * k) + value;
                written[number] = "<< /Predictor 1 >>";
                own.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
            }

            streams.Add(new(10 + (2 * k), $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 65))}] /DecodeParms [{own}]", [(11 + (2 * k), "<< >>")]));
        }

        var file = PlainObjectStreams(written, [.. streams]);
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, 5)).Should().Be(1, "a stream whose link the walk keeps is read as it is first met, and not again");
    }

    [Fact]
    public void A_stream_whose_link_and_parameters_the_walk_keeps_is_read_once_however_many_streams_giving_none_come_between_its_meetings()
    {
        // Object stream 8 takes two Flate steps' parameters from streams 5 and 6, which give /Predictor 1; 10 takes 64 Flate
        // steps' parameters from 64 streams that give none, each its /Length directly; 12 meets 5 again. Opened with the
        // smallest cache, 64 objects, the walk lets go of 5 among the objects it keeps as it reads the 64 streams, and keeps
        // their links, 5's among them, and 5's and 6's parameters alone: a stream that gives none takes no place among the
        // parameters kept, as many as the reader caches objects (#181). 12 takes 5 from its link and its parameters kept,
        // and reads it no more.
        var written = new Dictionary<int, string>
        {
            [5] = "<< /Predictor 1 /Length 2 >>\nstream\nab\nendstream",
            [6] = "<< /Predictor 1 /Length 2 >>\nstream\nab\nendstream",
        };
        var parameters = new StringBuilder();

        for (var k = 0; k < 64; k++)
        {
            written[100 + k] = "<< /Length 2 >>\nstream\nab\nendstream";
            parameters.Append(CultureInfo.InvariantCulture, $"{100 + k} 0 R ");
        }

        var file = PlainObjectStreams(
            written,
            new(8, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [5 0 R 6 0 R]", [(9, "<< >>")]),
            new(10, $"/Filter [{string.Concat(Enumerable.Repeat("/FlateDecode ", 64))}] /DecodeParms [{parameters}]", [(11, "<< >>")]),
            new(12, "/Filter /FlateDecode /DecodeParms 5 0 R", [(13, "<< >>")]));
        using var source = new OffsetCountingSource(file);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        document.Reader.SettleIndex();
        source.Reads.Clear();

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();

        ReadsAt(source.Reads, RowOf(file, 5)).Should().Be(1, "a stream whose link and parameters the walk keeps is read as it is first met, and not again");
    }

    [Theory]
    [InlineData("/Length", "/Length 100 0 R, 100 a stream whose /Length names 5")]
    [InlineData("/N", "/N 100 0 R, 100 a stream whose /Length names 5")]
    [InlineData("/First", "/First 100 0 R, 100 a stream whose /Length names 5")]
    [InlineData("/Type", "/Type 100 0 R, 100 a stream whose /Length names 5")]
    [InlineData("/Length", "/Length 100 0 R, 100 naming 101, a stream whose /Length names 5")]
    [InlineData("/Length", "/Length 100 0 R, 100 a stream whose /Length names 101, a stream whose /Length names 5")]
    [InlineData("/Length", "/Length 100 0 R, 100 a member of 9 naming 5")]
    [InlineData("/N", "/N and /First 100 0 R, 100 a stream whose /Length names 5")]
    public void A_stream_or_a_member_on_the_chain_of_a_key_the_reader_resolves_is_followed(string key, string shape)
    {
        // #277's comment: a link of the chain under /Length, /N, /First or /Type that is a stream is parsed, and its parse
        // resolves its /Length, which leads to 5; one another object stream holds is read from it, and its value read on.
        // The reader reports the loop; the walk stopped there, and found the stream broken, or nothing.
        var file = KeyShapes[shape].Build();

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive(key));
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeFalse("the loop is the fault, reported once");
        ReaderNeeds(file).Should().Be(5);
    }

    [Theory]
    [InlineData("0", null, false, false)]
    [InlineData("2.5", null, false, true)]
    [InlineData("2", "-1", false, true)]
    [InlineData("2", "0", true, false)]
    public void An_object_stream_needs_what_its_filters_name_only_when_its_count_and_start_let_it_decode(
        string count, string? first, bool circular, bool broken)
    {
        // The reader reads a stream's /N and /First before its filters, and decodes nothing when they declare no object, or
        // none it can read — a count that is no integer, a start below 0 —: /DecodeParms 5 0 R is never read. With /N 2.5,
        // the walk found a loop, which hid the true fault. A start of 0 is one the reader decodes from.
        var file = new StreamSeven("/Filter /FlateDecode /DecodeParms 5 0 R") { Five = "<< /Predictor 1 >>", Count = count, First = first }.Build();

        var report = Validate(file);

        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().Be(circular);
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().Be(broken);
        ReaderNeeds(file).Should().Be(circular ? 5 : null);
    }

    [Theory]
    [InlineData(32, true)]
    [InlineData(33, false)]
    public void A_count_at_the_end_of_a_chain_is_read_only_where_a_reference_takes_its_value(int links, bool circular)
    {
        // Stream 7's /N names the first of a chain of objects, each naming the next, the last 2. A reference takes the value
        // of the 32nd object of a chain at most, and reads none past it (#173): one link further, the count is null, and the
        // stream is not decoded.
        var file = new StreamSeven("/Filter /FlateDecode /DecodeParms 5 0 R")
        {
            Five = "<< /Predictor 1 >>",
            Count = "100 0 R",
            Written = ReferenceChain(100, links, "2"),
        }.Build();

        Validate(file).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().Be(circular);
        ReaderNeeds(file).Should().Be(circular ? 5 : null);
    }

    [Theory]
    [InlineData("/N 6 0 R, /Filter [/FlateDecode 5 0 R]", 6, "/N")]
    [InlineData("/First 6 0 R, a predictor 5 0 R", 6, "/First")]
    [InlineData("a predictor 5 0 R, of 12, and a /Columns 6 0 R", 5, "/DecodeParms")]
    [InlineData("two Flate steps, /DecodeParms [5 0 R 6 0 R]", 5, "/DecodeParms")]
    public void Of_the_objects_an_object_stream_holds_and_needs_the_one_the_reader_needs_first_is_named(string shape, int named, string key)
    {
        // The reader reads /N and /First before the filters, and a step's parameters in their order; a predictor the stream
        // holds reads as null, which is a predictor of 1, past which nothing more is read. The walk followed /Filter and
        // /DecodeParms before /N and /First, and named another object than the reader does.
        var file = OrderShapes[shape].Build();

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            $"Object stream 7 needs object {named}, which it holds, to be read: its {key} names it, and the object cannot be read before the stream is.");
        ReaderNeeds(file).Should().Be(named);
    }

    [Theory]
    [InlineData("/Length", 32, true)]
    [InlineData("/Length", 33, false)]
    [InlineData("/N", 32, true)]
    [InlineData("/N", 33, false)]
    [InlineData("/DecodeParms", 32, true)]
    [InlineData("/DecodeParms", 33, false)]
    [InlineData("the /Length of a stream /N names", 32, true)]
    [InlineData("the /Length of a stream /N names", 33, false)]
    public void An_object_on_a_chain_is_followed_as_far_as_the_reader_loads_the_chain(string key, int at, bool circular)
    {
        // A reference resolves through 32 objects, a /Length's chain counting the one it names; the last is loaded, and its
        // value examined, none past it read (#173).
        // Under /Length and /N, the object at the end is a stream whose /Length names 5, which its parse loads; under
        // /DecodeParms, or the /Length of a stream met on the way, it is 5, which the stream holds. One object further, the
        // reader loads nothing of it.
        const string Stream = "<< /Length 5 0 R >>\nstream\nab\nendstream";
        var lengthChain = ReferenceChain(110, at - 1, "5 0 R");
        lengthChain[100] = "<< /Length 110 0 R >>\nstream\nab\nendstream";
        var shape = key switch
        {
            "/Length" => new StreamSeven(string.Empty) { Five = "2", Data = SevenData.Plain, Length = "100 0 R", Written = ReferenceChain(100, at, Stream) },
            "/N" => new StreamSeven(string.Empty) { Five = "2", Data = SevenData.Plain, Count = "100 0 R", Written = ReferenceChain(100, at, Stream) },
            "/DecodeParms" => new StreamSeven("/Filter /FlateDecode /DecodeParms 100 0 R") { Five = "<< /Predictor 1 >>", Written = ReferenceChain(100, at - 1, "5 0 R") },
            _ => new StreamSeven(string.Empty) { Five = "2", Data = SevenData.Plain, Count = "100 0 R", Written = lengthChain },
        };
        var file = shape.Build();

        Validate(file).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().Be(circular);
        ReaderNeeds(file).Should().Be(circular ? 5 : null);
    }

    [Theory]
    [InlineData("/Length", 61, "5", true)]
    [InlineData("/Length", 62, "5", true)]
    [InlineData("/Length", 63, "5", false)]
    [InlineData("/N", 62, "5", true)]
    [InlineData("/N", 63, "5", true)]
    [InlineData("/N", 64, "5", false)]
    [InlineData("/N", 61, "a member of 9", true)]
    [InlineData("/N", 62, "a member of 9", false)]
    [InlineData("/N", 62, "an object", true)]
    [InlineData("/N", 63, "an object", false)]
    [InlineData("/Length and /N", 61, "a member of 9", true)]
    public void Streams_nested_on_a_chain_are_followed_as_deep_as_the_reader_nests_its_loads(string key, int streams, string last, bool circular)
    {
        // The key names the first of a chain of streams, each taking its /Length from the next, the last from 5 — or from
        // object 170, a member of object stream 9 or an object written in the file, whose value is 5 0 R. A read of 6 loads
        // the stream a level below it, its /Length a level further, its /N where the stream was; each nested stream a level
        // deeper; and nothing past 64 levels, so that 170 reads as null at the 65th, a member at the 64th already, its stream
        // loaded a level deeper. 5 itself is reported at any depth, as the stream holds it. A chain of streams /Length met
        // first, a level deeper than /N meets it, is parsed there and cut: /N, a level higher, parses it again, and reaches
        // 170 (#163).
        var chain = StreamChain(100, streams, last == "5" ? "5 0 R" : "170 0 R");
        Dictionary<int, string> nine = [];

        if (last == "a member of 9")
        {
            nine[170] = "5 0 R";
        }
        else if (last == "an object")
        {
            chain[170] = "5 0 R";
        }

        var file = new StreamSeven(string.Empty)
        {
            Five = "2",
            Data = SevenData.Plain,
            Length = key.StartsWith("/Length", StringComparison.Ordinal) ? "100 0 R" : null,
            Count = key.EndsWith("/N", StringComparison.Ordinal) ? "100 0 R" : "2",
            Written = chain,
            InNine = nine,
        }.Build();

        Validate(file).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().Be(circular);
        ReaderNeeds(file).Should().Be(circular ? 5 : null);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(1, false)]
    [InlineData(32, true)]
    [InlineData(32, false)]
    public void A_value_a_guard_cut_ends_what_the_walk_follows_as_it_ends_decoding(int at, bool guarded)
    {
        // Two Flate steps take their parameters from [100 0 R 5 0 R]; 100 is the first of a chain of references to
        // parameters that run past MaxObjectLength when it is lowered to 128 bytes, the chain's 1st object or its 32nd, the
        // last whose value a reference takes, which decoding asks whether a guard cut. Decoding ends at the first step's
        // parameters, which are the guard's, and never reads 5 (#263): the walk found a loop through 5 all the same.
        // Unguarded, the second step reads 5, which the stream holds.
        var file = new StreamSeven("/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 5 0 R]")
        {
            Five = "<< /Predictor 1 >>",
            Data = SevenData.FlateTwice,
            Written = ReferenceChain(100, at, "<< /Predictor 1 /Pad (" + new string('x', 200) + ") >>"),
        }.Build();
        var options = guarded ? new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } } : null;

        using var document = new PdfReader(options).Open(file);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().Be(!guarded);
        ReaderNeeds(file, options).Should().Be(guarded ? null : 5);
    }

    [Fact]
    public void A_value_whose_chain_runs_past_its_32nd_object_never_reads_the_object_a_guard_would_cut()
    {
        // As above, 100 heading a chain of 32 references, the 33rd object being the parameters that run past MaxObjectLength:
        // no resolution reads past the 32nd object, whose value it examines (#173), and the guard is never reached. The chain
        // reaches no value: the first step reads no parameters, the second 5, which the stream holds.
        var file = new StreamSeven("/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 5 0 R]")
        {
            Five = "<< /Predictor 1 >>",
            Data = SevenData.FlateTwice,
            Written = ReferenceChain(100, 33, "<< /Predictor 1 /Pad (" + new string('x', 200) + ") >>"),
        }.Build();
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } };

        using var document = new PdfReader(options).Open(file);
        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        ReaderNeeds(file, options).Should().Be(5);
    }

    [Fact]
    public void A_value_whose_chain_the_walk_takes_at_once_through_a_link_a_guard_cut_ends_what_the_walk_follows()
    {
        // Two Flate steps take their parameters from [100 0 R 5 0 R]; 100 heads a chain of 33 references, whose 32nd, 131,
        // the last whose value a reference takes (#173), runs past MaxObjectLength lowered to 128 bytes after the reference it
        // holds: the reader keeps it as far as it read it, and the chain goes on through it, a run of links the walk takes at
        // once. Decoding asks of the 32nd whether a guard cut it, and ends at the first step's parameters, which are the
        // guard's: it never reads 5 (#263).
        var file = new StreamSeven("/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 5 0 R]")
        {
            Five = "<< /Predictor 1 >>",
            Data = SevenData.FlateTwice,
            Written = Merged(ReferenceChain(100, 33, "100 0 R"), new() { [131] = "132 0 R %" + new string('x', 200) }),
        }.Build();
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 128 } };

        using var document = new PdfReader(options).Open(file);
        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        ReaderNeeds(file, options).Should().BeNull();
    }

    [Theory]
    [InlineData("/DecodeParms", "directly", false)]
    [InlineData("/DecodeParms", "through 49, written in the file", false)]
    [InlineData("/DecodeParms", "directly", true)]
    [InlineData("/DecodeParms", "through 49, written in the file", true)]
    [InlineData("/Length", "directly", true)]
    [InlineData("/Length", "through 49, written in the file", true)]
    public void A_chain_the_walk_follows_to_an_object_the_index_lists_free_reads_as_null_whether_or_not_the_file_writes_it(string key, string through, bool written)
    {
        // Stream 7 takes its /DecodeParms, or its /Length, from 50, directly or through 49, written in the file; the index lists
        // 50 free, and the file writes, in all but two cases, an object 50 near its header, 5 0 R, which no row places. The
        // reader reads a free object as null, whatever the file writes: 7 needs nothing. The walk reads it so, and does not
        // take it for a link of a run either, which would read 50 where the file writes it and lead 7 to 5, which it holds.
        var file = new HandWrittenFile(version: "1.5");

        if (written)
        {
            file.Object(50, "5 0 R");
        }

        var parameter = through.StartsWith("through", StringComparison.Ordinal) ? "49 0 R" : "50 0 R";
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [49] = (1, file.Object(49, "50 0 R"), 0),
        };
        var (data, first) = ConvergenceShapes.ObjectStreamData((5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>"));
        var compressed = Encoding.Latin1.GetString(HostileInputTests.Compress(Encoding.Latin1.GetBytes(data)));
        var entries = key == "/Length"
            ? $"/Filter /FlateDecode /Length {parameter}"
            : $"/Filter /FlateDecode /DecodeParms {parameter} /Length {compressed.Length}";
        rows[7] = (1, file.Object(7, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 2 /First {first} {entries} >>\nstream\n{compressed}\nendstream")), 0);
        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");

        using var document = new PdfReader().Open(file.Bytes);
        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
        Validate(file.Bytes).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        ReaderNeeds(file.Bytes).Should().BeNull();
    }

    [Theory]
    [InlineData("/Filter 3 0 R, 3 = [5 0 R]", "/Filter")]
    [InlineData("Flate, /DecodeParms 3 0 R, 3 = [5 0 R]", "/DecodeParms")]
    public void An_array_written_in_the_file_is_followed_whole_when_no_guard_bounds_the_chain_of_filters(string shape, string key)
    {
        // What the walk keeps of an array is as many elements as a chain of filters reads, and one more. With no bound on
        // the chain, that bound plus one overflowed, and every such array was kept empty: the loop through its element went
        // unseen, while the reader reported it.
        var file = shape.StartsWith("/Filter", StringComparison.Ordinal)
            ? new StreamSeven("/Filter 3 0 R") { Five = "/FlateDecode", Written = new Dictionary<int, string> { [3] = "[5 0 R]" } }.Build()
            : new StreamSeven("/Filter /FlateDecode /DecodeParms 3 0 R") { Five = "<< /Predictor 1 >>", Written = new Dictionary<int, string> { [3] = "[5 0 R]" } }.Build();
        var unbounded = new PdfReaderOptions { Limits = PdfReaderLimits.Unbounded };

        using var document = new PdfReader(unbounded).Open(file);
        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive(key));
        ReaderNeeds(file, unbounded).Should().Be(5);
    }

    [Theory]
    [InlineData("written in the file")]
    [InlineData("in the dictionary of a stream whose standing waits")]
    public void An_array_as_long_as_the_guard_on_filters_lets_decoding_read_is_kept_as_it_was_read(string where)
    {
        // A /Filter array of two Flate steps, under a guard of two filters, which decoding reads whole: object 3, which
        // stream 7 names as its /Filter, or the /Filter of object stream 5, which stream 3 takes its parameters from, whose
        // /DecodeParms names 11, which object stream 10 holds, so that 5's standing waits on 10's, and the walk keeps what
        // it read of 5's dictionary. Only an array longer than the guard is cut to what decoding reads: this one is kept as
        // it was read, and the walk allocates the same as under a guard of three filters.
        byte[] file;

        if (where == "written in the file")
        {
            file = new StreamSeven("/Filter 3 0 R")
            {
                Five = "<< /Predictor 1 >>",
                Data = SevenData.FlateTwice,
                Written = new() { [3] = "[/FlateDecode /FlateDecode]" },
            }.Build();
        }
        else
        {
            var (data, first) = ConvergenceShapes.ObjectStreamData((6, "<< /Predictor 1 >>"));
            var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
            {
                [3] = ConvergenceShapes.FlateObjectStream("/DecodeParms 6 0 R", (4, "<< >>")),
                [5] = (
                    string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {first} /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [11 0 R null]"),
                    HostileInputTests.Compress(HostileInputTests.Compress(Encoding.Latin1.GetBytes(data)))),
                [10] = ConvergenceShapes.FlateObjectStream(string.Empty, (11, "<< /Predictor 1 >>")),
            };
            file = ConvergenceShapes.StreamsAndMembers(objects, new() { [4] = (3, 0), [6] = (5, 0), [11] = (10, 0) });
        }

        var two = Allocations.Least(() => Open(2), document => ObjectStreamDependencies.Run(document), out var twoDocument, out var twoResult);
        var three = Allocations.Least(() => Open(3), document => ObjectStreamDependencies.Run(document), out var threeDocument, out var threeResult);

        using (twoDocument)
        using (threeDocument)
        {
            twoResult.CircularStreams.Should().BeEmpty();
            threeResult.CircularStreams.Should().BeEmpty();
            two.Should().Be(three, "an array no longer than the guard is kept as it was read, not copied");
        }

        PdfDocument Open(int filters) =>
            new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = filters } }).Open(file);
    }

    [Theory]
    [InlineData("[/FlateDecode 5 0 R /ASCIIHexDecode]")]
    [InlineData("[5 0 R /FlateDecode /ASCIIHexDecode]")]
    public void An_array_written_in_the_file_is_kept_as_far_as_the_guard_on_filters_lets_decoding_read_it(string three)
    {
        // Stream 7's /Filter is object 3, an array of three filters whose first or second is 5, which the stream holds, and
        // the reader decodes through two filters at most: it reads 5, and stops at the third. The walk keeps of the array
        // the two elements decoding reads, from the first.
        var file = new StreamSeven("/Filter 3 0 R")
        {
            Five = "/FlateDecode",
            Data = SevenData.FlateTwice,
            Written = new() { [3] = three },
        }.Build();
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxFilterChainLength = 2 } };

        using var document = new PdfReader(options).Open(file);
        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/Filter"));
        ReaderNeeds(file, options).Should().Be(5);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Two_object_streams_are_circular_through_their_parameters_only_where_decoding_reads_them(bool nineFiltered)
    {
        // Stream 7 takes its parameters from object 100, which object stream 9 holds; 9 names object 6, which 7 holds, as its
        // /DecodeParms. Compressed, 9 reads them: each stream needs the other, and each names its own first need. With no
        // filter, 9 never reads them, and neither stream needs the other — the walk found both circular.
        var file = new StreamSeven("/Filter /FlateDecode /DecodeParms 100 0 R")
        {
            InNine = new Dictionary<int, string> { [100] = "<< /Predictor 1 >>" },
            NineEntries = nineFiltered ? "/Filter /FlateDecode /DecodeParms 6 0 R" : "/DecodeParms 6 0 R",
        }.Build();

        var circular = Validate(file).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular).Select(finding => finding.Message);

        circular.Should().Equal(
            nineFiltered
                ?
                [
                    "Object stream 7 needs object 100, which object stream 9 holds, to be read: its /DecodeParms names it, and reading object stream 9 needs object stream 7 in turn.",
                    "Object stream 9 needs object 6, which object stream 7 holds, to be read: its /DecodeParms names it, and reading object stream 7 needs object stream 9 in turn.",
                ]
                : []);
    }

    [Theory]
    [InlineData("the object stream")]
    [InlineData("a stream its /N names")]
    public void A_stream_whose_length_names_the_stream_itself_reads_as_null_there_and_needs_nothing(string stream)
    {
        // The reader refuses to load again an object it is loading: a stream whose /Length names it reads as null there,
        // and its data is found by its endstream. Nothing the stream holds is needed on the way.
        var shape = stream == "the object stream"
            ? new StreamSeven(string.Empty) { Data = SevenData.Plain, Length = "7 0 R" }
            : new StreamSeven(string.Empty) { Data = SevenData.Plain, Count = "100 0 R", Written = StreamChain(100, 1, "100 0 R") };
        var file = shape.Build();

        Validate(file).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        ReaderNeeds(file).Should().BeNull();
    }

    [Fact]
    public void An_object_of_a_stream_met_on_a_chain_while_its_length_is_resolved_is_not_needed_by_the_stream_walked()
    {
        // Stream 7's /N names object stream 9, whose /Length names object 170, which 9 holds; 9's /DecodeParms names 6,
        // which 7 holds. Reading 6 parses 9 for 7's /N: 170 cannot be read while 9 is, and reads as null before 9 is decoded
        // — the reader reports 9, not 7, which needs nothing of 9. Only 9 is circular: taking 170 for a need of 7 made 7
        // circular through 9.
        var file = new StreamSeven(string.Empty)
        {
            Data = SevenData.Plain,
            Count = "9 0 R",
            InNine = new() { [170] = "<< /Predictor 1 >>" },
            NineEntries = "/Filter /FlateDecode /DecodeParms 6 0 R",
            NineLength = "170 0 R",
        }.Build();

        Validate(file).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Message).Should().Equal(
                "Object stream 9 needs object 170, which it holds, to be read: its /Length names it, and the object cannot be read before the stream is.");
        ReaderNeeds(file).Should().BeNull();
    }

    [Fact]
    public void Decoding_reads_no_entry_of_a_step_s_parameters_the_walk_does_not_keep()
    {
        // The walk keeps of a parameters dictionary written in the file the entries FilterChain.ParameterKeys lists, and
        // reads nothing else of it: an entry decoding came to read besides would be a need the walk could not see. A /Crypt
        // step, an LZW step and a Flate step, a predictor past 1, and every entry ISO 32000-1 gives a filter's parameters
        // besides.
        string[] names =
        [
            "EarlyChange", "Predictor", "Colors", "BitsPerComponent", "Columns", "K", "EndOfLine", "EncodedByteAlign", "Rows",
            "EndOfBlock", "BlackIs1", "DamagedRowsBeforeError", "JBIG2Globals", "ColorTransform", "Type", "Name",
        ];
        var parameters = new PdfDictionary();
        var keys = new Dictionary<PdfObject, PdfName>(ReferenceEqualityComparer.Instance);

        // Each value an instance of its own, by which the entry read is known: a predictor of 12, the rest past the
        // integers the library shares instances of.
        for (var index = 0; index < names.Length; index++)
        {
            var value = PdfInteger.Create(names[index] == "Predictor" ? 12 : 1_000_000 + index);
            parameters.Set(PdfName.Get(names[index]), value);
            keys[value] = PdfName.Get(names[index]);
        }

        var dictionary = new PdfDictionary();
        dictionary.Set(PdfName.Filter, new PdfArray([PdfName.Crypt, PdfName.LZWDecode, PdfName.FlateDecode]));
        dictionary.Set(PdfName.DecodeParms, parameters);
        var reads = new ParameterReads(keys, []);

        FilterChain.TryFollow(dictionary, maxFilters: 64, ref reads).Should().BeTrue();

        reads.Read.Distinct().Should().BeEquivalentTo(FilterChain.ParameterKeys.ToArray(), "decoding reads every entry the walk keeps, and nothing else");
    }

    [Fact]
    public void A_stream_whose_parameters_lead_back_to_it_through_a_stream_is_circular_and_not_also_broken()
    {
        // #277's sixth shape with a predictor of 12: the stream's parameters are object 3, a stream whose /Predictor is 5,
        // which the stream holds. The reader decodes it with no predictor, 5 reading as null, and reads its objects; the probe
        // decoded it with 5's own value and found its header broken. Once the loop is found, the broken finding, which the
        // loop explains, is not made as well.
        var file = new StreamSeven("/Filter /FlateDecode /DecodeParms 3 0 R")
        {
            Five = "12",
            Written = new Dictionary<int, string> { [3] = "<< /Predictor 5 0 R /Length 2 >>\nstream\nab\nendstream" },
        }.Build();

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        report.Contains(PdfValidationRuleId.XRefObjectStreamBroken).Should().BeFalse("the loop is the fault, reported once");
        ReaderNeeds(file).Should().Be(5);

        using var document = new PdfReader().Open(file);
        document.GetObject(new PdfObjectId(6)).Should().BeOfType<PdfDictionary>("the reader decodes the stream without the predictor");
    }

    [Theory]
    [InlineData("nothing")]
    [InlineData("5")]
    [InlineData("6")]
    [InlineData("7")]
    [InlineData("8")]
    [InlineData("5 6 7")]
    [InlineData("7 6 5")]
    [InlineData("6 5 7")]
    [InlineData("a validation")]
    public void Object_streams_that_take_their_parameters_from_one_another_s_objects_are_judged_alike_whatever_was_read_before(string before)
    {
        // Stream 10 takes its parameters from 6, which 11 holds; 11 from 5, which 10 holds; 12 from 8, which 10 holds. 11's
        // data reads 6 as 7 0 R through the predictor 5 gives, and as 77 0 R without one, so that what the reader serves of 6
        // depends on which of 10 and 11 it decoded first. The walk read 6 through the reader and followed it to 7, which 12
        // holds: 12 was found circular after nothing was read, or 6, and not after 5, 7 or 8, though no read of an object 10
        // holds decodes 12 (#277). Neither 10 nor 11 decodes alike in every read order, each lying on a loop with the other:
        // 6 and 5 are needs and read as null, 10 and 11 are circular, and 12, which leads into their loop, is not (#312).
        using var document = new PdfReader().Open(ConvergenceShapes.ObjectStreamsTakingParametersFromOneAnother());

        if (before == "a validation")
        {
            new PdfValidator().Validate(document);
        }
        else if (before != "nothing")
        {
            foreach (var number in before.Split(' '))
            {
                document.GetObject(new PdfObjectId(int.Parse(number, CultureInfo.InvariantCulture)));
            }
        }

        new PdfValidator().Validate(document).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Message).Should().Equal(
                "Object stream 10 needs object 6, which object stream 11 holds, to be read: its /DecodeParms names it, and reading object stream 11 needs object stream 10 in turn.",
                "Object stream 11 needs object 5, which object stream 10 holds, to be read: its /DecodeParms names it, and reading object stream 10 needs object stream 11 in turn.");
    }

    [Theory]
    [InlineData("100, directly")]
    [InlineData("100, through 99, written in the file")]
    [InlineData("100, once stream 3 has read 170")]
    [InlineData("100, its stream needing one that needs a third")]
    public void A_loop_through_the_value_of_an_object_whose_stream_needs_another_that_decodes_alike_is_found_as_the_reader_finds_it(string parameters)
    {
        // Stream 7 takes its parameters from 100, which 9 holds; 9 takes its own from 170, which 11 holds, and 11 needs
        // nothing, or 180, which 13 holds, and 13 needs nothing; 100 is 5 0 R, which 7 holds. The reader decodes 9 within 7's
        // decoding, 100 leads it to 5, and it reports that 7 needs 5. The walk read 100 as null, 9 meeting 170, and left the
        // loop unseen (#312). 9 decodes alike in every read order: its decoding needs 11, and 11's 13, which need nothing in
        // turn, and no stream among them needs 7 — the walk follows 100 to 5. So it does when 7 reaches 100 through 99,
        // written in the file, which a run of links passes; and when an object stream the walk takes first, 3, has read
        // 170, so that the run from 170 to 171 is known before 9's standing is.
        var file = ConvergenceShapes.LoopThroughAHolder(parameters);

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        ReaderNeeds(file).Should().Be(5);
    }

    [Fact]
    public void A_loop_through_the_value_of_an_object_whose_stream_lies_on_a_loop_itself_is_left_to_the_reader()
    {
        // Stream 7 takes its parameters from 100, which 9 holds, 5 0 R; 9 takes its own from 170, which 11 holds, and 11 its
        // own from 101, which 9 holds. The reader decodes 9 within 7's decoding, and 11 within 9's, which reads 101 as null,
        // 9 being decoded: 100 leads to 5, and it reports that 7 needs 5. What 9's decoding gives depends on which of 9 and
        // 11 the reader decoded first: 9 does not decode alike, and 100 is a need of 7, which reads as null. 9 and 11 are
        // circular; 7, whose loop closes only through 100's value, is left to the reader (#314).
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = ConvergenceShapes.FlateObjectStream("/DecodeParms 100 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = ConvergenceShapes.FlateObjectStream("/DecodeParms 170 0 R", (100, "5 0 R"), (101, "<< /Predictor 1 >>")),
            [11] = ConvergenceShapes.FlateObjectStream("/DecodeParms 101 0 R", (170, "<< /Predictor 1 >>")),
        };
        var file = ConvergenceShapes.StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [100] = (9, 0), [101] = (9, 1), [170] = (11, 0) });
        using var document = new PdfReader().Open(file);

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEquivalentTo([9, 11]);
        ReaderNeeds(file).Should().Be(5);
    }

    [Theory]
    [InlineData("free")]
    [InlineData("stored in object stream 20")]
    public void A_loop_through_the_value_of_an_object_whose_stream_reads_one_of_a_stream_the_chain_places_as_no_stream_is_left_to_the_reader(string nine)
    {
        // Stream 7 takes its parameters from 21, which 20 holds, 5 0 R; 20 takes its own from 100, which the chain places in
        // 9. The file writes 9 at its start, a stream holding 100, but the chain lists 9 free, or places it in 20: 9 is no
        // stream where the chain places it, whatever lies near where its row points, and the reader serves 100 as null. 20,
        // which reads 100, does not decode alike, and 21 is a need of 7, which reads as null: 7, whose loop closes only
        // through 21's value, is left to the reader, which decodes 20 without 100 and reports that 7 needs 5 (#314).
        var file = new HandWrittenFile(version: "1.5");
        FlateObjectStream(file, 9, [(100, "<< /Predictor 1 >>")], string.Empty);
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, FlateObjectStream(file, 7, [(5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")], "/DecodeParms 21 0 R"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [20] = (1, FlateObjectStream(file, 20, [(21, "5 0 R")], "/DecodeParms 100 0 R"), 0),
            [21] = (2, 20, 0),
            [100] = (2, 9, 0),
        };

        if (nine != "free")
        {
            rows[9] = (2, 20, 1);
        }

        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
        document.WasRepaired.Should().BeFalse();
        ReaderNeeds(file.Bytes).Should().Be(5);
    }

    [Theory]
    [InlineData("its /Type, then its /N")]
    [InlineData("its /Type, then its /Length")]
    [InlineData("its /Filter, then its /DecodeParms")]
    [InlineData("its /N, then its filters")]
    [InlineData("a predictor, then its /Columns")]
    public void A_stream_s_own_loop_behind_a_value_read_through_a_stream_that_decodes_alike_is_found(string gate)
    {
        // Object stream 5 takes its parameters from 40, which 4 holds, and 4 needs nothing: 5 decodes alike in every read
        // order, and serves 50, /ObjStm, 51, /FlateDecode, 52, 2, and 53, 12. Stream 7 takes one of its values from them, and
        // what decoding reads after it names an object 7 holds. The walk read the value as null, 5 meeting 40, and what
        // decoding reads after a null — a /Length, which a stream not of /Type /ObjStm does not judge; the filters, which a
        // count of null does not read; the parameters of a /Filter that is null; the /Columns of a predictor that is null —
        // it did not reach: 7's own loop, which the reader meets in every read order, went unseen. It follows the value.
        var (entries, key, needed, members) = gate switch
        {
            "its /Type, then its /N" => ("/Type 50 0 R /N 60 0 R", "/N", 60, ((int, string)[])[(6, "<< >>"), (60, "2")]),
            "its /Type, then its /Length" => ("/Type 50 0 R /N 2 /Length 61 0 R", "/Length", 61, [(6, "<< >>"), (61, "0")]),
            "its /Filter, then its /DecodeParms" => ("/Type /ObjStm /N 2 /Filter 51 0 R /DecodeParms 62 0 R", "/DecodeParms", 62, [(6, "<< >>"), (62, "<< /Predictor 1 >>")]),
            "its /N, then its filters" => ("/Type /ObjStm /N 52 0 R /Filter /FlateDecode /DecodeParms 62 0 R", "/DecodeParms", 62, [(6, "<< >>"), (62, "<< /Predictor 1 >>")]),
            _ => ("/Type /ObjStm /N 2 /Filter /FlateDecode /DecodeParms << /Predictor 53 0 R /Columns 62 0 R >>", "/DecodeParms", 62, [(6, "<< >>"), (62, "1")]),
        };
        var (data, first) = ConvergenceShapes.ObjectStreamData(members);
        var bytes = Encoding.Latin1.GetBytes(data);
        var written = entries.Contains("/Filter", StringComparison.Ordinal)
            ? HostileInputTests.Compress(entries.Contains("/Columns", StringComparison.Ordinal) ? ConvergenceShapes.PngRows(bytes, 1) : bytes)
            : bytes;
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [4] = ConvergenceShapes.FlateObjectStream(string.Empty, (40, "<< /Predictor 1 >>")),
            [5] = ConvergenceShapes.FlateObjectStream("/DecodeParms 40 0 R", (50, "/ObjStm"), (51, "/FlateDecode"), (52, "2"), (53, "12")),
            [7] = (string.Create(CultureInfo.InvariantCulture, $"{entries} /First {first}{(entries.Contains("/Length", StringComparison.Ordinal) ? string.Empty : " /Length @L")}"), written),
        };
        var file = ConvergenceShapes.StreamsAndMembers(
            objects,
            new() { [40] = (4, 0), [50] = (5, 0), [51] = (5, 1), [52] = (5, 2), [53] = (5, 3), [6] = (7, 0), [needed] = (7, 1) });

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            $"Object stream 7 needs object {needed}, which it holds, to be read: its {key} names it, and the object cannot be read before the stream is.");
        ReaderNeeds(file).Should().Be(needed);
    }

    [Theory]
    [InlineData("a holder reading a stream that names itself as its /Length", false)]
    [InlineData("a holder reading a stream whose /Length is written directly", true)]
    [InlineData("a holder whose /Length names itself", false)]
    [InlineData("a holder whose /Length names a stream naming it", false)]
    [InlineData("a holder whose /Length is written directly", true)]
    [InlineData("a holder whose /Length leads back to it through a link and 61 streams", false)]
    [InlineData("a holder whose /Length leads back to it through a link and 61 streams, its parameters direct", false)]
    [InlineData("a holder reading a stream twice whose /Length leads back to it through 61 streams", false)]
    [InlineData("a holder reading a stream twice whose /Length leads back to it through 62 streams", false)]
    [InlineData("a holder reading a stream twice whose /Length leads back to it through 63 streams", true)]
    [InlineData("a holder parsing a stream again once its cache let it go", false)]
    [InlineData("a holder parsing a stream again with nothing between", false)]
    [InlineData("a holder taking a nest whose cut re-enters a stream in flight", false)]
    public void An_object_of_a_stream_whose_decoding_reads_a_stream_again_while_the_reader_holds_it_is_not_followed(string shape, bool circular)
    {
        // Object stream 6 takes its parameters from 50, which 5 holds, 7 0 R where 5's last Flate step reads its predictor,
        // and 77 0 R where it does not. The reader re-enters a stream it holds in its loads — one whose /Length a decoding
        // resolves, 5 itself while its own is, one its deepest load names, one its cache let go and it parses again —, and
        // reads it as null for the rest of every decoding in flight (#51): 5 decoded inside 6, or after a read that left
        // something in its cache, reads its predictor otherwise than decoded first, and the reader meets 6's loop in some read
        // orders and not in others. 5 does not decode alike, and the walk does not follow 50: 6 is not circular, whatever was
        // read. So too where 5 meets itself again only while its own /Length is resolved, at the reader's deepest load, its
        // parameters written directly: nothing here reads 5 again, but the reader reads it as null for the rest of every
        // decoding in flight, which one enclosing 5's may read, and the walk does not follow 50 — on the safe side, leaving to
        // the reader a loop it meets in every read order. Where 5 reads nothing again — a /Length written directly, a chain cut short of the stream it leads back to —, it
        // decodes alike, and 50 leads 6 to 7. Parsing again a stream that a reader keeping it would not parse again, the walk
        // misses the loop the reader meets at the default cache in the shape with nothing between: deterministic, and on the
        // safe side of the read orders.
        var crafted = ConvergenceShapes.All[shape];
        using var document = new PdfReader().Open(crafted.File);

        var findings = new PdfValidator().Validate(document).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular);

        if (circular)
        {
            findings.Select(finding => finding.Message).Should().Equal(
                "Object stream 6 needs object 7, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
        }
        else
        {
            findings.Should().BeEmpty();
        }

        crafted.Reads.Any(reads => ReaderMeetsTheLoopOfSix(crafted.File, reads)).Should().BeTrue("the reader meets 6's loop in some read order");
    }

    [Theory]
    [InlineData("the stream holding it", false)]
    [InlineData("nothing", true)]
    [InlineData("the object itself, written again in the file", false)]
    [InlineData("a parameter only the rebuilt index holds", false)]
    [InlineData("a parameter written again in the file", false)]
    [InlineData("a run through an object written again in the file", false)]
    [InlineData("a nest through a stream written again in the file", false)]
    [InlineData("a nest holding such a nest", false)]
    [InlineData("a nest whose parse takes such a run", false)]
    [InlineData("a parameter neither index holds", true)]
    [InlineData("a parameter only the rebuilt index holds, past the chain's /Size", false)]
    [InlineData("a parameter neither index holds, past the chain's /Size", true)]
    [InlineData("the object itself, held at its index by a stream written after", false)]
    [InlineData("the object itself, held at its index by a stream written after, its own known to decode alike", false)]
    [InlineData("the object itself, at another index of its stream", false)]
    [InlineData("a parameter a stream holds, which the chain writes at the file's first byte", false)]
    public void An_object_is_followed_only_where_the_reader_s_rebuilt_index_places_what_its_stream_s_decoding_reads_as_the_chain_s(string redefined, bool circular)
    {
        // Stream 7 takes its parameters from 50, which object stream 9 holds, 5 0 R; 7 holds 5. The row of 30 leads nowhere,
        // and the validation rebuilds the index, which finds what the file writes besides what the chain's rows place. The
        // walk judges the chain's index (#128); the reader decodes 9 through its rebuilt one. Where the two place differently
        // what 9's decoding reads — 9 itself, 50, a parameter, an object a run of links passes or a stream a nest goes through
        // —, what the reader serves of 50 is no decoding the walk followed: 50 is a need of 7, which reads as null, and 7 is
        // not circular. Where they place it alike, 50 is followed to 5. A number past the chain's /Size, of which its index has
        // no row, is no more held there than one it lists free.
        var file = RedefinedByARebuild(redefined);
        using var document = new PdfReader().Open(file);

        var circularStreams = new PdfValidator().Validate(document).Findings
            .Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular).Select(finding => finding.Location.Object?.Number);

        document.WasRepaired.Should().BeTrue();
        circularStreams.Should().Equal(circular ? [7] : []);
    }

    [Theory]
    [InlineData("nothing", false)]
    [InlineData("a validation", false)]
    [InlineData("30, rebuilding the index", false)]
    [InlineData("nothing, the chain placing the later 9", true)]
    public void An_object_stream_a_rebuild_defines_again_is_followed_only_where_the_reader_s_index_places_it_as_the_chain_s(string before, bool laterOnly)
    {
        // Stream 7 takes its parameters from 100, which 9 holds, << /Predictor 1 >> where the chain places 9, needing
        // nothing; a later 9, which a rebuild finds, holds it as 8 0 R through a predictor it takes from 5, which 7 holds. The
        // walk followed 100 as the reader served it, from the later 9, after judging the chain's: 7 needed 8, a verdict neither
        // index gives. The reader's index places 9 otherwise than the chain's: 100 is a need, read as null, and 7 needs nothing
        // that leads back to it, as under the chain's index, whatever was read before. Where the chain's rows place the later
        // 9, 7 and 9 need each other.
        using var document = new PdfReader().Open(ConvergenceShapes.RedefinedHolder(laterOnly));

        if (before == "a validation")
        {
            new PdfValidator().Validate(document);
        }
        else if (before.StartsWith("30", StringComparison.Ordinal))
        {
            document.GetObject(new PdfObjectId(30));
        }

        var circular = new PdfValidator().Validate(document).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Message);

        circular.Should().Equal(
            laterOnly
                ? ["Object stream 7 needs object 100, which object stream 9 holds, to be read: its /DecodeParms names it, and reading object stream 9 needs object stream 7 in turn.",
                   "Object stream 9 needs object 5, which object stream 7 holds, to be read: its /DecodeParms names it, and reading object stream 7 needs object stream 9 in turn."]
                : []);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_object_whose_stream_the_reader_found_a_few_bytes_off_its_row_is_followed_as_the_chain_places_it(bool foundFirst)
    {
        // #312's file, object stream 9, which holds 100, 5 0 R, starting three bytes before where its row says: a load finds
        // it there, near the row, and corrects the reader's own index, rebuilding nothing. Until a rebuild, the reader's index
        // differs from the chain's only by such a correction, which places the object the chain's row places: 9 decodes
        // alike, whether a read found it first or not, and 100 leads 7 to 5, which it holds.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, FlateObjectStream(file, 7, [(5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")], "/DecodeParms 100 0 R"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [9] = (1, FlateObjectStream(file, 9, [(100, "5 0 R")], string.Empty) + 3, 0),
            [100] = (2, 9, 0),
        };
        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        if (foundFirst)
        {
            document.GetObject(new PdfObjectId(9)).Should().BeOfType<PdfStream>();
        }

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        document.WasRepaired.Should().BeFalse();
    }

    [Theory]
    [InlineData(61, true, true, PdfValidationRuleIds.XRefObjectStreamBroken)]
    [InlineData(61, true, false, PdfValidationRuleIds.XRefObjectStreamBroken)]
    [InlineData(61, false, true, PdfValidationRuleIds.XRefObjectStreamCircular)]
    [InlineData(60, true, true, PdfValidationRuleIds.XRefObjectStreamCircular)]
    public void An_object_of_a_stream_whose_decoding_the_reader_s_nesting_cuts_where_it_is_met_is_not_followed(int streams, bool indirectLength, bool endstreamInside, string rule)
    {
        // Stream 7 takes its /N from 100, which heads streams by /Length, the last naming 180, 170 0 R, which 9 holds, 5 0 R;
        // 7 holds 5. Met at the 63rd load with 61 streams, 170 has 9 decoded at the 64th, and 9's /Length, when it names 50, at
        // the 65th, which the reader's nesting cuts: 9 decodes as far as an endstream search finds, or not at all, depending
        // on how deep the read that first decoded it was. 9 does not decode alike there, and 170 reads as null: 7's /N is not
        // one the reader can read, which is xref.object-stream-broken's. Its /Length written directly, or the chain a stream
        // shorter, 9's decoding stays within the reader's nesting, and 170 leads 7 to 5 (#163 keeps the decoding the cut made).
        var file = ConvergenceShapes.Edge(streams, indirectLength, endstreamInside);

        Validate(file).Findings.Where(finding => finding.RuleId.Value.StartsWith("xref.object-stream-", StringComparison.Ordinal))
            .Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.Create(rule));
    }

    [Theory]
    [InlineData(61, PdfValidationRuleIds.XRefObjectStreamBroken)]
    [InlineData(60, PdfValidationRuleIds.XRefObjectStreamCircular)]
    public void An_object_of_a_stream_whose_length_is_a_run_of_links_the_walk_takes_at_once_is_followed_only_where_the_run_stays_within_the_reader_s_nesting(int streams, string rule)
    {
        // As above, 9's /Length taken from 60, 61 0 R, and 61, 60 0 R: a loop of links its parse loads a level below 9, as
        // many as a /Length chain loads, which the walk takes at once, a run with no load left after it. Met at the 63rd
        // load with 61 streams, 170 has 9 decoded at the 64th, and the run loaded at the 65th, which the reader's nesting
        // cuts, as 50 is: 9 does not decode alike there, and 170 reads as null: 7's /N is not one the reader can read. A
        // stream shorter, the run is loaded at the 64th, and 170 leads 7 to 5 (#312).
        var file = ConvergenceShapes.Edge(streams, indirectLength: true, endstreamInside: false, loopingLength: true);

        Validate(file).Findings.Where(finding => finding.RuleId.Value.StartsWith("xref.object-stream-", StringComparison.Ordinal))
            .Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.Create(rule));
    }

    [Theory]
    [InlineData(61, false, PdfValidationRuleIds.XRefObjectStreamBroken)]
    [InlineData(60, false, PdfValidationRuleIds.XRefObjectStreamCircular)]
    [InlineData(60, true, PdfValidationRuleIds.XRefObjectStreamBroken)]
    [InlineData(59, true, PdfValidationRuleIds.XRefObjectStreamCircular)]
    public void An_object_of_a_stream_whose_decoding_reads_another_s_object_is_followed_only_where_both_decodings_stay_within_the_reader_s_nesting(int streams, bool third, string rule)
    {
        // Stream 7 takes its /N from 100, which heads streams by /Length, the last naming 180, 170 0 R; 9 holds 170, 5 0 R
        // read through the predictor 9 takes from 70, 55 0 R without it; 11 holds 70, 71 0 R; 7 holds 5. Met at the 63rd load
        // with 61 streams, 170 has 9 decoded at the 64th, whose decoding reads 70 there, which has 11 decoded at the 65th,
        // which the reader's nesting cuts: 9 decodes without its predictor there, and with it read first. 9 does not decode
        // alike there, and 170 reads as null: 7's /N is not one the reader can read. A stream shorter, 11 is decoded at the
        // 64th, and 170 leads 7 to 5. Where 70 is the predictor itself, read through the one 11 takes from 72, which 13 holds,
        // 13 is decoded a level below 11: at the 65th with 60 streams.
        Validate(ConvergenceShapes.ThroughARun(streams, third)).Findings.Where(finding => finding.RuleId.Value.StartsWith("xref.object-stream-", StringComparison.Ordinal))
            .Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.Create(rule));
    }

    [Theory]
    [InlineData(false, false, false, new int[0])]
    [InlineData(true, false, false, new[] { 7 })]
    [InlineData(true, true, false, new[] { 7 })]
    [InlineData(true, false, true, new[] { 7 })]
    public void An_object_of_a_stream_whose_decoding_takes_a_nest_leading_back_to_it_is_followed_only_where_the_reader_meets_it_short_of_the_cut(bool deeper, bool entering, bool flattened, int[] circular)
    {
        // Stream 3, walked first, takes its /Length from stream 100, which heads 60 streams by /Length, the last naming object
        // stream 9: the walk keeps the nest of 100, 61 streams, 9 the last, cut where 9's /Length names 180, at the 65th load.
        // 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5. 9's /Length is 180, 100 0 R: its decoding takes
        // 100's nest from where 3's walk met it, which reaches 9 at the reader's deepest load, while the reader resolves 9's
        // /Length. The reader meets 9 again there, and reads it as null for the rest of every decoding in flight: 9 does not
        // decode alike, and 50 is a need of 7, read as null. 7 is not circular. Where 9's /Length is stream 190, whose own is
        // 180, the nest is taken a level deeper, and cut a stream short, where 160's /Length names 181, 9 0 R: the reader
        // reads 181 as null there, and never meets 9 again. 9 decodes alike, and 50 leads 7 to 5; the walk keeps the nest of
        // 190, 100 and the 60 streams it took, cut where 160's /Length names 181. Stream 13 takes its parameters from 12, which
        // 11 holds, 14 0 R; 13 holds 14. 11's decoding enters the loop at 102, and takes the nest of 190 at the 62nd load: its
        // second stream, 101, names 102 at the 65th, while 102's parse is in flight. The reader meets 102 again there: 11 does
        // not decode alike, and 12 is a need of 13. Where 3 takes its parameters from 100 too, a level higher than its
        // /Length, its walk parses 100 again from there, taking the links its first parse kept, and keeps the nest of 100
        // flattened, 9 the last: 9's decoding, meeting 100 through 190's /Length, takes that nest whole, and cuts it at 181 as
        // the links do.
        Validate(ConvergenceShapes.NestBackToAHolder(deeper, entering, flattened)).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Location.Object?.Number).Should().Equal([.. circular.Select(number => (int?)number)]);
    }

    [Theory]
    [InlineData(61, false, false, true)]
    [InlineData(62, false, false, false)]
    [InlineData(63, false, false, false)]
    [InlineData(60, true, false, true)]
    [InlineData(61, true, false, false)]
    [InlineData(61, false, true, true)]
    [InlineData(62, false, true, false)]
    public void An_object_of_a_stream_whose_decoding_reads_through_holders_past_the_reader_s_nesting_is_not_followed(int holders, bool throughLength, bool colorsHeldApart, bool circular)
    {
        // Stream 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5. 9 takes its own from 101, which object
        // stream 100 holds; 100 from 103, which 102 holds; and so on, each decoding loading the next holder a level below it.
        // Decoded at a first read of 5, 7 has 9 decoded at the 3rd load, and the last of 61 holders at the 64th: 50 leads 7 to
        // 5. The last of 62 is loaded at the 65th, which the reader's nesting cuts, and 50 is a need of 7, read as null; of
        // 63, at the 65th as well when 9 is read first: 9 does not decode alike, wherever it is met. When 9 takes its
        // /Length from 101 instead, a level deeper, 60 holders reach the 64th load. 9's /Filter and /DecodeParms then name
        // objects of two more object streams, each needing nothing, the second read only once the first is known: 9 is walked
        // a third time, which takes how deep its /Length reaches from the second, its holders known by then (#315). When 101
        // is a predictor of 12 whose /Colors is 16, which object stream 15 holds, needing nothing, 9's second walk meets 16
        // once its holders are known, and its third takes what the second followed of 101, and how deep it reached.
        Validate(ConvergenceShapes.HolderChain(holders, throughLength, colorsHeldApart)).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Location.Object?.Number).Should().Equal(circular ? [7] : []);
    }

    [Theory]
    [InlineData(61, new[] { 7, 9 })]
    [InlineData(62, new[] { 11 })]
    public void An_object_another_stream_holds_met_at_the_reader_s_deepest_load_is_no_need(int streams, int[] circular)
    {
        // Stream 7 takes its parameters from stream 100, which heads streams by /Length, the last naming 50, which 9 holds; 9
        // takes its own from 5, which 7 holds; 11 takes its own from 6, 8 0 R, which 7 holds, and holds 8. With 61 streams,
        // 7's parse of them meets 50 at the 63rd load, and has 9 decoded at the 64th: 7 needs 9, which needs 7, and 11 needs 7.
        // With 62, 50 is met at the 64th load, and 9 would be decoded past the reader's nesting: 50 reads as null before 9 is
        // decoded, at a first read of 7 as inside 11's or 9's decoding, a /Length that places a stream's data. 7 needs nothing
        // of 9, and decodes alike: 6 leads 11 to 8.
        Validate(ConvergenceShapes.NeedAtTheCut(streams)).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Location.Object?.Number).Should().Equal([.. circular.Select(number => (int?)number)]);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(64)]
    public void An_object_of_a_stream_whose_decoding_parses_a_nest_the_reader_s_nesting_cuts_below_it_is_followed(int streams)
    {
        // Stream 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5. 9 takes its own from stream 300, which heads
        // streams by /Length. With 64 of them, the nesting cuts the parse of the last but one, whose /Length the reader then
        // finds by searching for endstream, however deep the read that decodes 9: a cut that places a stream's data, the
        // stream's own, and that no stream in flight is met again at, reads the same values. 9 decodes alike, and 50 leads 7
        // to 5, as with 30 streams, which no load cuts.
        Single(Validate(ConvergenceShapes.NestBelow(streams)), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
    }

    [Fact]
    public void A_run_of_links_a_parse_takes_counts_not_for_how_deep_the_decoding_reaches()
    {
        // Stream 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5. 9 takes its own from stream 300, which heads
        // 62 streams by /Length, the last naming 400, 401 0 R, and 401, 2: the walk parses the last stream at the 63rd load,
        // and takes 400 at once at the 64th, the reader's deepest. A /Length a parse resolves places a stream's data alone,
        // and counts not for how deep 9's decoding reaches, the 2nd level: 50 is read a level below and leads 7 to 5.
        // Counted, the run would take 9 to the 64th level, past what a read of 50 allows (#312).
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = ConvergenceShapes.FlateObjectStream("/DecodeParms 50 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = ConvergenceShapes.FlateObjectStream("/DecodeParms 300 0 R", (50, "5 0 R")),
            [400] = ("401 0 R", null),
            [401] = ("2", null),
        };

        for (var stream = 0; stream < 62; stream++)
        {
            var length = stream + 1 < 62 ? 301 + stream : 400;
            objects[300 + stream] = (string.Create(CultureInfo.InvariantCulture, $"/Predictor 1 /Length {length} 0 R"), "ab"u8.ToArray());
        }

        var file = ConvergenceShapes.StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [50] = (9, 0) });

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        ReaderNeeds(file).Should().Be(5);
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(64, false)]
    [InlineData(8, true)]
    [InlineData(64, true)]
    public void A_stream_met_again_where_the_reader_s_nesting_cut_its_parse_cuts_the_parse_that_meets_it(int maxLoads, bool linked)
    {
        // Object stream 7 holds 5 and 6, and takes its /Length from stream 40, whose /Length is 41, whose /Length is 300: 300
        // heads streams by /Length, the last naming 5, and is met at the 5th load, where the nesting cuts its parse short of 5.
        // 7's two Flate steps take their parameters from streams 50 and 60: 50's /Length names 51, 51's names 60, and 60's
        // names 300, met at the 5th load again, where the reader serves what its cut parse gave — a cut to 60's parse too,
        // which the reader parses again where 7's second step meets it, at the 2nd load, and which reaches 5 from there (#163).
        // Where object stream 4, walked before 7, takes its parameters from 60, the walk keeps 60's link to 300, and 7's walk
        // takes that link rather than loading 300: meeting 300 through it is the same cut to 60's parse.
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [40] = ("/Length 41 0 R", "x"u8.ToArray()),
            [41] = ("/Length 300 0 R", "x"u8.ToArray()),
            [50] = ("/Length 51 0 R", "x"u8.ToArray()),
            [51] = ("/Length 60 0 R", "x"u8.ToArray()),
            [60] = ("/Length 300 0 R", "x"u8.ToArray()),
        };

        for (var stream = 0; stream < maxLoads - 3; stream++)
        {
            objects[300 + stream] = (stream + 1 < maxLoads - 3 ? string.Create(CultureInfo.InvariantCulture, $"/Length {301 + stream} 0 R") : "/Length 5 0 R", "x"u8.ToArray());
        }

        var (data, first) = ConvergenceShapes.ObjectStreamData((5, "1"), (6, "(six)"));
        objects[7] = (
            string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 2 /First {first} /Length 40 0 R /Filter [/FlateDecode /FlateDecode] /DecodeParms [50 0 R 60 0 R]"),
            HostileInputTests.Compress(HostileInputTests.Compress(Encoding.Latin1.GetBytes(data))));
        Dictionary<int, (int Stream, int Index)> members = new() { [5] = (7, 0), [6] = (7, 1) };

        if (linked)
        {
            objects[4] = ConvergenceShapes.FlateObjectStream("/DecodeParms 60 0 R", (8, "(eight)"));
            members[8] = (4, 0);
        }

        var file = ConvergenceShapes.StreamsAndMembers(objects, members);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = maxLoads } };
        using var document = new PdfReader(options).Open(file);

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        ReaderNeeds(file, options).Should().Be(5);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(64)]
    public void A_member_of_an_alike_stream_too_deep_for_its_reach_cuts_the_parse_that_meets_it(int maxLoads)
    {
        // Object stream 7 holds 5 and 6, and its two Flate steps take their parameters from streams 50 and 60. 50 heads
        // streams by /Length, the last naming 60, met at the load two short of the reader's nesting; 60's /Length is 90, which
        // object stream 9 holds, reading 5 0 R. 9 decodes alike in every read order, but takes its /N from 95, which object
        // stream 11 holds: its decoding reaches a level deeper than the nesting leaves it there, and cuts 60's parse. The
        // reader parses 60 again where 7's second step meets it, at the 2nd load, where 9 decodes whole and 90 leads to 5.
        var file = ConvergenceShapes.AlikeHolderTooDeepForItsReach(maxLoads);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = maxLoads } };
        using var document = new PdfReader(options).Open(file);

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        ReaderNeeds(file, options).Should().Be(5);
    }

    [Theory]
    [InlineData("a stream met again in flight", 64, true)]
    [InlineData("nothing", 64, false)]
    [InlineData("a holder decoded at the reader's deepest load", 3, false)]
    [InlineData("a holder past the reader's deepest load", 3, true)]
    public void The_probe_reads_as_null_what_an_object_stream_s_header_takes_from_a_stream_that_does_not_decode_alike_where_a_first_read_decodes_it(
        string through, int maxLoads, bool readAsNull)
    {
        // Object stream 20 takes its /N from 31, which object stream 30 holds, and 20 needs 31 wherever 30 does not decode
        // alike a level below a first read of it. 30 takes its /Length from stream 40, whose /Length is stream 41, whose
        // /Length is 40 again: the walk, following the reader's loads, meets 40 again while the reader holds it in its loads,
        // and takes 30 for a stream that does not decode alike in every read order. Or 30 takes nothing from elsewhere; or,
        // under a MaxNestedLoads of 3, its parameters from 51, which object stream 50 holds, decoded at the 3rd load from a
        // first read of 30, within the nesting; or its /Length from 51, loaded at the 3rd load and 50 decoded at the 4th,
        // past it. Where 30 does not decode alike where a first read decodes it, within the reader's nesting, the probe
        // reads 31 as null where 20's header takes it, as the walk does, whatever the reader served before: 20 has no /N.
        // Elsewhere it reads 31 as the reader serves it, and 20 is read (#313).
        var thirty = ConvergenceShapes.FlateObjectStream(through == "a holder decoded at the reader's deepest load" ? "/DecodeParms 51 0 R" : string.Empty, (31, "2"));
        var (twenty, first) = ConvergenceShapes.ObjectStreamData((21, "(twenty-one)"), (22, "(twenty-two)"));
        var length = through switch
        {
            "a stream met again in flight" => "/Length 40 0 R",
            "a holder past the reader's deepest load" => "/Length 51 0 R",
            _ => "/Length @L",
        };
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [30] = (thirty.Entries.Replace("/Length @L", length, StringComparison.Ordinal), thirty.Data),
            [40] = ("/Length 41 0 R", "x"u8.ToArray()),
            [41] = ("/Length 40 0 R", "x"u8.ToArray()),
            [50] = ConvergenceShapes.FlateObjectStream(string.Empty, (51, "<< /Predictor 1 >>")),
            [20] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 31 0 R /First {first} /Length @L"), Encoding.Latin1.GetBytes(twenty)),
        };
        var file = ConvergenceShapes.StreamsAndMembers(objects, new() { [31] = (30, 0), [51] = (50, 0), [21] = (20, 0), [22] = (20, 1) });
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = maxLoads } }).Open(file);

        string.Create(CultureInfo.InvariantCulture, $"{document.GetObject(new PdfObjectId(21))}").Should().Be("\"twenty-one\"");

        var report = new PdfValidator().Validate(document);
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken).Select(finding => finding.Message).Should().Equal(
            readAsNull ? ["Object stream 20, where the index places 2 objects, cannot be read: it has no /N that gives a count of objects."] : []);
        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
    }

    [Theory]
    [InlineData("/N 7 0 R", "2", false, true)]
    [InlineData("/N 2 /Filter 7 0 R", "/FlateDecode", false, true)]
    [InlineData("/N 7 0 R", "2", true, true)]
    [InlineData("/N 7 0 R", "2", false, false)]
    [InlineData("/N 2 /Filter 7 0 R", "/FlateDecode", false, false)]
    public void An_object_stream_a_rebuilt_index_places_a_few_bytes_off_is_walked_where_the_reader_decodes_it(string entries, string seven, bool looping, bool listed)
    {
        // Object stream 19 takes its /N, or its /Filter, from 7, which plain object stream 5 holds; 5's row points one byte
        // before its header, and object 3's at offset 1, where no object is, so that the index is rebuilt and places 5 where
        // its header starts, a place the chain's row does not give. 5 is walked there, as the reader decodes it: it decodes
        // alike, and the probe reads 7 as the reader serves it where 19's header takes it. Or 5 takes its /Length from stream
        // 40, whose /Length is 41, whose /Length is 40 again: 5 decodes as what the reader holds in its loads makes it, and
        // the probe reads 7 as null, whatever the reader served before: 19 has no /N (#410). A 5 the chain's index has no row
        // for, which only the rebuild finds, is walked where the rebuild places it all the same.
        var file = ConvergenceShapes.HolderARebuildPlacesAByteOff(entries, seven, looping, listed);
        using var document = new PdfReader().Open(file);

        var report = new PdfValidator().Validate(document);

        document.WasRepaired.Should().BeTrue();
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken).Select(finding => finding.Message).Should().Equal(
            [
                .. listed ? Array.Empty<string>() : ["The index places 1 object in object stream 5, which it does not hold as an object."],
                .. looping ? ["Object stream 19, where the index places 2 objects, cannot be read: it has no /N that gives a count of objects."] : Array.Empty<string>(),
            ]);
        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        string.Create(CultureInfo.InvariantCulture, $"{document.GetObject(new PdfObjectId(10))}").Should().Be("\"ten\"");
    }

    [Fact]
    public void The_probe_reads_as_null_what_an_object_stream_s_header_takes_from_a_circular_stream_no_walk_decoded()
    {
        // Object stream 30 takes its parameters from 31, which it holds: it is circular. Object stream 20 takes its /N from 33,
        // which 30 lists at index 2 and the file's own index places at index 1: row 2 lies outside the file, and reading
        // object 2 first rebuilds the index, which places 33 where 30 lists it. The walk of 20 reads 33 where the reader's
        // index places it otherwise than the chain's, as a need, without working out 30's standing; 30 is known not to decode
        // alike as circular alone. The probe reads 33 as null where 20's header takes it, as the walk does: 20 has no /N (#313).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, 99999, 0),
        };
        file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        var (thirty, first) = ConvergenceShapes.ObjectStreamData((31, "<< /Predictor 1 >>"), (32, "(thirty-two)"), (33, "2"));
        var data = Encoding.Latin1.GetString(HostileInputTests.Compress(Encoding.Latin1.GetBytes(thirty)));
        rows[30] = (1, file.Object(30, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 3 /First {first} /Length {data.Length} /Filter /FlateDecode /DecodeParms 31 0 R >>\nstream\n{data}\nendstream")), 0);
        var (twenty, twentyFirst) = ConvergenceShapes.ObjectStreamData((21, "(twenty-one)"), (22, "(twenty-two)"));
        rows[20] = (1, file.Object(20, string.Create(CultureInfo.InvariantCulture, $"<< /Type /ObjStm /N 33 0 R /First {twentyFirst} /Length {twenty.Length} >>\nstream\n{twenty}\nendstream")), 0);
        rows[31] = (2, 30, 0);
        rows[33] = (2, 30, 1);
        rows[21] = (2, 20, 0);
        rows[22] = (2, 20, 1);
        file.CrossReferenceStream(50, 51, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        document.GetObject(new PdfObjectId(2));
        document.WasRepaired.Should().BeTrue();

        var report = new PdfValidator().Validate(document);
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular).Select(finding => finding.Location.Object?.Number).Should().Equal(30);
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamBroken).Select(finding => finding.Message).Should().Equal(
            "Object stream 20, where the index places 2 objects, cannot be read: it has no /N that gives a count of objects.");
    }

    [Theory]
    [InlineData("in the same walk")]
    [InlineData("in an earlier walk")]
    public void A_stream_parsed_again_since_a_cut_and_whole_then_is_not_parsed_again_for_that_cut(string where)
    {
        // Under a MaxNestedLoads of 8, stream 41 heads streams 41 to 45 by /Length, the last naming stream 40, whose /Length
        // is 31, which object stream 30 holds: met as a parameter, 41 is loaded at the 2nd load and 40 at the 7th, where the
        // nesting cuts 31. 30 takes its /Length from 40 too, and its parameters from 21, which object stream 20 holds: 30 needs
        // its own 31, and 20's 21. 20 takes its parameters from 41, then 30, then 40, each a Flate step's: met under 30's
        // /Length, 40 is parsed again, at the 3rd load, a level higher than its cut, and reads 31 as null, 30 being in flight;
        // met as 20's third parameter, 40 is the one the reader parsed whole and keeps, and 20 needs nothing. In an earlier
        // walk, 41 is object stream 10's parameter, and 20 takes its parameters from 30, then 40: the cut there was the earlier
        // walk's, and 40 is parsed once in 20's. Only 30 is circular (#163).
        int[] parameters = where == "in the same walk" ? [41, 30, 40] : [30, 40];
        var (twenty, first) = ConvergenceShapes.ObjectStreamData((21, "<< /Predictor 1 >>"), (22, "(twenty-two)"));
        var data = Encoding.Latin1.GetBytes(twenty);

        foreach (var _ in parameters)
        {
            data = HostileInputTests.Compress(data);
        }

        var thirty = ConvergenceShapes.FlateObjectStream("/DecodeParms 21 0 R", (31, "1"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [40] = ("/Length 31 0 R", "x"u8.ToArray()),
            [30] = (thirty.Entries.Replace("/Length @L", "/Length 40 0 R", StringComparison.Ordinal), thirty.Data),
            [20] = (
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"/Type /ObjStm /N 2 /First {first} /Length @L /Filter [{string.Join(' ', parameters.Select(_ => "/FlateDecode"))}] /DecodeParms [{string.Join(' ', parameters.Select(number => $"{number} 0 R"))}]"),
                data),
        };

        for (var stream = 41; stream <= 45; stream++)
        {
            objects[stream] = (string.Create(CultureInfo.InvariantCulture, $"/Length {(stream < 45 ? stream + 1 : 40)} 0 R"), "x"u8.ToArray());
        }

        Dictionary<int, (int Stream, int Index)> members = new() { [31] = (30, 0), [21] = (20, 0), [22] = (20, 1) };

        if (where == "in an earlier walk")
        {
            objects[10] = ConvergenceShapes.FlateObjectStream("/DecodeParms 41 0 R", (11, "(eleven)"));
            members[11] = (10, 0);
        }

        var file = ConvergenceShapes.StreamsAndMembers(objects, members);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxNestedLoads = 8 } }).Open(file);

        new PdfValidator().Validate(document).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular)
            .Select(finding => finding.Location.Object?.Number).Should().Equal(30);
    }

    [Fact]
    public void A_walk_of_a_standing_taking_a_nest_whose_stream_it_parsed_before_parses_it_again_and_goes_on()
    {
        // Object stream 3, walked first, takes its parameters from stream 100, whose /Length names stream 101: the walk keeps
        // the nest of 100. 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5. 9 takes two Flate steps, the
        // first's parameters from 101, the second's from 100: 9's walk parses 101, then takes 100's nest, which holds 101.
        // The reader holds 101 in its loads no more: a reader whose cache let it go parses it again, as the walk does, and
        // the nest goes on. 9 decodes alike, and 50 leads 7 to 5. Taken for a stream the reader holds in its loads, 101
        // would have made 9 one that does not decode alike (#312).
        var (nine, first) = ConvergenceShapes.ObjectStreamData((50, "5 0 R"));
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [3] = ConvergenceShapes.FlateObjectStream("/DecodeParms 100 0 R", (4, "<< >>")),
            [7] = ConvergenceShapes.FlateObjectStream("/DecodeParms 50 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {first} /Length @L /Filter [/FlateDecode /FlateDecode] /DecodeParms [101 0 R 100 0 R]"), HostileInputTests.Compress(HostileInputTests.Compress(Encoding.Latin1.GetBytes(nine)))),
            [100] = ("/Length 101 0 R", "ab"u8.ToArray()),
            [101] = ("/Length 2", "ab"u8.ToArray()),
        };
        var file = ConvergenceShapes.StreamsAndMembers(objects, new() { [4] = (3, 0), [5] = (7, 0), [6] = (7, 1), [50] = (9, 0) });

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        ReaderNeeds(file).Should().Be(5);
    }

    [Theory]
    [InlineData(57)]
    [InlineData(60)]
    public void An_object_of_another_stream_a_parse_meets_counts_neither_for_how_deep_the_decoding_reaches_nor_against_its_standing(int streams)
    {
        // Stream 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5. 9 takes its own from stream 300, which heads
        // 57 or 60 streams by /Length, the last naming 61, which object stream 60 holds; 60 takes its parameters from 63, which
        // 62 holds, and so on through five holders, 60's decoding reaching 6 levels below where 61 is read. 9's walk meets 61
        // inside the parse of the nest, at the 59th load or the 62nd: 60's decoding reaches the 64th, the reader's deepest, or
        // past it, where the nesting cuts it. Either way 61's value places the last stream's data alone, and changes no value
        // 9's decoding reads: 9 decodes alike, reaching the 2nd level, and 50 leads 7 to 5. Counted for 9's reach, 61 would
        // take 9 to the 64th level, past what a read of 50 a level below allows; counted against 9's standing, 60 cut there
        // would make 9 one that does not decode alike (#312).
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = ConvergenceShapes.FlateObjectStream("/DecodeParms 50 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = ConvergenceShapes.FlateObjectStream("/DecodeParms 300 0 R", (50, "5 0 R")),
        };
        var members = new Dictionary<int, (int Stream, int Index)> { [5] = (7, 0), [6] = (7, 1), [50] = (9, 0) };

        for (var stream = 0; stream < streams; stream++)
        {
            var length = stream + 1 < streams ? string.Create(CultureInfo.InvariantCulture, $"{301 + stream} 0 R") : "61 0 R";
            objects[300 + stream] = ("/Predictor 1 /Length " + length, "ab"u8.ToArray());
        }

        for (var holder = 0; holder < 5; holder++)
        {
            var number = 60 + (2 * holder);
            var parameters = holder + 1 < 5 ? string.Create(CultureInfo.InvariantCulture, $"/DecodeParms {number + 3} 0 R") : string.Empty;
            objects[number] = ConvergenceShapes.FlateObjectStream(parameters, (number + 1, holder == 0 ? "2" : "<< /Predictor 1 >>"));
            members[number + 1] = (number, 0);
        }

        var file = ConvergenceShapes.StreamsAndMembers(objects, members);

        Single(Validate(file), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        ReaderNeeds(file).Should().Be(5);
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 6 })]
    [InlineData(new[] { 100 })]
    [InlineData(new[] { 100, 6 })]
    public void A_stream_the_reader_first_decodes_at_its_deepest_load_is_read_from_a_shallower_one_as_a_fresh_read_reads_it(int[] before)
    {
        // Stream 7 takes its parameters from 170, which 9 holds, 5 0 R; 9's /Length is 50, its data a string holding endstream,
        // then 170. Streams 100 onward, 62 of them, each take their /Length from the next, the last from 170. Read first, 100
        // has the reader decode 9 at its 64th load, 50 cut at the 65th, 170 left out; the walk then reads 170 from a shallower
        // place, where that decoding does not serve it, and finds 7 needing 5 in every order (#163).
        using var document = new PdfReader().Open(ConvergenceShapes.Shallow(62));

        foreach (var number in before)
        {
            document.GetObject(new PdfObjectId(number));
        }

        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeTrue();
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 30 })]
    [InlineData(new[] { 50 })]
    [InlineData(new[] { 30, 50 })]
    public void A_link_the_reader_kept_from_a_shallow_read_is_not_served_past_its_deepest_load(int[] before)
    {
        // Stream 6 holds 7 and takes its parameters from 50, which 5 holds: 7 0 R where 5's second Flate step reads stream 20's
        // predictor, 77 0 R otherwise. 20's /Length leads through 62 streams to 30, written in the file, 20 0 R. Read after
        // 30, which the reader kept from a shallow read, 50 meets 30 past the reader's nesting, where what was kept does not
        // serve it: 30 is cut there as in a fresh read, and 50 gives 7 0 R in every order (#163).
        using var document = new PdfReader().Open(ConvergenceShapes.CachedPastTheCut(62));

        foreach (var number in before)
        {
            document.GetObject(new PdfObjectId(number));
        }

        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeTrue();
    }

    [Fact]
    public void The_deepest_walk_gives_the_same_report_on_a_stack_of_256_KB_as_on_a_thread_of_its_own()
    {
        // Stream 3's /Length heads a nest of 60 streams ending at 6, which 5 holds; 5's /Length heads a nest of 60 ending at
        // 12, which 11 holds; 11 takes its parameters from stream 300, which heads a nest of 61. Judging 3, the walk works out
        // 5's standing from its 63rd level, and 5's walk 11's from its own deepest, each followed through the reader: the two
        // walks and the reader's loads nest about as deep as a validation goes: some 420 KB of stack on first run, which the
        // reader's probe, keeping 128 KB free, leaves uncut on a thread of 560 KB or more, and about 535 to 580 KB once tiered
        // PGO has recompiled the reader and the walks, as the profile it gathered makes them, uncut from 720 KB. The suite's
        // large stack, 1.5 MB, leaves the probe some 1,400 KB, more than twice what the read takes in either state. On 256 KB
        // the report is the same. The reader and the walks each ask the thread for room before going down a level, and
        // nothing overflows; read fresh, each value the walks read through the reader nests the reader's own loads below it,
        // whose probe cuts first. The reads differ in where the reader cuts them, and there alone: on the large stack, at its
        // bound on nested loads, which it reaches at stream 1002, three streams into 5's nest; on 256 KB, short of that bound,
        // where the stack runs short. A small read given a larger stack another thread left would read as the large one does,
        // and fail here (#312).
        const string Bound = "Object 1002 is loaded while 64 objects are being loaded, and reads as null there; it reads whole from a shallower place. Raise PdfReaderLimits.MaxNestedLoads to read past it.";
        var file = DeepStack(60, 60, 61);
        var options = new PdfReaderOptions { ObjectCacheCapacity = 1 };

        var large = Stacks.Run(Stacks.Large, () => Read(file, options));
        var small = Stacks.Run(Stacks.Small, () => Read(file, options));

        small.Findings.Should().Equal(large.Findings);
        large.Cuts.Should().Equal(Bound);
        small.Cuts.Should().NotBeEmpty().And.NotContain(Bound, "a read that reaches the bound ran on more than 256 KB");

        static (List<string> Findings, List<string> Cuts) Read(byte[] file, PdfReaderOptions options)
        {
            using var document = new PdfReader(options).Open(file);
            List<string> findings = [.. new PdfValidator().Validate(document).Findings.Select(finding => finding.ToString())];
            List<string> cuts =
            [
                .. document.Diagnostics
                    .Where(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitNestedLoads)
                    .Select(diagnostic => diagnostic.Message),
            ];
            return (findings, cuts);
        }
    }

    [Fact]
    public void The_walks_of_a_document_the_reader_holds_whole_are_cut_rather_than_run_past_the_end_of_the_stack()
    {
        // The deepest shape, its startxref naming the header: the reader rebuilds the index, and the walks read each object
        // through it, with no chain to read the object where it places it. Validated once at the thread's start, the document
        // is held whole in the reader's cache, which then serves the walks with no load, and none of the stack probes a load
        // makes. From a caller 41 frames holding 1 KB below the first the probe fails at, the walks went as deep as their
        // recursion goes, some 110 KB on first run, with no probe on the way, past the end of the stack: the process ended.
        // They ask the thread for room before each level: the first load of each walk reads as null, object 100 the first,
        // which stream 3's /Length names; the document reports it once, however many walks and validations are cut there
        // (#312). The orphan rule, which reads every object the rebuilt index holds, would load the chains before the walks.
        var file = StartxrefAtTheHeader(DeepStack(60, 60, 61));
        var validator = WithoutOrphanRule.Validator;

        var (first, second, cuts) = Stacks.Run(Stacks.Large, () =>
        {
            using var document = new PdfReader().Open(file);
            validator.Validate(document);
            var first = NearTheProbe(-40, () => validator.Validate(document));
            var second = NearTheProbe(-40, () => validator.Validate(document));
            return (first, second, WalkCuts(document));
        });

        second.Findings.Should().Equal(first.Findings);
        cuts.Should().Equal(new PdfDiagnostic(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitNestedLoads, ReadAsNull(100), ObjectAt(file, 100)));
    }

    [Fact]
    public void A_value_the_walk_that_judges_has_no_room_on_the_stack_to_load_reads_as_null()
    {
        // Stream 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5, and is circular; 9 takes its own from stream
        // 300, which heads 30 streams by /Length. From a caller below the first frame the stack probe fails at, the walk
        // judging 7 cannot load 50, which reads as null: 7 needs nothing. 50, held by an object stream, has no place of its
        // own in the file, nor has the report (#312).
        var file = StartxrefAtTheHeader(ConvergenceShapes.NestBelow(30));

        var (room, cut, cuts) = Stacks.Run(Stacks.Large, () =>
        {
            using var document = new PdfReader().Open(file);
            var room = new PdfValidator().Validate(document);
            var cut = NearTheProbe(-40, () => new PdfValidator().Validate(document));
            return (room, cut, WalkCuts(document));
        });

        Single(room, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        cut.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        cuts.Should().Equal(new PdfDiagnostic(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitNestedLoads, ReadAsNull(50)));
    }

    [Fact]
    public void A_stream_whose_standing_the_stack_leaves_no_room_to_work_out_does_not_decode_alike()
    {
        // Stream 7 takes its parameters from 50, which 9 holds, 5 0 R; 7 holds 5; 9 takes its own from stream 300, which
        // heads 60 streams by /Length. From a caller 20 frames holding 1 KB above the first the stack probe fails at, the
        // walk judging 7 loads 50, and the walk of 9's standing, made inside it, runs short of room in 300's nest: 9 is taken
        // for a stream that does not decode alike, and 50 for a need of 7's, which reads as null; on a thread with room, 9
        // decodes alike, and 50 leads 7 to 5. Which of 300's streams the walk is cut at depends on the frames the runtime
        // compiled, not on the file (#312).
        var file = StartxrefAtTheHeader(ConvergenceShapes.NestBelow(60));

        var (room, cut, cuts) = Stacks.Run(Stacks.Large, () =>
        {
            using var document = new PdfReader().Open(file);
            var room = new PdfValidator().Validate(document);
            var cut = NearTheProbe(20, () => new PdfValidator().Validate(document));
            return (room, cut, WalkCuts(document));
        });

        Single(room, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(HoldsFive("/DecodeParms"));
        cut.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        Enumerable.Range(300, 60)
            .Select(stream => new PdfDiagnostic(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.LimitNestedLoads, ReadAsNull(stream, unlike: 9), ObjectAt(file, stream)))
            .Should().Contain(cuts.Should().ContainSingle().Subject);
    }

    [Fact]
    public void A_walk_with_room_for_a_nest_follows_it_whole_wherever_the_stack_cut_an_earlier_walk_inside_it()
    {
        // Stream 3 takes its /Length from stream 100, which heads 40 streams by /Length, the last naming 8, which 7 holds,
        // 200 0 R; 200 heads 20 streams, the last naming 6, which 5 holds; 5 takes its /Length from 200, and is circular.
        // Judging 3, the walk meets 200 forty levels deeper than the walk judging 5 does, which then has room to reach 6
        // wherever the stack cut 3's inside 200's nest. A parse the stack cut gives no nest, how far it reached being the
        // thread's to say, not the file's: 5's walk parses 200 again. A nest given there, taken as the parse's whole, would
        // end 5's walk where 3's was cut. Where the stack cuts 3's walk depends on the frames the runtime compiled, not on
        // the file: the caller is moved 4 frames at a time, up to 100 frames, some 110 KB, above the first frame the probe
        // fails at, and from some of those places 3's walk is cut inside 200's nest (#312). The cut it holds is the walks'
        // own, which their probe reports; one the reader's probe or its parser's makes under a load the walks make is kept as
        // the read gave it (#163).
        var file = StartxrefAtTheHeader(NestBehindAHolder());
        var met = 0;

        for (var frames = 0; frames <= 100; frames += 4)
        {
            var (cut, cuts) = Stacks.Run(Stacks.Large, () =>
            {
                using var document = new PdfReader().Open(file);
                new PdfValidator().Validate(document);
                var cut = NearTheProbe(frames, () => new PdfValidator().Validate(document));
                return (cut, WalkCuts(document));
            });

            if (cuts is [var only] && Enumerable.Range(201, 19).Any(stream => only.Message == ReadAsNull(stream)))
            {
                met++;
                Single(cut, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
                    "Object stream 5 needs object 6, which it holds, to be read: its /Length names it, and the object cannot be read before the stream is.",
                    $"5's walk has room for 200's nest wherever the stack cut 3's inside it: {only.Message}");
            }
        }

        met.Should().BePositive("the stack cut 3's walk inside 200's nest from some of the callers");
    }

    [Fact]
    public void The_walks_the_stack_cuts_report_an_object_they_load_never_one_a_length_written_directly_would_name()
    {
        // Stream 7 takes its parameters from 50, which 9 holds, 5 0 R; 9 takes its own from stream 300, which heads 60 streams
        // by /Length, the last written directly, which the parse of that stream follows no further. From callers 0 to 90
        // frames holding 1 KB above the first the stack probe fails at, each lowered a further 0 to 896 bytes, the walks run
        // short of room in 300's nest, or do not, as the frames the runtime compiled say (#312); a walk cut there reports the
        // object whose load it had no room for, one of the file's, and the last stream's parse, which loads nothing, asks the
        // thread for no room.
        var file = StartxrefAtTheHeader(ConvergenceShapes.NestBelow(60));

        for (var frames = 0; frames <= 90; frames++)
        {
            for (var bytes = 0; bytes < 1024; bytes += 128)
            {
                var cuts = Stacks.Run(Stacks.Large, () =>
                {
                    using var document = new PdfReader().Open(file);
                    new PdfValidator().Validate(document);
                    NearTheProbe(frames, () => Lowered(bytes, () => new PdfValidator().Validate(document)));
                    return WalkCuts(document);
                });

                cuts.Should().OnlyContain(cut => !cut.Message.StartsWith("Object -", StringComparison.Ordinal), $"the walks load no object of no number, {frames} frames and {bytes} bytes above the probe's failure");
            }
        }
    }

    [Fact]
    public void A_run_of_links_the_walk_takes_at_the_reader_s_deepest_load_is_never_where_the_stack_cuts_it()
    {
        // Stream 3 takes its /Length from stream 100, which heads 61 streams by /Length, the last, 160, naming 170, which
        // names 171, which names 170 again: the walk parses 160 at the 63rd load, and follows its /Length at the 64th, the
        // reader's deepest, a run of 33 links it takes at once, as anywhere within the reader's nesting: the run loads nothing
        // the walk goes down from, and the walk asks the thread for no room there. The caller is moved half a frame of 1 KB
        // at a time from the first frame the probe fails at, up to the first place the walk has room for the whole nest from,
        // then lowered from that place 64 bytes at a time through the 2 KB below it, which hold the span of about a level's
        // frames from which the stack cuts the walk at 160's load: from the places below the first uncut, the stack cuts the
        // walk at 160's load or above it, and from none at the run. Loaded an object at a time there, 170 was cut where 160
        // was not (#312). The frames move as the runtime compiles the validator's methods again, partway through a sweep
        // (#342): where the first place uncut is cut once the sweep below it is done, or that sweep met no cut at 160's load,
        // the frames moved, and both sweeps are made again, three times more at most.
        var file = StartxrefAtTheHeader(PlainObjectStreams(
            Merged(StreamChain(100, 61, "170 0 R"), new() { [170] = "171 0 R", [171] = "170 0 R" }),
            new PlainObjectStream(3, string.Empty, [(4, "<< >>")], Length: "100 0 R")));
        var cuts = new List<string>();
        var uncut = 0;

        for (var attempt = 0; attempt <= 3; attempt++)
        {
            var first = -1;

            for (var halves = 0; halves <= 2000 && first < 0; halves++)
            {
                var cut = CutsFrom(halves, bytes: 0);
                cuts.AddRange(cut);
                first = cut.Count == 0 ? halves : -1;
            }

            if (first < 0)
            {
                break;
            }

            uncut++;
            var metAt160 = false;

            for (var bytes = 64; bytes <= 2048; bytes += 64)
            {
                var cut = CutsFrom(first, bytes);
                cuts.AddRange(cut);
                metAt160 |= cut.Contains(ReadAsNull(160));
            }

            if (CutsFrom(first, bytes: 0).Count == 0 && metAt160)
            {
                break;
            }
        }

        cuts.Should().Contain(ReadAsNull(160), "the stack cuts the walk at 160's load from some of the callers")
            .And.NotContain(ReadAsNull(170)).And.NotContain(ReadAsNull(171));
        uncut.Should().BePositive("the walk has room for the whole nest from some of the callers");

        // What the walk reported it had no room for, validated from a caller placed by half frames above the first frame the
        // probe fails at, the even ones half a frame lower, and lowered a further number of bytes.
        List<string> CutsFrom(int halves, int bytes) => Stacks.Run(Stacks.Large, () =>
        {
            using var document = new PdfReader().Open(file);
            new PdfValidator().Validate(document);
            NearTheProbe(halves / 2, () => Lowered(bytes, () => halves % 2 == 0
                ? HalfAFrameBelow(() => new PdfValidator().Validate(document))
                : new PdfValidator().Validate(document)));
            return WalkCuts(document).ConvertAll(diagnostic => diagnostic.Message);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_object_of_a_stream_the_chain_does_not_place_reads_as_null_whatever_a_rebuild_finds(bool rebuiltFirst)
    {
        // Stream 7 takes its parameters from 100, which the chain places in object stream 9; the chain holds 9 free, though
        // the file writes it, holding 100 as 5 0 R, which 7 holds. The row of stream 30 leads nowhere: reading it rebuilds the
        // index, which finds 9, and the reader then serves 100 from it. The walk judges the chain's index (#128): 9 is no
        // stream there, so 100 is a need of a stream that has no place, and reads as null, before a rebuild or after.
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, FlateObjectStream(file, 7, [(5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")], "/DecodeParms 100 0 R"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [100] = (2, 9, 0),
            [30] = (1, 1, 0),
            [31] = (2, 30, 0),
        };
        FlateObjectStream(file, 9, [(100, "5 0 R")], string.Empty);
        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);

        if (rebuiltFirst)
        {
            document.GetObject(new PdfObjectId(30));
        }

        new PdfValidator().Validate(document).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        document.WasRepaired.Should().BeTrue();
        document.GetObject(new PdfObjectId(100)).Should().BeOfType<PdfReference>("the rebuilt index places 100 in 9, which the reader decodes");
    }

    [Theory(Timeout = 60_000)]
    [InlineData("<< /Type /ObjStm /N 1 /First 6 >>")]
    [InlineData("<< /N 1 /First 6 >>")]
    [InlineData("42")]
    public async Task An_object_of_a_stream_the_chain_places_as_no_stream_reads_as_null_and_the_stream_is_broken(string nine)
    {
        // Stream 7 takes its parameters from 100, which the index places in object stream 9; 7 holds 5. 9 is a regular object
        // written with no stream: a dictionary, of /Type /ObjStm or not, or an integer. The reader decodes nothing of it, and
        // serves 100 as nothing: 9 does not decode alike, 100 is a need of 7, read as null, and 7 needs nothing that leads
        // back to it. The validation ends, its walk taking 9 for a stream that does not decode alike rather than one that
        // waits, and 9 is the broken rule's.
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [7] = ConvergenceShapes.FlateObjectStream("/DecodeParms 100 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")),
            [9] = (nine, null),
        };
        var file = ConvergenceShapes.StreamsAndMembers(objects, new() { [5] = (7, 0), [6] = (7, 1), [100] = (9, 0) });

        var report = await Task.Run(() => Validate(file), TestContext.Current.CancellationToken);

        report.Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        Single(report, PdfValidationRuleIds.XRefObjectStreamBroken).Message.Should().Be("Object 9, where the index places 1 object, is not a stream.");
    }

    [Fact]
    public void An_object_a_stream_decoding_alike_holds_is_read_from_it_though_the_file_writes_its_number_elsewhere()
    {
        // Stream 7 takes its parameters from 100, which stream 9 holds, << /Predictor 1 >>, 9 decoding alike in every read
        // order, needing nothing (#312). The file also
        // writes an object 100 near its start, << /Predictor 5 0 R >>, which no row places. The reader serves 100 from 9, and
        // decoding 7 needs nothing of it: the walk reads 100 as the reader serves it, not where an object of its number lies.
        var file = new HandWrittenFile(version: "1.5");
        file.Object(100, "<< /Predictor 5 0 R >>");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, FlateObjectStream(file, 7, [(5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>")], "/DecodeParms 100 0 R"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [9] = (1, FlateObjectStream(file, 9, [(100, "<< /Predictor 1 >>")], string.Empty), 0),
            [100] = (2, 9, 0),
        };
        file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");

        Validate(file.Bytes).Contains(PdfValidationRuleId.XRefObjectStreamCircular).Should().BeFalse();
        ReaderNeeds(file.Bytes).Should().BeNull();
    }

    [Theory]
    [InlineData("100 0 R", "Object stream 7 needs object 100, which object stream 9 holds, to be read: its /DecodeParms names it, and reading object stream 9 needs object stream 7 in turn.")]
    [InlineData("9 0 R", "Object stream 7 needs object 5, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.")]
    public void A_stream_of_another_type_whose_length_leads_back_makes_the_stream_whose_decoding_parses_it_circular_and_is_broken_itself(string parameters, string message)
    {
        // Stream 7 takes its parameters from 100, which 9 holds, or from 9 itself; 9 is of /Type /XObject and takes its
        // /Length from 5, which 7 holds. Decoding 7 parses 9, which needs 5, and the reader reports that 7 needs 5. The walk
        // dropped what 9's /Length needs, 9 not being an object stream (#274): a parameter naming 9 found the loop, one naming
        // 100 did not. What 9's /Length needs links it to 7, though it does not judge 9, whose objects are lost to its type.
        var file = new StreamSeven("/Filter /FlateDecode /DecodeParms " + parameters)
        {
            InNine = new() { [100] = "<< /Predictor 1 >>" },
            NineType = "/XObject",
            NineLength = "5 0 R",
        }.Build();

        var report = Validate(file);

        Single(report, PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(message);
        Single(report, PdfValidationRuleIds.XRefObjectStreamBroken).Location.Object.Should().Be(new PdfObjectId(9));
        ReaderNeeds(file).Should().Be(5);
    }

    [Fact]
    public void Object_streams_whose_decoding_goes_through_the_length_of_a_stream_of_another_type_are_circular_and_it_is_broken()
    {
        // Stream 7 holds 5, a PNG predictor of 11 columns, and takes its parameters from 100, which 9 holds; 9 is of /Type
        // /XObject and takes its /Length from 200, which 11 holds; 11 takes its parameters from 5. 11's data reads 200 as 56
        // through the predictor and as 4 without one: read first, 200 is 56; once 6 is read, 4, 11 having been decoded while
        // 7 was. The walk dropped what 9's /Length needs, and found none of the three circular.
        var file = new HandWrittenFile(version: "1.5");
        var data = Deflate("\0" + "200 0 4 56 ");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, FlateObjectStream(file, 7, [(5, "<< /Predictor 10 /Columns 11 >>"), (6, "<< /Title (six) >>")], "/DecodeParms 100 0 R"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [9] = (1, file.Object(9, "<< /Type /XObject /N 1 /First 6 /Length 200 0 R >>\nstream\n100 0 << /Predictor 1 >>\nendstream"), 0),
            [100] = (2, 9, 0),
            [11] = (1, file.Object(11, $"<< /Type /ObjStm /N 1 /First 7 /Filter /FlateDecode /DecodeParms 5 0 R /Length {data.Length} >>\nstream\n{data}\nendstream"), 0),
            [200] = (2, 11, 0),
        };
        file.CrossReferenceStream(201, 202, rows, "/Root 1 0 R");

        var report = Validate(file.Bytes);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular).Select(finding => finding.Message).Should().Equal(
            "Object stream 7 needs object 100, which object stream 9 holds, to be read: its /DecodeParms names it, and reading object stream 9 needs object stream 7 in turn.",
            "Object stream 11 needs object 5, which object stream 7 holds, to be read: its /DecodeParms names it, and reading object stream 7 needs object stream 11 in turn.");
        Single(report, PdfValidationRuleIds.XRefObjectStreamBroken).Location.Object.Should().Be(new PdfObjectId(9));

        using (var fresh = new PdfReader().Open(file.Bytes))
        {
            fresh.GetObject(new PdfObjectId(200)).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(56);
        }

        using var afterSix = new PdfReader().Open(file.Bytes);
        afterSix.GetObject(new PdfObjectId(6));
        afterSix.GetObject(new PdfObjectId(200)).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(4, "the reader keeps what it decoded 11 to while 7 was in flight");
    }

    [Theory]
    [InlineData(61, true)]
    [InlineData(62, false)]
    public void A_run_of_objects_a_stream_holds_is_not_taken_where_the_reader_reads_them_as_null(int streams, bool circular)
    {
        // Stream 7's /N names the first of a chain of streams, each taking its /Length from the next, the last from 180,
        // written in the file, which names 170, which 9 holds and which names 5. Stream 3, which the walk takes first, reads
        // 180 as its parameters, through a chain the walk keeps whole from 180 to 170, 9 decoding alike. Past 61
        // streams, 170 is read at the 64th level, where its stream would be loaded at the 65th: it reads as null, as the
        // reader reads it, though the chain kept from 180 passes it.
        var file = new StreamSeven(string.Empty)
        {
            Five = "2",
            Data = SevenData.Plain,
            Count = "100 0 R",
            Written = Merged(StreamChain(100, streams, "180 0 R"), new() { [180] = "170 0 R" }),
            InNine = new() { [170] = "5 0 R", [171] = "/ObjStm" },
            ThreeEntries = "/Type 171 0 R /Filter /FlateDecode /DecodeParms 180 0 R",
        }.Build();

        Validate(file).Findings.Where(finding => finding.RuleId == PdfValidationRuleId.XRefObjectStreamCircular).Select(finding => finding.Message)
            .Should().Equal(circular ? [HoldsFive("/N")] : []);
        ReaderNeeds(file).Should().Be(circular ? 5 : null);
    }

    [Theory]
    [InlineData("a longer chain", 60, 8192)]
    [InlineData("a longer chain", 61, 8192)]
    [InlineData("a longer chain", 62, 8192)]
    [InlineData("a longer chain", 62, ConvergenceShapes.SmallestCache)]
    [InlineData("a longer chain", 62, 8)]
    [InlineData("a longer chain", 62, 1)]
    [InlineData("a longer chain", 63, 8192)]
    [InlineData("a stream's /Length", 61, 8192)]
    [InlineData("a stream's /Length", 62, 8192)]
    [InlineData("a stream's /Length", 62, ConvergenceShapes.SmallestCache)]
    [InlineData("a stream's /Length", 63, 8192)]
    public void A_chain_that_ends_inside_a_run_the_walk_kept_reaches_only_as_deep_as_the_objects_it_loads_whatever_the_cache(string keptFrom, int ladder, int capacity)
    {
        // Stream 16 takes its predictor from 40, which 14 holds, 41 0 R; 16 holds 41. 14's decoding loads 32 objects of the
        // chain its predictor heads, the walk having kept a run that goes on past them to 1003, held by the first of a ladder
        // of holders: the run of 1001 to 1003, which 14's chain meets with two loads left, or the run of the chain's 32 and
        // 1003, which another stream's /Length, loading one object more than a value, kept from the chain's first. 14 reaches
        // the 2nd load, decodes alike wherever 16 meets 40, and 40 leads 16 to 41, as the reader finds. With 62 holders, the
        // ladder's decoding reaches 64 levels deeper: the run taken whole gave 14 that reach, and 16 read 40 as a need of 14,
        // unless a cache too small to keep the run let it go. A run longer than what a chain loads is not taken: the chain
        // reaches no deeper than what it loads (#312). Caches of 8 and 1 objects, which a caller may ask for, run the
        // smallest cache again: the reader keeps 64 objects at least.
        var file = keptFrom == "a longer chain" ? ConvergenceShapes.RunPastTheLoadsLeft(ladder) : ConvergenceShapes.LengthRunPastTheLoadsLeft(ladder);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = capacity }).Open(file);

        Single(new PdfValidator().Validate(document), PdfValidationRuleIds.XRefObjectStreamCircular).Message.Should().Be(
            "Object stream 16 needs object 41, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");

        using var reading = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = capacity }).Open(file);
        reading.GetObject(new PdfObjectId(41));
        reading.Diagnostics.Should().Contain(diagnostic =>
            diagnostic.Code == PdfDiagnosticCode.StreamSelfReference && diagnostic.Message.StartsWith("Object stream 16 needs object 41,", StringComparison.Ordinal));
    }

    [Fact]
    public void Object_streams_whose_chains_end_inside_a_run_the_walk_kept_cost_each_no_more_than_their_own_walk()
    {
        // Object streams each take their /Length, and their predictor, from 1001, the first of 40 objects written in the file,
        // each naming the next. A /Length loads 33 of them, one more than a value's chain: the walk keeps the run of 33 from
        // 1001, and each stream's predictor meets it with a load too few. Working out again the 32 that chain loads read
        // again, for each stream, the 31 objects the run passes over, which the walk does not keep: 5.2 KB a stream. Going
        // on an object at a time from 1001, the first stream's predictor reads them again, and keeps the run of 31 from
        // 1002, which fits the loads its chain has left there exactly; every stream after it takes that run whole and reads
        // nothing again: 2.5 KB a stream, its own walk and the reader's read of its dictionary, the first 17 as the 1,500th.
        // Refused where it fits exactly, the run would be gone round an object at a time as well, each object read again and
        // a run built from it, over the first 32 streams or so: 4.6 KB a stream for the first 17 (#312).
        const int One = 1;
        const int First = 17;
        const int Few = 500;
        const int Many = 1500;
        var one = StreamsSharingALengthChain(One);
        var first = StreamsSharingALengthChain(First);
        var few = StreamsSharingALengthChain(Few);
        var many = StreamsSharingALengthChain(Many);

        var oneAllocated = Allocations.Least(() => new PdfReader().Open(one), document => ObjectStreamDependencies.Run(document), out var oneDocument, out var oneResult);
        var firstAllocated = Allocations.Least(() => new PdfReader().Open(first), document => ObjectStreamDependencies.Run(document), out var firstDocument, out var firstResult);
        var fewAllocated = Allocations.Least(() => new PdfReader().Open(few), document => ObjectStreamDependencies.Run(document), out var fewDocument, out var fewResult);
        var manyAllocated = Allocations.Least(() => new PdfReader().Open(many), document => ObjectStreamDependencies.Run(document), out var manyDocument, out var manyResult);

        using (oneDocument)
        using (firstDocument)
        using (fewDocument)
        using (manyDocument)
        {
            oneResult.CircularStreams.Should().BeEmpty();
            firstResult.CircularStreams.Should().BeEmpty();
            fewResult.CircularStreams.Should().BeEmpty();
            manyResult.CircularStreams.Should().BeEmpty();
            ((firstAllocated - oneAllocated) / (First - One)).Should().BeLessThan(3584, "the first streams that share the chain cost no more than their own walk either");
            ((manyAllocated - fewAllocated) / (Many - Few)).Should().BeLessThan(3584, "what one more stream costs is its own walk");
        }

        // Gives a file of `streams` object streams, numbered from 10,000, each holding one dictionary.
        static byte[] StreamsSharingALengthChain(int streams)
        {
            var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>();
            var members = new Dictionary<int, (int Stream, int Index)>();

            for (var link = 1001; link <= 1040; link++)
            {
                objects[link] = (link < 1040 ? string.Create(CultureInfo.InvariantCulture, $"{link + 1} 0 R") : "7", null);
            }

            for (var stream = 10_000; stream < 10_000 + (2 * streams); stream += 2)
            {
                var (data, first) = ConvergenceShapes.ObjectStreamData((stream + 1, "<< >>"));
                objects[stream] = (
                    string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {first} /Length 1001 0 R /Filter /FlateDecode /DecodeParms << /Predictor 1001 0 R >>"),
                    HostileInputTests.Compress(Encoding.Latin1.GetBytes(data)));
                members[stream + 1] = (stream, 0);
            }

            return ConvergenceShapes.StreamsAndMembers(objects, members);
        }
    }

    [Theory]
    [InlineData(8192)]
    [InlineData(ConvergenceShapes.SmallestCache)]
    public void A_chain_meeting_a_run_whose_holder_s_decoding_reaches_exactly_the_reader_s_deepest_load_takes_it_whole_whatever_the_cache(int capacity)
    {
        // Object stream 10 takes its predictor from 5000, written in the file, which names 3001, the first of 30 objects
        // object stream 2002 holds, each naming the next, the last naming 3100, an integer written in the file. 2002 heads a
        // ladder of 61 or 62 object streams, each taking its predictor from an object the next holds. 10's chain loads 3001
        // at the second level, and meets the run of 3002 to 3030 the walk keeps: with 62 holders, the decoding of 2002 from
        // there reaches the reader's 64th load, its deepest, and the run is taken whole, as each of its objects would be
        // followed. Gone round an object at a time, each object the run passes over would be read again, and a run built
        // from it: about 30 KB more for the one stream, where the 62nd holder costs its own walk, about 6 KB (#312).
        var options = new PdfReaderOptions { ObjectCacheCapacity = capacity };
        var shorter = ChainThroughALadder(61);
        var longer = ChainThroughALadder(62);

        var shorterAllocated = Allocations.Least(() => new PdfReader(options).Open(shorter), document => ObjectStreamDependencies.Run(document), out var shorterDocument, out var shorterResult);
        var longerAllocated = Allocations.Least(() => new PdfReader(options).Open(longer), document => ObjectStreamDependencies.Run(document), out var longerDocument, out var longerResult);

        using (shorterDocument)
        using (longerDocument)
        {
            shorterResult.CircularStreams.Should().BeEmpty();
            longerResult.CircularStreams.Should().BeEmpty();
            (longerAllocated - shorterAllocated).Should().BeLessThan(16 * 1024, "a run whose holder reaches the reader's deepest load from where it is met is taken whole ({0} B for the 62nd holder)", longerAllocated - shorterAllocated);
        }

        // Gives the file of object stream 10, and a ladder of `ladder` holders whose first holds the chain from 3001.
        static byte[] ChainThroughALadder(int ladder)
        {
            var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
            {
                [10] = ConvergenceShapes.FlateObjectStream("/DecodeParms << /Predictor 5000 0 R >>", (11, "<< >>")),
                [3100] = ("1", null),
                [5000] = ("3001 0 R", null),
            };
            var members = new Dictionary<int, (int Stream, int Index)> { [11] = (10, 0) };
            var chain = new (int Number, string Body)[30];

            for (var link = 0; link < chain.Length; link++)
            {
                chain[link] = (3001 + link, string.Create(CultureInfo.InvariantCulture, $"{(link + 1 < chain.Length ? 3002 + link : 3100)} 0 R"));
            }

            ConvergenceShapes.Ladder(objects, members, ladder, chain);
            return ConvergenceShapes.StreamsAndMembers(objects, members);
        }
    }

    [Fact]
    public void A_run_through_objects_of_two_holders_reaches_as_deep_as_the_deeper_holder_s_decoding_wherever_it_lies_in_the_run()
    {
        // Object stream 10 takes its predictor from 5000, written in the file, which names 3001, which object stream 2002
        // holds; 3001 names 4001, which object stream 4000 holds, and 4001 names 11, which 10 holds itself. 2002 heads a
        // ladder of 63 holders, each taking its predictor from an object the next holds, so that its decoding reaches 64
        // levels deeper. 4000 needs nothing, and reaches two. Object stream 8, walked before 10, reads 3002 and
        // 4002, which 2002 and 4000 hold, so that both are known when 10's chain meets them. From the second level, where
        // 10's chain loads 3001, 2002's decoding runs past the reader's deepest load, which cuts it: 3001 is a need of 10,
        // read as null, and the chain ends there. The run through 3001 and 4001 reaches as deep as 2002's decoding, though
        // 4000's comes after it, and is not taken: 10 needs 2002, not itself.
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>
        {
            [8] = ConvergenceShapes.FlateObjectStream("/DecodeParms << /Predictor 12 /Colors 3002 0 R /BitsPerComponent 4002 0 R >>", (9, "<< >>")),
            [10] = ConvergenceShapes.FlateObjectStream("/DecodeParms << /Predictor 5000 0 R >>", (11, "<< >>")),
            [4000] = ConvergenceShapes.FlateObjectStream(string.Empty, (4001, "11 0 R"), (4002, "1")),
            [5000] = ("3001 0 R", null),
        };
        var members = new Dictionary<int, (int Stream, int Index)> { [9] = (8, 0), [11] = (10, 0), [4001] = (4000, 0), [4002] = (4000, 1) };
        ConvergenceShapes.Ladder(objects, members, 63, (3001, "4001 0 R"), (3002, "1"));

        using var document = new PdfReader().Open(ConvergenceShapes.StreamsAndMembers(objects, members));
        ObjectStreamDependencies.Run(document).CircularStreams.Should().BeEmpty();
    }

    [Theory]
    [InlineData("nothing", 30, false)]
    [InlineData("the broken stream", 30, false)]
    [InlineData("a validation", 30, false)]
    [InlineData("nothing", 3, false)]
    [InlineData("nothing", 30, true)]
    [InlineData("the broken stream", 30, true)]
    public void Object_streams_are_judged_where_the_chain_places_them_whatever_was_read_before(string before, int broken, bool throughObject)
    {
        // An object stream is not where its entry says: reading it rebuilds the index, which cannot find 7, whose header the
        // scan does not find (ChainFiles.HiddenHeader), and places 8 in object stream 20. The rebuild runs before the walk — the caller reads the broken
        // stream, or a validation settles the index — or during it, as the walk reads the broken stream. The walk reads each
        // stream, and each object written directly in the file its keys lead through, where the chain's row places it, the
        // chain's index read again for each lookup (#128): 7 and 8 are circular, at the positions their rows give, whatever
        // was read before the walk. Once, a rebuild before the walk, or during it from a broken stream the walk read first,
        // 3, lost both; and with the broken stream read first, so did an object 7's key leads through, which the rebuild
        // cannot find either.
        var file = RebuiltAfterTwoObjectStreams(broken, throughObject);
        using var document = new PdfReader().Open(file);

        if (before == "the broken stream")
        {
            document.GetObject(new PdfObjectId(broken)).Should().Be(PdfNull.Instance);
        }
        else if (before == "a validation")
        {
            new PdfValidator().Validate(document);
        }

        var dependencies = ObjectStreamDependencies.Run(document);

        document.WasRepaired.Should().BeTrue("the caller, the validation's settling or the walk's own read of the broken stream rebuilt the index");
        dependencies.CircularStreams.Should().BeEquivalentTo([7, 8]);
        dependencies.Circular.Select(finding => finding.Location.Object).Should().Equal(new PdfObjectId(7), new PdfObjectId(8));
        dependencies.Circular.Select(finding => finding.Location.Position)
            .Should().Equal(
                PdfTemplate.OffsetOf(file, ChainFiles.HiddenHeader(7)) + ChainFiles.HiddenHeaderLead,
                PdfTemplate.OffsetOf(file, ChainFiles.HiddenHeader(8)) + ChainFiles.HiddenHeaderLead);
        dependencies.Circular.Select(finding => finding.Message).Should().Equal(
            "Object stream 7 needs object 5, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.",
            "Object stream 8 needs object 15, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
    }

    [Fact]
    public void An_object_stream_a_few_bytes_off_its_row_is_judged_as_the_chain_wrote_it_once_a_rebuild_redefines_it()
    {
        // Object stream 7, which needs object 5 it holds, starts three bytes before where its row says; a later definition of
        // 7 is a string. Reading the broken stream 30 rebuilds the index, which serves the string: the walk reads the
        // stream near where the chain's row places it, as a load finds an object a few bytes off (#128).
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [7] = (1, FlateObjectStream(file, 7, [(5, "<< /Predictor 1 >>")], "/DecodeParms 5 0 R") + 3, 0),
            [5] = (2, 7, 0),
            [30] = (1, 9, 0),
            [31] = (2, 30, 0),
        };
        rows[6] = (1, file.Padding(6), 0);
        file.Object(7, "(later)");
        file.CrossReferenceStream(32, 33, rows, "/Root 1 0 R");
        using var document = new PdfReader().Open(file.Bytes);
        document.GetObject(new PdfObjectId(30)).Should().Be(PdfNull.Instance);
        document.WasRepaired.Should().BeTrue();

        var dependencies = ObjectStreamDependencies.Run(document);

        dependencies.Circular.Select(finding => finding.Message).Should().Equal(
            "Object stream 7 needs object 5, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is.");
    }

    [Theory]
    [InlineData("/Type /Catalog /Names [/Ok /A#00]", "Object 1 holds the name /A#00, under /Names[1], and a name cannot contain a null character.")]
    [InlineData("/Type /Catalog /X << /Y 1 >> /Z [1 2] /Names [/A#00]", "Object 1 holds the name /A#00, under /Names[0], and a name cannot contain a null character.")]
    [InlineData("/Type /Catalog /AP << /D << /Of#00f 1 >> >>", "Object 1 holds the name /Of#00f, as a key under /AP/D, and a name cannot contain a null character.")]
    [InlineData("/Type /Catalog /AP << /D#0A#1B << /Of#00f#9B 1 >> >>", "Object 1 holds the name /Of#00f#9B, as a key under /AP/D#0A#1B, and a name cannot contain a null character.")]
    [InlineData("/Type /Catalog /A << /B << /C << /D << /E << /F << /G << /H << /I << /J#00 1 >> >> >> >> >> >> >> >> >>", "Object 1 holds the name /J#00, as a key under /A/B/C/D (1 step) /F/G/H/I, and a name cannot contain a null character.")]
    public void A_name_with_a_null_character_is_located_inside_its_object(string catalog, string message)
    {
        Single(Validate(PdfTemplate.SoundWith("/Type /Catalog", catalog)), PdfValidationRuleIds.ObjectNameNullCharacter).Message
            .Should().Be(message);
    }

    [Fact]
    public void A_name_with_a_null_character_under_a_prev_written_deeper_in_the_trailer_is_located_there()
    {
        // P1-04: only the trailer's own /Prev and /XRefStm name sections; one written in its /Info is a value as any other.
        var finding = Single(
            Validate(PdfTemplate.SoundWith("<< /Size 4 /Root 1 0 R >>", "<< /Size 4 /Root 1 0 R /Info << /Prev /A#00B >> >>")),
            PdfValidationRuleIds.ObjectNameNullCharacter);

        finding.Message.Should().Be("The trailer holds the name /A#00B, under /Info/Prev, and a name cannot contain a null character.");
    }

    [Theory]
    [InlineData("/O#0At#1B 9 0 R", "Object 1 refers to object 9 0 under /O#0At#1B, which the file lacks: the reference reads as null.")]
    [InlineData("/A << /B << /C << /D << /E << /F << /G << /H << /I << /J 9 0 R >> >> >> >> >> >> >> >> >>", "Object 1 refers to object 9 0 under /A/B/C/D (2 steps) /G/H/I/J, which the file lacks: the reference reads as null.")]
    public void A_path_to_a_missing_object_quotes_its_keys_escaped_and_keeps_its_ends(string entry, string message)
    {
        Single(Validate(PdfTemplate.SoundWith("/Type /Catalog", "/Type /Catalog " + entry)), PdfValidationRuleIds.ObjectReferenceMissing)
            .Message.Should().Be(message);
    }

    [Theory]
    [MemberData(nameof(RebuiltTrailers.Shapes), MemberType = typeof(RebuiltTrailers))]
    public void A_reference_in_a_trailer_only_a_rebuild_finds_is_located_at_the_newest_trailer_it_merged(string shape)
    {
        var (file, trailer) = RebuiltTrailers.Build(shape, "/Info 9 0 R");

        var finding = Single(Validate(file), PdfValidationRuleIds.ObjectReferenceMissing);

        finding.Location.Position.Should().Be(trailer);
        finding.Message.Should().Be("The trailer refers to object 9 0 under /Info, which the file lacks: the reference reads as null.");
    }

    [Fact]
    public void A_name_set_on_a_trailer_the_reader_merged_none_of_is_located_at_the_document()
    {
        // The file has no trailer: the rebuild recovers /Root alone, which nothing locates at the trailer. A value a caller
        // sets on the trailer has no trailer in the file to point at.
        var file = PdfTemplate.SoundWith("trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n{xref:1}\n", string.Empty);
        using var document = new PdfReader().Open(file);
        document.Reader.TrailerLocation.Should().Be(-1);
        document.Trailer.SetEntry(PdfName.Get("Kind"), PdfName.Get("B\0"));

        var finding = Single(new PdfValidator().Validate(document), PdfValidationRuleIds.ObjectNameNullCharacter);

        finding.Message.Should().StartWith("The trailer holds the name /B#00");
        finding.Location.IsDocument.Should().BeTrue();
    }

    [Fact]
    public void A_name_with_a_null_character_in_the_trailer_is_found_past_the_keys_naming_sections()
    {
        // The update's trailer gives /Prev and /XRefStm, the keys that name sections, before /Kind: the search passes
        // over them as the walk does, so the name it reports is the one under /Kind, not the one under /XRefStm.
        var file = PdfTemplate.Build(PdfTemplate.Sound + """
            4 0 obj
            (an update)
            endobj
            xref
            4 1
            {row:4}
            trailer
            << /Size 5 /Root 1 0 R /Prev {xref:1} /XRefStm /A#00 /Kind /B#00 >>
            startxref
            {xref:2}
            %%EOF

            """);

        var finding = Single(Validate(file), PdfValidationRuleIds.ObjectNameNullCharacter);

        finding.Location.Position.Should().Be(PdfTemplate.OffsetOf(file, "trailer", occurrence: 2));
        finding.Message.Should().Be("The trailer holds the name /B#00, under /Kind, and a name cannot contain a null character.");
    }

    [Fact]
    public void A_name_with_a_null_character_is_found_in_a_stream_s_dictionary_and_as_an_object_s_whole_value()
    {
        var template = PdfTemplate.Sound
            .Replace("/Resources << >>", "/Resources << >> /Contents 4 0 R /Thumb 5 0 R", StringComparison.Ordinal)
            .Replace("xref\n0 4\n", "4 0 obj\n<< /Length 0 /Fil#00ter /None >>\nstream\n\nendstream\nendobj\n5 0 obj\n/Na#00me\nendobj\nxref\n0 6\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n{row:5}\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 6", StringComparison.Ordinal);

        Validate(PdfTemplate.Build(template)).Findings
            .Where(finding => finding.RuleId == PdfValidationRuleId.ObjectNameNullCharacter)
            .Select(finding => finding.Message).Should().Equal(
                "Object 4 holds the name /Fil#00ter, as a key of its dictionary, and a name cannot contain a null character.",
                "Object 5 holds the name /Na#00me, as its value, and a name cannot contain a null character.");
    }

    [Fact]
    public void A_reference_to_nothing_in_a_stream_s_dictionary_is_located_in_it()
    {
        var template = PdfTemplate.Sound
            .Replace("/Resources << >>", "/Resources << >> /Contents 4 0 R", StringComparison.Ordinal)
            .Replace("xref\n0 4\n", "4 0 obj\n<< /Length 0 /DecodeParms 9 0 R >>\nstream\n\nendstream\nendobj\nxref\n0 5\n", StringComparison.Ordinal)
            .Replace("{row:3}\n", "{row:3}\n{row:4}\n", StringComparison.Ordinal)
            .Replace("/Size 4", "/Size 5", StringComparison.Ordinal);

        Single(Validate(PdfTemplate.Build(template)), PdfValidationRuleIds.ObjectReferenceMissing).Message.Should().Be(
            "Object 4 refers to object 9 0 under /DecodeParms, which the file lacks: the reference reads as null.");
    }

    /// <summary>Object stream 7, uncompressed, holding object 5, /ObjStm, and 6; object 4 is <paramref name="four"/>, written in the file.</summary>
    private static byte[] ObjectStreamWith(string four) =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(4, four)
            .WithObject(5, "/ObjStm")
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: false);

    /// <summary>Gives <paramref name="text"/> compressed with Flate, as text written in a file is.</summary>
    private static string Deflate(string text)
    {
        using var compressed = new MemoryStream();

        using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal))
        {
            zlib.Write(Encoding.Latin1.GetBytes(text));
        }

        return Encoding.Latin1.GetString(compressed.ToArray());
    }

    /// <summary>
    /// Writes object stream <paramref name="number"/> into <paramref name="file"/>, holding <paramref name="members"/>
    /// Flate-compressed, its dictionary holding <paramref name="entries"/> besides its own, and gives where its header starts.
    /// </summary>
    private static long FlateObjectStream(HandWrittenFile file, int number, (int Number, string Body)[] members, string entries)
    {
        var header = new StringBuilder();
        var contents = new StringBuilder();

        foreach (var (member, body) in members)
        {
            header.Append(CultureInfo.InvariantCulture, $"{member} {contents.Length} ");
            contents.Append(body).Append(' ');
        }

        var data = Deflate(header.ToString() + contents);
        return file.Object(
            number,
            string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /ObjStm /N {members.Length} /First {header.Length} /Filter /FlateDecode {entries} /Length {data.Length} >>\nstream\n{data}\nendstream"));
    }

    /// <summary>
    /// Gives the object the reader says object stream 7 needs, which it holds, as a document of its own first reads object 6;
    /// null when it says none.
    /// </summary>
    private static int? ReaderNeeds(byte[] file, PdfReaderOptions? options = null)
    {
        const string Needs = "Object stream 7 needs object ";
        using var document = new PdfReader(options).Open(file);
        document.GetObject(new PdfObjectId(6));

        foreach (var diagnostic in document.Diagnostics)
        {
            if (diagnostic.Code == PdfDiagnosticCode.StreamSelfReference && diagnostic.Message.StartsWith(Needs, StringComparison.Ordinal))
            {
                var end = diagnostic.Message.IndexOf(',', Needs.Length);
                return int.Parse(diagnostic.Message.AsSpan(Needs.Length, end - Needs.Length), CultureInfo.InvariantCulture);
            }
        }

        return null;
    }

    /// <summary>Objects 5 and 6 in object stream 7, whose dictionary gets <paramref name="entries"/>; object 5 is <paramref name="parameter"/>.</summary>
    private static byte[] ObjectStream(string entries, string parameter, bool compress = true) =>
        new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, parameter)
            .WithObject(6, "<< /Title (six) >>")
            .BuildWithXRefStream(rootNumber: 1, compressedObjects: [5, 6], compressObjectStream: compress, objectStreamEntries: entries);

    /// <summary>
    /// Object 5 in object stream 10 and object 6 in object stream 11, both Flate-compressed, their dictionaries given
    /// <paramref name="first"/> and <paramref name="second"/>; the index is a cross-reference stream, object 12, and
    /// places object 7, when <paramref name="elsewhere"/> says so, in an object stream 20 the file lacks.
    /// </summary>
    private static byte[] TwoObjectStreams(string first, string second, bool elsewhere = false)
    {
        using var file = new MemoryStream();
        var offsets = new Dictionary<int, long>();

        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));

        void WriteStream(int number, string entries, byte[] data)
        {
            offsets[number] = file.Position;
            Write($"{number} 0 obj\n<< {entries} /Length {data.Length} >>\nstream\n");
            file.Write(data);
            Write("\nendstream\nendobj\n");
        }

        static byte[] Compressed(string text)
        {
            using var compressed = new MemoryStream();

            using (var zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal))
            {
                zlib.Write(Encoding.Latin1.GetBytes(text));
            }

            return compressed.ToArray();
        }

        Write("%PDF-1.5\n");
        offsets[1] = file.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = file.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        WriteStream(10, $"/Type /ObjStm /N 1 /First 4 /Filter /FlateDecode {first}", Compressed("5 0 << /Predictor 1 >>"));
        WriteStream(11, $"/Type /ObjStm /N 1 /First 4 /Filter /FlateDecode {second}", Compressed("6 0 << /Predictor 1 >>"));

        var xref = file.Position;
        var rows = new List<byte>();

        for (var number = 0; number <= 12; number++)
        {
            var (type, field2, field3) = number switch
            {
                1 or 2 or 10 or 11 => (1, offsets[number], 0),
                5 => (2, 10L, 0),
                6 => (2, 11L, 0),
                7 when elsewhere => (2, 20L, 0),
                12 => (1, xref, 0),
                0 => (0, 0L, 65535),
                _ => (0, 0L, 0),
            };

            rows.AddRange([(byte)type, (byte)(field2 >> 24), (byte)(field2 >> 16), (byte)(field2 >> 8), (byte)field2, (byte)(field3 >> 8), (byte)field3]);
        }

        Write($"12 0 obj\n<< /Type /XRef /Size 13 /W [1 4 2] /Root 1 0 R /Length {rows.Count} >>\nstream\n");
        file.Write(rows.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        return file.ToArray();
    }

    /// <summary>
    /// Object streams 7 and 8, Flate-compressed, each needing the first object it holds, their headers written as
    /// <see cref="ChainFiles.HiddenHeader"/> writes them — which the reader reads where the index places them, and a rebuild
    /// does not find —;
    /// object stream 20, which no entry names and which lists object 8; and object stream <paramref name="broken"/>, whose
    /// entry leads nowhere, holding the object numbered after it. The index is a cross-reference stream, object 32.
    /// </summary>
    /// <param name="broken">The number of the object stream whose entry leads nowhere: 30, or 3, which a walk in the order
    /// of numbers reads first.</param>
    /// <param name="throughObject">Whether 7's <c>/DecodeParms</c> leads to object 5 through object 12, written directly in
    /// the file with a header a rebuild does not find either.</param>
    private static byte[] RebuiltAfterTwoObjectStreams(int broken = 30, bool throughObject = false)
    {
        using var file = new MemoryStream();
        var offsets = new Dictionary<int, long>();

        void Write(string text) => file.Write(Encoding.Latin1.GetBytes(text));

        void WriteObjectStream(int number, string header, string objects, string entries)
        {
            offsets[number] = file.Position + ChainFiles.HiddenHeaderLead;
            var data = Deflate(header + objects);
            Write($"{ChainFiles.HiddenHeader(number)}\n<< /Type /ObjStm /N 2 /First {header.Length} /Filter /FlateDecode {entries} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n");
        }

        Write("%PDF-1.5\n");
        offsets[1] = file.Position;
        Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        offsets[2] = file.Position;
        Write("2 0 obj\n<< /Type /Pages /Kids [] /Count 0 >>\nendobj\n");
        WriteObjectStream(7, "5 0 6 19 ", "<< /Predictor 1 >> << /Title (six) >>", throughObject ? "/DecodeParms 12 0 R" : "/DecodeParms 5 0 R");
        WriteObjectStream(8, "15 0 16 19 ", "<< /Predictor 1 >> << /Title (sixteen) >>", "/DecodeParms 15 0 R");
        Write("20 0 obj\n<< /Type /ObjStm /N 1 /First 4 /Length 9 >>\nstream\n8 0 << >>\nendstream\nendobj\n");
        offsets[12] = file.Position + ChainFiles.HiddenHeaderLead;
        Write(ChainFiles.HiddenHeader(12) + "\n[5 0 R]\nendobj\n");

        var xref = file.Position;
        var rows = new List<byte>();

        for (var number = 0; number <= 32; number++)
        {
            var (type, field2, field3) = number switch
            {
                1 or 2 or 7 or 8 or 12 => (1, offsets[number], 0),
                5 or 15 => (2, number == 5 ? 7L : 8L, 0),
                6 or 16 => (2, number == 6 ? 7L : 8L, 1),
                _ when number == broken => (1, 1L, 0),
                _ when number == broken + 1 => (2, broken, 0),
                32 => (1, xref, 0),
                0 => (0, 0L, 65535),
                _ => (0, 0L, 0),
            };

            rows.AddRange([(byte)type, (byte)(field2 >> 24), (byte)(field2 >> 16), (byte)(field2 >> 8), (byte)field2, (byte)(field3 >> 8), (byte)field3]);
        }

        Write($"32 0 obj\n<< /Type /XRef /Size 33 /W [1 4 2] /Root 1 0 R /Length {rows.Count} >>\nstream\n");
        file.Write(rows.ToArray());
        Write($"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        return file.ToArray();
    }

    /// <summary>
    /// Determines whether the reader, reading <paramref name="reads"/> first in a document of its own, reports that object
    /// stream 6 needs object 7, which it holds.
    /// </summary>
    private static bool ReaderMeetsTheLoopOfSix(byte[] file, PdfObjectId[] reads)
    {
        using var document = new PdfReader().Open(file);

        foreach (var id in reads)
        {
            document.GetObject(id);
        }

        return document.Diagnostics.Any(diagnostic =>
            diagnostic.Code == PdfDiagnosticCode.StreamSelfReference && diagnostic.Message.StartsWith("Object stream 6 needs object 7,", StringComparison.Ordinal));
    }

    /// <summary>
    /// Object stream 7 holds 5, <c>&lt;&lt; /Predictor 1 &gt;&gt;</c>, and 6, and takes its parameters from 50, which object
    /// stream 9 holds, <c>5 0 R</c>; the row of 30 leads nowhere, so that the validation rebuilds the index, and the file
    /// writes, past what the chain's rows place, <paramref name="redefined"/> again — or nothing. Object streams 3 and 4,
    /// walked first, meet the streams a nest goes through, so that the walk keeps their nests before it works out 9's
    /// standing.
    /// </summary>
    private static byte[] RedefinedByARebuild(string redefined)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            [5] = (2, 7, 0),
            [6] = (2, 7, 1),
            [50] = (2, 9, 0),
            [30] = (1, 1, 0),
            [31] = (2, 30, 0),
        };
        var later = new List<(int Number, string Body)>();
        var parameters = string.Empty;
        var fiftyOne = false;

        switch (redefined)
        {
            case "the stream holding it":
                later.Add((9, ObjectStreamBody(string.Empty, (50, "5 0 R"))));
                break;
            case "the object itself, written again in the file":
                later.Add((50, "5 0 R"));
                break;
            case "a parameter only the rebuilt index holds":
                parameters = "/DecodeParms 80 0 R";
                later.Add((80, "<< /Predictor 1 >>"));
                break;
            case "a parameter neither index holds":
                parameters = "/DecodeParms 80 0 R";
                break;
            case "a parameter only the rebuilt index holds, past the chain's /Size":
                // The chain's /Size is 401: its index holds no row for 900, free or in use.
                parameters = "/DecodeParms 900 0 R";
                later.Add((900, "<< /Predictor 1 >>"));
                break;
            case "a parameter neither index holds, past the chain's /Size":
                parameters = "/DecodeParms 900 0 R";
                break;
            case "the object itself, held at its index by a stream written after":
                // Written past 9, stream 8's copy is the one a rebuild keeps (#189).
                later.Add((8, ObjectStreamBody(string.Empty, (50, "5 0 R"))));
                break;
            case "the object itself, held at its index by a stream written after, its own known to decode alike":
                // Stream 3, walked first, takes its parameters from 51, which 9 holds as well, and which both indexes place
                // alike: 9's standing is known before 7 is walked.
                later.Add((8, ObjectStreamBody(string.Empty, (50, "5 0 R"))));
                rows[3] = (1, file.Object(3, ObjectStreamBody("/DecodeParms 51 0 R", (60, "<< >>"))), 0);
                rows[60] = (2, 3, 0);
                rows[51] = (2, 9, 1);
                fiftyOne = true;
                break;
            case "the object itself, at another index of its stream":
                rows[50] = (2, 9, 1);
                break;
            case "a parameter a stream holds, which the chain writes at the file's first byte":
                parameters = "/DecodeParms 80 0 R";
                rows[80] = (1, 0, 0);
                file.Object(8, ObjectStreamBody(string.Empty, (80, "<< /Predictor 1 >>")));
                break;
            case "a parameter written again in the file":
                parameters = "/DecodeParms 80 0 R";
                rows[80] = (1, file.Object(80, "<< /Predictor 1 >>"), 0);
                later.Add((80, "<< /Predictor 1 >>"));
                break;
            case "a run through an object written again in the file":
                parameters = "/DecodeParms 81 0 R";
                rows[80] = (1, file.Object(80, "<< /Predictor 1 >>"), 0);
                rows[81] = (1, file.Object(81, "82 0 R"), 0);
                rows[82] = (1, file.Object(82, "80 0 R"), 0);
                later.Add((82, "80 0 R"));
                break;
            case "a nest through a stream written again in the file":
                parameters = "/DecodeParms 300 0 R";
                rows[3] = (1, file.Object(3, ObjectStreamBody("/DecodeParms 300 0 R", (60, "<< >>"))), 0);
                rows[60] = (2, 3, 0);
                rows[300] = (1, file.Object(300, "<< /Length 301 0 R >>\nstream\nab\nendstream"), 0);
                rows[301] = (1, file.Object(301, "<< /Length 2 >>\nstream\nab\nendstream"), 0);
                later.Add((301, "<< /Length 2 >>\nstream\nab\nendstream"));
                break;
            case "a nest holding such a nest":
                parameters = "/DecodeParms 310 0 R";
                rows[3] = (1, file.Object(3, ObjectStreamBody("/DecodeParms 300 0 R", (60, "<< >>"))), 0);
                rows[60] = (2, 3, 0);
                rows[4] = (1, file.Object(4, ObjectStreamBody("/DecodeParms 310 0 R", (61, "<< >>"))), 0);
                rows[61] = (2, 4, 0);
                rows[310] = (1, file.Object(310, "<< /Length 300 0 R >>\nstream\nab\nendstream"), 0);
                rows[300] = (1, file.Object(300, "<< /Length 301 0 R >>\nstream\nab\nendstream"), 0);
                rows[301] = (1, file.Object(301, "<< /Length 2 >>\nstream\nab\nendstream"), 0);
                later.Add((301, "<< /Length 2 >>\nstream\nab\nendstream"));
                break;
            case "a nest whose parse takes such a run":
                parameters = "/DecodeParms 300 0 R";
                rows[3] = (1, file.Object(3, ObjectStreamBody("/DecodeParms 300 0 R", (60, "<< >>"))), 0);
                rows[60] = (2, 3, 0);
                rows[300] = (1, file.Object(300, "<< /Length 81 0 R >>\nstream\nab\nendstream"), 0);
                rows[81] = (1, file.Object(81, "82 0 R"), 0);
                rows[82] = (1, file.Object(82, "301 0 R"), 0);
                rows[301] = (1, file.Object(301, "<< /Length 2 >>\nstream\nab\nendstream"), 0);
                later.Add((82, "301 0 R"));
                break;
        }

        rows[7] = (1, file.Object(7, ObjectStreamBody("/DecodeParms 50 0 R", (5, "<< /Predictor 1 >>"), (6, "<< /Title (six) >>"))), 0);
        rows[9] = (1, file.Object(9, fiftyOne ? ObjectStreamBody(parameters, (50, "5 0 R"), (51, "<< /Predictor 1 >>")) : ObjectStreamBody(parameters, (50, "5 0 R"))), 0);

        foreach (var (number, body) in later)
        {
            file.Object(number, body);
        }

        file.CrossReferenceStream(400, 401, rows, "/Root 1 0 R");
        return file.Bytes;

        static string ObjectStreamBody(string entries, params (int Number, string Body)[] members)
        {
            var (data, first) = ConvergenceShapes.ObjectStreamData(members);
            var compressed = Encoding.Latin1.GetString(HostileInputTests.Compress(Encoding.Latin1.GetBytes(data)));
            return string.Create(
                CultureInfo.InvariantCulture,
                $"<< /Type /ObjStm /N {members.Length} /First {first} /Filter /FlateDecode {entries} /Length {compressed.Length} >>\nstream\n{compressed}\nendstream");
        }
    }

    /// <summary>
    /// Object stream 3, holding 4, takes its <c>/Length</c> from stream 100, which heads <paramref name="judged"/> streams by
    /// <c>/Length</c>, the last naming 6, which 5 holds; 5 takes its own from stream 1000, which heads
    /// <paramref name="holder"/> streams, the last naming 12, which 11 holds; 11 takes its parameters from stream 300, which
    /// heads <paramref name="parameters"/> streams.
    /// </summary>
    private static byte[] DeepStack(int judged, int holder, int parameters)
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>();
        Nest(100, judged, "6 0 R", string.Empty);
        Nest(1000, holder, "12 0 R", string.Empty);
        Nest(300, parameters, "0", "/Predictor 1 ");
        Holding(3, 4, "<< >>", "/Length 100 0 R");
        Holding(5, 6, "0", "/Length 1000 0 R");
        Holding(11, 12, "0", "/Length @L /DecodeParms 300 0 R");
        return ConvergenceShapes.StreamsAndMembers(objects, new() { [4] = (3, 0), [6] = (5, 0), [12] = (11, 0) });

        void Nest(int head, int count, string last, string entries)
        {
            for (var stream = 0; stream < count; stream++)
            {
                var length = stream + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{head + stream + 1} 0 R") : last;
                objects[head + stream] = ($"{(stream == 0 ? entries : string.Empty)}/Length {length}", []);
            }
        }

        void Holding(int number, int member, string body, string entries)
        {
            var (data, first) = ConvergenceShapes.ObjectStreamData((member, body));
            objects[number] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {first} /Filter /FlateDecode {entries}"), HostileInputTests.Compress(Encoding.Latin1.GetBytes(data)));
        }
    }

    /// <summary>
    /// Object stream 3, holding 4, takes its <c>/Length</c> from stream 100, which heads 40 streams by <c>/Length</c>, the
    /// last naming 8, which 7 holds, <c>200 0 R</c>; 200 heads 20 streams, the last naming 6, which 5 holds; 5 takes its
    /// <c>/Length</c> from 200.
    /// </summary>
    private static byte[] NestBehindAHolder()
    {
        var objects = new SortedDictionary<int, (string Entries, byte[]? Data)>();
        Nest(100, 40, "8 0 R");
        Nest(200, 20, "6 0 R");
        Holding(3, 4, "<< >>", "/Length 100 0 R");
        Holding(5, 6, "0", "/Length 200 0 R");
        Holding(7, 8, "200 0 R", "/Length @L");
        return ConvergenceShapes.StreamsAndMembers(objects, new() { [4] = (3, 0), [6] = (5, 0), [8] = (7, 0) });

        void Nest(int head, int count, string last)
        {
            for (var stream = 0; stream < count; stream++)
            {
                var length = stream + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{head + stream + 1} 0 R") : last;
                objects[head + stream] = ($"/Length {length}", []);
            }
        }

        void Holding(int number, int member, string body, string entries)
        {
            var (data, first) = ConvergenceShapes.ObjectStreamData((member, body));
            objects[number] = (string.Create(CultureInfo.InvariantCulture, $"/Type /ObjStm /N 1 /First {first} /Filter /FlateDecode {entries}"), HostileInputTests.Compress(Encoding.Latin1.GetBytes(data)));
        }
    }

    /// <summary>
    /// Gives <paramref name="file"/> with its <c>startxref</c> naming the header: the reader finds no chain there, and
    /// rebuilds the index, through which it, and the walks, read every object.
    /// </summary>
    private static byte[] StartxrefAtTheHeader(byte[] file)
    {
        var text = Encoding.Latin1.GetString(file);
        var startxref = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        return Encoding.Latin1.GetBytes(string.Concat(text.AsSpan(0, startxref), "0", text.AsSpan(text.IndexOf('\n', startxref))));
    }

    /// <summary>Gives where object <paramref name="number"/> of <paramref name="file"/> starts.</summary>
    private static long ObjectAt(byte[] file, int number) =>
        Encoding.Latin1.GetString(file).IndexOf(string.Create(CultureInfo.InvariantCulture, $"\n{number} 0 obj"), StringComparison.Ordinal) + 1;

    /// <summary>
    /// Gives the report of object <paramref name="number"/>, which the walks had no room on the stack to load; and, of the
    /// walk working out the standing of object stream <paramref name="unlike"/>, that it takes that stream as decoding
    /// unlike.
    /// </summary>
    private static string ReadAsNull(int number, int? unlike = null) =>
        string.Create(CultureInfo.InvariantCulture, $"Object {number} is reached through more nested objects than the thread's stack lets the validator follow: the validator reads it as null") +
        (unlike is { } stream ? string.Create(CultureInfo.InvariantCulture, $", and takes object stream {stream} for one that does not decode alike in every read order.") : ".") +
        " The thread's stack had no room for more; read the document from a thread with a larger stack.";

    /// <summary>Gives what <paramref name="document"/> reported of the loads the walks had no room on the stack to make.</summary>
    private static List<PdfDiagnostic> WalkCuts(PdfDocument document) =>
    [
        .. document.Diagnostics.Where(diagnostic =>
            diagnostic.Code == PdfDiagnosticCode.LimitNestedLoads && diagnostic.Message.Contains("lets the validator follow", StringComparison.Ordinal)),
    ];

    /// <summary>
    /// Runs <paramref name="work"/> from a caller <paramref name="frames"/> frames holding 1 KB above the first frame the
    /// thread's stack probe fails at, where the probe finds room for about that many such frames more than it keeps free; or,
    /// for a count of 0 or less, that many frames and one more below it, where it fails at once. Gives what
    /// <paramref name="work"/> gave.
    /// </summary>
    /// <remarks>
    /// The frames go down from the caller one at a time, each asking the probe, and <paramref name="work"/> runs on the way
    /// back up, or further down: the caller is placed by where the probe fails rather than by a count from the thread's start,
    /// which frames the runtime compiles anew would move.
    /// </remarks>
    internal static T NearTheProbe<T>(int frames, Func<T> work)
    {
        T result = default!;
        Probed(frames, () => result = work());
        return result;
    }

    /// <summary>
    /// Goes down a frame holding 1 KB, to the first the stack probe fails at, and runs <paramref name="work"/> from the frame
    /// <paramref name="frames"/> above it, or that many frames and one more below it for a count of 0 or less.
    /// </summary>
    /// <returns>How many frames this one lies above the first the probe fails at.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Probed(int frames, Action work)
    {
        Span<byte> frame = stackalloc byte[1024];

        if (!RuntimeHelpers.TryEnsureSufficientExecutionStack())
        {
            return frames <= 0 ? Below(-frames, work) : 0;
        }

        // Written before the call and read after it, the frame stays whole through the call, which is no tail call.
        frame[frames & 1023] = 1;
        var above = Probed(frames, work) + 1;

        if (above == frames)
        {
            work();
        }

        return above + frame[frames & 1023] - 1;
    }

    /// <summary>
    /// Runs <paramref name="work"/> from a frame holding <paramref name="bytes"/> more, below the caller's, and gives what it
    /// gave.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T Lowered<T>(int bytes, Func<T> work)
    {
        Span<byte> frame = stackalloc byte[bytes + 1];

        // Written before the call and read after it, the frame stays whole through the call, which is no tail call.
        frame[bytes] = 1;
        var result = work();
        return frame[bytes] == 1 ? result : default!;
    }

    /// <summary>Runs <paramref name="work"/> from a frame holding half a KB, below the caller's, and gives what it gave.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static T HalfAFrameBelow<T>(Func<T> work)
    {
        Span<byte> frame = stackalloc byte[512];

        // Written before the call and read after it, the frame stays whole through the call, which is no tail call.
        frame[511] = 1;
        var result = work();
        return frame[511] == 1 ? result : default!;
    }

    /// <summary>Goes down <paramref name="frames"/> frames holding 1 KB more, asking nothing, and runs <paramref name="work"/> there.</summary>
    /// <returns>0.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Below(int frames, Action work)
    {
        Span<byte> frame = stackalloc byte[1024];
        frame[frames & 1023] = 1;

        if (frames == 0)
        {
            work();
        }
        else
        {
            Below(frames - 1, work);
        }

        return frame[frames & 1023] - 1;
    }

    /// <summary>Gives the finding of object stream 7 needing object 5, which it holds, through <paramref name="key"/>.</summary>
    private static string HoldsFive(string key) =>
        $"Object stream 7 needs object 5, which it holds, to be read: its {key} names it, and the object cannot be read before the stream is.";

    /// <summary>
    /// Objects <paramref name="first"/> onward, <paramref name="count"/> of them, each a reference to the next, the last
    /// <paramref name="last"/>.
    /// </summary>
    private static Dictionary<int, string> ReferenceChain(int first, int count, string last)
    {
        var objects = new Dictionary<int, string>();

        for (var index = 0; index < count; index++)
        {
            objects[first + index] = index + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{first + index + 1} 0 R") : last;
        }

        return objects;
    }

    /// <summary>Gives the objects of <paramref name="first"/> and <paramref name="second"/> together.</summary>
    private static Dictionary<int, string> Merged(Dictionary<int, string> first, Dictionary<int, string> second)
    {
        foreach (var (number, body) in second)
        {
            first[number] = body;
        }

        return first;
    }

    /// <summary>
    /// Streams <paramref name="first"/> onward, <paramref name="count"/> of them, each taking its <c>/Length</c> from the
    /// next, the last from <paramref name="last"/>.
    /// </summary>
    private static Dictionary<int, string> StreamChain(int first, int count, string last)
    {
        var objects = new Dictionary<int, string>();

        for (var index = 0; index < count; index++)
        {
            var length = index + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{first + index + 1} 0 R") : last;
            objects[first + index] = $"<< /Length {length} >>\nstream\nab\nendstream";
        }

        return objects;
    }

    /// <summary>
    /// Streams <paramref name="first"/>, <paramref name="first"/> + 2 and onward, <paramref name="count"/> of them, each
    /// taking its <c>/Length</c> from the object after it, which names the next stream, the last from
    /// <paramref name="last"/>: a chain loads a run of one link between two streams.
    /// </summary>
    private static Dictionary<int, string> LinkedStreamChain(int first, int count, string last)
    {
        var objects = new Dictionary<int, string>();

        for (var index = 0; index < count; index++)
        {
            var stream = first + (2 * index);
            var length = index + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{stream + 1} 0 R") : last;
            objects[stream] = $"<< /Length {length} >>\nstream\nab\nendstream";

            if (index + 1 < count)
            {
                objects[stream + 1] = string.Create(CultureInfo.InvariantCulture, $"{stream + 2} 0 R");
            }
        }

        return objects;
    }

    /// <summary>
    /// Object streams <paramref name="first"/>, <paramref name="first"/> + 2 and on, <paramref name="count"/> of them, each
    /// holding one object, the number after its own, which names the next one's, the last <paramref name="last"/>.
    /// </summary>
    private static List<PlainObjectStream> PlainHolderChain(int first, int count, string last)
    {
        var holders = new List<PlainObjectStream>();

        for (var index = 0; index < count; index++)
        {
            var value = index + 1 < count ? string.Create(CultureInfo.InvariantCulture, $"{first + (2 * index) + 3} 0 R") : last;
            holders.Add(new(first + (2 * index), string.Empty, [(first + (2 * index) + 1, value)]));
        }

        return holders;
    }

    /// <summary>
    /// Writes a file indexed by a cross-reference stream, of the objects <paramref name="written"/> directly in the file and
    /// the object streams <paramref name="streams"/>, whose data is written as it is: the walk of their dependencies reads
    /// none of it.
    /// </summary>
    private static byte[] PlainObjectStreams(Dictionary<int, string> written, params PlainObjectStream[] streams) =>
        RebuiltObjectStreams(written, twice: null, streams);

    /// <summary>
    /// Writes a file as <see cref="PlainObjectStreams"/> does, each object of
    /// <paramref name="written"/> that <paramref name="twice"/> names written again right after itself, its row placing the
    /// first; when <paramref name="twice"/> is given, the row of object 3, which the file does not write, places it at offset
    /// 1, where no object is, so that settling the index rebuilds it, and the rebuilt index places each object written twice
    /// at its second copy.
    /// </summary>
    private static byte[] RebuiltObjectStreams(Dictionary<int, string> written, HashSet<int>? twice, PlainObjectStream[] streams)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        foreach (var (number, body) in written)
        {
            rows[number] = (1, file.Object(number, body), 0);

            if (twice?.Contains(number) == true)
            {
                file.Object(number, body);
            }
        }

        if (twice is not null)
        {
            rows[3] = (1, 1, 0);
        }

        foreach (var stream in streams)
        {
            var header = new StringBuilder();
            var contents = new StringBuilder();

            for (var index = 0; index < stream.Members.Length; index++)
            {
                header.Append(CultureInfo.InvariantCulture, $"{stream.Members[index].Number} {contents.Length} ");
                contents.Append(stream.Members[index].Body).Append(' ');
                rows[stream.Members[index].Number] = (2, stream.Number, index);
            }

            var data = header.ToString() + contents;
            var length = stream.Length ?? data.Length.ToString(CultureInfo.InvariantCulture);
            rows[stream.Number] = (1, file.Object(stream.Number, $"<< /Type /ObjStm /N {stream.Count ?? stream.Members.Length.ToString(CultureInfo.InvariantCulture)} /First {header.Length} {stream.Entries} /Length {length} >>\nstream\n{data}\nendstream"), 0);
        }

        var size = rows.Keys.Max() + 1;
        file.CrossReferenceStream(size, size + 1, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// The shapes whose filters and parameters decoding reads or does not, by name: #277's table and comment, and those the
    /// measurement of the walk added.
    /// </summary>
    private static readonly Dictionary<string, StreamSeven> DecodingShapes = new()
    {
        // #277's table, and values decoding does not read that the walk took for needs.
        ["row 1: Flate, /DecodeParms << /Foo 5 0 R >>"] = new("/Filter /FlateDecode /DecodeParms << /Foo 5 0 R >>"),
        ["row 2: Flate, a /Columns 5 0 R past a predictor of 1"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 1 /Columns 5 0 R >>"),
        ["row 3: Flate, /DecodeParms [null 5 0 R]"] = new("/Filter /FlateDecode /DecodeParms [null 5 0 R]") { Five = "<< /Predictor 1 >>" },
        ["row 4: no filter, a /Predictor 5 0 R"] = new("/DecodeParms << /Predictor 5 0 R >>") { Data = SevenData.Plain },
        ["row 5: /Filter [/FlateDecode [5 0 R]]"] = new("/Filter [/FlateDecode [5 0 R]]"),
        ["/Filter [/FlateDecode /Foo 5 0 R]"] = new("/Filter [/FlateDecode /Foo 5 0 R]") { Five = "/FlateDecode" },
        ["/Filter 3 0 R, 3 = [/FlateDecode /Foo 5 0 R]"] = new("/Filter 3 0 R") { Five = "/FlateDecode", Written = new() { [3] = "[/FlateDecode /Foo 5 0 R]" } },
        ["Flate, /DecodeParms 3 0 R, 3 = [null 5 0 R]"] = new("/Filter /FlateDecode /DecodeParms 3 0 R") { Five = "<< /Predictor 1 >>", Written = new() { [3] = "[null 5 0 R]" } },
        ["Flate, /DecodeParms 3 0 R, 3 = [4 0 R], 4 = << /Foo 5 0 R >>"] = new("/Filter /FlateDecode /DecodeParms 3 0 R") { Written = new() { [3] = "[4 0 R]", [4] = "<< /Foo 5 0 R >>" } },
        ["ASCIIHex, which reads no parameters, /DecodeParms 5 0 R"] = new("/Filter /ASCIIHexDecode /DecodeParms 5 0 R") { Five = "<< /Predictor 1 >>", Data = SevenData.Hex },
        ["[/FlateDecode /Foo], /DecodeParms [null 5 0 R]"] = new("/Filter [/FlateDecode /Foo] /DecodeParms [null 5 0 R]") { Five = "<< /Predictor 1 >>" },
        ["[/FlateDecode /JBIG2Decode], /DecodeParms [null << /JBIG2Globals 5 0 R >>]"] = new("/Filter [/FlateDecode /JBIG2Decode] /DecodeParms [null << /JBIG2Globals 5 0 R >>]"),
        ["[/Crypt /FlateDecode], /DecodeParms [<< /Name 5 0 R >> null]"] = new("/Filter [/Crypt /FlateDecode] /DecodeParms [<< /Name 5 0 R >> null]") { Five = "/Identity" },
        ["Flate, a /Columns 5 0 R past a predictor 4 0 R of 1"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 4 0 R /Columns 5 0 R >>") { Written = new() { [4] = "1" } },
        ["Flate, a /Columns 5 0 R past a predictor of 1 object stream 9 holds"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 100 0 R /Columns 5 0 R >>") { InNine = new() { [100] = "1" } },
        ["Flate, parameters object stream 9 holds, << /Foo 5 0 R >>"] = new("/Filter /FlateDecode /DecodeParms 100 0 R") { InNine = new() { [100] = "<< /Foo 5 0 R >>" } },
        ["Flate, a /DecodeParms chain whose 31st object, which 9 holds, names a 32nd"] = new("/Filter /FlateDecode /DecodeParms 100 0 R")
        {
            Written = Merged(ReferenceChain(100, 30, "130 0 R"), ReferenceChain(140, 2, "<< /Predictor 5 0 R >>")),
            InNine = new() { [130] = "140 0 R" },
        },

        // Values decoding reads: the needs the walk had, and those it missed — a stream, a member on the way (#277).
        ["Flate, a /Columns 5 0 R past a predictor of 12"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns 5 0 R >>"),
        ["Flate, /DecodeParms 3 0 R, 3 = << /Predictor 12.0 /Columns 5 0 R >>"] = new("/Filter /FlateDecode /DecodeParms 3 0 R") { Written = new() { [3] = "<< /Predictor 12.0 /Columns 5 0 R >>" } },
        ["LZW, an /EarlyChange 5 0 R"] = new("/Filter /LZWDecode /DecodeParms << /EarlyChange 5 0 R >>") { Data = SevenData.Plain },
        ["/Filter 3 0 R, 3 = [5 0 R]"] = new("/Filter 3 0 R") { Five = "/FlateDecode", Written = new() { [3] = "[5 0 R]" } },
        ["Flate, /DecodeParms 3 0 R, 3 = [4 0 R], 4 = << /Predictor 5 0 R >>"] = new("/Filter /FlateDecode /DecodeParms 3 0 R") { Written = new() { [3] = "[4 0 R]", [4] = "<< /Predictor 5 0 R >>" } },
        ["Flate, a /Predictor 4 0 R, 4 = 3 0 R, 3 = 5 0 R"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 4 0 R >>") { Written = new() { [3] = "5 0 R", [4] = "3 0 R" } },
        ["row 6: Flate, parameters a stream whose /Predictor is 5 0 R"] = new("/Filter /FlateDecode /DecodeParms 3 0 R") { Written = new() { [3] = "<< /Predictor 5 0 R /Length 2 >>\nstream\nab\nendstream" } },
        ["row 7: Flate, parameters a stream whose /Length is 5 0 R"] = new("/Filter /FlateDecode /DecodeParms 3 0 R") { Five = "2", Written = new() { [3] = "<< /Length 5 0 R >>\nstream\nab\nendstream" } },
        ["Flate, a /Predictor that is a stream whose /Length is 5 0 R"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 3 0 R >>") { Five = "2", Written = new() { [3] = "<< /Length 5 0 R >>\nstream\nab\nendstream" } },
        ["/Filter 3 0 R, 3 a stream whose /Length is 5 0 R"] = new("/Filter 3 0 R") { Five = "2", Data = SevenData.Plain, Written = new() { [3] = "<< /Length 5 0 R >>\nstream\nab\nendstream" } },
        ["Flate, parameters object stream 9 holds, << /Predictor 5 0 R >>"] = new("/Filter /FlateDecode /DecodeParms 100 0 R") { InNine = new() { [100] = "<< /Predictor 5 0 R >>" } },
        ["Flate, a /Columns 5 0 R past a predictor of 12 object stream 9 holds"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 100 0 R /Columns 5 0 R >>") { InNine = new() { [100] = "12" } },
        ["two Flate steps, the second's parameters a chain to the first's, << /Predictor 5 0 R >>"] = new("/Filter [/FlateDecode /FlateDecode] /DecodeParms [101 0 R 100 0 R]")
        {
            Data = SevenData.FlateTwice,
            Written = new() { [100] = "101 0 R", [101] = "<< /Predictor 5 0 R >>" },
        },
    };

    /// <summary>The names of <see cref="DecodingShapes"/> whose values decoding does not read.</summary>
    public static TheoryData<string> ValuesDecodingDoesNotRead =>
    [
        "row 1: Flate, /DecodeParms << /Foo 5 0 R >>",
        "row 2: Flate, a /Columns 5 0 R past a predictor of 1",
        "row 3: Flate, /DecodeParms [null 5 0 R]",
        "row 4: no filter, a /Predictor 5 0 R",
        "row 5: /Filter [/FlateDecode [5 0 R]]",
        "/Filter [/FlateDecode /Foo 5 0 R]",
        "/Filter 3 0 R, 3 = [/FlateDecode /Foo 5 0 R]",
        "Flate, /DecodeParms 3 0 R, 3 = [null 5 0 R]",
        "Flate, /DecodeParms 3 0 R, 3 = [4 0 R], 4 = << /Foo 5 0 R >>",
        "ASCIIHex, which reads no parameters, /DecodeParms 5 0 R",
        "[/FlateDecode /Foo], /DecodeParms [null 5 0 R]",
        "[/FlateDecode /JBIG2Decode], /DecodeParms [null << /JBIG2Globals 5 0 R >>]",
        "Flate, a /Columns 5 0 R past a predictor 4 0 R of 1",
        "Flate, a /Columns 5 0 R past a predictor of 1 object stream 9 holds",
        "Flate, parameters object stream 9 holds, << /Foo 5 0 R >>",
        "Flate, a /DecodeParms chain whose 31st object, which 9 holds, names a 32nd",
    ];

    /// <summary>The names of <see cref="DecodingShapes"/> whose values decoding reads, with the key that leads to 5.</summary>
    public static TheoryData<string, string> ValuesDecodingReads => new()
    {
        { "Flate, a /Columns 5 0 R past a predictor of 12", "/DecodeParms" },
        { "Flate, /DecodeParms 3 0 R, 3 = << /Predictor 12.0 /Columns 5 0 R >>", "/DecodeParms" },
        { "LZW, an /EarlyChange 5 0 R", "/DecodeParms" },
        { "[/Crypt /FlateDecode], /DecodeParms [<< /Name 5 0 R >> null]", "/DecodeParms" },
        { "/Filter 3 0 R, 3 = [5 0 R]", "/Filter" },
        { "Flate, /DecodeParms 3 0 R, 3 = [4 0 R], 4 = << /Predictor 5 0 R >>", "/DecodeParms" },
        { "Flate, a /Predictor 4 0 R, 4 = 3 0 R, 3 = 5 0 R", "/DecodeParms" },
        { "row 6: Flate, parameters a stream whose /Predictor is 5 0 R", "/DecodeParms" },
        { "row 7: Flate, parameters a stream whose /Length is 5 0 R", "/DecodeParms" },
        { "Flate, a /Predictor that is a stream whose /Length is 5 0 R", "/DecodeParms" },
        { "/Filter 3 0 R, 3 a stream whose /Length is 5 0 R", "/Filter" },
        { "Flate, parameters object stream 9 holds, << /Predictor 5 0 R >>", "/DecodeParms" },
        { "Flate, a /Columns 5 0 R past a predictor of 12 object stream 9 holds", "/DecodeParms" },
        { "two Flate steps, the second's parameters a chain to the first's, << /Predictor 5 0 R >>", "/DecodeParms" },
    };

    /// <summary>
    /// Nests of streams the walk keeps and takes, or follows again, by name: each file, and the object streams the walk gives
    /// with no nest kept as circular. Object stream 10 walks first; a stream met under /DecodeParms is at the second level, one
    /// under an object stream's /Length at the third, and the streams of a nest each a level below the one before; the reader
    /// loads nothing past the 64th, and an object of the stream walked is a need at any depth.
    /// </summary>
    private static readonly Dictionary<string, (Func<byte[]> File, int[] Circular)> NestShapes = new()
    {
        // 100 heads 101 to 162, the last naming 13, which 12 holds. Under 10's /Length its parse reaches 161; under 12's
        // /DecodeParms, a level higher, it reaches 162 as well, whose /Length is 12's own object.
        ["met a level lower first, then higher up"] = (
            () => PlainObjectStreams(
                StreamChain(100, 63, "13 0 R"),
                new(10, string.Empty, [(11, "<< >>")], Length: "100 0 R"),
                new(12, "/Filter /FlateDecode /DecodeParms 100 0 R", [(13, "<< >>")])),
            [12]),

        // 100 heads 101 to 163, the last naming 13. 10 meets 100 at the second level, which parses 101 to 162; 12 at the
        // third, under its /Length, which parses 101 to 161, cut there; then meets 161 higher up, whose parse, made again
        // since the cut fell at the deeper meeting (#163), or 162's, reaches 163.
        ["taken a level lower, as far as the reader's nesting reaches"] = (
            () => PlainObjectStreams(
                StreamChain(100, 64, "13 0 R"),
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter /FlateDecode /DecodeParms 161 0 R", [(13, "<< >>")], Length: "100 0 R")),
            [12]),
        ["taken a level lower, short of the first stream past the reader's nesting"] = (
            () => PlainObjectStreams(
                StreamChain(100, 64, "13 0 R"),
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter /FlateDecode /DecodeParms 162 0 R", [(13, "<< >>")], Length: "100 0 R")),
            [12]),

        // 10 and 12 meet 100 at the second level, which parses 101 to 162, the second through links it keeps flattened (#181);
        // 14 at the third, under its /Length, which takes them as far as 161, then meets 162, whose parse reaches 163.
        ["taken flattened a level lower, short of the first stream past the reader's nesting"] = (
            () => PlainObjectStreams(
                StreamChain(100, 64, "15 0 R"),
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter /FlateDecode /DecodeParms 100 0 R", [(13, "<< >>")]),
                new(14, "/Filter /FlateDecode /DecodeParms 162 0 R", [(15, "<< >>")], Length: "100 0 R")),
            [14]),

        // Each stream meets 100, which parses 101 to 162, cut there, then 101 at the same level, whose parse, made again since
        // the cut fell deeper (#163), reaches 163, whose /Length names 13.
        ["taken, its streams parsed"] = (
            () => PlainObjectStreams(
                StreamChain(100, 64, "13 0 R"),
                new(10, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 101 0 R]", [(11, "<< >>")]),
                new(12, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 101 0 R]", [(13, "<< >>")])),
            [12]),

        // 12 meets 200, whose nest of 57 streams leads to 105 at the 60th level, which parses 106 to 109; then 100, whose
        // parse ends at 105, parsed; then 110, whose parse reaches 172, which names 13.
        ["taken up to a stream the walk parsed already"] = (
            () => PlainObjectStreams(
                Merged(StreamChain(100, 73, "13 0 R"), StreamChain(200, 58, "105 0 R")),
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter [/FlateDecode /FlateDecode /FlateDecode] /DecodeParms [200 0 R 100 0 R 110 0 R]", [(13, "<< >>")])),
            [12]),

        // The same, 8 and 10 meeting 100 first, the second through links it keeps flattened (#181): 12 takes them up to 105.
        ["taken flattened up to a stream the walk parsed already"] = (
            () => PlainObjectStreams(
                Merged(StreamChain(100, 73, "13 0 R"), StreamChain(200, 58, "105 0 R")),
                new(8, "/Filter /FlateDecode /DecodeParms 100 0 R", [(9, "<< >>")]),
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter [/FlateDecode /FlateDecode /FlateDecode] /DecodeParms [200 0 R 100 0 R 110 0 R]", [(13, "<< >>")])),
            [12]),

        // 12 parses 105, then 200, whose /Length names 100, whose nest ends at 105: 200's parse met a stream parsed already.
        // 14 parses 200 to 161, cut there; 16 takes its nest, then meets 110 higher up than the cut, and parses it again
        // (#163), as far as 173, which names 17.
        ["taken short inside a parse, which gives no nest"] = (
            () => PlainObjectStreams(
                Merged(StreamChain(100, 73, "17 0 R"), new() { [200] = "<< /Length 100 0 R >>\nstream\nab\nendstream" }),
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [105 0 R 200 0 R]", [(13, "<< >>")]),
                new(14, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [200 0 R 110 0 R]", [(15, "<< >>")]),
                new(16, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [200 0 R 110 0 R]", [(17, "<< >>")])),
            [16]),

        // 100 heads 101 to 161, the last naming 15. Under 10's /Length, 300 names 21, which 20, decoding alike, holds as
        // 100 0 R: 100 at the fourth level parses 101 to 160. Under 12's /Length, 200 names 100 at the fourth level, whose
        // nest is taken there, cut by the reader's nesting. Under 14's /DecodeParms, 200's parse reaches 161.
        ["taken where the reader's nesting cut it, inside a parse"] = (
            () => PlainObjectStreams(
                Merged(StreamChain(100, 62, "15 0 R"), new() { [200] = "<< /Length 100 0 R >>\nstream\nab\nendstream", [300] = "<< /Length 21 0 R >>\nstream\nab\nendstream" }),
                new(10, string.Empty, [(11, "<< >>")], Length: "300 0 R"),
                new(12, string.Empty, [(13, "<< >>")], Length: "200 0 R"),
                new(14, "/Filter /FlateDecode /DecodeParms 200 0 R", [(15, "<< >>")]),
                new(20, string.Empty, [(21, "100 0 R")])),
            [14]),

        // 10 meets 111, whose parse reaches 140, which names 13; then 100, whose parse ends at 111, parsed. 12 meets 100,
        // whose parse reaches 13.
        ["met past a stream the walk parsed already"] = (
            () => PlainObjectStreams(
                StreamChain(100, 41, "13 0 R"),
                new(10, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [111 0 R 100 0 R]", [(11, "<< >>")]),
                new(12, "/Filter /FlateDecode /DecodeParms 100 0 R", [(13, "<< >>")])),
            [12]),

        // 100's /Length names 11, which 10 holds: of 12's walk, a need, and what tells, as 10 meets 13, that 12 does not
        // decode alike.
        ["met past an object of an object stream"] = (
            () => PlainObjectStreams(
                new() { [100] = "<< /Length 11 0 R >>\nstream\nab\nendstream" },
                new(10, "/Filter /FlateDecode /DecodeParms 13 0 R", [(11, "<< >>")]),
                new(12, "/Filter /FlateDecode /DecodeParms 100 0 R", [(13, "<< /Predictor 1 >>")])),
            [10, 12]),

        // 100's /Length names 21, which 20, decoding alike, holds as 300 0 R: 12 takes it in a run, once 10 met it. 14 meets
        // 17, which 16 holds as 15 0 R: 16's own walk meets 21, whose holder decodes alike, and 16 decodes alike in turn
        // (#312), so that 17 leads 14 to 15, which it holds, as the reader finds it.
        ["met past a run through objects of object streams"] = (
            () => PlainObjectStreams(
                new() { [100] = "<< /Length 21 0 R >>\nstream\nab\nendstream", [300] = "2" },
                new(10, "/Filter /FlateDecode /DecodeParms 100 0 R", [(11, "<< >>")]),
                new(12, "/Filter /FlateDecode /DecodeParms 100 0 R", [(13, "<< >>")]),
                new(14, "/Filter /FlateDecode /DecodeParms 17 0 R", [(15, "<< >>")]),
                new(16, "/Filter /FlateDecode /DecodeParms 100 0 R", [(17, "15 0 R")]),
                new(20, string.Empty, [(21, "300 0 R")])),
            [14]),

        // 8 meets 100, whose /Length names 70, written in the file, then 61, which 60 holds as 9 0 R: 60's walk takes 100's
        // link, which ends at no stream, and 60 decodes alike, so that 61 leads 8 to 9, which it holds.
        ["taken by a walk of a standing, ending at an object written in the file"] = (
            () => PlainObjectStreams(
                new() { [100] = "<< /Length 70 0 R >>\nstream\nab\nendstream", [70] = "2" },
                new(8, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 61 0 R]", [(9, "<< >>")]),
                new(60, "/Filter /FlateDecode /DecodeParms 100 0 R", [(61, "9 0 R")])),
            [8]),

        // 8 meets 100, whose /Length names 101, whose own names 102, whose own names 101, then 61, which 60 holds as 9 0 R:
        // 60's walk takes 100's links to 101 and 102, then 102's back to 101, which the reader holds in its loads, and reads
        // again: 60 does not decode alike, and 61 is a need of 8.
        ["taken by a walk of a standing, looping back below its head"] = (
            () => PlainObjectStreams(
                new()
                {
                    [100] = "<< /Length 101 0 R >>\nstream\nab\nendstream",
                    [101] = "<< /Length 102 0 R >>\nstream\nab\nendstream",
                    [102] = "<< /Length 101 0 R >>\nstream\nab\nendstream",
                },
                new(8, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [100 0 R 61 0 R]", [(9, "<< >>")]),
                new(60, "/Filter /FlateDecode /DecodeParms 100 0 R", [(61, "9 0 R")])),
            []),

        // 100 heads 101 to 161 by /Length, the last naming object stream 70, whose /Length is 100. 4 and 6 meet 100, which
        // parses 101 to 161 and 70, met at the 64th load, whose chain the reader's nesting cuts; the second through links it
        // keeps flattened (#181). 8 meets 71, which 70 holds as 9 0 R: 70's walk takes the nest from its /Length, a level
        // deeper, up to 70 itself at the 64th load, which the reader holds in its loads as it resolves 70's /Length: 70 does
        // not decode alike, and 71 is a need of 8.
        ["taken flattened by a walk of a standing, leading back to it at the reader's nesting"] = (
            () => PlainObjectStreams(
                StreamChain(100, 62, "70 0 R"),
                new(4, "/Filter /FlateDecode /DecodeParms 100 0 R", [(5, "<< >>")]),
                new(6, "/Filter /FlateDecode /DecodeParms 100 0 R", [(7, "<< >>")]),
                new(8, "/Filter /FlateDecode /DecodeParms 71 0 R", [(9, "<< >>")]),
                new(70, string.Empty, [(71, "9 0 R")], Length: "100 0 R")),
            []),

        // 100's /Length names 21, which 20, decoding alike, holds as 300 0 R, a stream whose /Length names 41, which 40,
        // decoding alike, holds as 9 0 R, which 8 holds: 6 meets 21, then 100, which goes through 21 in a run, once 20 is
        // known, to 300, parsed. 8 meets 500, which heads 61 streams by /Length, the last naming 100, met at the 63rd load:
        // 21 is loaded at the 64th, where 20's decoding would reach past the reader's nesting, and reads as null; then 300,
        // whose /Length leads 8 to 9, which it holds.
        ["met past a run through objects of object streams, too deep for the run"] = (
            () => PlainObjectStreams(
                Merged(
                    new() { [100] = "<< /Length 21 0 R >>\nstream\nab\nendstream", [300] = "<< /Length 41 0 R >>\nstream\nab\nendstream" },
                    StreamChain(500, 61, "100 0 R")),
                new(6, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [21 0 R 100 0 R]", [(7, "<< >>")]),
                new(8, "/Filter [/FlateDecode /FlateDecode] /DecodeParms [500 0 R 300 0 R]", [(9, "<< >>")]),
                new(20, string.Empty, [(21, "300 0 R")]),
                new(40, string.Empty, [(41, "9 0 R")])),
            [8]),
    };

    /// <summary>#277's comment: a stream or a member on the chain of a key the reader resolves, by name.</summary>
    private static readonly Dictionary<string, StreamSeven> KeyShapes = new()
    {
        ["/Length 100 0 R, 100 a stream whose /Length names 5"] = new(string.Empty) { Five = "2", Data = SevenData.Plain, Length = "100 0 R", Written = StreamChain(100, 1, "5 0 R") },
        ["/N 100 0 R, 100 a stream whose /Length names 5"] = new(string.Empty) { Five = "2", Data = SevenData.Plain, Count = "100 0 R", Written = StreamChain(100, 1, "5 0 R") },
        ["/First 100 0 R, 100 a stream whose /Length names 5"] = new(string.Empty) { Five = "2", Data = SevenData.Plain, First = "100 0 R", Written = StreamChain(100, 1, "5 0 R") },
        ["/Type 100 0 R, 100 a stream whose /Length names 5"] = new(string.Empty) { Five = "2", Data = SevenData.Plain, Type = "100 0 R", Written = StreamChain(100, 1, "5 0 R") },
        ["/Length 100 0 R, 100 naming 101, a stream whose /Length names 5"] = new(string.Empty)
        {
            Five = "2",
            Data = SevenData.Plain,
            Length = "100 0 R",
            Written = new() { [100] = "101 0 R", [101] = "<< /Length 5 0 R >>\nstream\nab\nendstream" },
        },
        ["/Length 100 0 R, 100 a stream whose /Length names 101, a stream whose /Length names 5"] = new(string.Empty) { Five = "2", Data = SevenData.Plain, Length = "100 0 R", Written = StreamChain(100, 2, "5 0 R") },
        ["/Length 100 0 R, 100 a member of 9 naming 5"] = new(string.Empty) { Data = SevenData.Plain, Length = "100 0 R", InNine = new() { [100] = "5 0 R" } },
        ["/N and /First 100 0 R, 100 a stream whose /Length names 5"] = new(string.Empty)
        {
            Five = "2",
            Data = SevenData.Plain,
            Count = "100 0 R",
            First = "100 0 R",
            Written = StreamChain(100, 1, "5 0 R"),
        },
    };

    /// <summary>Shapes where the stream needs two objects it holds, by name.</summary>
    private static readonly Dictionary<string, StreamSeven> OrderShapes = new()
    {
        ["/N 6 0 R, /Filter [/FlateDecode 5 0 R]"] = new("/Filter [/FlateDecode 5 0 R]") { Five = "/FlateDecode", Count = "6 0 R" },
        ["/First 6 0 R, a predictor 5 0 R"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 5 0 R >>") { First = "6 0 R" },
        ["a predictor 5 0 R, of 12, and a /Columns 6 0 R"] = new("/Filter /FlateDecode /DecodeParms << /Predictor 5 0 R /Columns 6 0 R >>") { Five = "12" },
        ["two Flate steps, /DecodeParms [5 0 R 6 0 R]"] = new("/Filter [/FlateDecode /FlateDecode] /DecodeParms [5 0 R 6 0 R]") { Five = "<< /Predictor 1 >>", Data = SevenData.FlateTwice },
    };

    private static PdfValidationFinding Single(PdfValidationReport report, string ruleId)
    {
        report.Findings.Where(finding => finding.RuleId.Value == ruleId).Should().ContainSingle(
            $"one finding of {ruleId}, among: {string.Join("; ", report.Findings)}");
        return report.Findings.First(finding => finding.RuleId.Value == ruleId);
    }

    private static PdfValidationReport Validate(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        return new PdfValidator().Validate(document);
    }

    /// <summary>The cases a property draws, from a fixed seed, so that a failure replays exactly.</summary>
    private static Config PropertySettings =>
        Config.QuickThrowOnFailure.WithMaxTest(200).WithReplay(0x5EED_1729UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    /// <summary>
    /// A file of object streams numbered 10, 20 and so on, the <c>k</c>th holding <c>holds[k]</c> objects numbered after
    /// it, each <c>0</c>, and needing the objects <c>needs[k]</c> names, in that order: its <c>/Filter</c> names as many
    /// Flate steps, each of which reads the element of <c>/DecodeParms</c> at its place, and its data is compressed as many
    /// times. The index is a cross-reference stream.
    /// </summary>
    private static byte[] NeedingStreams(int[] holds, int[][] needs)
    {
        var file = new HandWrittenFile(version: "1.5");
        var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
        {
            [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
            [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
        };

        for (var k = 0; k < holds.Length; k++)
        {
            var number = 10 * (k + 1);
            var header = new StringBuilder();
            var contents = new StringBuilder();

            for (var index = 0; index < holds[k]; index++)
            {
                rows[number + index + 1] = (2, number, index);
                header.Append(CultureInfo.InvariantCulture, $"{number + index + 1} {contents.Length} ");
                contents.Append("0 ");
            }

            var data = header.ToString() + contents;
            var filters = new StringBuilder();
            var parameters = new StringBuilder();

            foreach (var need in needs[k])
            {
                data = Deflate(data);
                filters.Append("/FlateDecode ");
                parameters.Append(CultureInfo.InvariantCulture, $"{need} 0 R ");
            }

            var entries = needs[k].Length == 0 ? string.Empty : $"/Filter [{filters}] /DecodeParms [{parameters}] ";
            rows[number] = (1, file.Object(
                number,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"<< /Type /ObjStm /N {holds[k]} /First {header.Length} {entries}/Length {data.Length} >>\nstream\n{data}\nendstream")), 0);
        }

        var xref = 10 * (holds.Length + 1);
        file.CrossReferenceStream(xref, xref + 1, rows, "/Root 1 0 R");
        return file.Bytes;
    }

    /// <summary>
    /// Gives the circular streams of the file <see cref="NeedingStreams"/> writes and the finding of each, as a search from
    /// each need of each stream finds them: the first need of each stream it needs, in its own order, that names the stream
    /// itself or one from which a search through every stream's needs reaches it.
    /// </summary>
    /// <param name="needs">The objects each stream needs, in order.</param>
    /// <param name="members">The stream holding each object, by its place among the streams.</param>
    private static List<(int Stream, string Message)> SearchedWayBack(int[][] needs, List<(int Stream, int Object)> members)
    {
        var holder = members.ToDictionary(member => member.Object, member => member.Stream);
        var found = new List<(int Stream, string Message)>();

        for (var k = 0; k < needs.Length; k++)
        {
            var seen = new HashSet<int>();

            foreach (var need in needs[k])
            {
                var other = holder[need];

                // Of the objects of one stream, the first is the need: another says nothing more.
                if (!seen.Add(other) || (other != k && !Reaches(other, k)))
                {
                    continue;
                }

                var (stream, held) = (10 * (k + 1), 10 * (other + 1));
                found.Add((stream, other == k
                    ? $"Object stream {stream} needs object {need}, which it holds, to be read: its /DecodeParms names it, and the object cannot be read before the stream is."
                    : $"Object stream {stream} needs object {need}, which object stream {held} holds, to be read: its /DecodeParms names it, and reading object stream {held} needs object stream {stream} in turn."));
                break;
            }
        }

        return found;

        bool Reaches(int from, int target)
        {
            var reached = new HashSet<int> { from };
            var work = new Queue<int>([from]);

            while (work.TryDequeue(out var current))
            {
                foreach (var need in needs[current])
                {
                    if (holder[need] == target)
                    {
                        return true;
                    }

                    if (reached.Add(holder[need]))
                    {
                        work.Enqueue(holder[need]);
                    }
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Gives how many reads of <paramref name="reads"/> started where a read of the object a row places starts: the byte before
    /// <paramref name="row"/>, which tells a row that cuts a number.
    /// </summary>
    private static int ReadsAt(Dictionary<long, int> reads, long row) => reads.GetValueOrDefault(row - PdfFileReader.ByteBeforeRow);

    /// <summary>Gives where <paramref name="file"/> writes object <paramref name="number"/>, a line of its own.</summary>
    private static long RowOf(byte[] file, int number) =>
        Encoding.Latin1.GetString(file).IndexOf(string.Create(CultureInfo.InvariantCulture, $"\n{number} 0 obj\n"), StringComparison.Ordinal) + 1;

    /// <summary>Notes which entries of a step's parameters decoding reads, by the value each holds.</summary>
    /// <param name="keys">The entry each value is written under.</param>
    /// <param name="read">The entries read, in the order decoding reads them.</param>
    private readonly struct ParameterReads(Dictionary<PdfObject, PdfName> keys, List<PdfName> read) : IFilterValueReader
    {
        /// <summary>Gets the entries read, in the order decoding reads them.</summary>
        public List<PdfName> Read { get; } = read;

        /// <inheritdoc/>
        public bool TryRead(PdfName key, PdfObject? written, bool entry, out PdfObject? value)
        {
            if (written is not null && keys.TryGetValue(written, out var name))
            {
                Read.Add(name);
            }

            value = written;
            return true;
        }
    }

    /// <summary>How <see cref="StreamSeven"/> writes its stream's data.</summary>
    private enum SevenData
    {
        /// <summary>As it is.</summary>
        Plain,

        /// <summary>Flate-compressed once.</summary>
        Flate,

        /// <summary>Flate-compressed twice, for two Flate steps.</summary>
        FlateTwice,

        /// <summary>In hexadecimal, ended by <c>&gt;</c>.</summary>
        Hex,
    }

    /// <summary>An object stream <see cref="PlainObjectStreams"/> writes, its data as it is.</summary>
    /// <param name="Number">Its number.</param>
    /// <param name="Entries">What its dictionary holds besides its <c>/Type</c>, <c>/N</c>, <c>/First</c> and <c>/Length</c>.</param>
    /// <param name="Members">The objects it holds.</param>
    /// <param name="Length">Its <c>/Length</c>, the length of its data when null.</param>
    /// <param name="Count">Its <c>/N</c>, how many objects it holds when null.</param>
    private sealed record PlainObjectStream(int Number, string Entries, (int Number, string Body)[] Members, string? Length = null, string? Count = null);

    /// <summary>
    /// A file, indexed by a cross-reference stream, object 200, whose object stream 7 holds objects 5 and 6 — 5 being
    /// <see cref="Five"/> —, its dictionary giving <see cref="Entries"/> besides its own; objects written directly in the
    /// file; members of a second object stream, 9, whose dictionary gives <see cref="NineEntries"/> besides its own; and, when
    /// <see cref="ThreeEntries"/> gives one, an object stream 3, which the walk of the dependencies takes before 7.
    /// </summary>
    /// <param name="Entries">What stream 7's dictionary holds besides its <c>/Type</c>, <c>/N</c>, <c>/First</c> and <c>/Length</c>.</param>
    private sealed record StreamSeven(string Entries)
    {
        /// <summary>Gets object 5's value.</summary>
        public string Five { get; init; } = "1";

        /// <summary>Gets how stream 7's data is written.</summary>
        public SevenData Data { get; init; } = SevenData.Flate;

        /// <summary>Gets stream 7's <c>/Type</c>.</summary>
        public string Type { get; init; } = "/ObjStm";

        /// <summary>Gets stream 7's <c>/N</c>.</summary>
        public string Count { get; init; } = "2";

        /// <summary>Gets stream 7's <c>/First</c>, where its objects start when null.</summary>
        public string? First { get; init; }

        /// <summary>Gets stream 7's <c>/Length</c>, the length of its data when null.</summary>
        public string? Length { get; init; }

        /// <summary>Gets the objects written directly in the file besides the catalog and the page tree.</summary>
        public Dictionary<int, string> Written { get; init; } = [];

        /// <summary>Gets the objects object stream 9 holds; there is no object 9 when there are none.</summary>
        public Dictionary<int, string> InNine { get; init; } = [];

        /// <summary>Gets what stream 9's dictionary holds besides its own entries; its data is Flate-compressed when they name the filter.</summary>
        public string NineEntries { get; init; } = string.Empty;

        /// <summary>Gets stream 9's <c>/Length</c>, the length of its data when null.</summary>
        public string? NineLength { get; init; }

        /// <summary>Gets stream 9's <c>/Type</c>.</summary>
        public string NineType { get; init; } = "/ObjStm";

        /// <summary>
        /// Gets what the dictionary of object stream 3, which holds object 4, an empty dictionary, gives besides its
        /// <c>/N</c>, <c>/First</c> and <c>/Length</c>, its <c>/Type</c> included; there is no object 3 when null. Its data is
        /// Flate-compressed when they name the filter.
        /// </summary>
        public string? ThreeEntries { get; init; }

        /// <summary>Writes the file.</summary>
        public byte[] Build()
        {
            const string Six = "<< /Title (six) >>";
            var header = string.Create(CultureInfo.InvariantCulture, $"5 0 6 {Five.Length + 1} ");
            var plain = header + Five + " " + Six + " ";
            var data = Data switch
            {
                SevenData.Flate => Deflate(plain),
                SevenData.FlateTwice => Deflate(Deflate(plain)),
                SevenData.Hex => Convert.ToHexString(Encoding.Latin1.GetBytes(plain)) + ">",
                _ => plain,
            };

            var file = new HandWrittenFile(version: "1.5");
            var rows = new Dictionary<int, (int Type, long Field2, int Field3)>
            {
                [1] = (1, file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"), 0),
                [2] = (1, file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"), 0),
            };

            foreach (var (number, body) in Written)
            {
                rows[number] = (1, file.Object(number, body), 0);
            }

            var first = First ?? header.Length.ToString(CultureInfo.InvariantCulture);
            var length = Length ?? data.Length.ToString(CultureInfo.InvariantCulture);
            rows[7] = (1, file.Object(7, $"<< /Type {Type} /N {Count} /First {first} {Entries} /Length {length} >>\nstream\n{data}\nendstream"), 0);
            rows[5] = (2, 7, 0);
            rows[6] = (2, 7, 1);

            if (InNine.Count > 0)
            {
                var nineHeader = new StringBuilder();
                var nineBody = new StringBuilder();
                var index = 0;

                foreach (var (number, body) in InNine)
                {
                    nineHeader.Append(CultureInfo.InvariantCulture, $"{number} {nineBody.Length} ");
                    nineBody.Append(body).Append(' ');
                    rows[number] = (2, 9, index++);
                }

                var nineData = nineHeader.ToString() + nineBody;
                nineData = NineEntries.Contains("/FlateDecode", StringComparison.Ordinal) ? Deflate(nineData) : nineData;
                var nineLength = NineLength ?? nineData.Length.ToString(CultureInfo.InvariantCulture);
                rows[9] = (1, file.Object(9, $"<< /Type {NineType} /N {InNine.Count} /First {nineHeader.Length} {NineEntries} /Length {nineLength} >>\nstream\n{nineData}\nendstream"), 0);
            }

            if (ThreeEntries is not null)
            {
                const string Three = "4 0 << >> ";
                var threeData = ThreeEntries.Contains("/FlateDecode", StringComparison.Ordinal) ? Deflate(Three) : Three;
                rows[3] = (1, file.Object(3, $"<< {ThreeEntries} /N 1 /First 4 /Length {threeData.Length} >>\nstream\n{threeData}\nendstream"), 0);
                rows[4] = (2, 3, 0);
            }

            file.CrossReferenceStream(200, 201, rows, "/Root 1 0 R");
            return file.Bytes;
        }
    }
}
