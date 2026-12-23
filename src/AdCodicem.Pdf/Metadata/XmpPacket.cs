using System.Text;

namespace AdCodicem.Pdf.Metadata;

/// <summary>
/// What <see cref="XmpPacketReader"/> read of a metadata stream's packet: its text, where a description can be inserted, and
/// the nine properties of <see cref="XmpProperty"/> it holds, each value and each place, and its conformance claims.
/// </summary>
internal sealed class XmpPacket
{
    private readonly string?[] _values = new string?[XmpPropertyInfo.All.Count];
    private readonly int[] _readAt = new int[XmpPropertyInfo.All.Count];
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
    public bool Has(XmpProperty property) => _spans[(int)property].Count > 0;

    /// <summary>
    /// Gets the value of <paramref name="property"/>, or null when the packet does not hold it or holds it in a form the
    /// library does not read — a structure, a resource, an item that holds markup.
    /// </summary>
    /// <remarks>
    /// XMP admits a property once. In a packet that holds it at several places the value is the last one's that gives one —
    /// more than white space, and a date where the property is one —, or the first one's where none does: a tool that does not find the property under the description it looks for — pikepdf,
    /// before one whose <c>rdf:about</c> an old Adobe tool filled — writes it again after the stale one, and ExifTool reads
    /// the last (#1125).
    /// </remarks>
    public string? ValueOf(XmpProperty property) => _values[(int)property];

    /// <summary>Gets the index, among <see cref="SpansOf"/>, of the place <see cref="ValueOf"/> reads.</summary>
    public int ReadAt(XmpProperty property) => _readAt[(int)property];

    /// <summary>Gets every place <paramref name="property"/> stands, in the order of the text.</summary>
    public IReadOnlyList<XmpSpan> SpansOf(XmpProperty property) => _spans[(int)property];

    /// <summary>
    /// Gets the items of <paramref name="property"/>'s <c>rdf:Alt</c>, at the place <see cref="ValueOf"/> reads, in languages other
    /// than <c>x-default</c>, in their order: none where it was not read as an <c>rdf:Alt</c>.
    /// </summary>
    public IReadOnlyList<XmpLanguageItem> OtherLanguagesOf(XmpProperty property) => _languages[(int)property] ?? [];

    /// <summary>Gets the count of items of <paramref name="property"/>'s array at the place <see cref="ValueOf"/> reads: zero where it was not read as an array.</summary>
    public int ItemCountOf(XmpProperty property) => _itemCounts[(int)property];

    /// <summary>
    /// Gets the properties of the PDF/A and PDF/UA identification schemas the packet's descriptions hold — <c>pdfaid:part</c>,
    /// <c>pdfaid:conformance</c>, <c>pdfuaid:part</c> and the others —, each value and each place, in the order of the text.
    /// </summary>
    public IReadOnlyList<XmpClaim> Claims => _claims;

    /// <summary>Records a property of an identification schema, met where <see cref="XmpClaim.Span"/> says.</summary>
    internal void RecordClaim(XmpClaim claim) => _claims.Add(claim);

    /// <summary>
    /// Records <paramref name="property"/> met at <paramref name="span"/>: its value, or null for one not read, and, for one read as an
    /// array, its items in other languages than <c>x-default</c> and its count of items. The property's value is the last
    /// place's that gives one (<see cref="ValueOf"/>).
    /// </summary>
    internal void Record(XmpProperty property, string? value, XmpSpan span, IReadOnlyList<XmpLanguageItem>? languages = null, int itemCount = 0)
    {
        var index = (int)property;

        if (_spans[index].Count == 0 || GivesValue(property, value))
        {
            _readAt[index] = _spans[index].Count;
            _values[index] = value;
            _languages[index] = languages;
            _itemCounts[index] = itemCount;
        }

        _spans[index].Add(span);
    }

    /// <summary>Whether <paramref name="value"/>, a later place's, holds more than white space and, for a date, reads as one.</summary>
    private static bool GivesValue(XmpProperty property, string? value) =>
        !string.IsNullOrWhiteSpace(value)
        && (XmpPropertyInfo.All[(int)property].Form != XmpValueForm.Date || MetadataDate.TryParseXmp(value.Trim(), out _));
}
