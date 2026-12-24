using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What an unpacking holds of a member it decodes: the bytes go to the scratch storage, never to the heap. In the
/// <see cref="TimingCollection"/>: it measures the heap of the whole process, which a test running beside it would move.
/// </summary>
[Collection(TimingCollection.Name)]
public sealed class UnpackerMemoryTests
{
    private const int Length = 32 << 20;

    [Fact]
    public void A_compressed_member_is_decoded_to_the_scratch_storage_and_never_held_in_memory()
    {
        var token = TestContext.Current.CancellationToken;
        using var document = new PdfReader().Open(Portfolio());
        var scratch = new List<ScratchFile>();
        var unpacker = new PdfUnpacker(options => options.SpillInto(() =>
        {
            scratch.Add(new ScratchFile());
            return scratch[^1];
        }));
        var before = CheckpointStream.Retained();

        using var plan = unpacker.Analyze(document, cancellationToken: token);
        var output = new CheckpointStream(Length);
        _ = unpacker.Write(plan, output, cancellationToken: token);

        var decoded = scratch.Should().ContainSingle().Which;
        decoded.Length.Should().BeGreaterThan(Length);
        decoded.Peaks.Should().HaveCountGreaterThan(4, "the heap is measured as the member is decoded");
        output.Checkpoints.Should().HaveCount(3, "the member's page is written, its content with it");
        var peak = decoded.Peaks.Concat(output.Checkpoints).Max() - before;
        TestContext.Current.TestOutputHelper?.WriteLine($"{peak:N0} B held at most, for a member of {decoded.Length:N0} B.");
        peak.Should().BeLessThan(Length / 4, "memory follows neither the member nor what it decodes to");
    }

    /// <summary>Gives a portfolio whose one member, a page of <see cref="Length"/> bytes of content, is compressed.</summary>
    private static byte[] Portfolio()
    {
        // Noise in hexadecimal digits, in a comment: what the member decodes to compresses little when the volume is written.
        var content = "%" + Convert.ToHexString(Noise());
        var member = new PortfolioFile { Collection = null!, Covers = [101], PageEntries = "/Contents 500 0 R" }
            .WithObject(500, $"<< /Length {content.Length} >>\nstream\n{content}\nendstream")
            .Build();
        return new PortfolioFile().Deflated("a.pdf", member).Build();
    }

    private static byte[] Noise()
    {
        var noise = new byte[Length / 2];
        new Random(1123).NextBytes(noise);
        return noise;
    }

    /// <summary>A temporary file that measures the retained heap each four megabytes written.</summary>
    private sealed class ScratchFile() : FileStream(
        Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 4096, FileOptions.DeleteOnClose)
    {
        private long _measured;

        public List<long> Peaks { get; } = [];

        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, count);

            if (Position - _measured >= 4 << 20)
            {
                _measured = Position;
                Peaks.Add(CheckpointStream.Retained());
            }
        }
    }
}
