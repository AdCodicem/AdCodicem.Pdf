namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The two elements of a file identifier, the trailer's <c>/ID</c> (ISO 32000-1, 14.4): the permanent identifier, set when
/// the file was first written, and the changing identifier, which changes with each version written.
/// </summary>
/// <remarks>
/// Without one, a save keeps the input's permanent identifier — its own changing one when it has no other, an empty first
/// element counting as none, as an identifier never is empty — and takes as
/// the changing identifier the first 16 bytes of a SHA-256 of the bytes it wrote. Given one, a save writes it as it is: what
/// a caller needs to reproduce a file byte for byte, or to keep an identifier a system of its own assigned. The bytes are
/// copied when the identifier is built, and never change.
/// </remarks>
public sealed class PdfDocumentId : IEquatable<PdfDocumentId>
{
    /// <summary>The most bytes an element holds: what a string the reader reads within its token bound carries comfortably.</summary>
    public const int MaxLength = 255;

    private readonly byte[] _permanent;
    private readonly byte[] _changing;

    /// <summary>Initializes an identifier from its two elements' bytes, which it copies.</summary>
    /// <param name="permanent">The permanent identifier: 1 to <see cref="MaxLength"/> bytes, customarily 16.</param>
    /// <param name="changing">The changing identifier: 1 to <see cref="MaxLength"/> bytes, customarily 16.</param>
    /// <exception cref="ArgumentException">An element is empty or longer than <see cref="MaxLength"/> bytes.</exception>
    public PdfDocumentId(ReadOnlySpan<byte> permanent, ReadOnlySpan<byte> changing)
    {
        _permanent = Copy(permanent, nameof(permanent));
        _changing = Copy(changing, nameof(changing));
    }

    /// <summary>Gets the permanent identifier, the trailer's first <c>/ID</c> element.</summary>
    public ReadOnlyMemory<byte> Permanent => _permanent;

    /// <summary>Gets the changing identifier, the trailer's second <c>/ID</c> element.</summary>
    public ReadOnlyMemory<byte> Changing => _changing;

    /// <summary>Determines whether two identifiers hold the same bytes.</summary>
    public static bool operator ==(PdfDocumentId? left, PdfDocumentId? right) => left?.Equals(right) ?? right is null;

    /// <summary>Determines whether two identifiers hold different bytes.</summary>
    public static bool operator !=(PdfDocumentId? left, PdfDocumentId? right) => !(left == right);

    /// <inheritdoc/>
    public bool Equals(PdfDocumentId? other) =>
        other is not null && _permanent.AsSpan().SequenceEqual(other._permanent) && _changing.AsSpan().SequenceEqual(other._changing);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PdfDocumentId);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.AddBytes(_permanent);
        hash.Add(_permanent.Length);
        hash.AddBytes(_changing);
        return hash.ToHashCode();
    }

    /// <summary>Describes the identifier as the trailer writes it: <c>[&lt;permanent&gt; &lt;changing&gt;]</c>, in hexadecimal.</summary>
    public override string ToString() => $"[<{Convert.ToHexString(_permanent)}> <{Convert.ToHexString(_changing)}>]";

    private static byte[] Copy(ReadOnlySpan<byte> element, string name)
    {
        if (element.IsEmpty || element.Length > MaxLength)
        {
            throw new ArgumentException($"An identifier's element is 1 to {MaxLength} bytes; this one is {element.Length}.", name);
        }

        return element.ToArray();
    }
}
