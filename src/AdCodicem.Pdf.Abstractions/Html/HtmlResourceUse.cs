using System.Globalization;

namespace AdCodicem.Pdf.Html;

/// <summary>A resource a document asked for, and what became of it.</summary>
public sealed record HtmlResourceUse
{
    /// <summary>Says what became of a resource.</summary>
    /// <param name="request">What was asked for, where it was first.</param>
    /// <param name="outcome">What became of it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="outcome"/> is the default value, which says nothing.</exception>
    public HtmlResourceUse(HtmlResourceRequest request, HtmlResourceOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(request);
        Request = request;
        Outcome = outcome is not null ? outcome : throw new ArgumentException("The outcome is the default one, which says nothing.", nameof(outcome));
    }

    /// <summary>Gets what was asked for, where it was first.</summary>
    public HtmlResourceRequest Request { get; }

    /// <summary>Gets what became of it.</summary>
    public HtmlResourceOutcome Outcome { get; }

    /// <summary>Gives the use as text: <c>images/logo.svg, asked for at invoice.html:12:5: found nowhere</c>.</summary>
    /// <returns>The address, where it was asked for, and what became of it.</returns>
    public override string ToString()
    {
        var outcome = Outcome switch
        {
            HtmlResourceLoaded loaded => string.Create(CultureInfo.InvariantCulture, $"{loaded.Length} bytes read"),
            HtmlResourceRefused refused => $"refused: {refused.Reason}",
            HtmlResourceMissing => "found nowhere",
            HtmlResourceFailed failed => $"failed: {failed.Reason}",
            null => string.Empty,
        };
        return $"{Request.Address}, asked for at {Request.Location}: {outcome}";
    }
}
