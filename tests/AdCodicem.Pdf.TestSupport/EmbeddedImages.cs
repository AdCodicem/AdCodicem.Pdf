using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>An image of a document of the corpus, taken out as the file it was before its producer put it in a page.</summary>
/// <param name="Name">The document's name and the number of the image's object.</param>
/// <param name="Bytes">The image file.</param>
/// <param name="Width">The width the document's image dictionary gives; null where it gives none.</param>
/// <param name="Height">The height it gives.</param>
/// <param name="Wrapped">Whether another filter, Flate for all of the corpus, stood over the image's own.</param>
public sealed record EmbeddedImage(string Name, byte[] Bytes, int? Width, int? Height, bool Wrapped);

/// <summary>A CCITT stream of a document of the corpus, wrapped as the TIFF file a scanner would have made of it.</summary>
/// <param name="Name">The document's name and the number of the image's object.</param>
/// <param name="File">The document.</param>
/// <param name="Number">The number of the image's object.</param>
/// <param name="Bytes">The stream's bytes, the file's one strip.</param>
/// <param name="Tiff">The TIFF file.</param>
/// <param name="Group">3 or 4, the group of the coding.</param>
/// <param name="Masks">The number of an image whose <c>/Mask</c> the stream is; null where it is an image of its own.</param>
public sealed record EmbeddedFax(string Name, string File, int Number, byte[] Bytes, byte[] Tiff, int Group, int? Masks);

/// <summary>
/// The JPEG and JPEG 2000 files the documents of the corpus hold in their image streams (<c>docs/milestones/M07.md</c>,
/// acceptance): what M07's image pages are made of, by the unit suite's <c>CorpusImagePageTests</c> and by the integration
/// suite's referees.
/// </summary>
public static class EmbeddedImages
{
    /// <summary>Gives the images of <paramref name="file"/> whose last filter is <paramref name="filter"/>, in the order of their numbers.</summary>
    public static IEnumerable<EmbeddedImage> Of(string file, string filter)
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));

        foreach (var number in document.ObjectNumbers.Order())
        {
            if (document.GetObject(number) is not PdfStream stream || Filters(stream.Dictionary) is not [.., var last] filters || last != filter)
            {
                continue;
            }

            yield return new EmbeddedImage(
                $"{Path.GetFileNameWithoutExtension(file)}-{number}",
                stream.Decode().ToArray(),
                (int?)stream.Dictionary.GetInteger(PdfName.Get("Width")),
                (int?)stream.Dictionary.GetInteger(PdfName.Get("Height")),
                filters.Length > 1);
        }
    }

    /// <summary>Gives the CCITT streams of <paramref name="file"/>, each a TIFF file of one strip under the stream's own parameters.</summary>
    public static IEnumerable<EmbeddedFax> Faxes(string file)
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        var masked = new Dictionary<int, int>();

        foreach (var number in document.ObjectNumbers.Order())
        {
            if ((document.GetObject(number) as PdfStream)?.Dictionary.GetRaw(PdfName.Get("Mask")) is PdfReference mask)
            {
                _ = masked.TryAdd(mask.Id.Number, number);
            }
        }

        foreach (var number in document.ObjectNumbers.Order())
        {
            if (document.GetObject(number) is not PdfStream stream || Filters(stream.Dictionary) is not [.., "CCITTFaxDecode"])
            {
                continue;
            }

            var parameters = stream.Dictionary.Get(PdfName.DecodeParms) switch
            {
                PdfDictionary only => only,
                PdfArray list => (PdfDictionary)list[^1].Resolve()!,
                _ => null,
            };

            var data = stream.Decode().ToArray();
            var k = parameters?.GetInteger(PdfName.Get("K")) ?? 0;
            var black = parameters?.Get(PdfName.Get("BlackIs1"))?.ToString() == "true";
            var tiff = new TiffFile(little: number % 2 == 0);
            var strip = tiff.Put(data);

            _ = tiff.Directory(
                TiffFile.Longs(256, parameters?.GetInteger(PdfName.Get("Columns")) ?? 1728),
                TiffFile.Longs(257, stream.Dictionary.GetInteger(PdfName.Get("Height"))!.Value),
                TiffFile.Shorts(259, k < 0 ? 4 : 3),
                TiffFile.Shorts(262, black ? 1 : 0),
                TiffFile.Longs(273, strip),
                TiffFile.Longs(279, data.Length),
                TiffFile.Longs(292, k > 0 ? 1 : 0));

            yield return new EmbeddedFax(
                $"{Path.GetFileNameWithoutExtension(file)}-{number}",
                file,
                number,
                data,
                tiff.ToArray(),
                k < 0 ? 4 : 3,
                masked.TryGetValue(number, out var image) ? image : null);
        }
    }

    private static string[] Filters(PdfDictionary dictionary) => dictionary.Get(PdfName.Filter) switch
    {
        PdfName name => [name.Value],
        PdfArray array => [.. array.Select(element => element.Resolve()).OfType<PdfName>().Select(name => name.Value)],
        _ => [],
    };
}
