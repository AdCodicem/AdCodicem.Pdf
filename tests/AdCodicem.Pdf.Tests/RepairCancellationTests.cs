using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Repair;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A repair under a caller's token (ADR 61, ADR 62): canceled at any check of its analysis or of its application, it throws
/// <see cref="OperationCanceledException"/> and leaves the document as it was, a repair after it writing the bytes an
/// uninterrupted one writes.
/// </summary>
public sealed class RepairCancellationTests
{
    /// <summary>
    /// Documents whose repair reaches each kind of check: an index rebuilt, a reference nulled and a page tree derived again,
    /// in both modes; a signed document whose damaged update a conservative repair indexes again behind the write guard.
    /// </summary>
    public static TheoryData<string, PdfRepairMode> Repairs => new()
    {
        { "no-xref", PdfRepairMode.Conservative },
        { "no-xref", PdfRepairMode.Rebuild },
        { "dangling", PdfRepairMode.Conservative },
        { "dangling", PdfRepairMode.Rebuild },
        { "signed", PdfRepairMode.Conservative },
    };

    [Theory]
    [MemberData(nameof(Repairs))]
    public void A_repair_canceled_at_each_of_its_checks_throws_and_the_next_writes_what_an_uninterrupted_one_writes(string name, PdfRepairMode mode)
    {
        var input = Input(name);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        byte[] expected;
        long analysisChecks;
        long applyChecks;

        using (var document = PdfDocument.Open(input))
        {
            var plan = PdfRepairer.AnalyzeUnder(document, default);
            analysisChecks = document.Reader.LastOperationChecks;
            expected = Applied(repairer, plan, default);
            applyChecks = document.Reader.LastOperationChecks;
            plan.Remedies.Should().NotBeEmpty($"{name} needs a repair");
        }

        analysisChecks.Should().BeGreaterThan(1);
        applyChecks.Should().BeGreaterThan(1);

        // Every check of the analysis, each in turn — the validation's, the history's, the signatures' —: the analysis throws
        // at it, and the document analyzed and repaired again writes what an uninterrupted repair wrote.
        for (var cancelAt = 1L; cancelAt <= analysisChecks; cancelAt++)
        {
            using var document = PdfDocument.Open(input);
            FluentActions.Invoking(() => PdfRepairer.AnalyzeUnder(document, new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the analysis was canceled at its check {cancelAt}");

            Applied(repairer, repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), default)
                .Should().Equal(expected, $"an analysis canceled at check {cancelAt} leaves the document as it was");
        }

        // Every check of the application — a remedy's, the write guard's, the save's —, the plan applied again after it.
        for (var cancelAt = 1L; cancelAt <= applyChecks; cancelAt++)
        {
            using var document = PdfDocument.Open(input);
            var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
            FluentActions.Invoking(() => Applied(repairer, plan, new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the repair was canceled at its check {cancelAt}");

            Applied(repairer, plan, default).Should().Equal(expected, $"a repair canceled at check {cancelAt} leaves the document as it was");
        }
    }

    private static byte[] Applied(PdfRepairer repairer, PdfRepairPlan plan, OperationMonitor monitor)
    {
        var output = new MemoryStream();
        _ = repairer.ApplyUnder(plan, monitor, (document, options, saving) => document.SaveUnder(output, options, saving));
        return output.ToArray();
    }

    private static byte[] Input(string name) => name switch
    {
        "no-xref" => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 4 0 R >>")
            .Stream(4, string.Empty, "BT ET")
            .BuildClassic(1, includeXRef: false),
        "dangling" => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F1 9 0 R >> >> >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]"),
        _ => Damage.StartXRefWrong(SignedHistory.Update(SignedHistory.Signed(docMdp: "2"), $"6: {SignedHistory.TextField("/V (x)")}")),
    };
}
