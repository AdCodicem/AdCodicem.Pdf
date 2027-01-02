using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace AdCodicem.Pdf.Html;

/// <summary>A document that is a stream: a case of <see cref="HtmlSource"/>.</summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The case of a source that is a stream, beside HtmlText, HtmlFile and HtmlSections.")]
public sealed record HtmlStream : HtmlSource
{
    internal HtmlStream(Func<CancellationToken, Task<Stream>> openStream, Encoding? encoding)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        (Open, Encoding) = (openStream, encoding);
    }

    /// <summary>Gets what opens the document, called once for each time it is laid out with the token that cancels the render.</summary>
    public Func<CancellationToken, Task<Stream>> Open { get; }

    /// <summary>Gets the encoding the document is read in, whatever it says of itself but in a byte order mark; null for the one it says, found as browsers do, and UTF-8 where it says none.</summary>
    public Encoding? Encoding { get; }
}
