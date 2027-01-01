using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures what an embedded file costs (M06, #887): the managed MD5 a save computes for its <c>/CheckSum</c>, against the
/// BCL's; reading a Flate-compressed file, streamed through one buffer, against decoding it whole; and an incremental update
/// that writes one, its revision held in memory against held past nothing in a temporary file (#932).
/// </summary>
/// <remarks>
/// The managed MD5 exists for browser WebAssembly, which has no MD5, and for an output that does not depend on its platform:
/// its cost is the price of that, and must stay within a few times the BCL's. The streamed read allocates its 64 KB buffer and
/// the inflater, whatever the file's size; the whole decoding allocates the file. The update held in memory allocates its
/// revision, about the file stored as it is; the update spilled allocates its 64 KB buffers, and pays the temporary file's
/// write and read in time.
/// </remarks>
[MemoryDiagnoser]
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Security",
    "CA5351:Do Not Use Broken Cryptographic Algorithms",
    Justification = "The BCL's MD5 is the baseline the managed one is measured against; /CheckSum is a checksum, not security.")]
public class AttachmentBenchmarks
{
    private byte[] _data = null!;
    private PdfDocument _document = null!;
    private PdfAttachment _attachment = null!;
    private PdfDocument _updated = null!;
    private string _directory = null!;
    private readonly byte[] _buffer = new byte[81920];

    [Params(64 * 1024, 4 * 1024 * 1024)]
    public int Length { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        // Text that compresses as an invoice's XML does: repeated structure, varying figures.
        var text = new StringBuilder(Length + 64);

        for (var line = 0; text.Length < Length; line++)
        {
            _ = text.Append("<Line><Id>").Append(line).Append("</Id><Amount>").Append(line * 37 % 1000).Append(".00</Amount></Line>\n");
        }

        _data = Encoding.ASCII.GetBytes(text.ToString(0, Length));

        using var source = new PdfReader().Open(Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >> endobj\n"
            + "3 0 obj << /Type /Page /Parent 2 0 R >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n"));
        var data = _data;
        _ = source.Attachments.Add(new PdfAttachmentSpec("data.xml", () => new MemoryStream(data)) { MimeType = (PdfMediaType)"text/xml" });
        using var output = new MemoryStream();
        _ = source.Save(output, PdfSaveOptions.Default);
        _document = new PdfReader().Open(output.ToArray());
        _attachment = _document.Attachments.First();

        _directory = Directory.CreateTempSubdirectory("adpdf-bench-").FullName;
        _updated = new PdfReader().Open(output.ToArray());
        _ = _updated.Attachments.Add(new PdfAttachmentSpec("update.bin", () => new MemoryStream(data)) { Compress = false });
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _document.Dispose();
        _updated.Dispose();
        Directory.Delete(_directory, recursive: true);
    }

    [Benchmark(Baseline = true)]
    public byte[] Md5OfTheBcl() => MD5.HashData(_data);

    [Benchmark]
    public byte[] ManagedMd5() => Md5.Hash(_data);

    [Benchmark]
    public long FileReadStreamed()
    {
        using var stream = _attachment.OpenRead();
        long total = 0;
        int read;

        while ((read = stream.Read(_buffer)) > 0)
        {
            total += read;
        }

        return total;
    }

    [Benchmark]
    public long UpdateHeldInMemory() =>
        _updated.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, IncrementalMemoryLimit = null }).BytesWritten;

    [Benchmark]
    public long UpdateHeldInATemporaryFile() =>
        _updated.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, IncrementalMemoryLimit = 0, TemporaryDirectory = _directory }).BytesWritten;

    [Benchmark]
    public int FileDecodedWhole() => _attachment.FileSpecification.GetDictionary(PdfName.Get("EF"))!
        .GetRaw(PdfName.Get("F"))!.Resolve() is PdfStream stream
        ? stream.Decode(new PdfDiagnostics()).Length
        : 0;
}
