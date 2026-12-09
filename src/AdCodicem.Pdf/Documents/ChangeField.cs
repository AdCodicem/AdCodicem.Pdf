using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>A field of a revision's form, as the change classification walks it (<see cref="ChangeRoles"/>).</summary>
/// <param name="name">The field's name link; null where no field above it, nor it, has a <c>/T</c>.</param>
/// <param name="number">The number of the field's dictionary; −1 for one written direct.</param>
/// <param name="isSignature">Whether its <c>/FT</c>, its own or inherited, is <c>/Sig</c>.</param>
internal sealed class ChangeField(FieldNameLink? name, int number, bool isSignature)
{
    /// <summary>Gets the field's name link.</summary>
    public FieldNameLink? Name => name;

    /// <summary>Gets the number of the field's dictionary; −1 for one written direct.</summary>
    public int Number => number;

    /// <summary>Gets a value indicating whether the field is a signature field.</summary>
    public bool IsSignature => isSignature;

    /// <summary>Gets or sets a value indicating whether the field, or a widget of it, has a <c>/Rect</c> that encloses a surface.</summary>
    public bool IsVisible { get; set; }

    /// <summary>Gets or sets a value indicating whether the signature field's <c>/V</c> is a dictionary: it is signed.</summary>
    public bool IsSigned { get; set; }

    /// <summary>Gets or sets a value indicating whether its signature is a document time stamp.</summary>
    public bool IsTimestamp { get; set; }

    /// <summary>Gets or sets the number of its signature dictionary; −1 for one written direct, or none.</summary>
    public int SignatureNumber { get; set; } = -1;

    /// <summary>Gets or sets its signature dictionary, or null.</summary>
    public PdfDictionary? Signature { get; set; }

    /// <summary>Gets or sets its <c>/Lock</c>, resolved, where the field is signed; null where it has none.</summary>
    public PdfObject? Lock { get; set; }

    /// <summary>Gets or sets the number of its <c>/Lock</c>; −1 for one written direct, or none.</summary>
    public int LockNumber { get; set; } = -1;
}
