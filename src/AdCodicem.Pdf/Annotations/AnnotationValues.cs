using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Reads the values of one page's annotations, each long one that is an object of its own once: a file may have a million annotations name one text or
/// one list of points as long as itself, which reading it for each would make a million times the file.
/// </summary>
internal sealed class AnnotationValues
{
    /// <summary>What a value is long from: a shorter one costs less to read again than to keep.</summary>
    private const int Long = 1024;

    private readonly Dictionary<(PdfObjectId Id, string What), object?> _read = [];

    /// <summary>Reads the text of an entry.</summary>
    public string? Text(PdfDictionary? holder, PdfName key) => Once(holder.GetRaw(key), "text", static value => value.AsText());

    /// <summary>Gives what <paramref name="read"/> makes of <paramref name="value"/>, read once where it is a long object.</summary>
    /// <param name="value">The value, as its holder has it.</param>
    /// <param name="what">What it is read as: one object may be read as several things.</param>
    /// <param name="read">Reads it.</param>
    public T? Once<T>(PdfObject? value, string what, Func<PdfObject?, T?> read)
        where T : class
    {
        if (value is not PdfReference reference || !IsLong(reference.Resolve()))
        {
            return read(value);
        }

        if (!_read.TryGetValue((reference.Target(), what), out var known))
        {
            _read.Add((reference.Target(), what), known = read(value));
        }

        return (T?)known;
    }

    /// <summary>Tells whether to keep what is made of a value; a dictionary may hold a long one, and is shared by many annotations as a layer is.</summary>
    [SuppressMessage("Style", "IDE0072", Justification = "Every other object is as short as a number.")]
    private static bool IsLong(PdfObject? value) => value switch
    {
        PdfString text => text.Length >= Long,
        PdfArray array => array.Count >= Long || HoldsOthers(array),
        PdfDictionary or PdfStream => true,
        _ => false,
    };

    /// <summary>Tells whether an array of a few objects leads to others, which may be long: a list of strokes, or a border and its dashes.</summary>
    private static bool HoldsOthers(PdfArray array)
    {
        foreach (var item in array)
        {
            if (item is PdfReference or PdfArray)
            {
                return true;
            }
        }

        return false;
    }
}
