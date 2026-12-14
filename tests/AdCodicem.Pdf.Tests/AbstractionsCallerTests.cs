using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a caller that depends on <c>AdCodicem.Pdf.Abstractions</c> alone gets (ADR 64): every service and every document
/// reached through its interface answers as the implementation does, and a service refuses a document or a plan it did
/// not make.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Performance",
    "CA1859:Use concrete types when possible for improved performance",
    Justification = "The tests call through the interfaces a caller depends on.")]
public sealed class AbstractionsCallerTests
{
    private const string Id = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_caller_of_the_reader_interface_opens_every_kind_of_input()
    {
        var options = new PdfReaderOptions { DiagnosticCapacity = 5 };
        IPdfReader reader = new PdfReader(options);
        var bytes = PdfTemplate.Build(PdfTemplate.Sound);
        var path = Path.GetTempFileName();

        try
        {
            await File.WriteAllBytesAsync(path, bytes, Token);

            using (var document = reader.Open(path, cancellationToken: Token))
            {
                Opened(document);
            }

            using (var document = reader.Open(bytes, cancellationToken: Token))
            {
                Opened(document);
            }

            using (var document = reader.Open(new MemoryStream(bytes), cancellationToken: Token))
            {
                Opened(document);
            }

            using (var document = reader.Open(PdfFileSource.FromMemory(bytes), ownsSource: true, cancellationToken: Token))
            {
                Opened(document);
            }

            using (var document = await reader.OpenAsync(new AsyncOnlyStream(bytes, seekable: false), cancellationToken: Token))
            {
                Opened(document);
            }
        }
        finally
        {
            File.Delete(path);
        }

        static void Opened(IPdfDocument document)
        {
            document.Should().BeOfType<PdfDocument>();
            document.Version.Should().Be(PdfVersion.Pdf17);
            document.Diagnostics.Capacity.Should().Be(5, "the reader opens under the options it was built with");
            document.Pages.Count.Should().Be(1);
        }
    }

    [Fact]
    public void The_reader_interface_refuses_a_missing_stream_at_the_call()
    {
        IPdfReader reader = new PdfReader();

        // Refused when called, before any task exists to await, as the reader itself refuses it.
        FluentActions.Invoking(() => reader.OpenAsync(null!)).Should().Throw<ArgumentNullException>().WithParameterName("stream");
    }

    [Fact]
    public void A_caller_of_the_document_interface_reads_and_compares_its_revisions()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: []);
        IPdfReader reader = new PdfReader();
        using var document = reader.Open(file.Bytes);

        var history = document.GetRevisions(cancellationToken: Token);

        history.Revisions.Should().HaveCount(2);
        history.Revisions.Should().AllBeOfType<PdfRevision>();
        using var first = history.Revisions[0].Open();
        first.IsReadOnly.Should().BeTrue();
        history.Compare(history.Revisions[0], history.Revisions[1], cancellationToken: Token).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_history_refuses_a_revision_it_does_not_hold()
    {
        var file = new RevisionFile();
        var original = file.Table("/Size 4 /Root 1 0 R");
        file.Table($"/Size 4 /Root 1 0 R /Prev {original}", rows: []);
        using var document = new PdfReader().Open(file.Bytes);
        IPdfRevisionHistory history = document.GetRevisions();
        var substitute = Substitute.For<IPdfRevision>();
        substitute.Index.Returns(1);
        var past = Substitute.For<IPdfRevision>();
        past.Index.Returns(2);
        var negative = Substitute.For<IPdfRevision>();
        negative.Index.Returns(-1);

        FluentActions.Invoking(() => history.Compare(history.Revisions[0], substitute)).Should().Throw<ArgumentException>().WithParameterName("newer");
        FluentActions.Invoking(() => history.Compare(history.Revisions[0], past)).Should().Throw<ArgumentException>().WithParameterName("newer");
        FluentActions.Invoking(() => history.Compare(negative, history.Revisions[1])).Should().Throw<ArgumentException>().WithParameterName("older");
    }

    [Fact]
    public void A_caller_of_the_repairer_interface_analyzes_takes_a_remedy_out_and_applies_the_plan()
    {
        // The tree counts two pages and holds one: a remedy rederives it.
        var input = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 2 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .BuildClassic(1, trailerEntries: Id);
        IPdfReader reader = new PdfReader();
        IPdfRepairer repairer = new PdfRepairer();
        using var document = reader.Open(input);

        var plan = repairer.Analyze(document, cancellationToken: Token);
        var remedy = plan.Remedies.Single(remedy => remedy.Kind == PdfRepairRemedyKind.RederivePageTree);
        var narrowed = plan.Without(remedy);
        var output = new MemoryStream();
        var report = repairer.Apply(plan, output, cancellationToken: Token);

        plan.Should().BeOfType<PdfRepairPlan>();
        narrowed.Should().BeOfType<PdfRepairPlan>();
        narrowed.Remedies.Should().NotContain(remedy);
        report.Applied.Should().Contain(remedy);
        using var repaired = reader.Open(output.ToArray());
        new PdfValidator().Validate(repaired).Contains(PdfValidationRuleId.PageTreeCountMismatch).Should().BeFalse();
    }

    [Fact]
    public void A_service_refuses_a_document_or_a_plan_it_did_not_make()
    {
        // A substitute holds no reading state for the service to work over: a caller substitutes the service as well.
        var document = Substitute.For<IPdfDocument>();
        var plan = Substitute.For<IPdfRepairPlan>();
        var validator = new PdfValidator();
        var repairer = new PdfRepairer();
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

        FluentActions.Invoking(() => validator.Validate(document)).Should().Throw<ArgumentException>()
            .WithMessage("The document is not one PdfReader opened*").WithParameterName("document");
        FluentActions.Invoking(() => repairer.Analyze(document)).Should().Throw<ArgumentException>().WithParameterName("document");
        FluentActions.Invoking(() => repairer.Apply(plan, Stream.Null)).Should().Throw<ArgumentException>()
            .WithMessage("The plan is not one PdfRepairer.Analyze made*").WithParameterName("plan");
        FluentActions.Invoking(() => repairer.Apply(plan, path)).Should().Throw<ArgumentException>().WithParameterName("plan");
        File.Exists(path).Should().BeFalse("a plan refused writes nothing");

        FluentActions.Invoking(() => validator.Validate(null!)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        FluentActions.Invoking(() => repairer.Analyze(null!)).Should().Throw<ArgumentNullException>().WithParameterName("document");
        FluentActions.Invoking(() => repairer.Apply(null!, Stream.Null)).Should().Throw<ArgumentNullException>().WithParameterName("plan");
        FluentActions.Invoking(() => repairer.Apply(null!, path)).Should().Throw<ArgumentNullException>().WithParameterName("plan");
    }

    [Fact]
    public void The_structural_profile_names_the_rules_the_validator_runs_in_their_order()
    {
        // The profile, in the abstractions, names its rules; the rules are the implementation's: the two lists are one.
        var profile = ValidationProfile.Structural;
        var rules = profile.Rules;

        rules.Select(rule => rule.Id).Should().Equal(profile.RuleIds);
        rules.Where(rule => rule.ReadsContent).Select(rule => rule.Id).Should().Equal(profile.ContentRuleIds);
    }

    [Fact]
    public void A_profile_with_no_rules_the_validator_knows_is_refused()
    {
        var described = new ValidationProfile("described", 1, [PdfValidationRuleId.FileHeaderMissing], []);
        var foreign = new ValidationProfile("foreign", 1, [PdfValidationRuleId.FileHeaderMissing], [], ruleSet: new object());

        FluentActions.Invoking(() => described.Rules).Should().Throw<InvalidOperationException>().WithMessage("*'described'*");
        FluentActions.Invoking(() => foreign.Rules).Should().Throw<InvalidOperationException>().WithMessage("*'foreign'*");
    }
}
