using System.Text;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// Gives every name content may be read to hold: what follows each solidus, whatever holds it — an operand, a property list, an
/// inline image's dictionary or its data, a string, a comment.
/// </summary>
/// <remarks>
/// Not what <see cref="PdfContentReader"/> reads as a name, on purpose: it reads no operator and no token, so that no unknown
/// operator, unbalanced string or inline image whose end readers place differently can hide a name from it. Whoever prunes the
/// resources of content (<see cref="Documents.PdfResourceUsage"/>), or adds some to it, must take a name some reader finds there
/// for one: a name given for nothing costs little, one missed breaks the page.
/// </remarks>
/// <param name="content">The content, decoded.</param>
/// <param name="bytes">Room for a name's bytes; a name longer is given all the same, and takes a string.</param>
/// <param name="characters">Room for as many characters.</param>
internal ref struct PdfContentNames(ReadOnlySpan<byte> content, Span<byte> bytes, Span<char> characters)
{
    /// <summary>
    /// The room a name is given: no generator writes a longer one, ISO 32000-1 having let a name hold 127 bytes at most (Annex C).
    /// </summary>
    public const int Room = 128;

    private readonly Span<byte> _bytes = bytes;
    private readonly Span<char> _characters = characters;
    private ReadOnlySpan<byte> _rest = content;

    /// <summary>Gets the name, its escapes resolved, each byte a character; the next <see cref="MoveNext"/> writes over it.</summary>
    public ReadOnlySpan<char> Current { get; private set; }

    /// <summary>Gets a value indicating whether the content ends in the name given last, which what is joined to it may go on.</summary>
    public bool EndsInName { get; private set; }

    /// <summary>Moves to the next name.</summary>
    public bool MoveNext()
    {
        var solidus = _rest.IndexOf((byte)'/');

        if (solidus < 0)
        {
            return false;
        }

        _rest = _rest[(solidus + 1)..];
        var end = 0;

        while (end < _rest.Length && PdfCharacters.IsRegular(_rest[end]))
        {
            end++;
        }

        var raw = _rest[..end];

        if (raw.Length <= _bytes.Length)
        {
            var length = PdfStringDecoder.UnescapeName(raw, _bytes, out _);
            _ = Encoding.Latin1.GetChars(_bytes[..length], _characters);
            Current = _characters[..length];
        }
        else
        {
            Current = PdfStringDecoder.DecodeName(raw, out _);
        }

        EndsInName = end == _rest.Length;
        _rest = _rest[end..];
        return true;
    }
}
