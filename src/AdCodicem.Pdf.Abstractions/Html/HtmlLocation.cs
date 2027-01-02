using System.Globalization;

namespace AdCodicem.Pdf.Html;

/// <summary>A place in the HTML document rendered, or in one of its stylesheets.</summary>
public sealed record HtmlLocation
{
    /// <summary>Names a place.</summary>
    /// <param name="source">What it is in, as <see cref="Source"/> says.</param>
    /// <param name="line">The line, from 1.</param>
    /// <param name="column">The character of the line, from 1.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="line"/> or <paramref name="column"/> is under 1.</exception>
    public HtmlLocation(string source, int line, int column)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(line, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(column, 1);
        (Source, Line, Column) = (source, line, column);
    }

    /// <summary>
    /// Gets what the place is in: the path of an <see cref="HtmlFile"/>, as it was given; <c>document</c> for an <see cref="HtmlText"/> or an
    /// <see cref="HtmlStream"/>; <c>head</c> or <c>section 3</c>, counted from 1, for <see cref="HtmlSections"/>; the address of a stylesheet, with what is
    /// not printable in it as <c>%xx</c>, and cut after 127 characters, then followed by what tells it from another that starts the same; or <c>stylesheet 1</c>,
    /// counted from 1, for an <see cref="HtmlStylesheetText"/> of the options.
    /// </summary>
    public string Source { get; }

    /// <summary>Gets the line, from 1.</summary>
    public int Line { get; }

    /// <summary>Gets the character of the line, from 1.</summary>
    public int Column { get; }

    /// <summary>Gives the place as text: <c>invoice.html:12:5</c>.</summary>
    /// <returns>What it is in, the line and the column.</returns>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Source}:{Line}:{Column}");
}
