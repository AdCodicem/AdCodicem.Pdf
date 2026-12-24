using System.IO.Compression;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Where a split writes its parts (<see cref="PdfSplitOutput"/>): a folder, a zip archive, the caller's streams; what is left
/// when a write fails, and that nothing is replaced unless asked for.
/// </summary>
public class SplitOutputTests
{
    private static readonly PdfSplitter Splitter = new();

    public static TheoryData<bool> Ways => new() { false, true };

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_folder_is_made_and_holds_each_part_under_its_name(bool async)
    {
        using var directory = new TempDirectory();
        using var document = PdfSplitterTests.Document(2);
        var folder = Path.Combine(directory.Path, "volume", "parts");
        var plan = Splitter.Analyze(document);

        await WriteAsync(plan, PdfSplitOutput.ToFolder(folder), async);

        Names(folder).Should().Equal("1-Page 1.pdf", "2-Page 2.pdf");
        using var second = new PdfReader().Open(Path.Combine(folder, "2-Page 2.pdf"));
        PdfSplitterTests.Marks(second).Should().Equal("p2");
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_file_there_already_is_refused_before_a_byte_is_written_unless_overwritten(bool async)
    {
        using var directory = new TempDirectory();
        using var document = PdfSplitterTests.Document(2);
        var plan = Splitter.Analyze(document);
        var taken = Path.Combine(directory.Path, "2-Page 2.pdf");
        await File.WriteAllTextAsync(taken, "mine", TestContext.Current.CancellationToken);

        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.ToFolder(directory.Path), async)).Should().ThrowAsync<IOException>().WithMessage("*2-Page 2.pdf' exists already: nothing was written.");
        Names(directory.Path).Should().Equal("2-Page 2.pdf");
        (await File.ReadAllTextAsync(taken, TestContext.Current.CancellationToken)).Should().Be("mine");

        await WriteAsync(plan, PdfSplitOutput.ToFolder(directory.Path, overwrite: true), async);
        Names(directory.Path).Should().Equal("1-Page 1.pdf", "2-Page 2.pdf");
        using var second = new PdfReader().Open(taken);
        PdfSplitterTests.Marks(second).Should().Equal("p2");
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_zip_archive_holds_each_part_stored_and_the_same_bytes_every_time(bool async)
    {
        using var directory = new TempDirectory();
        using var document = PdfSplitterTests.Document(2);
        var plan = Splitter.Analyze(document);
        var path = Path.Combine(directory.Path, "parts.zip");
        var stream = new WriteOnly();

        await WriteAsync(plan, PdfSplitOutput.ToZip(path), async);
        await WriteAsync(plan, PdfSplitOutput.ToZip(stream), async);

        Names(directory.Path).Should().Equal("parts.zip");
        using (var archive = await ZipFile.OpenReadAsync(path, TestContext.Current.CancellationToken))
        {
            archive.Entries.Select(entry => entry.Name).Should().Equal("1-Page 1.pdf", "2-Page 2.pdf");
            archive.Entries.Should().OnlyContain(entry => entry.CompressedLength == entry.Length && entry.LastWriteTime.Year == 1980);
            using var copy = new MemoryStream();
            await using (var part = await archive.Entries[1].OpenAsync(TestContext.Current.CancellationToken))
            {
                await part.CopyToAsync(copy, TestContext.Current.CancellationToken);
            }

            using var second = new PdfReader().Open(copy.ToArray());
            PdfSplitterTests.Marks(second).Should().Equal("p2");
        }

        stream.Closed.Should().BeFalse("a stream of the caller's is left open");
        using var again = new ZipArchive(new MemoryStream(stream.Bytes));
        again.Entries.Should().HaveCount(2).And.OnlyContain(entry => entry.CompressedLength != entry.Length, "an entry whose length follows it is deflated, the only one a reader that does not seek finds the end of");

        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.ToZip(path), async)).Should().ThrowAsync<IOException>();
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        await WriteAsync(plan, PdfSplitOutput.ToZip(path, overwrite: true), async);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(bytes);
        Names(directory.Path).Should().Equal("parts.zip");
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_split_canceled_keeps_the_parts_written_whole_and_no_other(bool async)
    {
        using var directory = new TempDirectory();
        using var document = PdfSplitterTests.Document(3);
        var plan = Splitter.Analyze(document);
        var folder = Path.Combine(directory.Path, "parts");
        var zip = Path.Combine(directory.Path, "parts.zip");
        var stream = new WriteOnly();

        await Canceled(PdfSplitOutput.ToFolder(folder));
        await Canceled(PdfSplitOutput.ToZip(zip));
        await Canceled(PdfSplitOutput.ToZip(stream));

        Names(folder).Should().Equal("1-Page 1.pdf");
        Names(directory.Path).Should().BeEmpty("an archive cut short is no archive");
        FluentActions.Invoking(() => new ZipArchive(new MemoryStream(stream.Bytes))).Should().Throw<InvalidDataException>("the archive's directory is not written");

        async Task Canceled(PdfSplitOutput output)
        {
            using var source = new CancellationTokenSource();
            await FluentActions.Awaiting(() => WriteAsync(plan, output, async, new CancelInSecondPart(source), source.Token)).Should().ThrowAsync<OperationCanceledException>();
        }
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_part_whose_name_is_taken_as_it_is_written_leaves_no_temporary_file(bool async)
    {
        using var directory = new TempDirectory();
        using var document = PdfSplitterTests.Document(1);
        var plan = Splitter.Analyze(document);
        var taken = Path.Combine(directory.Path, plan.Parts[0].FileName);
        var progress = new Then(() => File.WriteAllText(taken, "another's"));

        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.ToFolder(directory.Path), async, progress)).Should().ThrowAsync<IOException>();

        Names(directory.Path).Should().Equal(plan.Parts[0].FileName);
        (await File.ReadAllTextAsync(taken, TestContext.Current.CancellationToken)).Should().Be("another's");
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_part_cut_short_is_not_ended_in_the_archive_of_the_caller_s_stream(bool async)
    {
        using var document = PdfSplitterTests.Document(1);
        var plan = Splitter.Analyze(document);
        using var stream = new MemoryStream();

        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.ToZip(stream), async, new Then(() => throw new InvalidOperationException("Stopped."))))
            .Should().ThrowAsync<InvalidOperationException>();

        stream.ToArray().Should().BeEmpty("closed, the entry would be written with its checksum and its lengths, as if the part were whole");
    }

    [Fact]
    public void A_split_canceled_before_it_starts_touches_nothing()
    {
        using var directory = new TempDirectory();
        using var document = PdfSplitterTests.Document(1);
        var folder = Path.Combine(directory.Path, "parts");

        FluentActions.Invoking(() => Splitter.Write(Splitter.Analyze(document), PdfSplitOutput.ToFolder(folder), cancellationToken: new CancellationToken(true)))
            .Should().Throw<OperationCanceledException>();
        Directory.Exists(folder).Should().BeFalse();
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task Each_stream_the_caller_opens_is_closed_as_its_part_ends_or_fails(bool async)
    {
        using var document = PdfSplitterTests.Document(2);
        var plan = Splitter.Analyze(document);
        var streams = new List<WriteOnly>();

        await WriteAsync(plan, PdfSplitOutput.To(part =>
        {
            streams.Should().OnlyContain(stream => stream.Closed);
            streams.Add(new WriteOnly());
            return streams[^1];
        }), async);
        streams.Should().HaveCount(2).And.OnlyContain(stream => stream.Closed);

        var failing = new WriteOnly { Fails = true };
        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.To(_ => failing), async)).Should().ThrowAsync<IOException>().WithMessage("The disk is full.");
        failing.Closed.Should().BeTrue();
        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.To(_ => null!), async)).Should().ThrowAsync<InvalidOperationException>().WithMessage("*gave no stream for '1-Page 1.pdf'.");
    }

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task A_stream_that_does_not_close_incomplete_hides_neither_a_failure_nor_a_cancellation(bool async)
    {
        using var document = PdfSplitterTests.Document(2);
        var plan = Splitter.Analyze(document);
        using var source = new CancellationTokenSource();

        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.To(_ => new WriteOnly { Fails = true, RefusesToClose = true }), async)).Should().ThrowAsync<IOException>().WithMessage("The disk is full.");
        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.To(part => new WriteOnly { RefusesToClose = part.Index == 1 }), async, new CancelInSecondPart(source), source.Token)).Should().ThrowAsync<OperationCanceledException>();
        await FluentActions.Awaiting(() => WriteAsync(plan, PdfSplitOutput.To(_ => new WriteOnly { RefusesToClose = true }), async)).Should().ThrowAsync<InvalidOperationException>("a part written whole is not whole until its stream closes").WithMessage("The upload is incomplete.");
    }

    [Fact]
    public void The_document_s_own_file_is_never_an_output()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "1-Page 1.pdf");

        using (var source = PdfSplitterTests.Document(1))
        using (var file = File.Create(path))
        {
            _ = source.Pages.Extract(file, [(PdfPageIndex)0]);
        }

        var before = File.ReadAllBytes(path);
        using var document = new PdfReader().Open(path);
        var plan = Splitter.Analyze(document);

        FluentActions.Invoking(() => Splitter.Write(plan, PdfSplitOutput.ToFolder(directory.Path, overwrite: true))).Should().Throw<ArgumentException>().WithParameterName("output").WithMessage("*a file the document is read from*");
        FluentActions.Invoking(() => Splitter.Write(plan, PdfSplitOutput.ToZip(path, overwrite: true))).Should().Throw<ArgumentException>();
        File.ReadAllBytes(path).Should().Equal(before);
    }

    [Fact]
    public void The_file_pages_were_inserted_from_is_never_an_output()
    {
        using var directory = new TempDirectory();
        var path = Path.Combine(directory.Path, "2-Page 2.pdf");

        using (var source = PdfSplitterTests.Document(1))
        using (var file = File.Create(path))
        {
            _ = source.Pages.Extract(file, [(PdfPageIndex)0]);
        }

        var before = File.ReadAllBytes(path);
        using var inserted = new PdfReader().Open(path);
        using var document = PdfSplitterTests.Document(1);
        document.Pages.Insert((PdfPageIndex)1, inserted);
        var plan = Splitter.Analyze(document);

        FluentActions.Invoking(() => Splitter.Write(plan, PdfSplitOutput.ToFolder(directory.Path, overwrite: true))).Should().Throw<ArgumentException>().WithParameterName("output").WithMessage("*a file the document is read from*");
        File.ReadAllBytes(path).Should().Equal(before);
    }

    [Fact]
    public void A_folder_under_a_part_s_name_is_refused_even_to_overwrite()
    {
        using var directory = new TempDirectory();
        using var document = PdfSplitterTests.Document(1);
        _ = Directory.CreateDirectory(Path.Combine(directory.Path, "1-Page 1.pdf"));

        FluentActions.Invoking(() => Splitter.Write(Splitter.Analyze(document), PdfSplitOutput.ToFolder(directory.Path, overwrite: true))).Should().Throw<IOException>();
        Names(directory.Path).Should().BeEmpty();
    }

    [Fact]
    public void An_output_names_a_place_that_writes()
    {
        FluentActions.Invoking(() => PdfSplitOutput.ToFolder(string.Empty)).Should().Throw<ArgumentException>().WithParameterName("path");
        FluentActions.Invoking(() => PdfSplitOutput.ToZip(string.Empty)).Should().Throw<ArgumentException>().WithParameterName("path");
        FluentActions.Invoking(() => PdfSplitOutput.ToZip((Stream)null!)).Should().Throw<ArgumentNullException>().WithParameterName("stream");
        FluentActions.Invoking(() => PdfSplitOutput.ToZip(new MemoryStream([], writable: false))).Should().Throw<ArgumentException>().WithParameterName("stream");
        FluentActions.Invoking(() => PdfSplitOutput.To(null!)).Should().Throw<ArgumentNullException>().WithParameterName("open");
        PdfSplitOutput.ToZip("a").Should().Be(PdfSplitOutput.ToZip("a")).And.NotBe(PdfSplitOutput.ToZip("a", overwrite: true)).And.NotBe(PdfSplitOutput.ToZip(new MemoryStream()));
        PdfSplitOutput.ToFolder("a").Should().Be(PdfSplitOutput.ToFolder("a")).And.NotBe(PdfSplitOutput.ToFolder("a", overwrite: true));
    }

    private static async Task WriteAsync(IPdfSplitPlan plan, PdfSplitOutput output, bool async, IProgress<PdfProgress>? progress = null, CancellationToken token = default)
    {
        if (async)
        {
            _ = await Splitter.WriteAsync(plan, output, progress, token);
        }
        else
        {
            _ = Splitter.Write(plan, output, progress, token);
        }
    }

    /// <summary>Every file of <paramref name="folder"/>, a temporary one left behind among them.</summary>
    private static List<string> Names(string folder) =>
        [.. Directory.EnumerateFiles(folder).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];

    /// <summary>Cancels as the write starts its second part, of one page each: the first ends, then the second starts, at one page.</summary>
    private sealed class CancelInSecondPart(CancellationTokenSource source) : IProgress<PdfProgress>
    {
        private int _seen;

        public void Report(PdfProgress value)
        {
            if (value.Completed == 1 && ++_seen == 2)
            {
                source.Cancel();
            }
        }
    }

    /// <summary>Does <paramref name="act"/> at the first progress told.</summary>
    private sealed class Then(Action act) : IProgress<PdfProgress>
    {
        private bool _done;

        public void Report(PdfProgress value)
        {
            if (!_done && value.Completed > 0)
            {
                _done = true;
                act();
            }
        }
    }

    /// <summary>A stream that writes and does nothing else, as a response's body: no length, no seek.</summary>
    private sealed class WriteOnly : Stream
    {
        private readonly MemoryStream _written = new();

        public bool Closed { get; private set; }

        public bool Fails { get; init; }

        public bool RefusesToClose { get; init; }

        public byte[] Bytes => _written.ToArray();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => !Closed;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Fails)
            {
                throw new IOException("The disk is full.");
            }

            _written.Write(buffer, offset, count);
        }

        protected override void Dispose(bool disposing)
        {
            Closed = true;
            base.Dispose(disposing);

            if (RefusesToClose)
            {
                throw new InvalidOperationException("The upload is incomplete.");
            }
        }
    }
}
