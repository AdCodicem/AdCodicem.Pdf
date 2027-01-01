namespace AdCodicem.Pdf.Html;

/// <summary>A resource a document asks for.</summary>
public sealed record HtmlResourceRequest
{
    /// <summary>Names a resource.</summary>
    /// <param name="address">Its address, as <see cref="Address"/> says.</param>
    /// <param name="kind">What it is asked for.</param>
    /// <param name="location">Where it is asked for.</param>
    /// <exception cref="ArgumentNullException"><paramref name="address"/> or <paramref name="location"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="address"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not one of <see cref="HtmlResourceKind"/>'s.</exception>
    public HtmlResourceRequest(string address, HtmlResourceKind kind, HtmlLocation location)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);
        ArgumentNullException.ThrowIfNull(location);
        Kind = Enum.IsDefined(kind) ? kind : throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a kind of resource.");
        (Address, Location) = (address, location);
    }

    /// <summary>
    /// Gets the address, as the document or the stylesheet that asks for it gives it once it is resolved against its own: absolute, such as
    /// <c>https://example.com/logo.svg</c>, or relative, such as <c>images/logo.svg</c>, never starting with <c>/</c> or <c>..</c>. It comes from the
    /// document, which may be anyone's: it is no path to open as it is.
    /// </summary>
    public string Address { get; }

    /// <summary>Gets what the resource is asked for.</summary>
    public HtmlResourceKind Kind { get; }

    /// <summary>Gets where the resource is asked for.</summary>
    public HtmlLocation Location { get; }
}
