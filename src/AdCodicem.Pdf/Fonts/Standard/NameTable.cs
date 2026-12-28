using System.Text;

namespace AdCodicem.Pdf.Fonts.Standard;

/// <summary>Names in ordinal order, written one after another, with where each starts: how the generated tables hold them.</summary>
internal readonly ref struct NameTable(ReadOnlySpan<byte> names, ReadOnlySpan<ushort> starts)
{
    private readonly ReadOnlySpan<byte> _names = names;
    private readonly ReadOnlySpan<ushort> _starts = starts;

    /// <summary>Gets how many names there are.</summary>
    public int Count => _starts.Length - 1;

    /// <summary>Gets the name at <paramref name="index"/>.</summary>
    public ReadOnlySpan<byte> this[int index] => _names[_starts[index].._starts[index + 1]];

    /// <summary>Gives where <paramref name="name"/> is, or -1 where it is not.</summary>
    public int IndexOf(ReadOnlySpan<byte> name)
    {
        var (low, high) = (0, Count - 1);

        while (low <= high)
        {
            var middle = (low + high) / 2;
            var order = this[middle].SequenceCompareTo(name);

            if (order == 0)
            {
                return middle;
            }

            (low, high) = order < 0 ? (middle + 1, high) : (low, middle - 1);
        }

        return -1;
    }

    /// <summary>Gives where <paramref name="name"/> is, or -1 where it is not: a name longer than any, or with a character past ASCII, is not.</summary>
    public int IndexOf(ReadOnlySpan<char> name)
    {
        Span<byte> bytes = stackalloc byte[64];
        return name.Length <= bytes.Length && Encoding.ASCII.TryGetBytes(name, bytes, out var written) && Ascii.IsValid(name) ? IndexOf(bytes[..written]) : -1;
    }
}
