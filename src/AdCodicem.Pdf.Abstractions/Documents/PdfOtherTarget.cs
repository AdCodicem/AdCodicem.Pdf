using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The running of an action none of the other targets says (ISO 32000-1, 12.6): JavaScript, <c>Launch</c>, a
/// <c>GoTo</c> that leads to no page, a type ISO 32000 does not define. Only a document read gives one.
/// </summary>
/// <remarks>Two are equal where their actions are the same object.</remarks>
public sealed record PdfOtherTarget : PdfLinkTarget
{
    internal PdfOtherTarget(PdfDictionary action) => Action = action;

    /// <summary>
    /// Gets the action, as the document holds it, its type its <c>/S</c>. A reference it holds is resolved through the document
    /// when read, so it is read while the document is open.
    /// </summary>
    public PdfDictionary Action { get; }

    /// <summary>Gets what stands for the document the action was read from, the only one that can take it back.</summary>
    internal object? Document { get; init; }

    /// <summary>Gets the reference to the action where the document holds it as an object of its own; null for one an item or a link holds.</summary>
    internal PdfReference? Reference { get; init; }

    /// <summary>
    /// Gets the item or the link that holds the action, where it is no object of its own; none, numbered 0, otherwise. The document may read
    /// it again as another instance, once its cache let the first go: the number is what tells that the action is the same.
    /// </summary>
    internal PdfObjectId Item { get; init; }

    /// <summary>Tells whether <paramref name="other"/> runs the same action, the same object.</summary>
    /// <param name="other">The target to compare with.</param>
    /// <returns>Whether the two are equal.</returns>
    public bool Equals(PdfOtherTarget? other) => other is not null && ReferenceEquals(Action, other.Action);

    /// <summary>Gives a hash of the action, as an object.</summary>
    /// <returns>The hash.</returns>
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Action);
}
