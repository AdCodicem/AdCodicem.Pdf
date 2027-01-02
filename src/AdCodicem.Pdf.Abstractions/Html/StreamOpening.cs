namespace AdCodicem.Pdf.Html;

/// <summary>Opens what is opened at once as what is awaited is.</summary>
internal static class StreamOpening
{
    /// <summary>Opens a stream. Bound to the function rather than written as a lambda, so that two sources of one function are equal.</summary>
    /// <param name="openStream">What opens it.</param>
    /// <param name="cancellationToken">What nothing takes: the opening is over as it returns.</param>
    /// <returns>The stream.</returns>
    internal static Task<Stream> OpenAsync(this Func<Stream> openStream, CancellationToken cancellationToken) => Task.FromResult(openStream());
}
