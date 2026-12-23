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

    private static string[] Filters(PdfDictionary dictionary) => dictionary.Get(PdfName.Filter) switch
    {
        PdfName name => [name.Value],
        PdfArray array => [.. array.Select(element => element.Resolve()).OfType<PdfName>().Select(name => name.Value)],
        _ => [],
    };
}
