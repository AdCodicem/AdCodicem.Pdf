namespace AdCodicem.Pdf.Documents;

/// <summary>What a revision after a signature did to an object (<see cref="PdfObjectChange.Kind"/>).</summary>
public enum PdfObjectChangeKind
{
    /// <summary>
    /// The object is defined after the signature and was not in the signed revision — absent or free there, whatever bytes
    /// its entry points to.
    /// </summary>
    Added,

    /// <summary>The signed revision defined the object, and a later revision defined it again, the same or otherwise.</summary>
    Redefined,

    /// <summary>The signed revision defined the object, and a later revision freed it.</summary>
    Freed,
}
