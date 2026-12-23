using System.Buffers;
using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>A document made of one image file by the assembler, written and read again: what the tests of image pages look at.</summary>
internal sealed class ImagePage : IDisposable
{
    private ImagePage(byte[] bytes, PdfOperationReport report)
    {
        Bytes = bytes;
        Report = report;
        Document = new PdfReader().Open(bytes);
    }

    /// <summary>Gets the document's bytes.</summary>
    public byte[] Bytes { get; }

    /// <summary>Gets the write's report.</summary>
    public PdfOperationReport Report { get; }

    /// <summary>Gets the document.</summary>
    public PdfDocument Document { get; }

    /// <summary>Gets its first page.</summary>
    public PdfPage Page => Document.Pages[(PdfPageIndex)0];

    /// <summary>Gets the page's image.</summary>
    public PdfStream Image => ImageOf(Page);

    /// <summary>Gets the codes of the report's entries, in order.</summary>
    public IEnumerable<PdfOperationCode> Codes => Report.Entries.Select(entry => entry.Code);

    /// <summary>Gets the six numbers of the matrix the page draws its image under.</summary>
    public double[] Matrix
    {
        get
        {
            var content = Content(Page);
            content.Should().StartWith("q ").And.EndWith(" cm /Im0 Do Q");
            return [.. content[2..^13].Split(' ').Select(number => double.Parse(number, CultureInfo.InvariantCulture))];
        }
    }

    /// <summary>Makes a document of <paramref name="file"/>'s bytes alone.</summary>
    public static ImagePage Of(byte[] file, PdfImagePageOptions? options = null) => Of([PdfAssemblyPart.FromImage(() => new MemoryStream(file), options)]);

    /// <summary>Makes a document of <paramref name="parts"/>.</summary>
    public static ImagePage Of(IReadOnlyList<PdfAssemblyPart> parts, PdfAssemblyOptions? options = null)
    {
        var assembler = new PdfAssembler(options ?? PdfAssemblyOptions.Default);
        var output = new MemoryStream();
        var report = assembler.Write(assembler.Analyze(parts), output);
        return new ImagePage(output.ToArray(), report);
    }

    /// <summary>Gives the one image of <paramref name="page"/>.</summary>
    public static PdfStream ImageOf(PdfPage page) =>
        page.Resources.GetDictionary(PdfName.XObject)!.GetStream(PdfName.Get("Im0"))!;

    /// <summary>Gives the content of <paramref name="page"/>, one stream.</summary>
    public static string Content(PdfPage page) => Encoding.ASCII.GetString(page.Dictionary.GetStream(PdfName.Contents)!.Decode().Span);

    /// <summary>Gives <paramref name="value"/> as the file writes it.</summary>
    public static string? Written(PdfObject? value)
    {
        if (value?.Resolve() is not { } resolved)
        {
            return null;
        }

        var output = new ArrayBufferWriter<byte>();
        new PdfObjectSerializer().Write(resolved, output);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    /// <summary>Gives entry <paramref name="key"/> of the image's dictionary, as the file writes it; null where there is none.</summary>
    public string? this[string key] => Written(Image.Dictionary.GetRaw(PdfName.Get(key)));

    /// <inheritdoc/>
    public void Dispose() => Document.Dispose();
}
