namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The opening of a destination the document names (ISO 32000-1, 12.3.2.3), made with
/// <see cref="PdfLinkTarget.ToNamedDestination"/>.
/// </summary>
public sealed record PdfNamedDestinationTarget : PdfLinkTarget
{
    internal PdfNamedDestinationTarget(string name) => Name = name;

    /// <summary>Gets the destination's name, as text.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets where the document said the name led when the target was read; null where it leads to no page of it, and for a
    /// target a caller makes.
    /// </summary>
    public PdfDestination? Destination { get; internal init; }

    /// <summary>
    /// Tells whether <paramref name="other"/> opens the destination of the same name. Where the name led is the document's to
    /// say, and takes no part in it.
    /// </summary>
    /// <param name="other">The target to compare with.</param>
    /// <returns>Whether the two are equal.</returns>
    public bool Equals(PdfNamedDestinationTarget? other) => other is not null && Name == other.Name;

    /// <summary>Gives a hash of the name.</summary>
    /// <returns>The hash.</returns>
    public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
