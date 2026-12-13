using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Repair;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A repair under a caller's token (ADR 61, ADR 62): canceled at any check of its analysis or of its application, it throws
/// <see cref="OperationCanceledException"/> and leaves the document as it was, a repair after it writing the bytes an
/// uninterrupted one writes.
/// </summary>
public sealed class RepairCancellationTests
{
    private const string Id = "/ID [<00112233445566778899AABBCCDDEEFF> <00112233445566778899AABBCCDDEEFF>]";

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
        { "orphans", PdfRepairMode.Conservative },
        { "orphans", PdfRepairMode.Rebuild },
        { "lost-root", PdfRepairMode.Rebuild },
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

        using (var document = new PdfReader().Open(input))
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
            using var document = new PdfReader().Open(input);
            FluentActions.Invoking(() => PdfRepairer.AnalyzeUnder(document, new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the analysis was canceled at its check {cancelAt}");

            Applied(repairer, repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken), default)
                .Should().Equal(expected, $"an analysis canceled at check {cancelAt} leaves the document as it was");
        }

        // Every check of the application — a remedy's, the write guard's, the save's —, the plan applied again after it.
        for (var cancelAt = 1L; cancelAt <= applyChecks; cancelAt++)
        {
            using var document = new PdfReader().Open(input);
            var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
            FluentActions.Invoking(() => Applied(repairer, plan, new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the repair was canceled at its check {cancelAt}");

            Applied(repairer, plan, default).Should().Equal(expected, $"a repair canceled at check {cancelAt} leaves the document as it was");
        }
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative)]
    [InlineData(PdfRepairMode.Rebuild)]
    public void A_repair_canceled_inside_the_page_tree_repair_of_many_orphans_leaves_the_document_as_it_was(PdfRepairMode mode)
    {
        const int Orphans = 2000;
        var input = WithOrphans(Orphans);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        using var document = new PdfReader().Open(input);
        var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        var reattached = plan.Remedies.Count(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage);
        reattached.Should().BeGreaterThan(Orphans / 4, "the validation reports the orphans up to its cap of findings");
        var version = document.ChangeVersion;
        var expected = Applied(repairer, plan, default);

        // The loss accounting's check a remedy, then the stage's start and two checks a remedy — its own and its advance's —
        // come first; the page tree repair checks once an object of the index from the next on, more than there are orphans,
        // before the save's first.
        var first = (3L * plan.Remedies.Count) + 2;

        foreach (var cancelAt in new[] { first, first + (reattached / 2), first + reattached })
        {
            FluentActions.Invoking(() => Applied(repairer, plan, new OperationMonitor(null, default, cancelAt)))
                .Should().Throw<OperationCanceledException>($"the repair was canceled at its check {cancelAt}")
                .Which.StackTrace.Should().Contain(nameof(PageTreeRepair), "the check is the page tree repair's");

            document.ChangeVersion.Should().Be(version, "a canceled repair leaves the document as it was");
            Applied(repairer, plan, default).Should().Equal(expected, $"a repair canceled at check {cancelAt} leaves the document as it was");
        }
    }

    /// <summary>A page tree whose root's <c>/Count</c> lies, beside <paramref name="count"/> pages nothing reaches.</summary>
    private static byte[] WithOrphans(int count)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(4, "<< /Type /Pages /Kids [] /Count 0 >>");

        for (var index = 0; index < count; index++)
        {
            builder.WithObject(10 + index, "<< /Type /Page /Parent 4 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        return builder.BuildClassic(1, trailerEntries: Id);
    }

    /// <summary>
    /// The page tree repair's loops over objects, as their checks are first met: the nodes walked, the index put in file order,
    /// the objects it gives looked through for orphans, each attached as it is found, and each orphan's parents read for what
    /// it inherits; or, beside a lost root, the index put in file order, the pages gathered and their parents read.
    /// </summary>
    public static TheoryData<string, PdfRepairMode, string[]> PageTreeLoops => new()
    {
        { "orphans", PdfRepairMode.Conservative, ["Walk", "InFileOrder", "Reattach", "Of"] },
        { "lost-root", PdfRepairMode.Rebuild, ["InFileOrder", "Gather", "Of"] },
    };

    [Theory]
    [MemberData(nameof(PageTreeLoops))]
    public void Each_loop_of_the_page_tree_repair_over_objects_checks_the_token(string name, PdfRepairMode mode, string[] loops)
    {
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        using var document = new PdfReader().Open(Input(name));
        var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        _ = Applied(repairer, plan, default);
        var checks = document.Reader.LastOperationChecks;
        var sites = new List<(string Method, int Line)>();

        // Every check of the application in turn: where the page tree repair's own code threw, the loop it sits in.
        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            try
            {
                _ = Applied(repairer, plan, new OperationMonitor(null, default, cancelAt));
            }
            catch (OperationCanceledException canceled)
            {
                foreach (var frame in new System.Diagnostics.StackTrace(canceled, fNeedFileInfo: true).GetFrames())
                {
                    if (frame.GetMethod() is { DeclaringType: { } type } method && (type == typeof(PageTreeRepair) || type.DeclaringType == typeof(PageTreeRepair)))
                    {
                        var site = (method.Name, frame.GetFileLineNumber());

                        if (!sites.Contains(site))
                        {
                            sites.Add(site);
                        }

                        break;
                    }
                }
            }
        }

        sites.Select(site => site.Method).Should().Equal(loops, $"each loop over objects checks the token once an object ({name})");
    }

    [Fact]
    public void A_rebuild_checks_the_token_while_it_leaves_references_to_nothing_out_of_content_arrays()
    {
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Rebuild });
        using var document = new PdfReader().Open(Input("dangling"));
        var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        _ = Applied(repairer, plan, default);
        var checks = document.Reader.LastOperationChecks;
        var met = false;

        for (var cancelAt = 1L; cancelAt <= checks && !met; cancelAt++)
        {
            try
            {
                _ = Applied(repairer, plan, new OperationMonitor(null, default, cancelAt));
            }
            catch (OperationCanceledException canceled)
            {
                met = new System.Diagnostics.StackTrace(canceled).GetFrames()
                    .Any(frame => frame.GetMethod() is { Name: "LeaveOutOfContents", DeclaringType: { } type } && type == typeof(PdfRepairer));
            }
        }

        met.Should().BeTrue("the loop over the remedies that null references checks the token once a remedy");
    }

    [Theory]
    [InlineData(PdfRepairMode.Conservative)]
    [InlineData(PdfRepairMode.Rebuild)]
    public void The_loops_over_the_pages_whose_content_arrays_fall_past_the_cap_check_the_token(PdfRepairMode mode)
    {
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = mode });
        using var document = new PdfReader().Open(Input("past-the-cap"));
        var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        plan.Validation.SuppressedCount.Should().BePositive();
        _ = Applied(repairer, plan, default);
        var checks = document.Reader.LastOperationChecks;
        var sites = new HashSet<string>(StringComparer.Ordinal);

        // Every check of the application in turn: the method of the accounting or of the nulling that threw, where one did.
        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            try
            {
                _ = Applied(repairer, plan, new OperationMonitor(null, default, cancelAt));
            }
            catch (OperationCanceledException canceled)
            {
                foreach (var frame in new System.Diagnostics.StackTrace(canceled).GetFrames())
                {
                    if (frame.GetMethod() is { DeclaringType: { } type } method && type != typeof(OperationMonitor))
                    {
                        if (type == typeof(LossAccounting) || type == typeof(ReferenceNulling))
                        {
                            _ = sites.Add(method.Name);
                        }

                        break;
                    }
                }
            }
        }

        sites.Should().Contain(["FindContentsPastTheCap", "LeaveOutPastTheCap"], "each loop over the pages past the cap checks the token once a page");
    }

    [Fact]
    public void Each_loop_of_the_look_for_the_orphans_that_name_a_stored_content_array_checks_the_token()
    {
        // Beside a tree whose /Count lies, the orphans the plan attaches; beside a sound one, those it leaves alone; and in both,
        // the objects of the index past the cap (#870).
        var sites = new HashSet<int>();

        foreach (var broken in new[] { true, false })
        {
            var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Conservative });
            using var document = new PdfReader().Open(OrphanArrays(broken));
            var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
            plan.Validation.SuppressedCount.Should().BePositive();
            _ = Applied(repairer, plan, default);
            var checks = document.Reader.LastOperationChecks;
            var past = false;

            // Every check of the application in turn, until one past the loss accounting's reading.
            for (var cancelAt = 1L; cancelAt <= checks && !past; cancelAt++)
            {
                try
                {
                    _ = Applied(repairer, plan, new OperationMonitor(null, default, cancelAt));
                }
                catch (OperationCanceledException canceled)
                {
                    var frames = new System.Diagnostics.StackTrace(canceled, fNeedFileInfo: true).GetFrames();
                    past = !frames.Any(frame => frame.GetMethod()?.DeclaringType == typeof(LossAccounting));

                    if (frames.FirstOrDefault(frame => frame.GetMethod()?.DeclaringType != typeof(OperationMonitor)) is { } thrower &&
                        thrower.GetMethod() is { Name: "FindOrphanContentArrays", DeclaringType: { } type } && type == typeof(LossAccounting))
                    {
                        _ = sites.Add(thrower.GetFileLineNumber());
                    }
                }
            }
        }

        sites.Should().HaveCount(3, "the loops over the orphans the plan attaches, over those it leaves alone, and over the index check the token once an object read (#870)");
    }

    [Fact]
    public void The_look_through_the_index_for_orphans_ends_once_each_array_is_found()
    {
        // Orphan 9, whose finding the validation kept, names array 8: the look through the index past the cap ends before it
        // reads an object, so that a token the read of object 1,500 cancels is first checked by the save, once the remedies
        // were applied, never by the loss accounting reading every object of the index (#870).
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [9 0 R /Fit] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 7 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(8, "[11 0 R 4 0 R]")
            .WithObject(9, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>");

        for (var index = 0; index < new PdfValidatorOptions().FindingCapacity + 500; index++)
        {
            builder.WithObject(20 + index, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        var bytes = builder.BuildClassic(1, trailerEntries: Id);
        using var cancellation = new CancellationTokenSource();
        using var source = new TripwireSource(bytes, System.Text.Encoding.Latin1.GetString(bytes).IndexOf("\n1500 0 obj", StringComparison.Ordinal) + 3, cancellation);
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(source, ownsSource: false);
        var repairer = new PdfRepairer(new PdfRepairOptions { Mode = PdfRepairMode.Conservative });
        var plan = repairer.Analyze(document, cancellationToken: TestContext.Current.CancellationToken);
        plan.Validation.SuppressedCount.Should().BePositive();
        plan.Remedies.Should().Contain(remedy => remedy.Kind == PdfRepairRemedyKind.ReattachPage && remedy.Object == new PdfObjectId(9));
        var reports = new List<PdfProgress>();
        source.Armed = true;

        var canceled = FluentActions.Invoking(() => repairer.Apply(plan, new MemoryStream(), new Recorder(reports), cancellation.Token))
            .Should().Throw<OperationCanceledException>().Which;

        reports.Should().Contain(report => report.Stage == PdfProgressStage.Repairing, "the remedies were applied before the save read object 1,500");
        canceled.StackTrace.Should().NotContain(nameof(LossAccounting), "the loss accounting read no object past the orphan it found");
    }

    /// <summary>Gathers the progress a repair reports.</summary>
    private sealed class Recorder(List<PdfProgress> reports) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => reports.Add(value);
    }

    /// <summary>A source in memory that, once armed, cancels a token when a read covers byte <paramref name="at"/>.</summary>
    private sealed class TripwireSource(byte[] bytes, long at, CancellationTokenSource cancellation) : PdfFileSource
    {
        public bool Armed { get; set; }

        public override long Length => bytes.Length;

        public override int Read(long offset, Span<byte> buffer)
        {
            var read = (int)Math.Max(0, Math.Min(buffer.Length, bytes.Length - offset));
            bytes.AsSpan((int)offset, read).CopyTo(buffer);

            if (Armed && offset <= at && at < offset + read)
            {
                cancellation.Cancel();
            }

            return read;
        }
    }

    /// <summary>
    /// More orphans than the validation keeps findings, before orphan 9,000, whose array 8 names object 11, which the file lacks;
    /// beside a tree whose /Count lies where <paramref name="broken"/>, otherwise a sound one.
    /// </summary>
    private static byte[] OrphanArrays(bool broken)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [9000 0 R /Fit] >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R] /Count {(broken ? 7 : 1)} >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(8, "[11 0 R 4 0 R]")
            .WithObject(9000, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 8 0 R >>");

        for (var index = 0; index < new PdfValidatorOptions().FindingCapacity + 10; index++)
        {
            builder.WithObject(20 + index, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> >>");
        }

        return builder.BuildClassic(1, trailerEntries: Id);
    }

    private static byte[] Applied(PdfRepairer repairer, PdfRepairPlan plan, OperationMonitor monitor)
    {
        var output = new MemoryStream();
        _ = repairer.ApplyUnder(plan, monitor, (document, options, saving) => document.SaveUnder(output, options, saving));
        return output.ToArray();
    }

    /// <summary>
    /// Pages 2000 and 2001 name object 9, which the file lacks, in an array of content streams they hold or in array 2002;
    /// the 1,001 objects from 100, each naming an object the file lacks, fill the validation's cap before them.
    /// </summary>
    private static byte[] PastTheCap()
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Junk 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [2000 0 R 2001 0 R] /Count 2 >>")
            .Stream(4, string.Empty, "BT ET")
            .WithObject(5, $"[{string.Concat(Enumerable.Range(100, 1001).Select(number => $"{number} 0 R "))}]")
            .WithObject(2000, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents [9 0 R 4 0 R] >>")
            .WithObject(2001, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Contents 2002 0 R >>")
            .WithObject(2002, "[9 0 R 4 0 R]");

        for (var number = 100; number < 1101; number++)
        {
            builder.WithObject(number, $"<< /X {number + 50000} 0 R >>");
        }

        return builder.BuildClassic(1, trailerEntries: Id);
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
            .BuildClassic(1, trailerEntries: Id),
        "orphans" => WithOrphans(2),
        "past-the-cap" => PastTheCap(),
        "lost-root" => new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 9 0 R >>")
            .WithObject(3, "<< /Type /Page /Parent 9 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(5, "<< /Type /Page /Parent 7 0 R /MediaBox [0 0 200 200] /Resources << >> >>")
            .WithObject(7, "<< /Type /Pages /Parent 9 0 R /Kids [5 0 R] /Count 1 /Rotate 90 >>")
            .BuildClassic(1, trailerEntries: Id),
        _ => Damage.StartXRefWrong(SignedHistory.Update(SignedHistory.Signed(docMdp: "2"), $"6: {SignedHistory.TextField("/V (x)")}")),
    };
}
