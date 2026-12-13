using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The reading service, <see cref="IPdfReader"/> and <see cref="PdfReader"/> (ADR 64): every way to open a document, under
/// the options the reader was built with.
/// </summary>
public class ReaderServiceTests
{
    [Fact]
    public void A_reader_without_options_opens_under_the_default_options()
    {
        var reader = new PdfReader();

        reader.Options.Should().BeSameAs(PdfReaderOptions.Default);
        using var document = reader.Open(Sound());
        document.Version.Should().Be(PdfVersion.Pdf17);
        FluentThrow<PdfEncryptedException>(() => reader.Open(Encrypted()));
    }

    [Fact]
    public async Task A_reader_opens_from_every_kind_of_input_under_the_options_it_was_built_with()
    {
        // Each input is encrypted: only the reader's options let it open.
        var options = new PdfReaderOptions { ThrowOnEncrypted = false };
        var reader = new PdfReader(options);
        var bytes = Encrypted();
        var path = Path.GetTempFileName();

        try
        {
            await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

            reader.Options.Should().BeSameAs(options);
            using (var document = reader.Open(path))
            {
                document.IsEncrypted.Should().BeTrue();
            }

            using (var document = reader.Open(bytes))
            {
                document.IsEncrypted.Should().BeTrue();
            }

            using (var document = reader.Open(new MemoryStream(bytes)))
            {
                document.IsEncrypted.Should().BeTrue();
            }

            using (var document = await reader.OpenAsync(new AsyncOnlyStream(bytes, seekable: false), cancellationToken: TestContext.Current.CancellationToken))
            {
                document.IsEncrypted.Should().BeTrue();
            }

            using (var document = reader.Open(PdfFileSource.FromMemory(bytes), ownsSource: true))
            {
                document.IsEncrypted.Should().BeTrue();
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Performance",
        "CA1859:Use concrete types when possible for improved performance",
        Justification = "The test calls through the interface a caller depends on.")]
    public void A_caller_that_depends_on_the_interface_opens_as_the_reader_does()
    {
        var options = new PdfReaderOptions { DiagnosticCapacity = 3 };
        IPdfReader reader = new PdfReader(options);
        var reports = new ProgressRecorder();

        using var document = reader.Open(Sound(), reports);

        reader.Options.Should().BeSameAs(options);
        document.Version.Should().Be(PdfVersion.Pdf17);
        reports.Reports[^1].Stage.Should().Be(PdfProgressStage.Indexing);
    }

    [Fact]
    public void A_source_the_document_does_not_own_stays_the_caller_s()
    {
        var reader = new PdfReader();
        var kept = new DisposalSource(Sound());
        var taken = new DisposalSource(Sound());

        using (reader.Open(kept, ownsSource: false))
        {
        }

        using (reader.Open(taken, ownsSource: true))
        {
        }

        kept.Disposed.Should().BeFalse();
        taken.Disposed.Should().BeTrue();
        kept.Dispose();
    }

    [Fact]
    public void A_reader_refuses_a_missing_input_at_the_call()
    {
        var reader = new PdfReader();

        FluentActions.Invoking(() => reader.Open((string)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => reader.Open(string.Empty)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => reader.Open((Stream)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => reader.Open(null!, ownsSource: true)).Should().Throw<ArgumentNullException>();

        // Refused when called, before any task exists to await.
        FluentActions.Invoking(() => reader.OpenAsync(null!)).Should().Throw<ArgumentNullException>();
        FluentThrow<PdfFormatException>(() => reader.Open(ReadOnlyMemory<byte>.Empty));
    }

    [Fact]
    public async Task A_reader_canceled_before_it_starts_opens_nothing()
    {
        var reader = new PdfReader();
        var bytes = Sound();
        var path = Path.GetTempFileName();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        try
        {
            await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);

            FluentActions.Invoking(() => reader.Open(path, cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();
            FluentActions.Invoking(() => reader.Open(bytes, cancellationToken: canceled.Token)).Should().Throw<OperationCanceledException>();
            FluentActions.Invoking(() => reader.Open(new MemoryStream(bytes), cancellationToken: canceled.Token))
                .Should().Throw<OperationCanceledException>();
            await FluentActions.Awaiting(async () => await reader.OpenAsync(new MemoryStream(bytes), cancellationToken: canceled.Token))
                .Should().ThrowAsync<OperationCanceledException>();
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] Sound() => PdfTemplate.Build(PdfTemplate.Sound);

    private static byte[] Encrypted() =>
        Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
                .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] >>")
                .WithObject(9, "<< /Filter /Standard /V 1 /R 2 /P -1 >>")
                .BuildClassic(rootNumber: 1))
            .Replace("/Root 1 0 R >>", "/Root 1 0 R /Encrypt 9 0 R >>", StringComparison.Ordinal));

    /// <summary>A source in memory that says whether it was disposed of.</summary>
    private sealed class DisposalSource(byte[] data) : PdfFileSource
    {
        private readonly PdfFileSource _inner = FromMemory(data);

        public bool Disposed { get; private set; }

        public override long Length => _inner.Length;

        public override int Read(long offset, Span<byte> buffer) => _inner.Read(offset, buffer);

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
