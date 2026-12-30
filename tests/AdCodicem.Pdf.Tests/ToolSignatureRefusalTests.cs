using AdCodicem.Pdf.Cli;
using AdCodicem.Pdf.Diagnostics;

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
