namespace AdCodicem.Pdf.Html;

/// <summary>A resource that could not be got: a case of <see cref="HtmlResourceAnswer"/> and of <see cref="HtmlResourceOutcome"/>.</summary>
public sealed record HtmlResourceFailed
{
    /// <summary>Says a resource could not be got.</summary>
    /// <param name="reason">Why, for the report.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="reason"/> is empty.</exception>
    public HtmlResourceFailed(string reason)
    {
        ArgumentException.ThrowIfNullOrEmpty(reason);
        Reason = reason;
    }

    /// <summary>Gets why it could not be got.</summary>
    public string Reason { get; }
}
