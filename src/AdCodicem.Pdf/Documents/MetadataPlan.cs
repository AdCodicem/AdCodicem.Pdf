using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a full rewrite writes in place of the document's metadata (M03, *PDF 2.0 output*): a new document information
/// dictionary, or none, and a new metadata stream, in place of the file's or added to the catalog.
/// </summary>
internal sealed class MetadataPlan
{
    /// <summary>The plan that changes nothing.</summary>
    public static readonly MetadataPlan None = new();

    private MetadataPlan() => Unwritten = new HashSet<int>(IO.SeededComparer.Instance);

    public MetadataPlan(bool infoReplaced, PdfDictionary? info, IReadOnlySet<int> unwritten)
    {
        Unwritten = unwritten;
        InfoReplaced = infoReplaced;
        Info = info;
    }

    /// <summary>Initializes a plan that writes <paramref name="packet"/> too, in place of <paramref name="packetTarget"/> (<see cref="PacketTarget"/>).</summary>
    public MetadataPlan(bool infoReplaced, PdfDictionary? info, IReadOnlySet<int> unwritten, PdfStream packet, PdfObjectId packetTarget)
        : this(infoReplaced, info, unwritten)
    {
        Packet = packet;
        PacketTarget = packetTarget;
    }

    /// <summary>Gets a value indicating whether the trailer's <c>/Info</c> is written as <see cref="Info"/>.</summary>
    public bool InfoReplaced { get; }

    /// <summary>Gets the information dictionary written, when <see cref="InfoReplaced"/>; null to write none.</summary>
    public PdfDictionary? Info { get; }

    /// <summary>Gets the metadata stream written, or null to write the document's as it is.</summary>
    public PdfStream? Packet { get; }

    /// <summary>
    /// Gets the object the catalog's <c>/Metadata</c> names, which <see cref="Packet"/> is written in place of; the default
    /// identifier when the catalog names none, or names no stream, and <see cref="Packet"/> is written as its <c>/Metadata</c>.
    /// </summary>
    public PdfObjectId PacketTarget { get; }

    /// <summary>
    /// Gets the numbers of the objects the plan leaves unwritten on purpose — the indirect values of the entries it took out
    /// of <c>/Info</c>, the indirect <c>/Length</c> of the packet it replaces —, which the rewrite does not count as objects
    /// nothing refers to, its reports saying where they went.
    /// </summary>
    public IReadOnlySet<int> Unwritten { get; }
}
