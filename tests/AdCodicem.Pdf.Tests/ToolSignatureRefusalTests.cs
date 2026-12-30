using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What the tool says a refused signed document can be written with: the options of the verb, one by one what they do, and none of the
/// library's members, which its user does not have.
/// </summary>
public sealed class ToolSignatureRefusalTests
{
    private const string Insist = "Pass --allow-invalidating-signatures to write it anyway";

    /// <summary>The verbs that have <c>--incremental</c>, each with an edit.</summary>
    public static TheoryData<string> Verbs => ["attachments", "bates", "normalize", "outline", "pages", "stamp"];

    [Theory]
    [MemberData(nameof(Verbs))]
    public void An_approval_signature_is_kept_by_the_option_the_refusal_names(string verb)
    {
        using var directory = new TempDirectory();
        var signed = Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf");

        var refused = ToolRun.Of(Edit(directory, verb, signed));
        var kept = ToolRun.Of([.. Edit(directory, verb, signed), "--incremental"]);

        ShouldBeRefused(refused, "Pass --incremental to keep what is signed, or --allow-invalidating-signatures to write it anyway.");
        kept.ExitCode.Should().Be(ToolExitCode.Success, kept.Error);
    }

    /// <summary>The certification that permits most, annotations included, refuses each edit as an update too: the refusal does not name it.</summary>
    [Theory]
    [MemberData(nameof(Verbs))]
    public void A_certification_is_not_said_to_be_kept(string verb)
    {
        using var directory = new TempDirectory();
        var certified = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p3-annotated.pdf");

        var refused = ToolRun.Of(Edit(directory, verb, certified));
        var update = ToolRun.Of([.. Edit(directory, verb, certified), "--incremental"]);
        var insisted = ToolRun.Of([.. Edit(directory, verb, certified), "--allow-invalidating-signatures"]);

        ShouldBeRefused(refused, $"{Insist}: the document is certified, and its certification may refuse the change with --incremental too.");
        ShouldBeRefused(update, $"{Insist}.");
        insisted.ExitCode.Should().Be(ToolExitCode.Success, insisted.Error);
    }

    /// <summary>An edit that changes nothing of the file breaks no certification as an update, so that the refusal does not say it would.</summary>
    [Fact]
    public void A_certification_is_said_to_refuse_an_update_as_a_possibility()
    {
        using var directory = new TempDirectory();
        string[] arguments = ["normalize", Corpus.PathOf("documents/signed/pyhanko-contract-certified-p3-annotated.pdf"), "-o", Path.Combine(directory.Path, "out.pdf"), "--flatten-rotation"];

        ShouldBeRefused(ToolRun.Of(arguments), $"{Insist}: the document is certified, and its certification may refuse the change with --incremental too.");
        ToolRun.Of([.. arguments, "--incremental"]).ExitCode.Should().Be(ToolExitCode.Success);
    }

    /// <summary>A lock refuses this edit as an update too, so that the refusal does not promise the option keeps what is signed.</summary>
    [Fact]
    public void A_field_lock_is_said_to_refuse_an_update_as_a_possibility()
    {
        using var directory = new TempDirectory();
        string[] arguments = ["pages", Corpus.PathOf("documents/signed/pyhanko-contract-locked-field-changed.pdf"), "-o", Path.Combine(directory.Path, "out.pdf"), "remove", "1"];

        ShouldBeRefused(
            ToolRun.Of(arguments),
            "Pass --incremental to keep what is signed, unless a field lock refuses the change, or --allow-invalidating-signatures to write it anyway.");
        ShouldBeRefused(ToolRun.Of([.. arguments, "--incremental"]), $"{Insist}.");
    }

    /// <summary>A signature not made yet locks nothing, and one whose listing meets a limit may lock anything.</summary>
    [Fact]
    public void What_may_refuse_an_update_is_read_from_the_signatures_made()
    {
        var exception = new PdfSignatureInvalidationException("Refused.");
        var unread = Substitute.For<IPdfDocument>();
        unread.GetSignatures().ReturnsForAnyArgs(_ => throw new PdfException("Not read."));
        var bytes = OutputVersionTests.Minimal("/AcroForm << /Fields [4 0 R] >>")
            .WithObject(4, "<< /FT /Sig /T (S) /V 5 0 R /Lock << /Action /All >> >>")
            .WithObject(5, $"<< /Type /Sig /ByteRange [0 0 0 0] /Contents <{new string('0', 64)}> >>")
            .BuildClassic(1);
        using var placeholder = new PdfReader().Open(bytes);

        SignatureRefusals.OfFullRewrite(exception, unread).Remedy.Should().Be(
            "Pass --incremental to keep what is signed, unless a permission of the signatures refuses the change, or --allow-invalidating-signatures to write it anyway.");
        placeholder.GetSignatures().Should().ContainSingle().Which.Coverage.Should().Be(PdfSignatureCoverage.Placeholder);
        SignatureRefusals.OfFullRewrite(exception, placeholder).Remedy.Should().Be(
            "Pass --incremental to keep what is signed, or --allow-invalidating-signatures to write it anyway.");
    }

    [Theory]
    [InlineData("damaged/pyhanko-contract-signed-update-size-wrong.pdf", "")]
    [InlineData("signed/pyhanko-contract-locked-field-changed.pdf", ", unless a field lock refuses the change")]
    [InlineData("signed/pyhanko-contract-certified-p3-annotated.pdf", ", unless the certification refuses the change")]
    public void A_rebuild_s_refusal_names_the_conservative_repair_first(string file, string unless)
    {
        using var directory = new TempDirectory();
        string[] arguments = ["repair", Corpus.PathOf($"documents/{file}"), "-o", Path.Combine(directory.Path, "out.pdf"), "--mode"];

        ShouldBeRefused(
            ToolRun.Of([.. arguments, "rebuild"]),
            $"Pass --mode conservative to keep what is signed{unless}, or --allow-invalidating-signatures to write it anyway.");
        ToolRun.Of([.. arguments, "conservative"]).ExitCode.Should().BeOneOf(ToolExitCode.Success, ToolExitCode.Findings);
    }

    [Fact]
    public void A_signed_part_the_plan_refuses_is_said_to_be_the_plan_s()
    {
        using var directory = new TempDirectory();
        var plan = Path.Combine(directory.Path, "plan.json");
        var signed = Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf");
        string[] arguments = ["merge", signed, "-o", Path.Combine(directory.Path, "out.pdf"), "--plan", plan];
        var remedy = $"{plan}: signedParts is refuse; carryUnsigned copies the pages without the signature, attachOriginal attaches the signed file as well.";

        File.WriteAllText(plan, """{ "signedParts": "refuse" }""");
        ShouldBeRefused(ToolRun.Of(arguments), remedy);
        ShouldBeRefused(ToolRun.Of([.. arguments, "--allow-invalidating-signatures"]), remedy);
        arguments[1] = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf");
        ShouldBeRefused(ToolRun.Of(arguments), $"{Insist}.");
        ShouldBeRefused(ToolRun.Of([.. arguments, "--allow-invalidating-signatures"]), remedy);

        File.WriteAllText(plan, """{ "signedParts": "carryUnsigned" }""");
        ToolRun.Of([.. arguments, "--allow-invalidating-signatures"]).ExitCode.Should().Be(ToolExitCode.Success);
    }

    [Theory]
    [InlineData(1, "1st")]
    [InlineData(2, "2nd")]
    [InlineData(3, "3rd")]
    [InlineData(4, "4th")]
    [InlineData(11, "11th")]
    [InlineData(13, "13th")]
    [InlineData(22, "22nd")]
    [InlineData(112, "112th")]
    public void A_document_among_those_merged_is_named_by_its_place_counted_from_1(int place, string ordinal)
    {
        using var directory = new TempDirectory();
        string[] arguments =
        [
            "merge", .. Enumerable.Repeat(Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf"), place - 1),
            Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf"),
            Corpus.PathOf("documents/signed/pyhanko-contract-fr-signed.pdf"), "-o", Path.Combine(directory.Path, "out.pdf"),
        ];

        var refused = ToolRun.Of(arguments);

        ShouldBeRefused(refused, $"{Insist}.");
        refused.Error.Should().StartWith($"adpdf: refused: The pages of the {ordinal} document given are certified");
    }

    [Fact]
    public void A_certified_part_is_refused_without_the_library_s_policy()
    {
        using var directory = new TempDirectory();
        var certified = Corpus.PathOf("documents/signed/pyhanko-contract-certified-p2-annotated.pdf");

        ShouldBeRefused(ToolRun.Of("merge", certified, "-o", Path.Combine(directory.Path, "out.pdf")), $"{Insist}.");
    }

    /// <summary>What the message of an update says after its remedy, of a comparison a limit cut, is no option's and stays.</summary>
    [Fact]
    public void What_a_message_says_after_the_remedy_stays()
    {
        var refusal = SignatureRefusals.Of(new PdfSignatureInvalidationException(
            "The update breaks a lock: leave the change out, or set PdfSignaturePolicy.AllowInvalidatingSignatures to write it all the same. A note."));

        (refusal.Message, refusal.Remedy).Should().Be(("The update breaks a lock. A note.", $"{Insist}."));
        SignatureRefusals.Of(new PdfSignatureInvalidationException("Another.")).Message.Should().Be("Another.");
    }

    private static void ShouldBeRefused(ToolRun run, string remedy)
    {
        run.ExitCode.Should().Be(ToolExitCode.Refused, run.Error);
        var lines = run.Error.Split('\n');
        lines.Should().HaveCount(3);
        lines[0].Should().StartWith("adpdf: refused: ").And.EndWith(".").And.NotMatchRegex(@"\bPdf[A-Z]");
        lines[1].Should().Be(remedy);
    }

    private static string[] Edit(TempDirectory directory, string verb, string input)
    {
        var output = Path.Combine(directory.Path, $"out{Directory.GetFileSystemEntries(directory.Path).Length}");

        switch (verb)
        {
            case "attachments":
                return ["attachments", input, "add", ToolRun.WriteFile(directory, "data"u8.ToArray()), "-o", output];
            case "bates":
                return ["bates", input, "-o", output, "--prefix", "A", "--digits", "2"];
            case "normalize":
                return ["normalize", input, "-o", output, "--fit", "letter"];
            case "outline":
                var outline = Path.Combine(directory.Path, "outline.json");
                File.WriteAllText(outline, """{ "version": 1, "items": [{ "title": "One", "page": 1 }] }""");
                return ["outline", input, "import", outline, "-o", output];
            case "pages":
                return ["pages", input, "-o", output, "rotate", "1"];
            default:
                return ["stamp", input, "-o", output, "--text", "COPY"];
        }
    }
}
