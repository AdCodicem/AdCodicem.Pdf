namespace AdCodicem.Pdf.Html;

/// <summary>A resource a document asks for.</summary>
public sealed record HtmlResourceRequest
{
    /// <summary>Names a resource.</summary>
    /// <param name="address">Its address, as <see cref="Address"/> says.</param>
    /// <param name="kind">What it is asked for.</param>
    /// <param name="location">Where it is asked for.</param>
    /// <exception cref="ArgumentNullException"><paramref name="location"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="address"/> is the default value, which is none.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not one of <see cref="HtmlResourceKind"/>'s.</exception>
    public HtmlResourceRequest(HtmlResourceAddress address, HtmlResourceKind kind, HtmlLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        Address = address.Value.Length > 0 ? address : throw new ArgumentException("The address is the default value, which is none.", nameof(address));
        Kind = Enum.IsDefined(kind) ? kind : throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a kind of resource.");
        Location = location;
    }

    /// <summary>
    /// Gets the address, resolved against that of the document or the stylesheet that asks for it: absolute, or relative where no place is named yet, a step above
    /// the root staying at the root as in a browser. It comes from the document, which may be anyone's.
    /// </summary>
    /// <remarks>A relative one and that of a file have their names as they were written, encoded or not; any other is written as <see cref="Uri.AbsoluteUri"/> writes it.</remarks>
    public HtmlResourceAddress Address { get; }

    /// <summary>Gets what the resource is asked for.</summary>
    public HtmlResourceKind Kind { get; }

    /// <summary>Gets where the resource is asked for.</summary>
    public HtmlLocation Location { get; }
}
