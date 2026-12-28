using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Reads the fonts of a census again, in its order. The census gives the fonts a holder writes one after another: the
/// holder's <c>/Font</c> is read once for all of them, and kept until the next holder's, one at a time (#168).
/// </summary>
internal struct FontEntryReading(PdfFileReader reader)
{
    private PdfDictionary? _fonts;
    private int _holder;
    private FontHolder _kind;

    /// <summary>Reads the font <paramref name="entry"/> names.</summary>
    /// <param name="entry">The font.</param>
    /// <param name="id">The font's object, or the object that holds the resource dictionary it is written in.</param>
    /// <returns>The font, or null where the entry no longer names a dictionary.</returns>
    public PdfDictionary? Read(FontEntry entry, out PdfObjectId id)
    {
        if (!entry.IsWritten)
        {
            id = entry.Id;
            return reader.GetObject(id) as PdfDictionary;
        }

        if (entry.Holder != _holder || entry.Kind != _kind)
        {
            var holder = FontCensus.Load(reader, entry.Holder);
            _fonts = entry.Kind switch
            {
                FontHolder.FontDictionary => holder.AsDictionary(),
                FontHolder.ResourcesObject => holder.AsDictionary().GetRaw(PdfName.Font).AsDictionary(),
                _ => FontCensus.ResourcesOf(holder, entry.Kind).GetRaw(PdfName.Font).AsDictionary(),
            };
            _holder = entry.Holder;
            _kind = entry.Kind;
        }

        id = reader.TryGetCarriedGeneration(entry.Holder, out var generation) ? new PdfObjectId(entry.Holder, generation) : new PdfObjectId(entry.Holder);
        return _fonts.GetRaw(entry.Key!) as PdfDictionary;
    }
}
