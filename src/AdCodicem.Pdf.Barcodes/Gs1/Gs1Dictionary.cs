namespace AdCodicem.Pdf.Barcodes;

/// <summary>GS1's Barcode Syntax Dictionary: the Application Identifiers, and the lists of codes some of their values are taken from.</summary>
internal static partial class Gs1Dictionary
{
    /// <summary>The digits of the longest AI.</summary>
    public const int LongestCode = 4;

    /// <summary>Gets every AI the dictionary has, in the order of their digits.</summary>
    public static ReadOnlySpan<Gs1Identifier> All => Identifiers;

    /// <summary>Finds the AI a text starts with; null where it starts with none.</summary>
    /// <remarks>
    /// No AI starts another, so that the one before or at the text, in their order, is the only one it can start with. The AIs of a row
    /// differ by their last digit alone, so that what is between two of them in that order is one.
    /// </remarks>
    public static Gs1Identifier? Find(ReadOnlySpan<char> text)
    {
        var (low, high) = (0, Identifiers.Length);

        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = Identifiers[middle].First.AsSpan().SequenceCompareTo(text) <= 0 ? (middle + 1, high) : (low, middle);
        }

        return low > 0 && Identifiers[low - 1] is var found && text.Length >= found.First.Length
            && text[..found.First.Length].SequenceCompareTo(found.Last) <= 0
            ? found
            : null;
    }

    /// <summary>Says whether a list has a code.</summary>
    /// <param name="list">One of the generated lists, each code between two spaces.</param>
    /// <param name="code">The code, of four characters at most, none of them a space.</param>
    public static bool Lists(string list, ReadOnlySpan<char> code)
    {
        Span<char> spaced = stackalloc char[code.Length + 2];
        spaced.Fill(' ');
        code.CopyTo(spaced[1..]);
        return list.AsSpan().Contains(spaced, StringComparison.Ordinal);
    }
}
