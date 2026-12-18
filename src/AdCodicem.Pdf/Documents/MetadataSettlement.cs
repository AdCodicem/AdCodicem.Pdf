using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What settling the nine entries of the document information dictionary with an XMP equivalent leaves to write
/// (<see cref="MetadataPlanner"/>): the dictionary, where an entry changed, and the edits of the packet.
/// </summary>
/// <param name="InfoReplaced">Whether the dictionary changed: <see cref="Info"/> is then the one to write.</param>
/// <param name="Info">The dictionary to write where it changed, the entries left as they were included; null where it is left with nothing.</param>
/// <param name="Removed">The places in the packet's text taken out.</param>
/// <param name="Added">The properties given the packet, in the order of the nine entries.</param>
internal sealed record MetadataSettlement(
    bool InfoReplaced,
    PdfDictionary? Info,
    IReadOnlyList<XmpSpan> Removed,
    IReadOnlyList<KeyValuePair<XmpPropertyInfo, string>> Added)
{
    /// <summary>Gets a value indicating whether the packet is edited, or created where there is none.</summary>
    public bool EditsPacket => Removed.Count > 0 || Added.Count > 0;
}
