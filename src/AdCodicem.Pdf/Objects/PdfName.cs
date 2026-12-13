using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Objects;

/// <summary>
/// Represents a PDF name such as <c>/Type</c>. Names are interned, so equality is usually a reference
/// comparison and dictionary lookups stay cheap.
/// </summary>
public sealed class PdfName : PdfObject, IEquatable<PdfName>
{
    private static readonly ConcurrentDictionary<string, PdfName> Interned = new(StringComparer.Ordinal);

    /// <summary>UTF-8 that refuses a lone surrogate rather than replacing it, so that no text changes on its way to a name.</summary>
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private PdfName(string value)
    {
        Value = value;
        IsBytes = !value.AsSpan().ContainsAnyExceptInRange('\0', '\u00FF');
    }

    /// <summary>Gets the name without its leading solidus.</summary>
    public string Value { get; }

    /// <summary>
    /// Gets whether each character of <see cref="Value"/> stands for one byte, as in every name read from a file. A name a
    /// caller builds with <see cref="Get"/> can hold characters past U+00FF, which no byte carries and the writer refuses.
    /// </summary>
    /// <remarks>Known once, when the name is interned: a message that quotes a name need not read it whole again.</remarks>
    internal bool IsBytes { get; }

    /// <summary>Returns the interned name for <paramref name="value"/>.</summary>
    /// <remarks>
    /// A name is bytes, and each character of <paramref name="value"/> stands for one, from U+0000 to U+00FF, as the reader
    /// carries the names it reads: <c>Get("Caf\u00E9")</c> is the name of the four bytes <c>43 61 66 E9</c>, written
    /// <c>/Caf#E9</c>. A character past U+00FF stands for no byte, and writing a name that holds one throws
    /// <see cref="Diagnostics.PdfWriteException"/>: <see cref="FromText"/> builds a name from text.
    /// </remarks>
    public static PdfName Get(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Interned.GetOrAdd(value, static v => new PdfName(v));
    }

    /// <summary>
    /// Returns the interned name of <paramref name="text"/>'s UTF-8 bytes, the encoding ISO 32000-2 (7.3.5) recommends for a
    /// name that stands for text.
    /// </summary>
    /// <remarks>
    /// <c>FromText("Caf\u00E9")</c> is the name of the five bytes <c>43 61 66 C3 A9</c>, written <c>/Caf#C3#A9</c>, and
    /// <see cref="Value"/> holds them a character each, as <c>Get</c> takes them; text in ASCII gives the name
    /// <c>Get</c> gives.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> holds a lone surrogate, which UTF-8 does not encode.</exception>
    public static PdfName FromText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        byte[] bytes;
        try
        {
            bytes = StrictUtf8.GetBytes(text);
        }
        catch (EncoderFallbackException lone)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The text holds a lone surrogate, U+{(int)lone.CharUnknown:X4} at character {lone.Index}, which UTF-8 does not encode."),
                nameof(text),
                lone);
        }

        return Get(Encoding.Latin1.GetString(bytes));
    }

    /// <inheritdoc/>
    public bool Equals(PdfName? other) =>
        ReferenceEquals(this, other) || (other is not null && string.Equals(Value, other.Value, StringComparison.Ordinal));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as PdfName);

    /// <inheritdoc/>
    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    /// <summary>
    /// Describes the name for a debugger or a log as a PDF writer writes it, with its solidus: on one line, in printable
    /// ASCII, every byte a writer does not write as itself as <c>#xx</c>, and cut past 127 bytes, with how many bytes the
    /// whole holds.
    /// </summary>
    /// <remarks>
    /// The text the library's messages quote a name with, and which reads back as the name up to 127 bytes. What the file
    /// wrote reaches no terminal or log through it, however long or however strange: a line feed is <c>#0A</c>, an escape
    /// <c>#1B</c>. <see cref="Value"/> is the name itself.
    /// </remarks>
    public override string ToString() => IO.FileQuote.Name(this);

    /// <summary>Compares two names for equality.</summary>
    public static bool operator ==(PdfName? left, PdfName? right) =>
        ReferenceEquals(left, right) || (left is not null && left.Equals(right));

    /// <summary>Compares two names for inequality.</summary>
    public static bool operator !=(PdfName? left, PdfName? right) => !(left == right);

#pragma warning disable CS1591 // Well-known names; their meaning is the PDF specification's.
    public static readonly PdfName Type = Get("Type");
    public static readonly PdfName Subtype = Get("Subtype");
    public static readonly PdfName Length = Get("Length");
    public static readonly PdfName Length1 = Get("Length1");
    public static readonly PdfName Filter = Get("Filter");
    public static readonly PdfName DecodeParms = Get("DecodeParms");
    public static readonly PdfName Root = Get("Root");
    public static readonly PdfName Info = Get("Info");
    public static readonly PdfName Encrypt = Get("Encrypt");
    public static readonly PdfName Size = Get("Size");
    public static readonly PdfName Prev = Get("Prev");
    public static readonly PdfName XRefStm = Get("XRefStm");
    public static readonly PdfName Index = Get("Index");
    public static readonly PdfName W = Get("W");
    public static readonly PdfName XRef = Get("XRef");
    public static readonly PdfName ObjStm = Get("ObjStm");
    public static readonly PdfName N = Get("N");
    public static readonly PdfName First = Get("First");
    public static readonly PdfName Extends = Get("Extends");
    public static readonly PdfName ID = Get("ID");
    public static readonly PdfName Catalog = Get("Catalog");
    public static readonly PdfName Pages = Get("Pages");
    public static readonly PdfName Page = Get("Page");
    public static readonly PdfName Kids = Get("Kids");
    public static readonly PdfName Count = Get("Count");
    public static readonly PdfName Parent = Get("Parent");
    public static readonly PdfName MediaBox = Get("MediaBox");
    public static readonly PdfName CropBox = Get("CropBox");
    public static readonly PdfName BleedBox = Get("BleedBox");
    public static readonly PdfName TrimBox = Get("TrimBox");
    public static readonly PdfName ArtBox = Get("ArtBox");
    public static readonly PdfName UserUnit = Get("UserUnit");
    public static readonly PdfName Resources = Get("Resources");
    public static readonly PdfName Contents = Get("Contents");
    public static readonly PdfName Rotate = Get("Rotate");
    public static readonly PdfName Annots = Get("Annots");
    public static readonly PdfName Font = Get("Font");
    public static readonly PdfName XObject = Get("XObject");
    public static readonly PdfName Version = Get("Version");
    public static readonly PdfName Metadata = Get("Metadata");
    public static readonly PdfName StructTreeRoot = Get("StructTreeRoot");
    public static readonly PdfName MarkInfo = Get("MarkInfo");
    public static readonly PdfName Lang = Get("Lang");
    public static readonly PdfName OutputIntents = Get("OutputIntents");
    public static readonly PdfName Names = Get("Names");
    public static readonly PdfName Outlines = Get("Outlines");
    public static readonly PdfName Dests = Get("Dests");
    public static readonly PdfName FlateDecode = Get("FlateDecode");
    public static readonly PdfName LZWDecode = Get("LZWDecode");
    public static readonly PdfName ASCII85Decode = Get("ASCII85Decode");
    public static readonly PdfName ASCIIHexDecode = Get("ASCIIHexDecode");
    public static readonly PdfName RunLengthDecode = Get("RunLengthDecode");
    public static readonly PdfName DCTDecode = Get("DCTDecode");
    public static readonly PdfName JPXDecode = Get("JPXDecode");
    public static readonly PdfName JBIG2Decode = Get("JBIG2Decode");
    public static readonly PdfName CCITTFaxDecode = Get("CCITTFaxDecode");
    public static readonly PdfName Crypt = Get("Crypt");
    public static readonly PdfName Predictor = Get("Predictor");
    public static readonly PdfName Colors = Get("Colors");
    public static readonly PdfName BitsPerComponent = Get("BitsPerComponent");
    public static readonly PdfName Columns = Get("Columns");
    public static readonly PdfName EarlyChange = Get("EarlyChange");
#pragma warning restore CS1591
}
