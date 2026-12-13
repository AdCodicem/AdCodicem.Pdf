using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.TestSupport;
using AdCodicem.Pdf.Validation;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Opening and validating under a caller's token and reporter (ADR 61): canceled at any check, each throws
/// <see cref="OperationCanceledException"/>, an opening leaving nothing open and a validation leaving the document as usable
/// as before; progress reported at start, at end and at a bounded rate between; neither a check nor a report allocating.
/// </summary>
public sealed class CancellationTests
{
    private static readonly PdfValidator Validator = new(new PdfValidatorOptions { FindingCapacity = int.MaxValue });

    /// <summary>
    /// The files the properties run on: one section, three, a rebuild as it opens, a rebuild as a validation starts, of one
    /// piece and of two.
    /// </summary>
    public static TheoryData<string> Files => ["sound", "updated", "no-xref", "misplaced", "misplaced-large"];

    [Theory]
    [MemberData(nameof(Files))]
    public void Opening_canceled_at_each_of_its_checks_throws_and_leaves_nothing_open(string name)
    {
        var bytes = File(name);
        long checks;

        using (var document = PdfDocument.Open(PdfFileSource.FromMemory(bytes), null, ownsSource: true, default(OperationMonitor)))
        {
            checks = document.Reader.LastOperationChecks;
        }

        checks.Should().BeGreaterThan(0);

        // Every check, each in turn: the opening throws at it, whatever it was doing — a section, a piece of a scan.
        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var cancellation = new CancellationTokenSource();
            var source = new CancelingSource(bytes, cancellation, cancelAt: 0);
            FluentActions.Invoking(() => PdfDocument.Open(source, null, ownsSource: true, new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the opening was canceled at its check {cancelAt}");
            source.Disposed.Should().BeTrue("a canceled opening leaves nothing open");
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void A_validation_canceled_at_each_of_its_checks_leaves_the_document_as_an_uninterrupted_one_would(string name)
    {
        var bytes = File(name);
        long checks;
        int[] before;
        int[] after;
        string expected;
        string[] diagnostics;

        using (var document = new PdfReader().Open(bytes))
        {
            before = [.. document.ObjectNumbers];
            expected = Json(Validator.ValidateUnder(document, default));
            checks = document.Reader.LastOperationChecks;
            after = [.. document.ObjectNumbers];
            diagnostics = Describe(document.Diagnostics);
        }

        checks.Should().BeGreaterThan(0);

        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var document = new PdfReader().Open(bytes);
            FluentActions.Invoking(() => Validator.ValidateUnder(document, new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the validation was canceled at its check {cancelAt}");

            // The index is the one the document had before, or, a rebuild having begun, the one it leaves: never part of it.
            // Every other turn, the next validation is what finds a canceled rebuild, not a caller's look at the index.
            if (cancelAt % 2 == 0)
            {
                int[] numbers = [.. document.ObjectNumbers];
                (numbers.SequenceEqual(before) || numbers.SequenceEqual(after)).Should().BeTrue($"the index stands whole after a cancel at check {cancelAt}");
            }

            Json(Validator.Validate(document)).Should().Be(expected, $"a validation canceled at check {cancelAt} leaves the document as usable as before");
            document.ObjectNumbers.Should().Equal(after);
            Describe(document.Diagnostics).Should().Equal(diagnostics);
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void Opening_canceled_at_any_read_throws_and_leaves_nothing_open(string name)
    {
        var bytes = File(name);
        var (reads, objects) = Baseline(bytes);

        Check.One(Settings, Prop.ForAll(Gen.Choose(1, (int)reads).ToArbitrary(), cancelAt =>
        {
            using var cancellation = new CancellationTokenSource();
            var source = new CancelingSource(bytes, cancellation, cancelAt);
            OpenOrCancel(source, objects, progress: null, cancellation.Token);
        }));
    }

    [Theory]
    [MemberData(nameof(Files))]
    public void A_validation_canceled_at_any_read_leaves_the_document_to_report_as_an_uninterrupted_one_would(string name)
    {
        var bytes = File(name);
        var expected = Uninterrupted(bytes);
        using var unused = new CancellationTokenSource();
        using var counted = new PdfReader().Open(new CancelingSource(bytes, unused, 0), ownsSource: true);
        var source = (CancelingSource)counted.Source;
        var opened = source.Reads;
        Validator.Validate(counted);
        var reads = (int)(source.Reads - opened);
        reads.Should().BeGreaterThan(0);

        Check.One(Settings, Prop.ForAll(Gen.Choose(1, reads).ToArbitrary(), cancelAt =>
        {
            using var cancellation = new CancellationTokenSource();
            using var document = new PdfReader().Open(new CancelingSource(bytes, cancellation, 0), ownsSource: true);
            var canceling = (CancelingSource)document.Source;
            canceling.CancelAtRead = canceling.Reads + cancelAt;
            ValidateOrCancel(document, expected, progress: null, cancellation.Token);
        }));
    }

    /// <summary>The walks a validation runs, each of which checks the token once an object, a page, an entry or a font.</summary>
    public static TheoryData<string> Walks =>
        ["probe", "page tree", "object graph", "Arlington", "stream data", "font census", "fonts", "navigation", "object streams"];

    [Theory]
    [MemberData(nameof(Walks))]
    public void Each_walk_of_a_validation_answers_to_its_token(string walk)
    {
        // A Word document with object streams, fonts, an outline and links: every walk has something to visit.
        using var document = new PdfReader().Open(Corpus.Read("vendor/opf-format-corpus/pdfmaker8-word-va-lms-process-reference.pdf"));
        document.Reader.SettleIndex();
        var pages = PageTreeWalk.Run(document);
        var graph = ObjectGraph.Run(document, pages);
        var census = FontCensus.Run(document, pages);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        document.Reader.BeginOperation(new OperationMonitor(null, cancellation.Token));

        try
        {
            Action run = walk switch
            {
                "probe" => () => CrossReferenceProbe.Run(document),
                "page tree" => () => PageTreeWalk.Run(document),
                "object graph" => () => ObjectGraph.Run(document, pages),
                "Arlington" => () => ArlingtonWalk.Run(document, pages),
                "stream data" => () => StreamDataCheck.Run(document, graph, int.MaxValue, new ContentBudget(document.Reader.Guard)),
                "font census" => () => FontCensus.Run(document, pages),
                "fonts" => () => FontCheck.Run(document, census, pages, int.MaxValue),
                "navigation" => () => NavigationWalk.Run(document, pages),
                _ => () => ObjectStreamDependencies.Run(document),
            };

            run.Should().Throw<OperationCanceledException>();
        }
        finally
        {
            document.Reader.EndOperation();
        }
    }

    [Fact]
    public void Every_overload_refuses_a_token_canceled_before_it_starts()
    {
        var bytes = File("sound");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var token = cancellation.Token;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        System.IO.File.WriteAllBytes(path, bytes);

        try
        {
            FluentActions.Invoking(() => new PdfReader().Open(path, cancellationToken: token)).Should().Throw<OperationCanceledException>();
            FluentActions.Invoking(() => new PdfReader().Open(bytes, cancellationToken: token)).Should().Throw<OperationCanceledException>();
            FluentActions.Invoking(() => new PdfReader().Open(new MemoryStream(bytes), cancellationToken: token)).Should().Throw<OperationCanceledException>();

            var owned = new CancelingSource(bytes, cancellation, 0);
            FluentActions.Invoking(() => new PdfReader().Open(owned, ownsSource: true, cancellationToken: token)).Should().Throw<OperationCanceledException>();
            owned.Disposed.Should().BeTrue();

            using var kept = new CancelingSource(bytes, cancellation, 0);
            FluentActions.Invoking(() => new PdfReader().Open(kept, ownsSource: false, cancellationToken: token)).Should().Throw<OperationCanceledException>();
            kept.Disposed.Should().BeFalse();

            using var document = new PdfReader().Open(bytes);
            FluentActions.Invoking(() => Validator.Validate(document, cancellationToken: token)).Should().Throw<OperationCanceledException>();
            document.ObjectCount.Should().Be(4);
        }
        finally
        {
            // The file opened from its path was closed by the canceled opening: it deletes.
            System.IO.File.Delete(path);
        }

        System.IO.File.Exists(path).Should().BeFalse();
    }

    [Fact]
    public void Opening_reports_each_stage_it_runs_from_its_start_to_its_end()
    {
        var sound = new ProgressRecorder();
        new PdfReader().Open(File("sound"), progress: sound).Dispose();
        sound.Reports.Should().Equal(new PdfProgress(PdfProgressStage.Indexing, 0, -1), new PdfProgress(PdfProgressStage.Indexing, 1, 1));

        var updated = new ProgressRecorder();
        new PdfReader().Open(File("updated"), progress: updated).Dispose();
        updated.Reports.Should().Equal(new PdfProgress(PdfProgressStage.Indexing, 0, -1), new PdfProgress(PdfProgressStage.Indexing, 3, 3));

        var bytes = File("no-xref");
        var rebuilt = new ProgressRecorder();
        new PdfReader().Open(bytes, progress: rebuilt).Dispose();
        rebuilt.Reports.Should().StartWith([new PdfProgress(PdfProgressStage.Indexing, 0, -1)]);
        rebuilt.Reports.Should().ContainInOrder(
            new PdfProgress(PdfProgressStage.Rebuilding, 0, bytes.Length), new PdfProgress(PdfProgressStage.Rebuilding, bytes.Length, bytes.Length));
    }

    [Fact]
    public void A_rebuild_reports_how_far_its_scan_has_read_and_is_canceled_between_its_pieces()
    {
        // The 1000-page journal, its startxref spelled wrong, is rebuilt by a scan of two pieces.
        var bytes = Corpus.Read("documents/stress/reportlab-journal-1000-pages.pdf");
        var at = Encoding.Latin1.GetString(bytes).LastIndexOf("startxref", StringComparison.Ordinal);
        bytes[at + 5] = (byte)'X';

        var reports = new ProgressRecorder();
        new PdfReader().Open(bytes, progress: reports).Dispose();
        var rebuilding = reports.Reports.Where(report => report.Stage == PdfProgressStage.Rebuilding).ToArray();
        rebuilding.Should().HaveCount(3);
        rebuilding[1].Completed.Should().BeInRange(1, bytes.Length - 1);
        rebuilding[2].Should().Be(new PdfProgress(PdfProgressStage.Rebuilding, bytes.Length, bytes.Length));

        using var cancellation = new CancellationTokenSource();
        var source = new CancelingSource(bytes, cancellation, 0);
        var canceling = new ProgressRecorder(cancellation: cancellation, cancelWhen: (_, report) => report.Stage == PdfProgressStage.Rebuilding);
        FluentActions.Invoking(() => new PdfReader().Open(source, ownsSource: true, canceling, cancellation.Token))
            .Should().Throw<OperationCanceledException>();
        source.Disposed.Should().BeTrue();
        canceling.Reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Rebuilding, 0, bytes.Length));
    }

    [Fact]
    public void A_validation_reports_its_rules_and_the_rebuild_it_runs_before_them()
    {
        var reports = new ProgressRecorder();

        using (var document = new PdfReader().Open(File("misplaced")))
        {
            Validator.Validate(document, reports);
        }

        var all = reports.Reports;
        var total = Validator.Options.Profile.Rules.Count - (Validator.Options.IncludeContentRules ? 0 : Validator.Options.Profile.ContentRuleIds.Count);
        all[0].Stage.Should().Be(PdfProgressStage.Rebuilding);
        var validating = all.SkipWhile(report => report.Stage == PdfProgressStage.Rebuilding).ToArray();
        validating.Should().OnlyContain(report => report.Stage == PdfProgressStage.Validating && report.Total == total);
        validating[0].Completed.Should().Be(0);
        validating[^1].Completed.Should().Be(total);
        validating.Select(report => report.Completed).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public void A_rebuild_a_validation_runs_over_a_large_file_reports_between_its_pieces()
    {
        var reports = new ProgressRecorder();

        using (var document = new PdfReader().Open(File("misplaced-large")))
        {
            Validator.Validate(document, reports);
        }

        // The file the properties cancel in the middle of a two-piece scan does make one.
        reports.Reports.Where(report => report.Stage == PdfProgressStage.Rebuilding).Should().HaveCount(3);
    }

    [Fact]
    public void A_rebuild_a_source_cancels_of_its_own_keeps_the_course_of_a_failing_source()
    {
        using var cancellation = new CancellationTokenSource();
        var bytes = File("misplaced");
        long last;

        using (var counted = new PdfReader().Open(new CancelingSource(bytes, cancellation, 0), ownsSource: true))
        {
            _ = counted.GetObject(3);
            last = ((CancelingSource)counted.Source).Reads;
        }

        using var document = new PdfReader().Open(new CancelingSource(bytes, cancellation, 0), ownsSource: true);
        var source = (CancelingSource)document.Source;

        // A read sets the rebuild off under no operation; the source throws an OperationCanceledException of its own at the
        // rebuild's last read.
        source.ThrowAtRead = last;
        FluentActions.Invoking(() => document.GetObject(3)).Should().Throw<OperationCanceledException>();
        document.WasRepaired.Should().BeTrue();

        // Asking what the index holds finishes nothing, as after any source failure (#167): the source is not asked again.
        var reads = source.Reads;
        _ = document.ObjectCount;
        source.Reads.Should().Be(reads);
    }

    [Fact]
    public void A_validation_canceled_in_its_rebuild_leaves_the_rebuild_for_the_next_one()
    {
        var bytes = File("misplaced");
        var expected = Uninterrupted(bytes);
        using var cancellation = new CancellationTokenSource();
        using var document = new PdfReader().Open(bytes);
        var canceling = new ProgressRecorder(cancellation: cancellation, cancelWhen: (_, report) => report.Stage == PdfProgressStage.Rebuilding);
        var taken = document.ObjectNumbers;

        FluentActions.Invoking(() => Validator.Validate(document, canceling, cancellation.Token)).Should().Throw<OperationCanceledException>();
        document.WasRepaired.Should().BeTrue();

        // What describes the index runs the canceled rebuild again first: it is never left empty for a caller to list, nor
        // an enumeration taken before.
        taken.Should().Equal(1, 2, 4, 3);
        document.Catalog.Should().NotBeNull();
        document.Trailer.Count.Should().BeGreaterThan(0);
        document.ObjectCount.Should().Be(4);
        document.ObjectNumbers.Should().Equal(1, 2, 4, 3);
        Json(Validator.Validate(document)).Should().Be(expected);
    }

    [Fact]
    public void What_is_read_after_an_operation_answers_to_no_token_and_reports_nowhere()
    {
        using var cancellation = new CancellationTokenSource();
        var reports = new ProgressRecorder();
        using var document = new PdfReader().Open(File("misplaced"), progress: reports, cancellationToken: cancellation.Token);
        var opening = reports.Count;
        document.WasRepaired.Should().BeFalse();
        cancellation.Cancel();

        // The rebuild the misplaced page sets off as it is read runs under no token, and reports to no one.
        foreach (var number in document.ObjectNumbers)
        {
            _ = document.GetObject(number);
        }

        document.WasRepaired.Should().BeTrue();
        Validator.Validate(document).Should().NotBeNull();
        reports.Count.Should().Be(opening);
    }

    [Fact]
    public async Task Opening_asynchronously_reads_a_stream_that_refuses_synchronous_reads()
    {
        var bytes = File("updated");
        var token = TestContext.Current.CancellationToken;

        using (var document = await new PdfReader().OpenAsync(new AsyncOnlyStream(bytes, seekable: false), cancellationToken: token))
        {
            using var synchronous = new PdfReader().Open(bytes);
            document.ObjectCount.Should().Be(synchronous.ObjectCount);
        }

        // A seekable stream is read from its start, wherever it stands.
        var seekable = new AsyncOnlyStream(bytes, seekable: true) { Position = 100 };
        var reports = new ProgressRecorder();

        using (var document = await new PdfReader().OpenAsync(seekable, progress: reports, cancellationToken: token))
        {
            document.Version.Should().Be(PdfVersion.Pdf17);
            reports.Reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Indexing, 3, 3));
        }

        using (var document = await new PdfReader().OpenAsync(new MemoryStream(bytes, 0, bytes.Length, writable: false, publiclyVisible: true), cancellationToken: token))
        {
            document.ObjectCount.Should().BeGreaterThan(0);
        }
    }

    [Fact]
    public async Task Opening_asynchronously_is_canceled_while_the_stream_is_read()
    {
        var bytes = File("no-xref");
        using var cancellation = new CancellationTokenSource();
        var stream = new AsyncOnlyStream(bytes, seekable: false, cancellation, cancelAtRead: 2);

        await FluentActions.Awaiting(async () => await new PdfReader().OpenAsync(stream, cancellationToken: cancellation.Token))
            .Should().ThrowAsync<OperationCanceledException>();
        stream.AsyncReads.Should().BeLessThan(bytes.Length / 4096);

        using var before = new CancellationTokenSource();
        await before.CancelAsync();
        await FluentActions.Awaiting(async () => await new PdfReader().OpenAsync(new MemoryStream(bytes), cancellationToken: before.Token))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData("updated")]
    [InlineData("no-xref")]
    public void Opening_allocates_the_same_with_a_live_token_and_a_reporter(string name)
    {
        var bytes = File(name);
        using var cancellation = new CancellationTokenSource();
        var reports = new ProgressRecorder();

        var without = Allocations.Least(() => Open(bytes, null, default), out _);
        var with = Allocations.Least(() => Open(bytes, reports, cancellation.Token), out _);

        with.Should().Be(without);
        reports.Count.Should().BeGreaterThan(0);

        static int Open(byte[] bytes, ProgressRecorder? reports, CancellationToken token)
        {
            reports?.Clear();
            using var document = new PdfReader().Open(bytes, progress: reports, cancellationToken: token);
            return document.ObjectCount;
        }
    }

    [Theory]
    [InlineData("updated")]
    [InlineData("misplaced")]
    public void A_validation_allocates_the_same_with_a_live_token_and_a_reporter(string name)
    {
        var bytes = File(name);
        using var cancellation = new CancellationTokenSource();
        var reports = new ProgressRecorder();

        var without = Allocations.Least<PdfDocument, int>(() => new PdfReader().Open(bytes), document => Validate(document, null, default), out _, out _);
        var with = Allocations.Least<PdfDocument, int>(() => new PdfReader().Open(bytes), document => Validate(document, reports, cancellation.Token), out _, out _);

        with.Should().Be(without);
        reports.Count.Should().BeGreaterThan(0);

        static int Validate(PdfDocument document, ProgressRecorder? reports, CancellationToken token)
        {
            using (document)
            {
                reports?.Clear();
                return Validator.Validate(document, reports, token).Findings.Count;
            }
        }
    }

    /// <summary>Opens <paramref name="source"/> under a token its reads or <paramref name="progress"/> may cancel.</summary>
    private static void OpenOrCancel(CancelingSource source, int objects, ProgressRecorder? progress, CancellationToken token)
    {
        PdfDocument document;

        try
        {
            document = new PdfReader().Open(source, ownsSource: true, progress, token);
        }
        catch (OperationCanceledException)
        {
            source.Disposed.Should().BeTrue("a canceled opening leaves nothing open");
            return;
        }

        using (document)
        {
            document.ObjectCount.Should().Be(objects);
        }
    }

    /// <summary>Validates <paramref name="document"/> under a token its reads or <paramref name="progress"/> may cancel.</summary>
    private static void ValidateOrCancel(PdfDocument document, string expected, ProgressRecorder? progress, CancellationToken token)
    {
        try
        {
            Json(Validator.Validate(document, progress, token)).Should().Be(expected);
            return;
        }
        catch (OperationCanceledException)
        {
        }

        Json(Validator.Validate(document, cancellationToken: CancellationToken.None)).Should().Be(expected, "a canceled validation leaves the document as usable as before");
    }

    /// <summary>How many reads an uncanceled opening makes, and how many objects it indexes.</summary>
    private static (long Reads, int Objects) Baseline(byte[] bytes)
    {
        using var cancellation = new CancellationTokenSource();
        var source = new CancelingSource(bytes, cancellation, 0);
        using var document = new PdfReader().Open(source, ownsSource: true);
        return (source.Reads, document.ObjectCount);
    }

    /// <summary>The report an uninterrupted validation of a document fresh from <paramref name="bytes"/> gives, as JSON.</summary>
    private static string Uninterrupted(byte[] bytes)
    {
        using var document = new PdfReader().Open(bytes);
        return Json(Validator.Validate(document));
    }

    /// <summary>What a record holds, in an order that does not depend on the order things were read in.</summary>
    private static string[] Describe(Diagnostics.PdfDiagnostics diagnostics) =>
        [.. diagnostics.Select(entry => $"{entry.Severity} {entry.Code} {entry.Position} {entry.Message}").Order(StringComparer.Ordinal)];

    private static string Json(PdfValidationReport report)
    {
        using var stream = new MemoryStream();
        report.WriteJson(stream);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    internal static byte[] File(string name) => name switch
    {
        "sound" => PdfTemplate.Build(PdfTemplate.Sound),
        "updated" => TestPdfBuilder.AppendIncrementalUpdate(
            TestPdfBuilder.AppendIncrementalUpdate(PdfTemplate.Build(PdfTemplate.Sound), 1, [(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")]),
            1,
            [(1, "<< /Type /Catalog /Pages 2 0 R /Lang (fr) >>")]),
        "no-xref" => Corpus.Read("documents/damaged/invoice-no-xref.pdf"),

        // The page's row places it 800 bytes into the string before it: reading the page rebuilds the index, and so does
        // the start of a validation.
        "misplaced" => PdfTemplate.Build(PdfTemplate.Spread.Replace("{row:3}", "{row:3:0:-800}", StringComparison.Ordinal)),

        // The same, its string 1.5 MB long, so that the rebuild's scan reads two pieces.
        "misplaced-large" => PdfTemplate.Build(PdfTemplate.Spread
            .Replace(new string('x', 1200), new string('x', 1_500_000), StringComparison.Ordinal)
            .Replace("{row:3}", "{row:3:0:-800}", StringComparison.Ordinal)),
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static Config Settings =>
        Config.QuickThrowOnFailure.WithMaxTest(40).WithReplay(0x5EED_0061UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);
}
