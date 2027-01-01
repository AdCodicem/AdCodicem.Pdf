namespace AdCodicem.Pdf.Html;

/// <summary>What a resolver of the application's own answers: a case of <see cref="HtmlResourcePlace"/>.</summary>
public sealed record HtmlResolverPlace : HtmlResourcePlace
{
    /// <summary>Allows what <paramref name="resolver"/> answers.</summary>
    /// <param name="resolver">The resolver.</param>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is null.</exception>
    public HtmlResolverPlace(IHtmlResourceResolver resolver)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        Resolver = resolver;
    }

    /// <summary>Gets the resolver.</summary>
    public IHtmlResourceResolver Resolver { get; }
}
