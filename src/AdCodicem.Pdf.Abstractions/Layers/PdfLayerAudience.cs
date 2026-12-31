namespace AdCodicem.Pdf.Layers;

/// <summary>Whom a layer is meant for (<c>/User</c>, ISO 32000-1, Table 102). Two are equal where they give the same names in the same order.</summary>
/// <param name="Kind">What the names are the names of.</param>
/// <param name="Names">The names, any of which is enough.</param>
public sealed record PdfLayerAudience(PdfLayerAudienceKind Kind, IReadOnlyList<string> Names)
{
    /// <summary>Gets the names, any of which is enough.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public IReadOnlyList<string> Names
    {
        get;
        init => field = PdfLayer.Kept(value);
    } = PdfLayer.Kept(Names);

    /// <inheritdoc/>
    public bool Equals(PdfLayerAudience? other) =>
        other is not null && Kind == other.Kind && (ReferenceEquals(Names, other.Names) || Names.SequenceEqual(other.Names, StringComparer.Ordinal));

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);

        foreach (var name in Names)
        {
            hash.Add(name, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }
}
