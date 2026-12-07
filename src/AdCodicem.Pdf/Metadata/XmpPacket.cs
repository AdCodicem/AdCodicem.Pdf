using System.Text;

namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// What <see cref="XmpPacketReader"/> read of a metadata stream's packet: its text, where a description can be inserted, and
/// the nine properties of <see cref="XmpProperty"/> it holds, each value and each place.
/// </summary>
internal sealed class XmpPacket
{
    private readonly string?[] _values = new string?[XmpPropertyInfo.All.Count];
    private readonly bool[] _present = new bool[XmpPropertyInfo.All.Count];
    private readonly List<XmpSpan>[] _spans = new List<XmpSpan>[XmpPropertyInfo.All.Count];

    internal XmpPacket(string text, Encoding encoding, bool byteOrderMark)
    {
        Text = text;
        Encoding = encoding;
        ByteOrderMark = byteOrderMark;

        for (var i = 0; i < _spans.Length; i++)
        {
            _spans[i] = [];
        }
    }

    /// <summary>Gets the packet's text, decoded.</summary>
    public string Text { get; }

    /// <summary>Gets the encoding the packet was written in, which an edited packet is written in again.</summary>
    public Encoding Encoding { get; }

    /// <summary>Gets a value indicating whether the packet's bytes began with its encoding's byte order mark.</summary>
    public bool ByteOrderMark { get; }

    /// <summary>Gets the offset of the <c>&lt;</c> of the first <c>rdf:RDF</c> element's end tag, where a description is inserted.</summary>
    public int InsertAt { get; internal set; } = -1;

    /// <summary>Gets the <c>rdf:about</c> of the first description, which a description inserted repeats.</summary>
    public string About { get; internal set; } = string.Empty;

    /// <summary>Gets the <c>pdfaid:part</c> the packet claims, or null.</summary>
    public string? PdfAPart { get; internal set; }

    /// <summary>Determines whether the packet holds <paramref name="property"/>, readable or not.</summary>
    public bool Has(XmpProperty property) => _present[(int)property];

    /// <summary>
    /// Gets the value of <paramref name="property"/> where it was first met, or null when the packet does not hold it or
    /// holds it in a form the library does not read — a structure, a resource, an item that holds markup.
    /// </summary>
    public string? ValueOf(XmpProperty property) => _values[(int)property];

    /// <summary>Gets every place <paramref name="property"/> stands, in the order of the text.</summary>
    public IReadOnlyList<XmpSpan> SpansOf(XmpProperty property) => _spans[(int)property];

    /// <summary>Records <paramref name="property"/> met at <paramref name="span"/>, its value <paramref name="value"/> or null for one not read.</summary>
    internal void Record(XmpProperty property, string? value, XmpSpan span)
    {
        var index = (int)property;

        if (!_present[index])
        {
            _present[index] = true;
            _values[index] = value;
        }

        _spans[index].Add(span);
    }
}
