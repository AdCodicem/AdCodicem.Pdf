using System.Diagnostics.CodeAnalysis;

namespace AdCodicem.Pdf.Documents;

/// <summary>A permission a signature declares, which a change can break (<see cref="PdfObjectChange.BrokenPermission"/>).</summary>
[SuppressMessage(
    "Naming",
    "CA1711:Identifiers should not have incorrect suffix",
    Justification = "ISO 32000-2 names these the permissions a signature declares (DocMDP's /P, the FieldMDP lock); the suffix guards code-access-security permission types, which this enum is not.")]
public enum PdfSignaturePermission
{
    /// <summary>
    /// A certification's DocMDP permission, its <c>/P</c>: 1 allows no change but a security store and document time
    /// stamps, 2 adds filling in forms and signing, 3 adds annotations (ISO 32000-2, 12.8.2.2).
    /// </summary>
    DocMdp,

    /// <summary>
    /// A field lock: the fields a signature field's <c>/Lock</c>, or its signature's FieldMDP reference, forbids changing
    /// once it is signed (ISO 32000-2, 12.7.5.5 and 12.8.2.4).
    /// </summary>
    FieldLock,
}
