using System.Threading.Tasks.Sources;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A save, a validation or a change started from inside an operation the document runs — from a progress reporter, the output
/// stream or the source it calls — is refused (#634): it would read the document as the running operation left it, the
/// change set aside, and take that operation's token and reporter.
/// </summary>
public sealed class ReentryTests
{
    private static readonly PdfName Marker = PdfName.Get("Marker");

    /// <summary>How long one side of a test waits on the other before it fails: far past what a save of a few megabytes takes.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromMinutes(2);

    [Fact]
    public void A_save_started_from_a_validations_reporter_is_refused_and_the_validation_goes_on()
    {
        using var document = new PdfReader().Open(Minimal());
        Exception? refused = null;
        var reporter = new Once(() => refused = Catch(() => document.Save(new MemoryStream())));

        var report = new PdfValidator().Validate(document, reporter);

        refused.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a validation is under way");
        report.Should().BeEquivalentTo(new PdfValidator().Validate(document));
    }

    [Fact]
    public void A_save_or_a_validation_started_from_a_saves_reporter_is_refused_and_the_save_goes_on()
    {
        using var document = new PdfReader().Open(Minimal());
        Exception? save = null;
        Exception? validation = null;
        var reporter = new Once(() =>
        {
            save = Catch(() => document.Save(new MemoryStream()));
            validation = Catch(() => new PdfValidator().Validate(document));
        });
        var output = new MemoryStream();

        _ = document.Save(output, progress: reporter);

        save.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a save is under way");
        validation.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("A validation cannot start while a save");
        output.ToArray().Should().Equal(Saved(document));
    }

    [Fact]
    public void A_change_or_a_save_started_from_an_incremental_updates_reporter_is_refused_and_the_update_goes_on()
    {
        using var document = new PdfReader().Open(Minimal());
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText("Updated"));
        document.SetInfo(info);
        var update = new PdfSaveOptions { Mode = PdfSaveMode.Incremental };
        Exception? save = null;
        Exception? change = null;
        var reporter = new Once(() =>
        {
            save = Catch(() => document.Save(new MemoryStream(), update));
            change = Catch(() => document.RemoveInfo());
        });
        var expected = new MemoryStream();
        _ = document.Save(expected, update);
        var output = new MemoryStream();

        _ = document.Save(output, update, reporter);

        save.Should().BeOfType<InvalidOperationException>();
        change.Should().BeOfType<InvalidOperationException>();
        output.ToArray().Should().Equal(expected.ToArray(), "the update writes the document as it began");
    }

    [Fact]
    public void An_asynchronous_save_started_during_another_is_refused_at_the_call()
    {
        using var document = new PdfReader().Open(Minimal());
        Exception? refused = null;
        ValueTask<PdfSaveResult> returned = default;
        var reporter = new Once(() => refused = Catch(() => returned = document.SaveAsync(new MemoryStream())));

        _ = document.Save(new MemoryStream(), progress: reporter);

        refused.Should().BeOfType<InvalidOperationException>();
        returned.Should().Be(default(ValueTask<PdfSaveResult>), "the call threw, returning no task");
    }

    [Fact]
    public async Task A_save_started_from_the_output_stream_of_an_asynchronous_save_is_refused()
    {
        using var document = new PdfReader().Open(Minimal());
        Exception? refused = null;
        var output = new CallingStream(() => refused = Catch(() => document.Save(new MemoryStream())));

        _ = await document.SaveAsync(output);

        refused.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a save is under way");
        output.ToArray().Should().Equal(Saved(document));
    }

    [Fact]
    public void A_save_to_a_path_started_during_another_is_refused_before_the_path_is_touched()
    {
        // The directory does not exist: a save that went as far as making its temporary file would fail on it instead.
        using var document = new PdfReader().Open(Minimal());
        var path = Path.Combine(Path.GetTempPath(), $"adcodicem-absent-{Guid.NewGuid():N}", "out.pdf");
        Exception? refused = null;
        var reporter = new Once(() => refused = Catch(() => document.Save(path)));

        _ = document.Save(new MemoryStream(), progress: reporter);

        refused.Should().BeOfType<InvalidOperationException>();
        FluentActions.Invoking(() => document.Save(path)).Should().Throw<DirectoryNotFoundException>("outside another save, the same call reaches the path");
    }

    [Theory]
    [InlineData("set")]
    [InlineData("add")]
    [InlineData("remove")]
    [InlineData("info")]
    public void A_change_made_during_a_save_is_refused_and_the_save_writes_the_document_as_it_began(string change)
    {
        // The first report comes before the first object is written: a change recorded then would be written.
        using var document = new PdfReader().Open(Minimal());
        var before = Saved(document);
        Exception? refused = null;
        var output = new MemoryStream();

        _ = document.Save(output, progress: new Once(() => refused = Catch(() => Change(document, change))));

        refused.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("The document cannot change while a save is under way");
        output.ToArray().Should().Equal(before);
        Unchanged(document, before);
    }

    [Fact]
    public void A_change_made_from_the_output_stream_of_a_save_is_refused()
    {
        using var document = new PdfReader().Open(Minimal());
        var before = Saved(document);
        Exception? refused = null;
        var output = new CallingStream(() => refused = Catch(() => Change(document, "set")));

        _ = document.Save(output);

        refused.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("The document cannot change while a save is under way");
        Unchanged(document, before);
    }

    [Fact]
    public async Task A_document_whose_asynchronous_save_has_not_completed_refuses_a_change_a_save_and_a_validation()
    {
        using var document = new PdfReader().Open(Minimal());
        var before = Saved(document);
        var output = new GatedStream();

        var saving = document.SaveAsync(output, cancellationToken: TestContext.Current.CancellationToken);

        output.Reached.IsCompleted.Should().BeTrue("the save waits on the output's first write");
        saving.IsCompleted.Should().BeFalse();
        // Added, not set: setting the catalog reads it first, which is refused as a read (#670).
        Catch(() => Change(document, "add")).Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("The document cannot change while a save is under way");
        Catch(() => document.Save(new MemoryStream())).Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("A save cannot start while a save is under way");
        Catch(() => new PdfValidator().Validate(document)).Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("A validation cannot start while a save is under way");

        output.Release();
        _ = await saving;

        output.ToArray().Should().Equal(before);
        _ = new PdfValidator().Validate(document);
        Change(document, "set");
        Text(Saved(document)).Should().Contain("/Marker 1");
    }

    [Fact]
    public async Task Layers_of_a_document_disposed_while_its_save_waits_are_a_disposed_document_s()
    {
        var document = new PdfReader().Open(ManyPages());
        var layers = document.Layers;
        var configuration = layers.Default;
        _ = configuration.Shown;
        var output = new GatedStream();
        var saving = document.SaveAsync(output, cancellationToken: TestContext.Current.CancellationToken).AsTask();
        saving.IsCompleted.Should().BeFalse();

        document.Dispose();

        Catch(() => _ = layers.Count).Should().BeOfType<ObjectDisposedException>();
        Catch(() => layers.Add("New")).Should().BeOfType<ObjectDisposedException>();
        Catch(() => _ = configuration.Shown).Should().BeOfType<ObjectDisposedException>();
        output.Release();
        await saving.ContinueWith(static _ => { }, TestContext.Current.CancellationToken, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    [Fact]
    public async Task A_document_whose_asynchronous_save_has_not_completed_refuses_a_read_and_its_save_reads_on()
    {
        using var document = new PdfReader().Open(ManyPages());
        _ = document.Outline;
        var layers = document.Layers;
        var configuration = layers.Default;
        _ = configuration.Shown;
        var before = Saved(document);
        var page = document.GetObject(1).Should().BeOfType<PdfDictionary>().Subject.GetDictionary(PdfName.Pages)!.GetRaw(PdfName.Get("Kids"));
        using var numbers = document.ObjectNumbers.GetEnumerator();
        numbers.MoveNext().Should().BeTrue();
        var output = new GatedStream();
        Exception? reporterRead = null;
        var reporter = new Once(() => reporterRead = Catch(() => _ = document.GetObject(3)));

        var saving = document.SaveAsync(output, progress: reporter, cancellationToken: TestContext.Current.CancellationToken);

        saving.IsCompleted.Should().BeFalse();
        const string Refusal = "The document cannot be read while a save is under way";
        Catch(() => document.GetObject(1)).Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith(Refusal);
        Catch(() => document.GetObject(new PdfObjectId(1, 0))).Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith(Refusal);
        Catch(() => _ = document.Trailer).Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith(Refusal);
        Catch(() => _ = document.Catalog).Should().BeOfType<InvalidOperationException>();
        Catch(() => _ = document.Info).Should().BeOfType<InvalidOperationException>();
        Catch(() => _ = document.ObjectCount).Should().BeOfType<InvalidOperationException>();
        Catch(() => _ = document.ObjectNumbers).Should().BeOfType<InvalidOperationException>();
        Catch(() => _ = document.Outline).Should().BeOfType<InvalidOperationException>();
        Catch(() => _ = layers.Count).Should().BeOfType<InvalidOperationException>();
        Catch(() => layers.Add("New")).Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith(Refusal);
        Catch(() => _ = configuration.Shown).Should().BeOfType<InvalidOperationException>();
        Catch(() => numbers.MoveNext()).Should().BeOfType<InvalidOperationException>();
        Catch(() => ((PdfArray)page!)[0].Resolve()).Should().BeOfType<InvalidOperationException>();

        output.Release();
        _ = await saving;

        // The save's own reporter read as the save does; the save wrote what it began with, and the document reads again,
        // from this thread or from another, outside any save's execution context.
        reporterRead.Should().BeNull();
        output.ToArray().Should().Equal(before);
        document.GetObject(3).Should().BeOfType<PdfDictionary>();
        document.ObjectCount.Should().BeGreaterThan(0);
        PdfObject? elsewhere = null;
        Thread other;

        using (ExecutionContext.SuppressFlow())
        {
            other = new Thread(() => elsewhere = document.GetObject(3));
            other.Start();
        }

        other.Join();
        elsewhere.Should().BeOfType<PdfDictionary>();
    }

    [Fact]
    public async Task An_asynchronous_save_reads_on_after_its_waits_whatever_flows_and_its_stream_reads_only_before_waiting()
    {
        using var document = new PdfReader().Open(ManyPages());
        var before = Saved(document);
        var output = new ReadingStream(document);
        Task saving;

        // The caller's execution context does not flow into the save's continuations: the save's own reads are its own all
        // the same.
        using (ExecutionContext.SuppressFlow())
        {
            saving = document.SaveAsync(output, cancellationToken: TestContext.Current.CancellationToken).AsTask();
        }

        await saving;

        output.ToArray().Should().Equal(before);
        output.Waits.Should().BeGreaterThan(1);
        output.BeforeWaiting.Should().BeNull();
        output.WhileWaiting.Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith("The document cannot be read while a save is under way");
    }

    [Fact]
    public async Task A_read_made_while_an_asynchronous_save_runs_on_another_thread_is_refused_and_the_saves_reporter_reads()
    {
        // A stream of four megabytes: its data is copied a megabyte at a time, each piece reported, then written through a write
        // that resumes the save on the thread pool.
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R >>")
            .Stream(4, "", new string('q', 4 << 20))
            .BuildClassic(1));
        var before = Saved(document);
        var output = new PoolStream();
        using var running = new ManualResetEventSlim();
        using var gate = new ManualResetEventSlim();
        Exception? reporterRead = null;
        var resumed = false;

        // Held at the first report after a write resumed the save elsewhere, until the caller has read; bounded, so that a
        // caller that never releases it fails the test rather than holds a thread for good.
        var reporter = new Each(report =>
        {
            if (output.Resumed && !resumed)
            {
                resumed = true;
                reporterRead = Catch(() => _ = document.GetObject(3));
                running.Set();

                if (!gate.Wait(Deadline, TestContext.Current.CancellationToken))
                {
                    throw new TimeoutException("The caller never released the save's reporter.");
                }
            }
        });

        // The caller reads from a thread of its own, started before the save: the reporter may hold the thread that called
        // SaveAsync — the save copies on while a write it has not awaited yet resumes on the pool — or a pool thread whose
        // local queue keeps a work item no other thread steals while the pool is saturated; either way, a caller that
        // waited for SaveAsync to return, or for the pool, would never come, and the whole suite hung on it (#746).
        using var finished = new ManualResetEventSlim();
        var reached = false;
        Exception? callerRead = null;
        var caller = new Thread(() =>
        {
            try
            {
                reached = WaitHandle.WaitAny([running.WaitHandle, finished.WaitHandle], Deadline) == 0;
                callerRead = reached ? Catch(() => document.GetObject(3)) : null;
            }
            finally
            {
                gate.Set();
            }
        })
        {
            IsBackground = true,
        };
        caller.Start();

        var saving = document.SaveAsync(output, progress: reporter, cancellationToken: TestContext.Current.CancellationToken).AsTask();
        _ = saving.ContinueWith(_ => finished.Set(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

        _ = await saving;
        caller.Join(Deadline).Should().BeTrue("the caller ends once the save has");

        reached.Should().BeTrue("the save reaches its reporter");
        callerRead.Should().BeOfType<InvalidOperationException>().Which.Message.Should().StartWith("The document cannot be read while a save is under way");
        reporterRead.Should().BeNull();
        output.ToArray().Should().Equal(before);
    }

    [Fact]
    public async Task An_asynchronous_save_reads_on_whatever_thread_its_frames_resume_on()
    {
        // Each write completes from a thread of its own that has a synchronization context: the save's frame that awaited it
        // runs there, and the frames above it, which cannot run inline under that context, on the thread pool.
        using var document = new PdfReader().Open(ManyPages());
        var before = Saved(document);
        var output = new ContextCompletedStream();

        _ = await document.SaveAsync(output, cancellationToken: TestContext.Current.CancellationToken);

        output.ToArray().Should().Equal(before);
        output.Completed.Should().BeGreaterThan(1);

        // The save wrote on, and so read on, from threads none of the writes completed from.
        output.WritingThreads.Keys.Should().NotBeEmpty().And.NotIntersectWith(output.CompletingThreads.Keys);
    }

    [Fact]
    public void A_saves_reporter_reads_on_the_saves_thread_under_another_execution_context()
    {
        // The reporter runs the read in a context captured before the save, which does not name it: the save's thread does.
        using var document = new PdfReader().Open(Minimal());
        var captured = ExecutionContext.Capture()!;
        Exception? read = null;
        var reporter = new Once(() => ExecutionContext.Run(captured, _ => read = Catch(() => _ = document.ObjectCount), null));

        _ = document.Save(new MemoryStream(), progress: reporter);

        read.Should().BeNull();
    }

    [Fact]
    public async Task A_document_disposed_while_its_asynchronous_save_has_not_completed_does_not_throw_and_the_save_fails()
    {
        var document = new PdfReader().Open(ManyPages());
        var output = new GatedStream();

        var saving = document.SaveAsync(output, cancellationToken: TestContext.Current.CancellationToken);

        saving.IsCompleted.Should().BeFalse();
        FluentActions.Invoking(document.Dispose).Should().NotThrow();
        FluentActions.Invoking(document.Dispose).Should().NotThrow();
        output.Release();

        await FluentActions.Awaiting(async () => await saving).Should().ThrowAsync<ObjectDisposedException>();
    }

    [Fact]
    public void A_document_whose_save_failed_saves_and_changes_again()
    {
        using var document = new PdfReader().Open(Minimal());

        FluentActions.Invoking(() => document.Save(new FailingStream())).Should().Throw<IOException>();
        FluentActions.Invoking(() => document.SaveAsync(new FailingStream()).AsTask().GetAwaiter().GetResult()).Should().Throw<IOException>();

        Change(document, "set");
        Text(Saved(document)).Should().Contain("/Marker 1");
    }

    [Fact]
    public void A_change_made_from_a_validations_reporter_is_refused_and_the_validation_goes_on()
    {
        using var document = new PdfReader().Open(Minimal());
        var before = Saved(document);
        var expected = new PdfValidator().Validate(document);
        Exception? refused = null;
        var reporter = new Once(() => refused = Catch(() => Change(document, "set")));

        var report = new PdfValidator().Validate(document, reporter);

        refused.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("The document cannot change while a validation is under way");
        report.Should().BeEquivalentTo(expected);
        Unchanged(document, before);
    }

    [Fact]
    public void A_save_or_a_change_started_from_inside_a_read_of_the_source_is_refused()
    {
        using var source = new CallbackSource(Minimal());
        using var document = new PdfReader().Open(source, ownsSource: false);
        Exception? save = null;
        Exception? change = null;
        source.OnNextRead = () =>
        {
            save = Catch(() => document.Save(new MemoryStream()));
            change = Catch(() => Change(document, "add"));
        };

        _ = document.GetObject(new PdfObjectId(3));

        save.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("A save cannot start while a read of the document is under way");
        change.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("The document cannot change while a read of the document is under way");
        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance, "the refused addition was not recorded");
    }

    [Fact]
    public void A_save_or_a_change_started_from_inside_the_read_a_first_change_makes_of_the_file_is_refused()
    {
        // The first change settles the index, reading the file alone: no object is loaded then, and no rebuild runs.
        using var source = new CallbackSource(Minimal());
        using var document = new PdfReader().Open(source, ownsSource: false);
        Exception? save = null;
        Exception? change = null;
        source.OnNextRead = () =>
        {
            save = Catch(() => document.Save(new MemoryStream()));
            change = Catch(() => Change(document, "add"));
        };

        Change(document, "set");

        save.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a read of the document");
        change.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a read of the document");
        Text(Saved(document)).Should().Contain("/Marker 1");
        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance, "the refused addition was not recorded");
    }

    [Fact]
    public void A_save_or_a_change_started_from_inside_a_rebuild_run_outside_any_operation_is_refused()
    {
        // A validation canceled in its rebuild leaves it to what next describes the index, which runs it outside any
        // operation and any read of an object.
        using var source = new CallbackSource(CancellationTests.File("misplaced"));
        using var document = new PdfReader().Open(source, ownsSource: false);
        using var cancellation = new CancellationTokenSource();
        var canceling = new ProgressRecorder(cancellation: cancellation, cancelWhen: (_, report) => report.Stage == PdfProgressStage.Rebuilding);
        FluentActions.Invoking(() => new PdfValidator().Validate(document, canceling, cancellation.Token)).Should().Throw<OperationCanceledException>();
        Exception? save = null;
        Exception? change = null;
        source.OnNextRead = () =>
        {
            save = Catch(() => document.Save(new MemoryStream()));
            change = Catch(() => Change(document, "add"));
        };

        _ = document.ObjectCount;

        save.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a read of the document");
        change.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("a read of the document");
        document.GetObject(new PdfObjectId(5)).Should().BeSameAs(PdfNull.Instance, "the refused addition was not recorded");
    }

    [Fact]
    public void An_edit_started_from_inside_a_rebuild_a_load_set_off_is_refused_and_loses_nothing()
    {
        // Page 4 is in an object stream whose count is object 31, which the index misplaces: the rebuild that finds 31 opens the
        // stream once the load has ended, and not from within it.
        var file = new HandWrittenFile(version: "1.5");
        var at = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] >>"),
            [3] = file.Object(3, "<< /Type /Page /Parent 2 0 R >>"),
            [30] = file.Object(30, "<< /Type /ObjStm /N 31 0 R /First 4 /Length 35 >>\nstream\n4 0 << /Type /Page /Parent 2 0 R >>\nendstream"),
        };
        _ = file.Object(31, "1");
        at[31] = file.Position + 100_000;
        file.CompressedCrossReferenceStream(32, 33, number => number == 4 ? (2, 30, 0) : at.TryGetValue(number, out var offset) ? (1, (int)offset, 0) : (0, 0, 0), "/Root 1 0 R");
        var refused = 0;

        for (var (read, reads) = (0, 1); read < reads; read++)
        {
            using var source = new CallbackSource(file.Bytes);
            using var document = new PdfReader().Open(source, ownsSource: false);
            reads = 0;
            source.OnEveryRead = () => refused += reads++ == read && Catch(() => document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90)) is not null ? 1 : 0;

            _ = document.GetObject(new PdfObjectId(31));

            source.OnEveryRead = null;
            document.GetObject(new PdfObjectId(4)).Should().BeOfType<PdfDictionary>($"the edit was refused in read {read}");
        }

        refused.Should().BeGreaterThan(1);
    }

    /// <summary>Pages enough that a save reads on past the output's first write, where a gated stream makes it wait.</summary>
    private static byte[] ManyPages()
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(3, 200).Select(number => $"{number} 0 R"))}] /Count 200 >>");

        for (var number = 3; number < 203; number++)
        {
            builder.WithObject(number, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Padding ({new string('x', 1000)}) >>");
        }

        return builder.BuildClassic(1);
    }

    private static byte[] Minimal() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
        .BuildClassic(1);

    private static void Change(PdfDocument document, string change)
    {
        switch (change)
        {
            case "set":
                var catalog = document.Catalog!.Clone();
                catalog.Set(Marker, PdfInteger.Create(1));
                document.SetObject(new PdfObjectId(1), catalog);
                break;
            case "add":
                _ = document.AddObject(PdfInteger.Create(1));
                break;
            case "remove":
                document.RemoveObject(new PdfObjectId(3));
                break;
            default:
                var info = new PdfDictionary();
                info.Set(Marker, PdfInteger.Create(1));
                document.SetInfo(info);
                break;
        }
    }

    /// <summary>
    /// Asserts that no change was recorded: the document saves as <paramref name="before"/>, and no number past the file's
    /// reads an object — a full rewrite leaves out an added object nothing refers to, which the bytes would not show.
    /// </summary>
    private static void Unchanged(PdfDocument document, byte[] before)
    {
        Saved(document).Should().Equal(before, "the refused change was not recorded");
        document.GetObject(new PdfObjectId(4)).Should().BeSameAs(PdfNull.Instance, "the refused addition was not recorded");
    }

    private static byte[] Saved(PdfDocument document)
    {
        var output = new MemoryStream();
        _ = document.Save(output);
        return output.ToArray();
    }

    private static string Text(byte[] bytes) => System.Text.Encoding.Latin1.GetString(bytes);

    private static Exception? Catch(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }

    /// <summary>A reporter that runs <paramref name="action"/> at its first report only.</summary>
    private sealed class Once(Action action) : IProgress<PdfProgress>
    {
        private bool _done;

        public void Report(PdfProgress value)
        {
            if (!_done)
            {
                _done = true;
                action();
            }
        }
    }

    /// <summary>A stream that runs <paramref name="action"/> at its first write, whichever way it is written.</summary>
    private sealed class CallingStream(Action action) : MemoryStream
    {
        private bool _done;

        public override void Write(byte[] buffer, int offset, int count)
        {
            Call();
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Call();
            base.Write(buffer);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Call();
            return base.WriteAsync(buffer, cancellationToken);
        }

        private void Call()
        {
            if (!_done)
            {
                _done = true;
                action();
            }
        }
    }

    /// <summary>A stream whose first asynchronous write or flush waits until <see cref="Release"/>.</summary>
    private sealed class GatedStream : MemoryStream
    {
        private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Reached => _reached.Task;

        public void Release() => _gate.TrySetResult();

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Wait();
            await base.WriteAsync(buffer, cancellationToken);
        }

        public override async Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        {
            await Wait();
            await base.WriteAsync(buffer.AsMemory(offset, count), cancellationToken);
        }

        public override async Task FlushAsync(CancellationToken cancellationToken)
        {
            await Wait();
            await base.FlushAsync(cancellationToken);
        }

        private Task Wait()
        {
            _ = _reached.TrySetResult();
            return _gate.Task;
        }
    }

    /// <summary>
    /// A stream whose every asynchronous write reads the document before it waits, and again once it waits, and completes
    /// later.
    /// </summary>
    private sealed class ReadingStream(PdfDocument document) : MemoryStream
    {
        public int Waits { get; private set; }

        public Exception? BeforeWaiting { get; private set; }

        public Exception? WhileWaiting { get; private set; }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            BeforeWaiting ??= Catch(() => _ = document.GetObject(3));
            Waits++;
            await Task.Yield();
            WhileWaiting ??= Catch(() => _ = document.GetObject(3));
            await base.WriteAsync(buffer, cancellationToken);
        }
    }

    /// <summary>A stream whose every asynchronous write completes on the thread pool.</summary>
    private sealed class PoolStream : MemoryStream
    {
        public bool Resumed { get; private set; }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            await base.WriteAsync(buffer, cancellationToken);
            Resumed = true;
        }
    }

    /// <summary>
    /// A stream whose asynchronous writes complete, once awaited, from a new thread whose synchronization context posts to
    /// the thread pool, the awaiting continuation run inline there.
    /// </summary>
    private sealed class ContextCompletedStream : MemoryStream, IValueTaskSource
    {
        private ManualResetValueTaskSourceCore<bool> _core;
        private int _completed;

        public int Completed => Volatile.Read(ref _completed);

        public System.Collections.Concurrent.ConcurrentDictionary<int, bool> CompletingThreads { get; } = new();

        /// <summary>Gets the threads the writes after the first were given from, the save's frames having resumed there.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<int, bool> WritingThreads { get; } = new();

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Completed > 0)
            {
                WritingThreads[Environment.CurrentManagedThreadId] = true;
            }

            Write(buffer.Span);
            _core.Reset();
            return new ValueTask(this, _core.Version);
        }

        public void GetResult(short token) => _core.GetResult(token);

        public ValueTaskSourceStatus GetStatus(short token) => _core.GetStatus(token);

        public void OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
        {
            _core.OnCompleted(continuation, state, token, flags);
            var completing = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new PoolContext());
                CompletingThreads[Environment.CurrentManagedThreadId] = true;
                Interlocked.Increment(ref _completed);
                _core.SetResult(true);
            })
            {
                IsBackground = true,
            };
            completing.Start();
        }
    }

    /// <summary>A synchronization context of its own type, which posts to the thread pool.</summary>
    private sealed class PoolContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state) => ThreadPool.QueueUserWorkItem(_ => d(state));
    }

    /// <summary>A reporter that runs an action at each report.</summary>
    private sealed class Each(Action<PdfProgress> action) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value) => action(value);
    }

    /// <summary>A stream whose every write fails.</summary>
    private sealed class FailingStream : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => throw new IOException("The output failed.");

        public override void Write(ReadOnlySpan<byte> buffer) => throw new IOException("The output failed.");

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
            ValueTask.FromException(new IOException("The output failed."));
    }
}
