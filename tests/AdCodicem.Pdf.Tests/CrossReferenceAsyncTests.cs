using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A save that writes a cross-reference stream and object streams asynchronously (M03, slices 4 and 9): through the stream's
/// <c>WriteAsync</c> alone, the bytes a synchronous save writes, the buffer given to the stream a buffer's worth at a time.
/// </summary>
public sealed class CrossReferenceAsyncTests
{
    private static readonly PdfSaveOptions Streams = new()
    {
        CrossReference = PdfCrossReferenceFormat.Stream,
        ObjectStreams = PdfObjectStreamMode.Generate,
    };

    [Theory]
    [InlineData("documents/stress/reportlab-journal-1000-pages.pdf")]
    [InlineData("documents/report/qpdf-objstm-report.pdf")]
    public async Task An_asynchronous_save_with_streams_writes_the_synchronous_bytes_through_WriteAsync_alone(string file)
    {
        var token = TestContext.Current.CancellationToken;
        using var document = new PdfReader().Open(Corpus.Read(file), cancellationToken: token);
        var synchronous = new MemoryStream();
        var expected = document.Save(synchronous, Streams, cancellationToken: token);
        using var output = new AsyncOnlyWriteStream(yields: true);

        var result = await document.SaveAsync(output, Streams, cancellationToken: token);

        output.Written.Should().Equal(synchronous.ToArray());
        result.ObjectsWritten.Should().Be(expected.ObjectsWritten);
        result.CrossReference.Should().Be(new CrossReferencePlan(Stream: true, ObjectStreams: true));

        // An object stream holds 64 KB decoded at most, and the cross-reference stream is compressed whole: the buffer the
        // stream is given grows past its capacity by one of them at most.
        output.LargestWrite.Should().BeLessThanOrEqualTo(3 * PdfOutputBuffer.Capacity);
    }
}
