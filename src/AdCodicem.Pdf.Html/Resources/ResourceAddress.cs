namespace AdCodicem.Pdf.Html.Resources;

/// <summary>The address of a resource, resolved against what names it, by what it is relative to.</summary>
/// <param name="Text">The address, without its fragment: what <see cref="HtmlResourceRequest.Address"/> is, and what a resource is known by in a render.</param>
internal closed record ResourceAddress(string Text)
{
    /// <summary>Gets what a document's own addresses are relative to where no <c>base</c> says otherwise: the root of each place allowed.</summary>
    public static ResourceAddress Root { get; } = new PlacedAddress(string.Empty, string.Empty);
}
