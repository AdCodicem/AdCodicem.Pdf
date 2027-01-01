using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Writes the text <c>content</c> asks for, in the order of the document, which its quotes depend on (CSS Content 3).</summary>
/// <remarks>
/// A rule of a few words can have each element of a document say a text of a million: what they come to is held to what a document may be, as the text
/// written in it is (<see cref="PdfRenderLimits.MaxDocumentLength"/>).
/// </remarks>
/// <param name="guard">Gives the limit, and says that it is reached.</param>
/// <param name="locate">Gives the place of an element.</param>
internal sealed class GeneratedContent(LimitGuard guard, Func<IElement, HtmlLocation> locate)
{
    /// <summary>What <c>quotes: auto</c> gives.</summary>
    private static readonly string[] Usual = ["\u201C", "\u201D", "\u2018", "\u2019"];

    private readonly StringBuilder _text = new();
    private long _left = guard.Limits.MaxDocumentLength;

    /// <summary>How many quotes are open.</summary>
    private int _quotes;

    /// <summary>Writes the text of a part of an element.</summary>
    /// <param name="style">The style of the part.</param>
    /// <param name="element">The element, whose attributes may be asked for.</param>
    /// <returns>The text; null where the part is not there, for lack of any <c>content</c>.</returns>
    /// <exception cref="PdfLimitExceededException">The limit is reached, and the options ask for an exception.</exception>
    internal string? TextOf(ComputedStyle style, IElement element)
    {
        // What comes after a slash is what is said of it, not what is shown.
        var content = style.Content.Content is ListValue { Separator: ListSeparator.Slash } spoken ? spoken.Items[0] : style.Content.Content;

        if (content is KeywordValue { Keyword: Keyword.Normal or Keyword.None })
        {
            return null;
        }

        _text.Clear();

        if (_left <= 0)
        {
            return string.Empty;
        }

        foreach (var item in content is ListValue list ? list.Items : [content])
        {
            var text = TextOf(item, style, element);

            // One that says nothing is counted too: a document can ask for as many, as many times as it has elements.
            _left -= text.Length + 1L;

            if (_left <= 0)
            {
                Refuse(element);
                break;
            }

            _text.Append(text);
        }

        return _text.ToString();
    }

    private string TextOf(StyleValue item, ComputedStyle style, IElement element) => item switch
    {
        StringValue text => text.Text,
        KeywordValue { Keyword: Keyword.OpenQuote } => Quote(style, _quotes++, side: 0),
        KeywordValue { Keyword: Keyword.NoOpenQuote } => Silent(_quotes++),
        KeywordValue { Keyword: Keyword.CloseQuote } when _quotes > 0 => Quote(style, --_quotes, side: 1),
        KeywordValue { Keyword: Keyword.NoCloseQuote } when _quotes > 0 => Silent(--_quotes),
        FunctionValue { Name: Keyword.Attr, Arguments: ListValue { Items: [IdentValue name, StringValue otherwise] } } => element.GetAttribute(name.Name) ?? otherwise.Text,
        FunctionValue { Name: Keyword.Attr, Arguments: IdentValue name } => element.GetAttribute(name.Name) ?? string.Empty,

        // Counters, images and what depends on the page have no text yet.
        _ => string.Empty,
    };

    private static string Silent(int _) => string.Empty;

    private static string Quote(ComputedStyle style, int depth, int side) => style.List.Quotes switch
    {
        ListValue { Items: var quotes } => ((StringValue)quotes[(Math.Min(depth, (quotes.Length / 2) - 1) * 2) + side]).Text,
        KeywordValue { Keyword: Keyword.None } => string.Empty,
        _ => Usual[(Math.Min(depth, (Usual.Length / 2) - 1) * 2) + side],
    };

    private void Refuse(IElement element)
    {
        var limit = guard.Limits.MaxDocumentLength;
        guard.Report(
            PdfDiagnosticCode.LimitDocumentLength,
            nameof(PdfRenderLimits.MaxDocumentLength),
            limit,
            string.Create(CultureInfo.InvariantCulture, $"The text that stylesheets add comes to more than {limit} characters: what goes past is left out."),
            locate(element));
    }
}
