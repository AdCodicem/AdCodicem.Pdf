using System.Text;

namespace AdCodicem.Pdf.Html;

/// <summary>
/// The HTML an <see cref="IPdfRenderer"/> renders: a text (<see cref="HtmlText"/>), a file (<see cref="HtmlFile"/>), a stream (<see cref="HtmlStream"/>), or
/// a document given in sections (<see cref="HtmlSections"/>).
/// </summary>
/// <remarks>
/// A source allows nothing beside itself: the images, the stylesheets and the fonts it names are looked for in the places
/// <see cref="PdfRenderOptions.Resources"/> allows, whatever folder or site the source comes from. Its <see cref="object.ToString"/> says nothing of what the
/// document holds: a log that names a source gives away nobody's invoice.
/// </remarks>
public closed record HtmlSource
{
    /// <summary>Gives a source that is a text.</summary>
    /// <param name="html">The document.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="html"/> is null.</exception>
    public static HtmlText FromText(string html) => new(html);

    /// <summary>Gives a source that is a file. It does not allow the files beside it (<see cref="HtmlResourceOptionsBuilder.AllowFolder"/>).</summary>
    /// <param name="path">The file, which is opened when it is rendered.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or has the character U+0000.</exception>
    public static HtmlFile FromFile(string path) => new(path);

    /// <summary>Gives a source that is the stream <paramref name="openStream"/> opens.</summary>
    /// <param name="openStream">
    /// Opens the document. It is called once for each time the document is laid out (<see cref="PdfRenderResult.LayoutPasses"/>), and gives the same bytes
    /// each time; each stream is disposed once read.
    /// </param>
    /// <param name="encoding">The encoding of the document, whatever it says of itself but in a byte order mark; when null, the one it says, found as browsers do, and UTF-8 where it says none.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    /// <remarks>What is opened far away is opened by the overload that is awaited: this one holds the thread of the render until it is.</remarks>
    public static HtmlStream FromStream(Func<Stream> openStream, Encoding? encoding = null)
    {
        ArgumentNullException.ThrowIfNull(openStream);
        return new HtmlStream(openStream.OpenAsync, encoding);
    }

    /// <summary>Gives the source <see cref="FromStream(Func{Stream}, Encoding?)"/> gives, of a stream whose opening is awaited.</summary>
    /// <param name="openStream">
    /// Opens the document, given the token that cancels the render. It is called once for each time the document is laid out
    /// (<see cref="PdfRenderResult.LayoutPasses"/>), and gives the same bytes each time; each stream is disposed once read.
    /// </param>
    /// <param name="encoding">The encoding of the document, whatever it says of itself but in a byte order mark; when null, the one it says, found as browsers do, and UTF-8 where it says none.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    public static HtmlStream FromStream(Func<CancellationToken, Task<Stream>> openStream, Encoding? encoding = null) => new(openStream, encoding);

    /// <summary>
    /// Gives a source that is a head and the sections of a body, each read, laid out and let go of before the next: the one whose memory does not grow
    /// with the document.
    /// </summary>
    /// <param name="head">What the document has before its body's content, as <see cref="HtmlSections.Head"/> says; empty for none.</param>
    /// <param name="sections">The sections, enumerated once for each time the document is laid out, and the same each time.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static HtmlSections FromSections(string head, IEnumerable<string> sections)
    {
        ArgumentNullException.ThrowIfNull(sections);
        return new HtmlSections(head, sections.ToAsyncEnumerable());
    }

    /// <summary>Gives the source <see cref="FromSections(string, IEnumerable{string})"/> gives, of sections that are awaited.</summary>
    /// <param name="head">What the document has before its body's content, as <see cref="HtmlSections.Head"/> says; empty for none.</param>
    /// <param name="sections">The sections, enumerated once for each time the document is laid out, and the same each time.</param>
    /// <returns>The source.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public static HtmlSections FromSections(string head, IAsyncEnumerable<string> sections) => new(head, sections);
}
