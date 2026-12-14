using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The <c>signature</c> family of the structural profile (M04 slice 8): each rule on a file that breaks it, a sound file, and
/// a file that is unusual and legal, read from what the signatures' listing and the change classification already read.
/// </summary>
public sealed class SignatureRuleTests
{
    public static TheoryData<string, byte[]> SoundFiles => new()
    {
        { "an approval over the whole file", SignedFiles.WholeFile() },
        { "a certification of the second level", SignedHistory.Signed("2") },
        { "a certification without transform parameters, of the second level by default", SignedHistory.Signed("none") },
        { "a field filled in under a certification of the second level", SignedHistory.Update(SignedHistory.Signed("2"), "6: " + SignedHistory.TextField("/V (Filled)")) },
        { "a field outside an exclusion lock filled in", SignedHistory.Update(SignedHistory.Signed(fieldLock: "/Action /Exclude /Fields [(Name)]"), "6: " + SignedHistory.TextField("/V (Filled)")) },
        { "an approval followed by a revision that writes the page again as it was", SignedHistory.Update(SignedHistory.Signed(), "3: " + SignedHistory.Page()) },
        { "a signature over its revision that trailing bytes follow", [.. SignedFiles.WholeFile(), .. "junk after the marker\n"u8] },
        { "the usage rights of PDF 1.5, which carry no range", UsageRightsOfPdf15() },
        { "an empty signature field", SignedFiles.Builder().BuildClassic(1) },
        { "contents in lower case written before the range", ContentsBeforeRange() },
        { "a signature field in an object stream whose dictionary is written in the file", FieldInObjectStream() },
    };

    [Theory]
    [MemberData(nameof(SoundFiles))]
    public void A_sound_or_legal_but_unusual_signed_file_gives_no_signature_finding(string what, byte[] file)
    {
        SignatureFindings(Validate(file)).Should().BeEmpty(what);
    }

    [Fact]
    public void The_unusual_layouts_of_contents_and_of_a_packed_field_are_whole_file_signatures()
    {
        foreach (var file in new[] { ContentsBeforeRange(), FieldInObjectStream() })
        {
            using var document = new PdfReader().Open(file);
            document.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.WholeFile);
        }
    }

    [Theory]
    [InlineData("a last length past the file")]
    [InlineData("no range")]
    public void A_range_iso_32000_does_not_allow_is_a_warning_at_the_signature(string shape)
    {
        var bytes = SignedFiles.WholeFile();
        var (start, end) = SignedFiles.ContentsOf(bytes);
        var file = shape == "no range"
            ? SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /Contents <3082ABCD> >>").BuildClassic(1)
            : SignedFiles.Patch(bytes, 0, start, end, bytes.Length - end + 1);

        var finding = Only(Validate(file), PdfValidationRuleIds.SignatureByteRangeMalformed);

        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Location.Object.Should().Be(new PdfObjectId(5, 0));
        finding.Location.Position.Should().BePositive();
        finding.Message.Should().StartWith("The approval signature has a /ByteRange that is absent");
        finding.Remedy.Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(3, 0)]
    [InlineData(0, -3)]
    public void A_gap_that_is_not_exactly_the_contents_is_an_error(int after, int before)
    {
        var bytes = SignedFiles.WholeFile();
        var (start, end) = SignedFiles.ContentsOf(bytes);
        var wrapped = SignedFiles.Patch(bytes, 0, start + before, end + after, bytes.Length - end - after);

        var finding = Only(Validate(wrapped), PdfValidationRuleIds.SignatureGapNotContents);

        finding.Severity.Should().Be(PdfValidationSeverity.Error);
        finding.Location.Object.Should().Be(new PdfObjectId(5, 0));
        finding.Message.Should().Contain("not exactly its own /Contents");
    }

    [Fact]
    public void Contents_that_are_no_hexadecimal_string_leave_a_gap_that_is_not_contents()
    {
        SignatureFindings(Validate(SignedFiles.WholeFile("(3082ABCD)"))).Should().ContainSingle()
            .Which.RuleId.Should().Be(PdfValidationRuleId.SignatureGapNotContents);
    }

    [Fact]
    public void Covered_bytes_that_end_inside_the_revision_are_a_partial_coverage()
    {
        var bytes = SignedFiles.WholeFile();

        var finding = Only(Validate(SignedFiles.Cover(bytes, bytes.Length - 20)), PdfValidationRuleIds.SignatureRevisionPartiallyCovered);

        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().Contain("covers bytes that end at no revision's end");
    }

    [Fact]
    public void A_second_gap_beside_the_contents_is_a_partial_coverage()
    {
        var bytes = SignedFiles.Builder()
            .WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0000000000 0000000000 0000000000 0000000000 0000000000 0000000000] /Contents <3082ABCD> >>")
            .BuildClassic(1);
        var (start, end) = SignedFiles.ContentsOf(bytes);
        var slot = Encoding.Latin1.GetString(bytes).IndexOf("[0000000000", StringComparison.Ordinal);
        Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"[{0:D10} {10:D10} {20:D10} {start - 20:D10} {end:D10} {bytes.Length - end:D10}]")).CopyTo(bytes, slot);

        Only(Validate(bytes), PdfValidationRuleIds.SignatureRevisionPartiallyCovered).Message.Should().Contain("leaves out bytes beside its own /Contents");
    }

    [Fact]
    public void A_signature_over_a_revision_that_later_ones_follow_is_not_partial()
    {
        var first = SignedFiles.WholeFile();
        var updated = TestPdfBuilder.AppendIncrementalUpdate(first, 1, [(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")]);

        Validate(updated).Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SignatureRevisionPartiallyCovered);
    }

    [Fact]
    public void A_dictionary_in_an_object_stream_is_a_warning()
    {
        var bytes = SignedFiles.Builder().WithObject(5, "<< /Type /Sig /ByteRange [0 10 20 30] /Contents <3082ABCD> >>")
            .BuildWithXRefStream(1, compressedObjects: [5]);

        var finding = Only(Validate(bytes), PdfValidationRuleIds.SignatureDictionaryInObjectStream);

        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().Contain("lies in an object stream");
    }

    [Fact]
    public void A_dictionary_written_direct_where_no_key_leads_to_it_has_no_bytes_of_its_own()
    {
        var bytes = SignedFiles.Builder(field: $"<< /T (Parent) /Kids [<< /FT /Sig /T (Signature1) /V {SignedFiles.Dictionary()} >>] >>").BuildClassic(1);

        var finding = Only(Validate(SignedFiles.Cover(bytes, bytes.Length)), PdfValidationRuleIds.SignatureDictionaryInObjectStream);

        finding.Message.Should().Contain("is written where no key of the file leads to it");
        finding.Location.Object.Should().BeNull("a direct dictionary has no object of its own");
    }

    [Theory]
    [InlineData("[/Name /Name /Name /Name]")]
    [InlineData("[0 0 0 0]")]
    public void A_placeholder_is_information(string range)
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /ByteRange {range} /Contents <0000> >>").BuildClassic(1);

        var finding = Only(Validate(bytes), PdfValidationRuleIds.SignatureUnsignedPlaceholder);

        finding.Severity.Should().Be(PdfValidationSeverity.Information);
        finding.Remedy.Should().BeNull();
        finding.Message.Should().Contain("nothing is signed");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("4")]
    [InlineData("/Two")]
    public void A_certification_whose_level_cannot_be_read_is_a_warning(string level)
    {
        var finding = Only(Validate(SignedHistory.Signed(level)), PdfValidationRuleIds.SignaturePermissionsMalformed);

        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().StartWith("The certification declares terms that cannot be read");
    }

    [Theory]
    [InlineData("/Reference [<< /TransformMethod /DocMDP /TransformParams [1] >>]")]
    [InlineData("/Reference [<< /TransformMethod /FieldMDP >>]")]
    public void A_certification_without_a_readable_docmdp_transform_is_a_warning(string reference)
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] >> /Perms << /DocMDP 5 0 R >>").WithObject(5, SignedFiles.Dictionary(entries: reference)).BuildClassic(1);

        Only(Validate(SignedFiles.Cover(bytes, bytes.Length)), PdfValidationRuleIds.SignaturePermissionsMalformed).Message.Should().Contain("declares terms that cannot be read");
    }

    [Fact]
    public void A_second_docmdp_transform_beside_the_certification_is_a_warning()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >> /Perms << /DocMDP 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 2 >> >>]"))
            .WithObject(6, "<< /FT /Sig /T (Second) /V 7 0 R >>")
            .WithObject(7, "<< /Type /Sig /ByteRange [/A /B] /Contents <00> /Reference [<< /TransformMethod /DocMDP /TransformParams << /P 1 >> >>] >>")
            .BuildClassic(1);

        // The second signature is a placeholder too: what it declares is read all the same.
        Of(Validate(SignedFiles.Cover(bytes, bytes.Length)), PdfValidationRuleIds.SignaturePermissionsMalformed).Message
            .Should().Be("The approval signature holds a DocMDP transform beside the certification /Perms /DocMDP names: a document has one certification at most (ISO 32000-2, 12.8.2.2).");
    }

    [Fact]
    public void A_certification_no_field_holds_is_a_warning()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R] >> /Perms << /DocMDP 5 0 R >>", "<< /FT /Sig /T (Empty) >>")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 2 >> >>]"))
            .BuildClassic(1);

        Only(Validate(SignedFiles.Cover(bytes, bytes.Length)), PdfValidationRuleIds.SignaturePermissionsMalformed).Message
            .Should().Be("The certification is named by /Perms /DocMDP and held by no signature field (ISO 32000-2, 12.8.4.4).");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2")]
    public void A_lock_that_disagrees_with_its_reference_is_a_warning(string? docMdp)
    {
        var reference = (docMdp is null ? string.Empty : $"<< /TransformMethod /DocMDP /TransformParams << /P {docMdp} >> >> ")
            + "<< /TransformMethod /FieldMDP /TransformParams << /Action /Include /Fields [(b)] >> >>";
        var perms = docMdp is null ? string.Empty : "/Perms << /DocMDP 5 0 R >>";
        var bytes = SignedFiles.Builder($"/AcroForm << /Fields [4 0 R] >> {perms}", "<< /FT /Sig /T (Signature1) /V 5 0 R /Lock << /Action /Include /Fields [(a)] >> >>")
            .WithObject(5, SignedFiles.Dictionary(entries: $"/Reference [{reference}]"))
            .BuildClassic(1);

        Only(Validate(SignedFiles.Cover(bytes, bytes.Length)), PdfValidationRuleIds.SignaturePermissionsMalformed).Message
            .Should().Contain("has a field /Lock that disagrees with its FieldMDP reference");
    }

    [Fact]
    public void A_certification_after_an_approval_signature_is_a_warning()
    {
        var first = SignedHistory.Signed();
        var update = SignedHistory.Update(first, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 20 0 R]", entries: "/Perms << /DocMDP 21 0 R >> ")}
            20: << /FT /Sig /T (Certification) /V 21 0 R >>
            21: {SignedFiles.Dictionary(entries: "/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 2 >> >>]")}
            """);
        var certified = PatchLast(update, first.Length);

        var report = Validate(certified);

        // The catalog's new /Perms is itself a change no class explains, after the approval.
        Of(report, PdfValidationRuleIds.SignatureUnexplainedChange).Location.Object.Should().Be(new PdfObjectId(5, 0));
        Of(report, PdfValidationRuleIds.SignaturePermissionsMalformed).Message
            .Should().Be("The certification closes a later revision than an approval signature, where a certification shall be the document's first signature (ISO 32000-2, 12.8.2.2).");
    }

    [Fact]
    public void A_lock_a_second_field_adds_keeps_what_the_rules_read_of_the_signature()
    {
        // Field 6 hands signature 5 again with a /Lock, which the listing adds to the permissions it read through field 4:
        // the coverage's defect, the dictionary's place and the certification's unreadable terms stay with it.
        var built = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >> /Perms << /DocMDP 5 0 R >>")
            .WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 5 >> >>]"))
            .WithObject(6, "<< /FT /Sig /T (Again) /V 5 0 R /Lock << /Action /All >> >>")
            .BuildClassic(1);
        var (start, end) = SignedFiles.ContentsOf(built);
        var file = SignedFiles.Patch(built, 0, start, end, built.Length - end + 1);
        using var document = new PdfReader().Open(file);
        document.GetSignatures().Single().Permissions.Lock.Should().NotBeNull("the second field's lock was added");

        var report = Validate(file);

        var findings = SignatureFindings(report);
        findings.Select(finding => finding.RuleId).Should().BeEquivalentTo([PdfValidationRuleId.SignatureByteRangeMalformed, PdfValidationRuleId.SignaturePermissionsMalformed]);
        findings.Should().OnlyContain(finding => finding.Location.Object == new PdfObjectId(5, 0) && finding.Location.Position > 0);
        Of(report, PdfValidationRuleIds.SignaturePermissionsMalformed).Message.Should().Contain("declares terms that cannot be read");
    }

    [Fact]
    public void A_change_a_certification_forbids_is_an_error_naming_the_first_one()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}\n9: << /Producer (Second) >>");

        var finding = Only(Validate(bytes), PdfValidationRuleIds.SignatureForbiddenChange);

        finding.Severity.Should().Be(PdfValidationSeverity.Error);
        finding.Location.Object.Should().Be(new PdfObjectId(5, 0));
        // The /Info change beside the forged content is accompanied: the content breaks the certification, not the metadata (#758).
        finding.Message.Should().Be("The certification is followed by 1 change(s) its permissions forbid, the first object 7 0 R (Redefined, Other), which breaks DocMdp.");
    }

    [Fact]
    public void A_locked_field_changed_is_an_error_naming_the_field()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(fieldLock: "/Action /Include /Fields [(Name)]"), "6: " + SignedHistory.TextField("/V (Changed)"));

        Only(Validate(bytes), PdfValidationRuleIds.SignatureForbiddenChange).Message.Should().Contain("(Redefined, FormFill), which breaks FieldLock");
    }

    [Fact]
    public void An_incremental_saving_attack_after_an_approval_signature_is_a_warning()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed(), $"""
            3: {SignedHistory.Page(contents: "[7 0 R 46 0 R]")}
            46: {SignedHistory.Stream("BT (Appended) Tj ET")}
            """);

        var report = Validate(bytes);

        var finding = Only(report, PdfValidationRuleIds.SignatureUnexplainedChange);
        finding.Severity.Should().Be(PdfValidationSeverity.Warning);
        finding.Message.Should().Be("The approval signature is followed by 2 change(s) no signing, filling in, annotating or archiving explains, the first object 3 0 R (Redefined): content a viewer shows and no signature covers.");
        report.Findings.Should().NotContain(item => item.RuleId == PdfValidationRuleId.SignatureForbiddenChange, "an approval alone forbids nothing");
    }

    [Fact]
    public void A_forbidden_change_is_not_also_unexplained()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}");

        SignatureFindings(Validate(bytes)).Select(finding => finding.RuleId).Should().Equal(PdfValidationRuleId.SignatureForbiddenChange);
    }

    [Fact]
    public void The_change_rules_are_content_rules_left_out_on_request()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}");
        using var document = new PdfReader().Open(bytes);

        var report = new PdfValidator(new PdfValidatorOptions { IncludeContentRules = false }).Validate(document);

        SignatureFindings(report).Should().BeEmpty();
        report.SkippedRuleIds.Should().Contain([PdfValidationRuleId.SignatureForbiddenChange, PdfValidationRuleId.SignatureUnexplainedChange]);
    }

    [Fact]
    public void The_listing_is_kept_and_the_changes_are_not()
    {
        // The validation's listing is the document's, so GetSignatures reads nothing more after it; the classifications are
        // the validation's alone, so what the document keeps does not grow with the signatures' changes.
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}");
        using var source = new CountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        new PdfValidator().Validate(document);
        var read = source.BytesRead;

        var signature = document.GetSignatures().Single();
        source.BytesRead.Should().Be(read, "the listing is kept");

        document.ClassifyChanges(signature).Verdict.Should().Be(PdfChangeVerdict.ForbiddenChanges);
        source.BytesRead.Should().BeGreaterThan(read, "the classification is made again");
    }

    [Fact]
    public void Signatures_that_close_the_same_revision_are_classified_once()
    {
        // Two approvals over the first revision, one change after it: one classification, two findings.
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /T (Second) /V 7 0 R >>")
            .WithObject(7, SignedFiles.Dictionary())
            .BuildClassic(1);
        var signed = PatchLast(SignedFiles.Cover(bytes, bytes.Length), 0);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>")]);
        using var source = new CountingSource(updated);
        using var document = new PdfReader().Open(source, ownsSource: false);

        var report = new PdfValidator().Validate(document);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange).Should().HaveCount(2);
        var once = source.BytesRead;
        using var again = new CountingSource(updated);
        using var single = new PdfReader().Open(again, ownsSource: false);
        var first = single.GetSignatures()[0];
        var before = again.BytesRead;
        single.ClassifyChanges(first);
        var classification = again.BytesRead - before;
        classification.Should().BePositive();
        once.Should().BeLessThan(before + (2 * classification), "the second signature's classification is the first's");
    }

    [Fact]
    public void A_validation_of_a_signed_document_or_a_form_reports_its_rules_alone()
    {
        // The field walk and the history's reading run on the reader's monitor, which counts the validation's rules.
        var fields = string.Join(' ', Enumerable.Range(10, 300).Select(number => $"{number} 0 R"));
        var form = SignedHistory.Update(SignedHistory.Signed("2"), string.Join('\n', Enumerable.Range(10, 300).Select(number => $"{number}: << /FT /Tx /T (F{number}) >>"))
            + $"\n1: {SignedHistory.Catalog(fields: $"[4 0 R 6 0 R {fields}]", entries: "/Perms << /DocMDP 5 0 R >> ")}");
        var reports = new ProgressRecorder();

        using (var document = new PdfReader().Open(form))
        {
            new PdfValidator().Validate(document, reports);
        }

        var total = ValidationProfile.Structural.Rules.Count;
        reports.Reports.Should().OnlyContain(report => report.Stage == PdfProgressStage.Validating && report.Total == total);
        reports.Reports[^1].Completed.Should().Be(total);
        reports.Reports.Select(report => report.Completed).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void Past_the_classifications_a_validation_may_make_the_change_rules_are_silent_and_the_guard_says_so()
    {
        var file = TwoSignedRevisionsThenAChange();
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        // The second signature closes another revision, which the bound leaves unclassified: one finding, the first's.
        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange).Should().ContainSingle();
        var limit = document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitSignatureClassification).Subject;
        limit.Message.Should().Be("The validation classifies the changes after 1 signed revision, the oldest it must compare; the change rules do not judge 1 signature closing later ones, from this one on in the field tree's order. Raise PdfReaderLimits.MaxSignatureClassifications to read past it.");
        limit.Position.Should().BePositive();
        var inPart = Of(report, PdfValidationRuleIds.SignatureCheckedInPart);
        inPart.Severity.Should().Be(PdfValidationSeverity.Information);
        inPart.Location.Object.Should().Be(new PdfObjectId(21, 0));
        inPart.Message.Should().Be("The change rules did not judge 1 signature closing revisions past the 1 oldest they compared, as many as PdfReaderLimits.MaxSignatureClassifications lets them.");
    }

    [Fact]
    public void Within_the_classifications_a_validation_may_make_every_signed_revision_is_judged()
    {
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 2 } }).Open(TwoSignedRevisionsThenAChange());

        var report = new PdfValidator().Validate(document);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange).Should().HaveCount(2);
        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SignatureCheckedInPart);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitSignatureClassification);
    }

    [Fact]
    public void A_signature_over_the_newest_revision_spends_no_classification()
    {
        // The second signature closes the newest revision: its changes are none, and judging it compares nothing (#741).
        var file = SignRevision(SignedHistory.Signed(), "Second", 20, "[4 0 R 6 0 R 20 0 R]");
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SignatureCheckedInPart);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitSignatureClassification);
    }

    [Fact]
    public void A_revision_a_call_already_classified_spends_no_classification()
    {
        // The older signature's changes were classified by a call: the validation reuses them, and the bound of one is left
        // for the newer signature's revision (#741).
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(TwoSignedRevisionsThenAChange());
        document.ClassifyChanges(document.GetSignatures()[0]);

        var report = new PdfValidator().Validate(document);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange).Should().HaveCount(2);
        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SignatureCheckedInPart);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitSignatureClassification);
    }

    [Fact]
    public void Signatures_that_share_a_revision_a_call_classified_are_all_judged_from_it()
    {
        var bytes = SignedFiles.Builder("/AcroForm << /Fields [4 0 R 6 0 R] >>")
            .WithObject(5, SignedFiles.Dictionary())
            .WithObject(6, "<< /FT /Sig /T (Second) /V 7 0 R >>")
            .WithObject(7, SignedFiles.Dictionary())
            .BuildClassic(1);
        var signed = PatchLast(SignedFiles.Cover(bytes, bytes.Length), 0);
        var updated = TestPdfBuilder.AppendIncrementalUpdate(signed, 1, [(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>")]);
        var forged = SignRevision(updated, "Third", 30, "[4 0 R 6 0 R 30 0 R]");
        forged = SignedHistory.Update(forged, "9: << /Producer (Last) >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(forged);
        document.ClassifyChanges(document.GetSignatures()[0]);

        var report = new PdfValidator().Validate(document);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange).Should().HaveCount(2, "both signatures of the first revision are judged from the kept classification");
        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SignatureCheckedInPart);
    }

    [Fact]
    public void A_classification_past_the_content_rules_bound_is_not_judged()
    {
        // The content stream is rewritten under the same filter: telling a change from a recompression decodes it, which the
        // content rules' bound, spent by the stream rules, refuses — the signature is left unjudged, never read as forged (#740).
        var signed = SignedHistory.Signed("1", extraObjects: $"7: {SignedHistory.Stream("425420285369676E6564207465787429205466204554>", "/Filter /ASCIIHexDecode")}");
        var bytes = SignedHistory.Update(signed, $"7: {SignedHistory.Stream("42 54 20 28 53 69 67 6E 65 64 20 74 65 78 74 29 20 54 66 20 45 54>", "/Filter /ASCIIHexDecode")}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1 } }).Open(bytes);

        var report = new PdfValidator().Validate(document);

        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SignatureForbiddenChange);
        Of(report, PdfValidationRuleIds.SignatureCheckedInPart).Message.Should().Be(
            "The change rules did not judge 1 signature whose changes they would have told by decoding past PdfReaderLimits.MaxContentCheckLength.");
        document.Diagnostics.Should().ContainSingle(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    [Fact]
    public void A_verdict_on_streams_whose_filter_is_written_apart_is_not_reused_for_another_revision()
    {
        // Stream 7's /Filter is object 10, which the second revision redefines: the same bytes decode otherwise in each
        // signed revision's view, so the verdict for the first signature does not serve the second (#740).
        var signed = SignedHistory.Signed(extraObjects: $"""
            7: {SignedHistory.Stream(Hex, "/Filter 10 0 R")}
            10: /ASCIIHexDecode
            """);
        var second = PatchLast(
            SignedHistory.Update(signed, $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 20 0 R]")}
                10: /ASCII85Decode
                20: << /FT /Sig /T (Second) /V 21 0 R >>
                21: {SignedFiles.Dictionary()}
                """),
            signed.Length);
        var rewritten = SignedHistory.Update(second, $"7: {SignedHistory.Stream(Ascii85, "/Filter 10 0 R")}");

        var report = Validate(rewritten);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange)
            .Select(finding => finding.Location.Object).Should().BeEquivalentTo([new PdfObjectId(5, 0), new PdfObjectId(21, 0)]);
    }

    [Fact]
    public void A_recompressed_stream_two_signed_revisions_precede_is_decoded_once_and_no_change()
    {
        var signed = SignRevision(
            SignedHistory.Signed(extraObjects: $"7: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}"), "Second", 20, "[4 0 R 6 0 R 20 0 R]");
        var bytes = SignedHistory.Update(signed, $"7: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}");

        // The bound holds the stream rules' decoding of the newest stream and one decoding of the pair: the second signature's
        // classification is served the first's verdict, or it would be refused.
        var bound = SpacedHex.Length + Decoded.Length + Hex.Length + SpacedHex.Length + (2 * Decoded.Length);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = bound } }).Open(bytes);
        var report = new PdfValidator().Validate(document);

        SignatureFindings(report).Should().BeEmpty();
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_change_rules_report_the_content_bound_where_the_stream_rules_stayed_within_it(bool throwOnLimit)
    {
        // Two rewritten streams; the stream rules decode both within the bound, and the classification of the first revision,
        // which two signatures close, decodes one pair past it: the second pair is refused, both signatures left unjudged,
        // and the signature of the middle revision is left out by MaxSignatureClassifications (#740, #741).
        var page = SignedHistory.Page(contents: "[7 0 R 11 0 R]");
        var first = SignedHistory.Signed(extraObjects: $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 12 0 R]")}
            3: {page}
            7: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}
            11: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}
            12: << /FT /Sig /T (Twin) /V 13 0 R >>
            13: {SignedFiles.Dictionary()}
            """);
        first = PatchLast(first, 0);
        var middle = SignRevision(first, "Middle", 20, "[4 0 R 6 0 R 12 0 R 20 0 R]");
        var rewritten = SignedHistory.Update(middle, $"""
            7: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}
            11: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}
            """);
        var streamRules = 2 * (SpacedHex.Length + Decoded.Length);
        using var document = new PdfReader(new PdfReaderOptions
        {
            ThrowOnLimit = throwOnLimit,
            // Thrown, the classifications' own bound would stop the validation first: it is left at its default there.
            Limits = PdfReaderLimits.Default with { MaxContentCheckLength = streamRules + 1, MaxSignatureClassifications = throwOnLimit ? 100 : 1 },
        }).Open(rewritten);

        if (throwOnLimit)
        {
            var validating = () => new PdfValidator().Validate(document);
            validating.Should().Throw<PdfLimitExceededException>().Which.LimitName.Should().Be(nameof(PdfReaderLimits.MaxContentCheckLength));
            return;
        }

        var report = new PdfValidator().Validate(document);

        var limit = document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck).Should().ContainSingle().Subject;
        limit.Message.Should().Contain("the change rules did not decode a stream the revisions after a signature rewrite");
        var inPart = Of(report, PdfValidationRuleIds.SignatureCheckedInPart);
        inPart.Location.Object.Should().Be(new PdfObjectId(5, 0), "the first signature the listing gives");
        inPart.Message.Should().Be(
            "The change rules did not judge 1 signature closing revisions past the 1 oldest they compared, as many as PdfReaderLimits.MaxSignatureClassifications lets them, nor 2 signatures whose changes they would have told by decoding past PdfReaderLimits.MaxContentCheckLength.");
        report.Findings.Should().NotContain(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange || finding.RuleId == PdfValidationRuleId.SignatureForbiddenChange);
    }

    [Fact]
    public void The_content_bound_is_spent_once_what_was_decoded_reaches_it()
    {
        // The bound holds the stream rules' decodings and exactly one pair: the second pair, met with the bound reached, is
        // refused (#740).
        var page = SignedHistory.Page(contents: "[7 0 R 11 0 R]");
        var signed = SignedHistory.Signed(extraObjects: $"""
            3: {page}
            7: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}
            11: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}
            """);
        var bytes = SignedHistory.Update(signed, $"""
            7: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}
            11: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}
            """);
        var bound = (2 * (SpacedHex.Length + Decoded.Length)) + Hex.Length + SpacedHex.Length + (2 * Decoded.Length);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = bound } }).Open(bytes);

        var report = new PdfValidator().Validate(document);

        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.SignatureCheckedInPart);
    }

    [Fact]
    public void A_content_bound_the_stream_rules_reached_is_reported_once()
    {
        // Two streams: the stream rules decode the first, reach the bound and report it; the classification is refused, and
        // reports nothing more (#740).
        var page = SignedHistory.Page(contents: "[7 0 R 11 0 R]");
        var signed = SignedHistory.Signed(extraObjects: $"""
            3: {page}
            7: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}
            11: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}
            """);
        var bytes = SignedHistory.Update(signed, $"7: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1 } }).Open(bytes);

        var report = new PdfValidator().Validate(document);

        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.SignatureCheckedInPart);
        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitContentCheck).Should().ContainSingle();
    }

    [Theory]
    [InlineData("an encrypted document")]
    [InlineData("an unreliable history")]
    public void Classifications_that_compare_nothing_spend_nothing(string what)
    {
        // Every signed revision of such a document is not analyzed: none is weighed against a bound of one (#741).
        var file = what == "an encrypted document"
            ? SignedHistory.Update(
                SignRevision(SignedHistory.Signed(), "Second", 20, "[4 0 R 6 0 R 20 0 R]"),
                "9: << /Producer (Last) >>\n40: " + SecurityRuleTests.Rc4,
                trailer: "/Info 9 0 R /Encrypt 40 0 R " + SecurityRuleTests.IdEntry)
            : Unreliable(SignedHistory.Update(SignRevision(SignedHistory.Signed(), "Second", 20, "[4 0 R 6 0 R 20 0 R]"), "9: << /Producer (Last) >>"));
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false, ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(file);
        var history = document.GetRevisions();
        (what == "an encrypted document" ? document.IsEncrypted : !history.IsReliable).Should().BeTrue(what);

        var validating = () => new PdfValidator().Validate(document);

        validating.Should().NotThrow(what);
    }

    [Fact]
    public void A_signature_whose_classification_decodes_nothing_is_judged_past_the_content_bound()
    {
        // The second revision recompresses stream 7 and is signed; the third changes the page. The first signature's
        // classification would decode the rewritten pair past the bound and is refused; the second's compares stream 7 with
        // itself, decodes nothing, and is judged (#740).
        var signed = SignedHistory.Signed(extraObjects: $"7: {SignedHistory.Stream(Hex, "/Filter /ASCIIHexDecode")}");
        var second = PatchLast(
            SignedHistory.Update(signed, $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 20 0 R]")}
                7: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}
                20: << /FT /Sig /T (Second) /V 21 0 R >>
                21: {SignedFiles.Dictionary()}
                """),
            signed.Length);
        var changed = SignedHistory.Update(second, $"3: {SignedHistory.Page(contents: "[7 0 R 46 0 R]")}\n46: {SignedHistory.Stream("BT (Appended) Tj ET")}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 1 } }).Open(changed);

        var report = new PdfValidator().Validate(document);

        Of(report, PdfValidationRuleIds.SignatureUnexplainedChange).Location.Object.Should().Be(new PdfObjectId(21, 0));
        Of(report, PdfValidationRuleIds.SignatureCheckedInPart).Message.Should().Contain("1 signature whose changes");
    }

    [Fact]
    public void A_verdict_on_data_one_view_reads_otherwise_is_not_reused()
    {
        // Stream 7 declares a /Length of 6 that its endstream does not confirm. The first revision's view finds the keyword
        // and reads the 45 bytes; the second, signed, places object 50 ten bytes into the data, so its view keeps the length
        // declared. The verdict on the first reading — the same text recompressed — does not serve the second (#740).
        var signed = SignedHistory.Signed(extraObjects: $"7: << /Filter /ASCIIHexDecode /Length 6 >>\\nstream\\n{Hex}\\nendstream");
        var dataAt = Encoding.Latin1.GetString(signed).IndexOf(Hex, StringComparison.Ordinal);
        var update = Encoding.Latin1.GetString(SignedHistory.Update(signed, $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 20 0 R]")}
            20: << /FT /Sig /T (Second) /V 21 0 R >>
            21: {SignedFiles.Dictionary()}
            50: (inside)
            """));
        var row = update.LastIndexOf("50 1\n", StringComparison.Ordinal) + "50 1\n".Length;
        update = update[..row] + (dataAt + 10).ToString("D10", CultureInfo.InvariantCulture) + update[(row + 10)..];
        var second = PatchLast(Encoding.Latin1.GetBytes(update), signed.Length);
        var rewritten = SignedHistory.Update(second, $"7: {SignedHistory.Stream(SpacedHex, "/Filter /ASCIIHexDecode")}");

        var report = Validate(rewritten);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange)
            .Select(finding => finding.Location.Object).Should().Contain(new PdfObjectId(21, 0));
    }

    [Fact]
    public void A_verdict_on_data_whose_end_one_view_hides_is_not_reused()
    {
        // Stream 7's /Length is object 10, which the second, signed revision rewrites as an array longer than an object may
        // be: in its view the length is a guard's, the end hidden, and the truncated deflate body's running out says nothing;
        // in the first revision's view it is reported. The newest revision recompresses what the second view decodes: a
        // recompression after the second signature, whatever the first one's verdict (#740).
        var text = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("BT (Signed text) Tj ET ", 40)));
        var truncated = Zlib(text)[..^20];
        var filler = new string('A', truncated.Length);
        var signed = Fill(
            SignedHistory.Signed(extraObjects: $"7: << /Filter /FlateDecode /Length 10 0 R >>\\nstream\\n{filler}\\nendstream\n10: {truncated.Length}"),
            filler,
            truncated);
        var array = string.Join(' ', Enumerable.Range(0, 300).Select(index => index.ToString(CultureInfo.InvariantCulture)));
        var second = PatchLast(
            SignedHistory.Update(signed, $"""
                1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 20 0 R]")}
                10: [{array}]
                20: << /FT /Sig /T (Second) /V 21 0 R >>
                21: {SignedFiles.Dictionary()}
                """),
            signed.Length);
        var options = new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 600 } };
        byte[] decoded;

        using (var document = new PdfReader(options).Open(second))
        {
            using var view = document.GetRevisions().Revisions[1].Open();
            var stream = (PdfStream)view.GetObject(7)!;
            stream.Data.EndHidden.Should().BeTrue("the second revision's view reads the length as a guard's");
            decoded = stream.Decode(new Diagnostics.PdfDiagnostics()).ToArray();
        }

        var recompressed = Zlib(decoded);
        var placeholder = new string('B', recompressed.Length);
        var rewritten = Fill(
            SignedHistory.Update(second, $"7: << /Filter /FlateDecode /Length {recompressed.Length} >>\\nstream\\n{placeholder}\\nendstream"),
            placeholder,
            recompressed);
        using var newest = new PdfReader(options).Open(rewritten);

        var report = new PdfValidator().Validate(newest);

        report.Findings.Where(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange)
            .Select(finding => finding.Location.Object).Should().NotContain(new PdfObjectId(21, 0));
    }

    [Theory]
    [InlineData("/Filter [/ASCIIHexDecode] /DecodeParms [null]")]
    [InlineData("/Filter /ASCIIHexDecode /DecodeParms << /Unused [1 2] >>")]
    public void A_recompressed_stream_whose_decoding_entries_are_written_direct_takes_a_kept_verdict(string entries)
    {
        // Filters and parameters written direct, in arrays and dictionaries, refer to nothing: two signed revisions compare
        // the same pair, and the second takes the first's verdict within a bound that holds one decoding of it (#740).
        var signed = SignRevision(SignedHistory.Signed(extraObjects: $"7: {SignedHistory.Stream(Hex, entries)}"), "Second", 20, "[4 0 R 6 0 R 20 0 R]");
        var bytes = SignedHistory.Update(signed, $"7: {SignedHistory.Stream(SpacedHex, entries)}");
        var bound = SpacedHex.Length + Decoded.Length + Hex.Length + SpacedHex.Length + (2 * Decoded.Length);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = bound } }).Open(bytes);

        var report = new PdfValidator().Validate(document);

        SignatureFindings(report).Should().BeEmpty(entries);
    }

    [Fact]
    public void Within_the_content_rules_bound_a_recompressed_stream_is_no_change()
    {
        var signed = SignedHistory.Signed("1", extraObjects: $"7: {SignedHistory.Stream("425420285369676E6564207465787429205466204554>", "/Filter /ASCIIHexDecode")}");
        var bytes = SignedHistory.Update(signed, $"7: {SignedHistory.Stream("42 54 20 28 53 69 67 6E 65 64 20 74 65 78 74 29 20 54 66 20 45 54>", "/Filter /ASCIIHexDecode")}");

        var report = Validate(bytes);

        SignatureFindings(report).Should().BeEmpty();
    }

    [Fact]
    public void The_oldest_signed_revision_is_classified_first_whatever_the_field_order()
    {
        // The field tree lists the newer signature first; the changes after the older one hold every later change, the
        // forgery among them, and the bound spends itself on that one (#741).
        var signed = SignedHistory.Signed();
        var file = SignedHistory.Update(
            SignRevision(SignRevision(signed, "Middle", 20, "[20 0 R 4 0 R 6 0 R]"), "Last", 30, "[30 0 R 20 0 R 4 0 R 6 0 R]"),
            $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        Of(report, PdfValidationRuleIds.SignatureUnexplainedChange).Location.Object.Should().Be(new PdfObjectId(5, 0));
        Of(report, PdfValidationRuleIds.SignatureCheckedInPart).Message.Should().Contain("2 signatures closing revisions past the 1 oldest");
    }

    [Fact]
    public void The_classification_guard_is_reported_once_however_many_signatures_it_leaves()
    {
        var file = SignRevision(TwoSignedRevisionsThenAChange(), "Third", 30, "[4 0 R 6 0 R 20 0 R 30 0 R]");
        file = SignedHistory.Update(file, "9: << /Producer (Last) >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(file);

        new PdfValidator().Validate(document);

        document.Diagnostics.Where(entry => entry.Code == PdfDiagnosticCode.LimitSignatureClassification).Should().ContainSingle();
    }

    [Fact]
    public void The_classification_guard_counts_the_revisions_it_classified()
    {
        var file = SignedHistory.Update(SignRevision(TwoSignedRevisionsThenAChange(), "Third", 30, "[4 0 R 6 0 R 20 0 R 30 0 R]"), "9: << /Producer (Last) >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 2 } }).Open(file);

        new PdfValidator().Validate(document);

        document.Diagnostics.Single(entry => entry.Code == PdfDiagnosticCode.LimitSignatureClassification).Message
            .Should().StartWith("The validation classifies the changes after 2 signed revisions, the oldest it must compare; the change rules do not judge 1 signature");
    }

    [Fact]
    public void A_classification_a_call_kept_is_the_one_the_validation_judges()
    {
        var bytes = SignedHistory.Update(SignedHistory.Signed("1"), $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}");
        using var source = new CountingSource(bytes);
        using var document = new PdfReader().Open(source, ownsSource: false);
        document.ClassifyChanges(document.GetSignatures().Single());
        var read = source.BytesRead;

        var report = new PdfValidator().Validate(document);

        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.SignatureForbiddenChange);
        using var fresh = new CountingSource(bytes);
        using var other = new PdfReader().Open(fresh, ownsSource: false);
        other.GetSignatures();
        new PdfValidator().Validate(other);
        (source.BytesRead - read).Should().BeLessThan(fresh.BytesRead, "the validation read no classification again");
    }

    [Fact]
    public void A_signature_that_closes_no_revision_spends_no_classification()
    {
        // A placeholder closes no revision, and is not analyzed whatever the bound: the guard weighs signed revisions alone.
        var file = SignedHistory.Update(
            SignedHistory.Signed(),
            $"""
            1: {SignedHistory.Catalog(fields: "[4 0 R 6 0 R 20 0 R]")}
            20: << /FT /Sig /T (Reserved) /V 21 0 R >>
            21: << /Type /Sig /ByteRange [0 0 0 0] /Contents <00> >>
            7: {SignedHistory.Stream("BT (Forged) Tj ET")}
            """);
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(file);

        var report = new PdfValidator().Validate(document);

        report.Findings.Should().Contain(finding => finding.RuleId == PdfValidationRuleId.SignatureUnexplainedChange);
        document.Diagnostics.Should().NotContain(entry => entry.Code == PdfDiagnosticCode.LimitSignatureClassification);
    }

    [Fact]
    public void The_classification_guard_throws_when_the_caller_asked_for_it()
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnLimit = true, Limits = PdfReaderLimits.Default with { MaxSignatureClassifications = 1 } }).Open(
            TwoSignedRevisionsThenAChange());

        var validating = () => new PdfValidator().Validate(document);

        validating.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitSignatureClassification);
    }

    [Fact]
    public void The_classification_guard_takes_a_positive_count_and_bounds_nothing_unbounded()
    {
        var zero = () => PdfReaderLimits.Default with { MaxSignatureClassifications = 0 };

        zero.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(PdfReaderLimits.MaxSignatureClassifications));
        PdfReaderLimits.Default.MaxSignatureClassifications.Should().Be(100);
        PdfReaderLimits.Unbounded.MaxSignatureClassifications.Should().Be(int.MaxValue);
    }

    [Fact]
    public void A_field_name_the_file_writes_is_never_quoted()
    {
        var bytes = SignedFiles.Builder(field: "<< /FT /Sig /T <FEFF00E4000A> /V 5 0 R >>")
            .WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0 0 0 0] /Contents <00> >>").BuildClassic(1);

        Only(Validate(bytes), PdfValidationRuleIds.SignatureUnsignedPlaceholder).Message.Should().MatchRegex("^[ -~]+$");
    }

    [Fact]
    public void A_docmdp_transform_no_perms_names_certifies_nothing()
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary(entries: "/Reference [<< /TransformMethod /DocMDP /TransformParams << /P 2 >> >>]")).BuildClassic(1);

        Only(Validate(SignedFiles.Cover(bytes, bytes.Length)), PdfValidationRuleIds.SignaturePermissionsMalformed).Message
            .Should().Be("The approval signature holds a DocMDP transform that no /Perms /DocMDP names: it certifies nothing (ISO 32000-2, 12.8.2.2).");
    }

    [Fact]
    public void A_signature_named_by_perms_alone_is_named_by_its_kind()
    {
        var bytes = SignedFiles.Builder("/Perms << /UR3 5 0 R >>").WithObject(5, $"<< {SignedFiles.Head} /ByteRange [0 0 0 0] /Contents <00> >>").BuildClassic(1);

        Only(Validate(bytes), PdfValidationRuleIds.SignatureUnsignedPlaceholder).Message.Should().StartWith("The usage-rights signature is a placeholder");
    }

    private static byte[] Zlib(byte[] data)
    {
        using var output = new MemoryStream();

        using (var deflate = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Writes <paramref name="data"/> over <paramref name="placeholder"/>, of its length, in <paramref name="file"/>.</summary>
    private static byte[] Fill(byte[] file, string placeholder, byte[] data)
    {
        var at = Encoding.Latin1.GetString(file).IndexOf(placeholder, StringComparison.Ordinal);
        var filled = (byte[])file.Clone();
        data.CopyTo(filled, at);
        return filled;
    }

    /// <summary>Points the newest startxref past the file's end, so that the index is rebuilt and the history unreliable.</summary>
    private static byte[] Unreliable(byte[] file)
    {
        var text = Encoding.Latin1.GetString(file);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var end = text.IndexOf('\n', at);
        return Encoding.Latin1.GetBytes(text[..at] + "9" + text[at..end] + text[end..]);
    }

    /// <summary>An approval over the first revision, another over the second, then an update that changes the page.</summary>
    private static byte[] TwoSignedRevisionsThenAChange() =>
        SignedHistory.Update(SignRevision(SignedHistory.Signed(), "Second", 20, "[4 0 R 6 0 R 20 0 R]"), $"7: {SignedHistory.Stream("BT (Forged) Tj ET")}");

    /// <summary>Appends a revision that adds field <paramref name="number"/>, signed by the next object over that revision.</summary>
    private static byte[] SignRevision(byte[] file, string name, int number, string fields) =>
        PatchLast(
            SignedHistory.Update(file, $"""
                1: {SignedHistory.Catalog(fields: fields)}
                {number}: << /FT /Sig /T ({name}) /V {number + 1} 0 R >>
                {number + 1}: {SignedFiles.Dictionary()}
                """),
            file.Length);

    /// <summary>The text "BT (Signed text) Tf ET", which every encoding below decodes to.</summary>
    private const string Decoded = "BT (Signed text) Tf ET";

    /// <summary><see cref="Decoded"/> in hexadecimal, digits only.</summary>
    private const string Hex = "425420285369676E6564207465787429205466204554>";

    /// <summary><see cref="Decoded"/> in hexadecimal, a space between bytes: the same data recompressed.</summary>
    private const string SpacedHex = "42 54 20 28 53 69 67 6E 65 64 20 74 65 78 74 29 20 54 66 20 45 54>";

    /// <summary><see cref="Decoded"/> in ASCII85.</summary>
    private const string Ascii85 = "6<#'U;e]l^ARlp*AU&;G+B2qq78s~>";

    /// <summary>A field packed in an object stream, which is legal, whose signature dictionary is written in the file's own bytes.</summary>
    private static byte[] FieldInObjectStream()
    {
        var bytes = SignedFiles.Builder().WithObject(5, SignedFiles.Dictionary()).BuildWithXRefStream(1, compressedObjects: [4]);
        return SignedFiles.Cover(bytes, bytes.Length);
    }

    /// <summary>A dictionary whose <c>/Contents</c>, of lower-case digits, comes before its <c>/ByteRange</c>: both legal, both rare.</summary>
    private static byte[] ContentsBeforeRange()
    {
        var bytes = SignedFiles.Builder().WithObject(5, $"<< {SignedFiles.Head} /Contents <3082abcd> /ByteRange {SignedFiles.RangeSlot} >>").BuildClassic(1);
        var text = Encoding.Latin1.GetString(bytes);
        var start = text.IndexOf("<3082abcd>", StringComparison.Ordinal);
        var end = start + "<3082abcd>".Length;
        return SignedFiles.Patch(bytes, 0, start, end, bytes.Length - end);
    }

    private static byte[] UsageRightsOfPdf15() =>
        SignedFiles.Builder("/Perms << /UR 5 0 R >>").WithObject(5, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.sha1 /Contents <3082ABCD> >>").BuildClassic(1);

    /// <summary>Patches the last range slot of <paramref name="bytes"/> to cover the revision that starts at <paramref name="from"/>'s end, up to the file's end.</summary>
    private static byte[] PatchLast(byte[] bytes, int from)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var slot = text.LastIndexOf("/ByteRange [", StringComparison.Ordinal) + "/ByteRange ".Length;
        slot.Should().BeGreaterThan(from);
        var start = text.IndexOf('<', text.IndexOf("/Contents", slot, StringComparison.Ordinal));
        var end = text.IndexOf('>', start) + 1;
        var values = string.Create(CultureInfo.InvariantCulture, $"[{0:D10} {start:D10} {end:D10} {bytes.Length - end:D10}]");
        var patched = (byte[])bytes.Clone();
        Encoding.ASCII.GetBytes(values).CopyTo(patched, slot);
        return patched;
    }

    private static PdfValidationReport Validate(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        return new PdfValidator().Validate(document);
    }

    private static List<PdfValidationFinding> SignatureFindings(PdfValidationReport report) =>
        [.. report.Findings.Where(finding => finding.RuleId.Value.StartsWith("signature.", StringComparison.Ordinal))];

    /// <summary>The one finding of <paramref name="ruleId"/> in the report.</summary>
    private static PdfValidationFinding Of(PdfValidationReport report, string ruleId)
    {
        report.Findings.Where(finding => finding.RuleId.Value == ruleId).Should().ContainSingle($"one finding of {ruleId}, among: {string.Join("; ", report.Findings)}");
        return report.Findings.First(finding => finding.RuleId.Value == ruleId);
    }

    /// <summary>The one signature finding of the report, of <paramref name="ruleId"/>.</summary>
    private static PdfValidationFinding Only(PdfValidationReport report, string ruleId)
    {
        var findings = SignatureFindings(report);
        findings.Should().ContainSingle($"one signature finding, of {ruleId}, among: {string.Join("; ", report.Findings)}");
        findings[0].RuleId.Should().Be(PdfValidationRuleId.Create(ruleId));
        return findings[0];
    }
}
