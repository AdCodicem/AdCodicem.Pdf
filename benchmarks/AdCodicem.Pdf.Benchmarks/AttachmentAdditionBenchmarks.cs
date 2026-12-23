using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using BenchmarkDotNet.Attributes;

namespace AdCodicem.Pdf.Benchmarks;

/// <summary>
/// Measures attaching many files to one document (#1005): one <see cref="IPdfAttachmentCollection.AddRange"/> against an
/// <see cref="IPdfAttachmentCollection.Add(PdfAttachmentSpec)"/> a file.
/// </summary>
/// <remarks>
/// Each edit lists the attachments, copies the change set and writes the name tree: one a file costs the square of their
/// number, one for all costs their number. No file's bytes are read.
/// </remarks>
[MemoryDiagnoser]
public class AttachmentAdditionBenchmarks
{
    private byte[] _file = null!;
    private PdfAttachmentSpec[] _specs = null!;

    [Params(100, 1000)]
    public int Files { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _file = Encoding.ASCII.GetBytes(
            "%PDF-1.7\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n2 0 obj << /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >> endobj\n"
            + "3 0 obj << /Type /Page /Parent 2 0 R >> endobj\ntrailer << /Root 1 0 R >>\n%%EOF\n");
        _specs = new PdfAttachmentSpec[Files];

        for (var i = 0; i < _specs.Length; i++)
        {
            _specs[i] = new PdfAttachmentSpec(string.Create(CultureInfo.InvariantCulture, $"annex-{i:D4}.xml"), () => new MemoryStream([1]))
            {
                Relationship = PdfAssociatedFileRelationship.Data,
            };
        }
    }

    [Benchmark(Baseline = true)]
    public int AddedTogether()
    {
        using var document = new PdfReader().Open(_file);
        return document.Attachments.AddRange(_specs).Count;
    }

    [Benchmark]
    public int AddedOneAtATime()
    {
        using var document = new PdfReader().Open(_file);
        PdfAttachment? last = null;

        foreach (var spec in _specs)
        {
            last = document.Attachments.Add(spec);
        }

        return last!.FileName.Length;
    }
}
