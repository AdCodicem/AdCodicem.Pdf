namespace AdCodicem.Pdf.Html.Resources;

/// <summary>A place resources may come from, for the length of a render.</summary>
internal interface IResourcePlace
{
    /// <summary>Asks the place for a resource.</summary>
    /// <param name="address">Its address.</param>
    /// <param name="request">What asks for it: the same address, as the application is given it.</param>
    /// <param name="cancellationToken">Canceled with the render.</param>
    /// <returns>The answer.</returns>
    ValueTask<PlaceAnswer> AskAsync(ResourceAddress address, HtmlResourceRequest request, CancellationToken cancellationToken);
}
