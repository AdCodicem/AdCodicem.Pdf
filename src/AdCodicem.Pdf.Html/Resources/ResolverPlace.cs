namespace AdCodicem.Pdf.Html.Resources;

/// <summary>A resolver of the application's own (<see cref="HtmlResolverPlace"/>), which is asked for every address but those refused before any place is.</summary>
/// <param name="resolver">The resolver.</param>
internal sealed class ResolverPlace(IHtmlResourceResolver resolver) : IResourcePlace
{
    /// <inheritdoc/>
    public async ValueTask<PlaceAnswer> AskAsync(ResourceAddress address, HtmlResourceRequest request, CancellationToken cancellationToken) =>
        await resolver.ResolveAsync(request, cancellationToken).ConfigureAwait(false) switch
        {
            HtmlResourceContent content => content,
            HtmlResourceRefused refused => refused,
            HtmlResourceMissing missing => missing,
            HtmlResourceFailed failed => failed,
            null => new HtmlResourceFailed("The application's resolver gave no answer."),
        };
}
