namespace AdCodicem.Pdf.Html;

/// <summary>A document given as a head and the sections of its body: a case of <see cref="HtmlSource"/>.</summary>
public sealed record HtmlSections : HtmlSource
{
    internal HtmlSections(string head, IAsyncEnumerable<string> sections)
    {
        ArgumentNullException.ThrowIfNull(head);
        ArgumentNullException.ThrowIfNull(sections);
        (Head, Sections) = (head, sections);
    }

    /// <summary>
    /// Gets what the document has before its body's content: the content of its <c>head</c>, and, where they have attributes, the tags that open
    /// <c>html</c> and <c>body</c>, such as <c>&lt;html lang="fr"&gt;&lt;title&gt;Ledger&lt;/title&gt;&lt;body class="ledger"&gt;</c>.
    /// </summary>
    /// <remarks>
    /// Its stylesheets hold for every section, and are loaded once. Those of a section hold for it alone, after them: the rules of both are read for it.
    /// Start it with <c>&lt;!doctype html&gt;</c>: without one the document is in quirks mode, as in a browser, where the text of a table does not take the size of
    /// the text around it.
    /// </remarks>
    public string Head { get; }

    /// <summary>Gets the sections, in order, each a fragment of the body whose elements are closed in it.</summary>
    public IAsyncEnumerable<string> Sections { get; }

    /// <summary>Gives the source as text: <c>HTML sections</c>, and nothing of what they hold.</summary>
    /// <returns>What the source is.</returns>
    public override string ToString() => "HTML sections";
}
