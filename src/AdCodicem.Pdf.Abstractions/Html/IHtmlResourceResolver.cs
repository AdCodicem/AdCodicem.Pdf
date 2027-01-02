namespace AdCodicem.Pdf.Html;

/// <summary>Gives the resources of documents from wherever an application keeps them: a database, a cache, a store of its own.</summary>
/// <remarks>
/// A place like the others, asked in its turn (<see cref="HtmlResourceOptionsBuilder.AskResolver"/>). One instance serves every render of the renderer it is
/// given to, on any number of threads. A render waits for its answer however long it takes: bound the time in it.
/// </remarks>
public interface IHtmlResourceResolver
{
    /// <summary>Answers for a resource.</summary>
    /// <param name="request">What is asked for, by a document that may be anyone's.</param>
    /// <param name="cancellationToken">Canceled with the render.</param>
    /// <returns>
    /// The task, whose result is the answer. An exception it throws ends the render: what the document can go without is answered as
    /// <see cref="HtmlResourceFailed"/>.
    /// </returns>
    ValueTask<HtmlResourceAnswer> ResolveAsync(HtmlResourceRequest request, CancellationToken cancellationToken);
}
