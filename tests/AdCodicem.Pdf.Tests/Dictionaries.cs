using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Builds a dictionary in one expression, now that its indexer is get-only (#191).</summary>
internal static class Dictionaries
{
    /// <summary>Returns a dictionary holding <paramref name="entries"/>, in their order.</summary>
    public static PdfDictionary Of(params ReadOnlySpan<(PdfName Key, PdfObject Value)> entries)
    {
        var dictionary = new PdfDictionary(entries.Length);

        foreach (var (key, value) in entries)
        {
            dictionary.Set(key, value);
        }

        return dictionary;
    }
}
