using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Writes a file of revisions by hand: the catalog, the page tree and the page as objects 1 to 3, then sections whose tails
/// a test writes as it needs them. Offsets are counted from the header.
/// </summary>
internal sealed class RevisionFile
{
    /// <summary>The catalog, the page tree and the page, objects 1 to 3.</summary>
    public const string Objects = "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>\nendobj\n";

    private readonly StringBuilder _text = new();
    private readonly Dictionary<int, long> _objects = [];
    private readonly int _prefix;

    public RevisionFile(string prefix = "", bool objects = true)
    {
        _prefix = prefix.Length;
        _text.Append(prefix).Append("%PDF-1.7\n");

        if (objects)
        {
            Raw(Objects);
        }
    }

    public long Position => _text.Length - _prefix;

    public byte[] Bytes => Encoding.Latin1.GetBytes(_text.ToString());

    public void Raw(string text)
    {
        // The objects written so far are indexed where they are, for the tables that index them.
        var at = Position;
        _text.Append(text);
        var position = 0;

        while ((position = text.IndexOf(" 0 obj", position, StringComparison.Ordinal)) > 0)
        {
            var start = text.LastIndexOf('\n', position - 1) + 1;
            _objects[int.Parse(text.AsSpan(start, position - start), CultureInfo.InvariantCulture)] = at + start;
            position++;
        }
    }

    public void Patch(string placeholder, string value) => _text.Replace(placeholder, value);

    /// <summary>
    /// Writes a classic table — of the objects written so far, or of <paramref name="rows"/>, an offset of −1 standing for
    /// where the object was written —, its trailer, and <paramref name="tail"/>, <c>{at}</c> standing for its offset.
    /// </summary>
    public long Table(string trailer, (int Number, long Offset)[]? rows = null, string tail = "startxref\n{at}\n%%EOF\n", string? subsections = null)
    {
        var at = Position;
        var text = new StringBuilder("xref\n");

        if (subsections is not null)
        {
            text.Append(subsections);
        }
        else
        {
            text.Append("0 1\n0000000000 65535 f \n");

            foreach (var (number, offset) in rows ?? [.. _objects.Select(pair => (pair.Key, pair.Value))])
            {
                text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{(offset < 0 ? _objects[number] : offset):D10} 00000 n \n");
            }
        }

        text.Append("trailer\n<< ").Append(trailer).Append(" >>\n").Append(tail.Replace("{at}", at.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        _text.Append(text);
        return at;
    }

    /// <summary>
    /// Writes cross-reference stream <paramref name="number"/> indexing the objects written so far and itself, its
    /// dictionary holding <paramref name="entries"/>, its rows followed by <paramref name="junk"/> in its data, and <paramref name="tail"/>.
    /// </summary>
    public long Stream(int number, string entries, string tail = "startxref\n{at}\n%%EOF\n", string junk = "")
    {
        var at = Position;
        _objects[number] = at;
        var data = new StringBuilder();

        for (var row = 0; row <= number; row++)
        {
            var offset = Math.Max(_objects.GetValueOrDefault(row, -1), 0);
            data.Append((char)(_objects.ContainsKey(row) ? 1 : 0)).Append((char)((offset >> 8) & 0xFF)).Append((char)(offset & 0xFF));
        }

        var size = data.Length / 3;

        // The junk follows the rows, inside the data the stream's /Length gives.
        data.Append(junk);
        _text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Type /XRef /W [1 2 0] /Size {size} {entries} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n");
        _text.Append(tail.Replace("{at}", at.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        return at;
    }

    /// <summary>
    /// Writes cross-reference stream <paramref name="number"/>, <c>/W [1 2 1]</c>, indexing the objects written so far, itself
    /// and <paramref name="members"/> as held in object stream <paramref name="objectStream"/> in that order, its dictionary
    /// holding <paramref name="entries"/>, and <paramref name="tail"/>.
    /// </summary>
    public long CompressedStream(int number, string entries, int objectStream, int[] members, string tail = "startxref\n{at}\n%%EOF\n")
    {
        var at = Position;
        _objects[number] = at;
        var size = Math.Max(number, members.Max()) + 1;
        var data = new StringBuilder();

        for (var row = 0; row < size; row++)
        {
            var member = Array.IndexOf(members, row);

            if (member >= 0)
            {
                data.Append((char)2).Append((char)((objectStream >> 8) & 0xFF)).Append((char)(objectStream & 0xFF)).Append((char)member);
            }
            else if (_objects.TryGetValue(row, out var offset))
            {
                data.Append((char)1).Append((char)((offset >> 8) & 0xFF)).Append((char)(offset & 0xFF)).Append((char)0);
            }
            else
            {
                data.Append((char)0).Append((char)0).Append((char)0).Append((char)0);
            }
        }

        _text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Type /XRef /W [1 2 1] /Size {size} {entries} /Length {data.Length} >>\nstream\n{data}\nendstream\nendobj\n");
        _text.Append(tail.Replace("{at}", at.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal));
        return at;
    }
}
