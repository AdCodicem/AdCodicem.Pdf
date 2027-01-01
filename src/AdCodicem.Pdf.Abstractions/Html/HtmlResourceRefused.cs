namespace AdCodicem.Pdf.Html;

/// <summary>A resource that is not given, though it may exist: a case of <see cref="HtmlResourceAnswer"/> and of <see cref="HtmlResourceOutcome"/>.</summary>
public sealed record HtmlResourceRefused
{
    /// <summary>Refuses a resource.</summary>
    /// <param name="reason">Why, for the report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    public HtmlResourceRefused(string reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(reason);
        Reason = reason;
    }

    /// <summary>Gets why it is refused.</summary>
    public string Reason { get; }
}
