using System.Text;

namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// What <see cref="XmpPacketReader"/> read of a metadata stream's packet: its text, where a description can be inserted, and
/// the nine properties of <see cref="XmpProperty"/> it holds, each value and each place, and its conformance claims.
/// </summary>
internal sealed class XmpPacket
{
    private readonly string?[] _values = new string?[XmpPropertyInfo.All.Count];
    private readonly bool[] _present = new bool[XmpPropertyInfo.All.Count];
    private readonly List<XmpSpan>[] _spans = new List<XmpSpan>[XmpPropertyInfo.All.Count];
    private readonly IReadOnlyList<XmpLanguageItem>?[] _languages = new IReadOnlyList<XmpLanguageItem>?[XmpPropertyInfo.All.Count];
    private readonly int[] _itemCounts = new int[XmpPropertyInfo.All.Count];
    private readonly List<XmpClaim> _claims = [];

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

    /// <summary>Determines whether the packet holds <paramref name="property"/>, readable or not.</summary>
    public bool Has(XmpProperty property) => _present[(int)property];

    /// <summary>
    /// Gets the value of <paramref name="property"/> where it was first met, or null when the packet does not hold it or
    /// holds it in a form the library does not read — a structure, a resource, an item that holds markup.
    /// </summary>
    public string? ValueOf(XmpProperty property) => _values[(int)property];

    /// <summary>Gets every place <paramref name="property"/> stands, in the order of the text.</summary>
    public IReadOnlyList<XmpSpan> SpansOf(XmpProperty property) => _spans[(int)property];

    /// <summary>
    /// Gets the items of <paramref name="property"/>'s <c>rdf:Alt</c> where it was first met in languages other than
    /// <c>x-default</c>, in their order: none where it was not read as an <c>rdf:Alt</c>.
    /// </summary>
    public IReadOnlyList<XmpLanguageItem> OtherLanguagesOf(XmpProperty property) => _languages[(int)property] ?? [];

    /// <summary>Gets the count of items of <paramref name="property"/>'s array where it was first met: zero where it was not read as an array.</summary>
    public int ItemCountOf(XmpProperty property) => _itemCounts[(int)property];

    /// <summary>
    /// Gets the properties of the PDF/A and PDF/UA identification schemas the packet's descriptions hold — <c>pdfaid:part</c>,
    /// <c>pdfaid:conformance</c>, <c>pdfuaid:part</c> and the others —, each value and each place, in the order of the text.
    /// </summary>
    public IReadOnlyList<XmpClaim> Claims => _claims;

    /// <summary>Records a property of an identification schema, met where <see cref="XmpClaim.Span"/> says.</summary>
    internal void RecordClaim(XmpClaim claim) => _claims.Add(claim);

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

    /// <summary>
    /// Records the items of <paramref name="property"/>'s array where it was first met — the property recorded just before,
    /// read: <paramref name="languages"/>, an <c>rdf:Alt</c>'s items in other languages than <c>x-default</c>, and
    /// <paramref name="count"/>, its count of items. A later place of the property records nothing.
    /// </summary>
    internal void RecordItems(XmpProperty property, IReadOnlyList<XmpLanguageItem>? languages, int count)
    {
        var index = (int)property;

        if (_spans[index].Count == 1)
        {
            _languages[index] = languages;
            _itemCounts[index] = count;
        }
    }
}
