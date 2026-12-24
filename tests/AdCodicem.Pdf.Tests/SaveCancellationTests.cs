using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Saving under a caller's token and reporter (ADR 61): canceled at any check, a save throws
/// <see cref="OperationCanceledException"/> and leaves the document usable, the next save writing what an uninterrupted one
/// writes; an asynchronous save never calls the stream's synchronous <c>Write</c>; a save to a file deletes its temporary
/// file when canceled; progress is reported at start, at end and at a bounded rate between; neither a check nor a report
/// allocates.
/// </summary>
public sealed class SaveCancellationTests
{
    /// <summary>
    /// The documents the properties save: one section, three, a rebuild as the save settles the index, of one piece and of
    /// two, a stream copied in three pieces, and an edit the change set holds.
    /// </summary>
    public static TheoryData<string, bool> Files
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var name in (string[])["sound", "updated", "no-xref", "misplaced", "misplaced-large", "pieces", "edited", "objstm"])
            {
                data.Add(name, false);
                data.Add(name, true);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Files))]
    public async Task A_save_canceled_at_each_of_its_checks_throws_and_the_next_save_writes_what_an_uninterrupted_one_writes(string name, bool async)
    {
        byte[] expected;
        long checks;

        using (var document = Open(name))
        {
            expected = await Save(document, default, async);
            checks = document.Reader.LastOperationChecks;
        }

        checks.Should().BeGreaterThan(0);

        // Every check, each in turn: the save throws at it, whatever it was doing — the settling's rebuild, an object, a
        // piece of a stream —, and the same document saved again writes the bytes an uninterrupted save wrote.
        for (var cancelAt = 1L; cancelAt <= checks; cancelAt++)
        {
            using var document = Open(name);
            var monitor = new OperationMonitor(null, default, cancelAt);
            await FluentActions.Awaiting(async () => await Save(document, monitor, async))
                .Should().ThrowAsync<OperationCanceledException>($"the save was canceled at its check {cancelAt}");

            (await Save(document, default, async)).Should().Equal(expected, $"a save canceled at check {cancelAt} leaves the document as it was");

            if (name == "edited")
            {
                ((PdfString)document.Info!.Get(PdfName.Get("Title"))!).ToText().Should().Be("Edited", "the change set stays whole");
            }
        }
    }

    [Fact]
    public async Task Saving_asynchronously_never_calls_the_streams_synchronous_write()
    {
        var token = TestContext.Current.CancellationToken;

        // A stream copied in three pieces, and a thousand pages whose table is given to the stream a buffer at a time.
        foreach (var bytes in (byte[][])[Pieces(), Corpus.Read("documents/stress/reportlab-journal-1000-pages.pdf")])
        {
            using var document = new PdfReader().Open(bytes);
            var synchronous = new MemoryStream();
            var expected = document.Save(synchronous);
            using var output = new AsyncOnlyWriteStream(yields: true);
            var reports = new ProgressRecorder();

            var result = await document.SaveAsync(output, progress: reports, cancellationToken: token);

            output.Written.Should().Equal(synchronous.ToArray());
            result.BytesWritten.Should().Be(expected.BytesWritten);
            result.ObjectsWritten.Should().Be(expected.ObjectsWritten);
            output.AsyncWrites.Should().BeGreaterThan(1);
            output.WriteLengths.SkipLast(1).Should().OnlyContain(length => length >= PdfOutputBuffer.Capacity, "the stream is given a full buffer at a time");
            reports.Reports[^1].Should().Be(new PdfProgress(PdfProgressStage.Writing, result.ObjectsWritten, result.ObjectsWritten));

            // The buffer is given to the stream once it holds 64 KB: a stream's data, whatever its length, does not grow it.
            output.LargestWrite.Should().BeLessThanOrEqualTo(2 * PdfOutputBuffer.Capacity);
        }
    }

    [Fact]
    public async Task A_save_refuses_its_arguments_at_the_call_and_a_token_canceled_before_it_starts()
    {
        var bytes = CancellationTests.File("sound");
        using var document = new PdfReader().Open(bytes);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var token = cancellation.Token;

        FluentActions.Invoking(() => document.SaveAsync((Stream)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.SaveAsync(string.Empty)).Should().Throw<ArgumentException>();

        var unwritable = new MemoryStream(new byte[16], writable: false);
        FluentActions.Invoking(() => document.Save(unwritable)).Should().Throw<ArgumentException>().WithParameterName("output");
        FluentActions.Invoking(() => document.SaveAsync(unwritable)).Should().Throw<ArgumentException>().WithParameterName("output");

        var output = new MemoryStream();
        FluentActions.Invoking(() => document.Save(output, cancellationToken: token)).Should().Throw<OperationCanceledException>();
        await FluentActions.Awaiting(async () => await document.SaveAsync(output, cancellationToken: token)).Should().ThrowAsync<OperationCanceledException>();
        output.Length.Should().Be(0, "a save canceled before it starts writes nothing");

        document.Dispose();
        FluentActions.Invoking(() => document.SaveAsync(new MemoryStream())).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => document.SaveAsync(Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()))).Should().Throw<ObjectDisposedException>();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_save_to_a_file_canceled_midway_deletes_its_temporary_file_and_leaves_the_target_as_it_was(bool async)
    {
        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var target = Path.Combine(directory.FullName, "out.pdf");
            await File.WriteAllBytesAsync(target, "before"u8.ToArray(), TestContext.Current.CancellationToken);
            using var document = new PdfReader().Open(Pieces());
            using var cancellation = new CancellationTokenSource();

            // Canceled as the copy of the stream's data reports its first piece: the temporary file holds part of the file.
            var canceling = new ProgressRecorder(cancellation: cancellation, cancelWhen: (_, report) => report.Stage == PdfProgressStage.Copying);

            if (async)
            {
                await FluentActions.Awaiting(async () => await document.SaveAsync(target, progress: canceling, cancellationToken: cancellation.Token))
                    .Should().ThrowAsync<OperationCanceledException>();
            }
            else
            {
                FluentActions.Invoking(() => document.Save(target, progress: canceling, cancellationToken: cancellation.Token))
                    .Should().Throw<OperationCanceledException>();
            }

            directory.GetFiles().Select(file => file.Name).Should().Equal("out.pdf");
            (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal("before"u8.ToArray());

            // Saved again, uninterrupted, the file is the one a save into a stream writes.
            var expected = new MemoryStream();
            document.Save(expected, cancellationToken: TestContext.Current.CancellationToken);
            var result = async
                ? await document.SaveAsync(target, cancellationToken: TestContext.Current.CancellationToken)
                : document.Save(target, cancellationToken: TestContext.Current.CancellationToken);
            (await File.ReadAllBytesAsync(target, TestContext.Current.CancellationToken)).Should().Equal(expected.ToArray());
            result.BytesWritten.Should().Be(expected.Length);
            directory.GetFiles().Should().ContainSingle();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_document_read_from_its_file_is_copied_a_piece_at_a_time_as_one_held_in_memory_is(bool async)
    {
        var bytes = Pieces();
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

        try
        {
            var expected = new MemoryStream();

            using (var held = new PdfReader().Open(bytes))
            {
                held.Save(expected, cancellationToken: TestContext.Current.CancellationToken);
            }

            // Read from the file, a stream's pieces are read from it rather than lent from memory.
            using var document = new PdfReader().Open(path);
            var reports = new ProgressRecorder();
            (await Save(document, new OperationMonitor(reports, default), async)).Should().Equal(expected.ToArray());
            reports.Reports.Where(report => report.Stage == PdfProgressStage.Copying).Should().HaveCount(4);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Saving_asynchronously_over_the_file_the_document_reads_is_refused_at_the_call()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        await File.WriteAllBytesAsync(path, CancellationTests.File("sound"), TestContext.Current.CancellationToken);

        try
        {
            using var document = new PdfReader().Open(path);
            FluentActions.Invoking(() => document.SaveAsync(path)).Should().Throw<ArgumentException>().WithParameterName("path");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_save_reports_the_objects_it_writes_and_the_copy_of_a_long_stream_within_them()
    {
        var reports = new ProgressRecorder();
        int objects;

        using (var document = new PdfReader().Open(CancellationTests.File("sound")))
        {
            objects = document.Save(new MemoryStream(), progress: reports, cancellationToken: TestContext.Current.CancellationToken).ObjectsWritten;
        }

        objects.Should().Be(3);
        reports.Reports.Should().Equal(new PdfProgress(PdfProgressStage.Writing, 0, -1), new PdfProgress(PdfProgressStage.Writing, 3, 3));

        var bytes = Pieces();
        var pieces = new ProgressRecorder();
        PdfSaveResult result;

        using (var document = new PdfReader().Open(bytes))
        {
            result = document.Save(new MemoryStream(), progress: pieces, cancellationToken: TestContext.Current.CancellationToken);
        }

        var written = (long)result.ObjectsWritten;
        var length = (long)LongStreamLength;
        pieces.Reports.Should().Equal(
            new PdfProgress(PdfProgressStage.Writing, 0, -1),
            new PdfProgress(PdfProgressStage.Copying, 0, length),
            new PdfProgress(PdfProgressStage.Copying, DocumentRewriter.CopyBufferLength, length),
            new PdfProgress(PdfProgressStage.Copying, 2L * DocumentRewriter.CopyBufferLength, length),
            new PdfProgress(PdfProgressStage.Copying, length, length),
            new PdfProgress(PdfProgressStage.Writing, written, written));
    }

    [Fact]
    public void A_save_settling_the_index_reports_its_rebuild_before_its_objects()
    {
        var bytes = CancellationTests.File("misplaced");
        var reports = new ProgressRecorder();

        using (var document = new PdfReader().Open(bytes))
        {
            document.Save(new MemoryStream(), progress: reports, cancellationToken: TestContext.Current.CancellationToken);
        }

        reports.Reports.Should().StartWith([new PdfProgress(PdfProgressStage.Rebuilding, 0, bytes.Length)]);
        reports.Reports.Should().ContainInOrder(
            new PdfProgress(PdfProgressStage.Rebuilding, bytes.Length, bytes.Length), new PdfProgress(PdfProgressStage.Writing, 0, -1));
    }

    [Fact]
    public void A_save_of_many_objects_reports_once_a_thousand_of_them()
    {
        var reports = new ProgressRecorder();
        PdfSaveResult result;

        using (var document = new PdfReader().Open(Corpus.Read("documents/stress/reportlab-journal-1000-pages.pdf")))
        {
            result = document.Save(new MemoryStream(), progress: reports, cancellationToken: TestContext.Current.CancellationToken);
        }

        var written = result.ObjectsWritten;
        written.Should().BeGreaterThan(2 * OperationMonitor.UnitsPerReport);
        reports.Reports.Should().OnlyContain(report => report.Stage == PdfProgressStage.Writing);
        reports.Reports.Select(report => report.Completed).Should().Equal(
            [.. Enumerable.Range(0, (written - 1) / OperationMonitor.UnitsPerReport + 1).Select(i => (long)i * OperationMonitor.UnitsPerReport), written]);
        reports.Reports[^1].Total.Should().Be(written);
    }

    [Fact]
    public void What_is_read_after_a_save_answers_to_no_token_and_reports_nowhere()
    {
        using var cancellation = new CancellationTokenSource();
        var reports = new ProgressRecorder();
        using var document = new PdfReader().Open(CancellationTests.File("updated"));
        document.Save(new MemoryStream(), progress: reports, cancellationToken: cancellation.Token);
        var count = reports.Count;
        cancellation.Cancel();

        foreach (var number in document.ObjectNumbers)
        {
            _ = document.GetObject(number);
        }

        document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken).ObjectsWritten.Should().BeGreaterThan(0);
        reports.Count.Should().Be(count);
    }

    [Theory]
    [InlineData("updated", PdfSaveMode.FullRewrite, false)]
    [InlineData("pieces", PdfSaveMode.FullRewrite, false)]
    [InlineData("journal", PdfSaveMode.FullRewrite, false)]
    [InlineData("updated", PdfSaveMode.FullRewrite, true)]
    [InlineData("journal", PdfSaveMode.FullRewrite, true)]
    [InlineData("updated", PdfSaveMode.Incremental, false)]
    [InlineData("journal", PdfSaveMode.Incremental, false)]
    [InlineData("updated", PdfSaveMode.Incremental, true)]
    [InlineData("journal", PdfSaveMode.Incremental, true)]
    public void A_save_allocates_the_same_with_a_live_token_and_a_reporter(string name, PdfSaveMode mode, bool async)
    {
        using var document = Open(name);
        using var cancellation = new CancellationTokenSource();
        var reports = new ProgressRecorder();
        var output = new MemoryStream(4 * 1024 * 1024);
        var options = new PdfSaveOptions { Mode = mode };

        if (mode == PdfSaveMode.Incremental)
        {
            // An update with something to append: /Info edited, its packet brought in step where there is one.
            var info = document.Info?.Clone() ?? new PdfDictionary();
            info.Set(PdfName.Get("Title"), PdfString.FromText("Updated"));
            document.SetInfo(info);
        }

        // Saved once first, so that both measures read a document whose reads are made. A memory stream completes every
        // write at once, so an asynchronous save runs to its end on this thread, where the measure counts.
        _ = Save(document, output, options, async, null, default);
        var (without, with, rounds) = (long.MaxValue, long.MaxValue, 0);

        // The platform's incremental hash, which a save uses, allocates 224 bytes more the first time after a collection, and
        // the collections other tests cause can fall before every save of one measure and of none of the other (#1167). What it
        // adds is met by some saves alone, so the least of each over a few rounds is what the save allocates; what a token or a
        // reporter cost would be in every save.
        do
        {
            without = Math.Min(without, Allocations.Least(() => Save(document, output, options, async, null, default), out _));
            with = Math.Min(with, Allocations.Least(() => Save(document, output, options, async, reports, cancellation.Token), out _));
        }
        while (with != without && ++rounds < 10);

        with.Should().Be(without);
        reports.Count.Should().BeGreaterThan(0);

        static long Save(PdfDocument document, MemoryStream output, PdfSaveOptions options, bool async, ProgressRecorder? reports, CancellationToken token)
        {
            reports?.Clear();
            output.Position = 0;
            if (!async)
            {
                return document.Save(output, options, reports, token).BytesWritten;
            }

            var saving = document.SaveAsync(output, options, reports, token);
            return saving.IsCompleted ? saving.Result.BytesWritten : throw new InvalidOperationException("A memory stream completes the save on this thread.");
        }
    }

    [Fact]
    public void Data_of_the_callers_is_asked_for_its_bytes_once_however_many_pieces_it_is_copied_in()
    {
        using var document = new PdfReader().Open(CancellationTests.File("sound"));
        var data = new MadeEachTime(LongStreamLength);
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Extra"), document.AddObject(new PdfStream(new PdfDictionary(), data)));
        document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, catalog);
        var output = new MemoryStream();

        var reports = new ProgressRecorder();
        document.Save(output, progress: reports, cancellationToken: TestContext.Current.CancellationToken);

        data.Calls.Should().Be(1);
        reports.Reports.Where(report => report.Stage == PdfProgressStage.Copying).Select(report => report.Completed).Should().Equal(
            0, DocumentRewriter.CopyBufferLength, 2L * DocumentRewriter.CopyBufferLength, LongStreamLength);
        using var saved = new PdfReader().Open(output.ToArray());
        saved.Catalog!.GetStream(PdfName.Get("Extra"))!.GetRawBytes().Length.Should().Be(LongStreamLength);
    }

    [Fact]
    public void Data_of_one_piece_is_copied_within_its_object_and_data_that_comes_short_reports_no_bytes_as_objects()
    {
        // Exactly one piece long: no stage of its own.
        var reports = new ProgressRecorder();

        using (var document = WithStream(new MadeEachTime(DocumentRewriter.CopyBufferLength)))
        {
            document.Save(new MemoryStream(), progress: reports, cancellationToken: TestContext.Current.CancellationToken);
        }

        reports.Reports.Should().OnlyContain(report => report.Stage == PdfProgressStage.Writing);

        // Data of the caller's that gives fewer bytes than its length is refused; the bytes it gave are no objects written.
        var cut = new ProgressRecorder();

        using (var document = WithStream(new MadeEachTime(5000, given: 2000)))
        {
            FluentActions.Invoking(() => document.Save(new MemoryStream(), progress: cut, cancellationToken: TestContext.Current.CancellationToken))
                .Should().Throw<Diagnostics.PdfWriteException>();
        }

        cut.Reports.Should().OnlyContain(report => report.Completed < 10);
    }

    [Fact]
    public void A_save_answers_to_its_token_and_refuses_an_unwritable_stream_before_it_reads_a_signed_document()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, "<< /FT /Sig /V << /ByteRange [0 1 2 3] >> >>")
            .BuildClassic(1);
        using var document = new PdfReader().Open(bytes);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        FluentActions.Invoking(() => document.Save(new MemoryStream(new byte[4], writable: false))).Should().Throw<ArgumentException>().WithParameterName("output");
        FluentActions.Invoking(() => document.Save(new MemoryStream())).Should().Throw<Diagnostics.PdfSignatureInvalidationException>();

        // The index settled by the save refused, the next save's first check is its own, before the signatures are read.
        FluentActions.Invoking(() => document.Save(new MemoryStream(), cancellationToken: cancellation.Token)).Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_save_counts_its_checks_once_it_ends()
    {
        // At least one as it starts, one as it starts writing, one for each of the three objects; the opening's count replaced.
        using var document = new PdfReader().Open(CancellationTests.File("sound"));
        var opening = document.Reader.LastOperationChecks;
        document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        document.Reader.LastOperationChecks.Should().BeGreaterThanOrEqualTo(5).And.NotBe(opening);
    }

    [Fact]
    public void A_path_that_differs_from_the_documents_own_by_case_alone_names_another_file_where_names_are_case_sensitive()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var path = Path.Combine(directory.FullName, "doc.pdf");
            File.WriteAllBytes(path, CancellationTests.File("sound"));
            using var document = new PdfReader().Open(path);

            document.Save(Path.Combine(directory.FullName, "DOC.pdf"), cancellationToken: TestContext.Current.CancellationToken).ObjectsWritten.Should().Be(3);
            File.Exists(Path.Combine(directory.FullName, "DOC.pdf")).Should().BeTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_path_that_differs_by_case_alone_from_another_existing_file_replaces_that_file_where_names_are_case_sensitive()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory();

        try
        {
            // The file and its directory each spelled otherwise by case, and each there: two files, not one.
            var path = Path.Combine(directory.FullName, "dir", "doc.pdf");
            var other = Path.Combine(directory.FullName, "DIR", "doc.pdf");
            var sibling = Path.Combine(directory.FullName, "dir", "DOC.pdf");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            Directory.CreateDirectory(Path.GetDirectoryName(other)!);
            File.WriteAllBytes(path, CancellationTests.File("sound"));
            File.WriteAllBytes(other, "before"u8.ToArray());
            File.WriteAllBytes(sibling, "before"u8.ToArray());
            using var document = new PdfReader().Open(path);

            document.Save(other, cancellationToken: TestContext.Current.CancellationToken).ObjectsWritten.Should().Be(3);
            document.Save(sibling, cancellationToken: TestContext.Current.CancellationToken).ObjectsWritten.Should().Be(3);
            File.ReadAllBytes(other).Should().StartWith("%PDF-"u8.ToArray());
            File.ReadAllBytes(sibling).Should().Equal(File.ReadAllBytes(other));
            File.ReadAllBytes(path).Should().Equal(CancellationTests.File("sound"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Two_spellings_name_two_files_where_a_directory_lists_both_or_only_one_finds_a_file()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var upper = Path.Combine(directory.FullName, "A.pdf");
            var lower = Path.Combine(directory.FullName, "a.pdf");
            File.WriteAllBytes(upper, []);

            PdfDocument.NamesSameFile(upper, upper).Should().BeTrue();
            PdfDocument.NamesSameFile(upper, Path.Combine(directory.FullName, "B.pdf")).Should().BeFalse();
            File.WriteAllBytes(Path.Combine(directory.FullName, "Bb.pdf"), []);
            PdfDocument.NamesSameFile(upper, Path.Combine(directory.FullName, "Bb.pdf")).Should().BeFalse();

            // One spelling finds no file: the target is not there, or the source went since it was opened.
            PdfDocument.NamesSameFile(upper, lower).Should().BeFalse();
            PdfDocument.NamesSameFile(lower, upper).Should().BeFalse();

            // Both there, and the directory lists both: two files. A directory named otherwise by case alone, the same.
            File.WriteAllBytes(lower, []);
            PdfDocument.NamesSameFile(lower, upper).Should().BeFalse();
            Directory.CreateDirectory(Path.Combine(directory.FullName, "D"));
            Directory.CreateDirectory(Path.Combine(directory.FullName, "d"));
            File.WriteAllBytes(Path.Combine(directory.FullName, "D", "x.pdf"), []);
            File.WriteAllBytes(Path.Combine(directory.FullName, "d", "x.pdf"), []);
            PdfDocument.NamesSameFile(Path.Combine(directory.FullName, "d", "x.pdf"), Path.Combine(directory.FullName, "D", "x.pdf")).Should().BeFalse();

            // A hidden name is listed as any other.
            File.WriteAllBytes(Path.Combine(directory.FullName, ".h.pdf"), []);
            File.WriteAllBytes(Path.Combine(directory.FullName, ".H.pdf"), []);
            PdfDocument.NamesSameFile(Path.Combine(directory.FullName, ".h.pdf"), Path.Combine(directory.FullName, ".H.pdf")).Should().BeFalse();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void Two_spellings_in_a_directory_that_cannot_be_listed_are_taken_for_one_file()
    {
        // A privileged process lists any directory; a runner's user cannot list one it may only pass through.
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        Assert.SkipWhen(Environment.IsPrivilegedProcess, "A privileged process lists any directory: CI's runner user runs this.");

        var directory = Directory.CreateTempSubdirectory();
        var hidden = Path.Combine(directory.FullName, "hidden");

        try
        {
            Directory.CreateDirectory(hidden);
            File.WriteAllBytes(Path.Combine(hidden, "a.pdf"), []);
            File.WriteAllBytes(Path.Combine(hidden, "A.pdf"), []);
            File.SetUnixFileMode(hidden, UnixFileMode.UserExecute | UnixFileMode.UserWrite);

            // Not shown to be two files, the path is refused: a refusal costs another name, a wrong save the file read.
            PdfDocument.NamesSameFile(Path.Combine(hidden, "a.pdf"), Path.Combine(hidden, "A.pdf")).Should().BeTrue();

            // The first name that differs lies in a directory that can be listed, below one that cannot: refused all the same,
            // the walk stopping at the directory it cannot list rather than reading it as empty.
            File.SetUnixFileMode(hidden, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.CreateDirectory(Path.Combine(hidden, "Abc"));
            Directory.CreateDirectory(Path.Combine(hidden, "abc"));
            File.WriteAllBytes(Path.Combine(hidden, "Abc", "FILE.pdf"), []);
            File.WriteAllBytes(Path.Combine(hidden, "Abc", "file.pdf"), []);
            File.WriteAllBytes(Path.Combine(hidden, "abc", "file.pdf"), []);
            File.SetUnixFileMode(hidden, UnixFileMode.UserExecute | UnixFileMode.UserWrite);
            PdfDocument.NamesSameFile(Path.Combine(hidden, "abc", "file.pdf"), Path.Combine(hidden, "Abc", "FILE.pdf")).Should().BeTrue();
        }
        finally
        {
            File.SetUnixFileMode(hidden, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_canceled_save_whose_temporary_file_cannot_be_deleted_throws_its_cancellation(bool async)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var directory = Directory.CreateTempSubdirectory();

        try
        {
            var target = Path.Combine(directory.FullName, "out.pdf");
            using var document = new PdfReader().Open(Pieces());
            using var cancellation = new CancellationTokenSource();

            // As the copy reports its first piece, the temporary file is unlinked under the open stream and a directory takes
            // its name, which File.Delete refuses whoever runs the test, as a Windows file an indexer holds is refused.
            var canceling = new ProgressRecorder(cancellation: cancellation, cancelWhen: (_, report) =>
            {
                if (report.Stage != PdfProgressStage.Copying)
                {
                    return false;
                }

                var temporary = directory.GetFiles(".*.tmp").Should().ContainSingle().Subject.FullName;
                File.Delete(temporary);
                Directory.CreateDirectory(temporary);
                return true;
            });

            if (async)
            {
                await FluentActions.Awaiting(async () => await document.SaveAsync(target, progress: canceling, cancellationToken: cancellation.Token))
                    .Should().ThrowAsync<OperationCanceledException>();
            }
            else
            {
                FluentActions.Invoking(() => document.Save(target, progress: canceling, cancellationToken: cancellation.Token))
                    .Should().Throw<OperationCanceledException>();
            }

            // What the save could not delete stays; the target was never made.
            directory.GetDirectories().Should().ContainSingle().Which.Name.Should().EndWith(".tmp");
            File.Exists(target).Should().BeFalse();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_canceled_save_whose_temporary_files_directory_became_a_file_throws_its_cancellation()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var parent = Directory.CreateTempSubdirectory();
        var directory = Path.Combine(parent.FullName, "out");
        Directory.CreateDirectory(directory);

        try
        {
            using var document = new PdfReader().Open(Pieces());
            using var cancellation = new CancellationTokenSource();

            // The directory moves away under the open temporary file and a file takes its name: deleting the temporary file
            // then throws an IOException, as a Windows file another process holds does.
            var canceling = new ProgressRecorder(cancellation: cancellation, cancelWhen: (_, report) =>
            {
                if (report.Stage != PdfProgressStage.Copying)
                {
                    return false;
                }

                Directory.Move(directory, directory + "-gone");
                File.WriteAllBytes(directory, []);
                return true;
            });

            FluentActions.Invoking(() => document.Save(Path.Combine(directory, "out.pdf"), progress: canceling, cancellationToken: cancellation.Token))
                .Should().Throw<OperationCanceledException>();
            Directory.GetFiles(directory + "-gone").Should().ContainSingle().Which.Should().EndWith(".tmp");
        }
        finally
        {
            parent.Delete(recursive: true);
        }
    }

    private static PdfDocument WithStream(PdfStreamData data)
    {
        var document = new PdfReader().Open(CancellationTests.File("sound"));
        var catalog = document.Catalog!.Clone();
        catalog.Set(PdfName.Get("Extra"), document.AddObject(new PdfStream(new PdfDictionary(), data)));
        document.SetObject(((PdfReference)document.Trailer.GetRaw(PdfName.Root)!).Id, catalog);
        return document;
    }

    [Fact]
    public void A_save_canceled_as_a_long_stream_starts_copying_copies_its_first_piece_before_it_stops()
    {
        using var document = new PdfReader().Open(Pieces());
        using var cancellation = new CancellationTokenSource();
        var canceling = new ProgressRecorder(cancellation: cancellation, cancelWhen: (_, report) => report.Stage == PdfProgressStage.Copying);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Save(output, progress: canceling, cancellationToken: cancellation.Token))
            .Should().Throw<OperationCanceledException>();

        // Checked before each piece past the first: the first is copied, the second is not.
        output.Length.Should().BeInRange(DocumentRewriter.CopyBufferLength - PdfOutputBuffer.Capacity, DocumentRewriter.CopyBufferLength + PdfOutputBuffer.Capacity);
    }

    [Fact]
    public void Data_of_the_callers_that_cancels_as_it_is_asked_for_is_copied_and_the_next_check_stops_the_save()
    {
        // Data of one piece that cancels as its bytes are asked for: copied whole, the save stopped at the next object.
        using var cancellation = new CancellationTokenSource();
        var output = new MemoryStream();

        using (var document = WithStream(new CancelingData(500_000, 500_000, cancellation)))
        {
            FluentActions.Invoking(() => document.Save(output, cancellationToken: cancellation.Token)).Should().Throw<OperationCanceledException>();
        }

        output.Length.Should().BeGreaterThan(400_000, "the data asked for was copied before the next check");

        // Data that comes short and cancels: the check before the next piece stops the save, before the shortness is told.
        using var shortened = new CancellationTokenSource();

        using (var document = WithStream(new CancelingData(10, 5, shortened)))
        {
            FluentActions.Invoking(() => document.Save(new MemoryStream(), cancellationToken: shortened.Token)).Should().Throw<OperationCanceledException>();
        }
    }

    [Fact]
    public void Data_of_the_callers_is_told_from_a_documents_by_where_it_comes_from_not_by_the_position_it_gives()
    {
        // A position of the caller's own: the data is still asked for its bytes once, and still refused when it comes short.
        var output = new MemoryStream();

        using (var document = WithStream(new Positioned(2_000_000, first: 2_000_000, after: 10)))
        {
            document.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        }

        using (var saved = new PdfReader().Open(output.ToArray()))
        {
            saved.Catalog!.GetStream(PdfName.Get("Extra"))!.GetRawBytes().Length.Should().Be(2_000_000);
        }

        using (var document = WithStream(new Positioned(3, first: 2, after: 2)))
        {
            FluentActions.Invoking(() => document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken))
                .Should().Throw<Diagnostics.PdfWriteException>();
        }
    }

    [Fact]
    public void A_disposed_document_refuses_a_path_after_the_path_s_own_refusals()
    {
        var document = new PdfReader().Open(CancellationTests.File("sound"));
        document.Dispose();

        FluentActions.Invoking(() => document.Save((string)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => document.Save(string.Empty)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => document.Save("a\0b")).Should().Throw<ObjectDisposedException>();
    }

    /// <summary>Stream data of the caller's that cancels a token as its bytes are asked for, and gives as many as told.</summary>
    private sealed class CancelingData(int length, int given, CancellationTokenSource cancellation) : PdfStreamData
    {
        public override int Length => length;

        public override ReadOnlyMemory<byte> GetBytes()
        {
            cancellation.Cancel();
            return new byte[given];
        }
    }

    /// <summary>Stream data of the caller's that gives a position, and bytes that change once first given.</summary>
    private sealed class Positioned(int length, int first, int after) : PdfStreamData
    {
        private bool _given;

        public override int Length => length;

        public override long Position => 100;

        public override ReadOnlyMemory<byte> GetBytes()
        {
            var count = _given ? after : first;
            _given = true;
            return new byte[count];
        }
    }

    /// <summary>Stream data of the caller's that makes its bytes each time they are asked for, and counts the times.</summary>
    private sealed class MadeEachTime(int length, int given = -1) : PdfStreamData
    {
        public int Calls { get; private set; }

        public override int Length => length;

        public override ReadOnlyMemory<byte> GetBytes()
        {
            Calls++;
            return new byte[given < 0 ? length : given];
        }
    }

    private const int LongStreamLength = (2 * DocumentRewriter.CopyBufferLength) + 1000;

    /// <summary>A document whose page has a stream of 2 MB and some, copied in three pieces, and a short one.</summary>
    private static byte[] Pieces() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents [4 0 R 5 0 R] >>")
        .Stream(4, "", new string('q', LongStreamLength))
        .Stream(5, "", "Q")
        .BuildClassic(1);

    private static PdfDocument Open(string name)
    {
        if (name == "pieces")
        {
            return new PdfReader().Open(Pieces());
        }

        if (name == "objstm")
        {
            // Read with a cross-reference stream: saved with one, and object streams (slice 4).
            return new PdfReader().Open(Corpus.Read("documents/report/qpdf-objstm-report.pdf"));
        }

        if (name == "journal")
        {
            return new PdfReader().Open(Corpus.Read("documents/stress/reportlab-journal-1000-pages.pdf"));
        }

        if (name != "edited")
        {
            return new PdfReader().Open(CancellationTests.File(name));
        }

        var document = new PdfReader().Open(CancellationTests.File("updated"));
        var info = new PdfDictionary();
        info.Set(PdfName.Get("Title"), PdfString.FromText("Edited"));
        document.SetInfo(info);
        return document;
    }

    /// <summary>Saves <paramref name="document"/> under <paramref name="monitor"/>, synchronously or not, and gives the bytes.</summary>
    private static async Task<byte[]> Save(PdfDocument document, OperationMonitor monitor, bool async)
    {
        if (!async)
        {
            var output = new MemoryStream();
            _ = document.SaveUnder(output, null, monitor);
            return output.ToArray();
        }

        using var stream = new AsyncOnlyWriteStream();
        _ = await document.SaveUnderAsync(stream, null, monitor, TestContext.Current.CancellationToken);
        return stream.Written;
    }
}
