using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads the text of a <see cref="PdfPageSelection"/>. Total: any text gives its items or an error with its position, in one
/// pass and in time that follows its length, which is bounded, as is the number of its items.
/// </summary>
internal ref struct PageSelectionParser
{
    /// <summary>What a label's item starts with.</summary>
    public const string Label = "label:";

    /// <summary>What a bookmark's item starts with.</summary>
    public const string Outline = "outline:";

    /// <summary>What an item that keeps its odd pages ends with.</summary>
    public const string Odd = ":odd";

    /// <summary>What an item that keeps its even pages ends with.</summary>
    public const string Even = ":even";

    private readonly ReadOnlySpan<char> _text;
    private int _at;
    private PdfPageSelectionError? _error;

    private PageSelectionParser(ReadOnlySpan<char> text) => _text = text;

    /// <summary>Reads <paramref name="text"/>.</summary>
    /// <param name="text">The text.</param>
    /// <param name="items">The items, one at least; null where the text is no selection.</param>
    /// <param name="error">What is wrong with the text; null where it is a selection.</param>
    /// <returns>Whether the text is a selection.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out PdfPageSelectionItem[]? items, [NotNullWhen(false)] out PdfPageSelectionError? error)
    {
        var parser = new PageSelectionParser(text);
        items = parser.Read();
        error = parser._error;
        return items is not null;
    }

    /// <summary>Gives the text a written label or title stands for: each character after a backslash taken as it is.</summary>
    public static string Unescape(ReadOnlySpan<char> escaped)
    {
        if (!escaped.Contains('\\'))
        {
            return escaped.ToString();
        }

        var text = new StringBuilder(escaped.Length);

        for (var at = 0; at < escaped.Length; at++)
        {
            if (escaped[at] == '\\')
            {
                at++;
            }

            _ = text.Append(escaped[at]);
        }

        return text.ToString();
    }

    /// <summary>Gives the titles a bookmark's path holds, from the outline's top level down.</summary>
    public static List<string> Titles(ReadOnlySpan<char> path)
    {
        var titles = new List<string>();

        while (IndexOfUnescaped(path, "/") is var slash and >= 0)
        {
            titles.Add(Unescape(path[..slash]));
            path = path[(slash + 1)..];
        }

        titles.Add(Unescape(path));
        return titles;
    }

    /// <summary>Gives where <paramref name="value"/> first stands in <paramref name="text"/>, its first character not escaped; -1 for nowhere.</summary>
    private static int IndexOfUnescaped(ReadOnlySpan<char> text, ReadOnlySpan<char> value)
    {
        for (var at = 0; at < text.Length; at++)
        {
            if (text[at] == '\\')
            {
                at++;
            }
            else if (text[at..].StartsWith(value))
            {
                return at;
            }
        }

        return -1;
    }

    private PdfPageSelectionItem[]? Read()
    {
        if (_text.Length > PdfPageSelection.MaxTextLength)
        {
            Fail(PdfPageSelection.MaxTextLength, string.Create(CultureInfo.InvariantCulture, $"a selection's text is at most {PdfPageSelection.MaxTextLength} characters."));
            return null;
        }

        var items = new List<PdfPageSelectionItem>();

        while (true)
        {
            if (items.Count == PdfPageSelection.MaxItems)
            {
                Fail(_at, string.Create(CultureInfo.InvariantCulture, $"a selection's text holds at most {PdfPageSelection.MaxItems} items."));
                return null;
            }

            if (Item(first: items.Count == 0) is not { } item)
            {
                return null;
            }

            items.Add(item);

            if (_at == _text.Length)
            {
                return [.. items];
            }

            // An item stops at a comma or at the end, or has failed.
            _at++;
        }
    }

    private PdfPageSelectionItem? Item(bool first)
    {
        var excluded = _at < _text.Length && _text[_at] == '!';

        if (excluded)
        {
            if (first)
            {
                return Fail(_at, "an exclusion takes pages out of those the items before it name, so it cannot come first: write 1-z before it for every other page.");
            }

            _at++;
        }

        var rest = _text[_at..];
        var item = rest.StartsWith(Label) ? Named(PageSelectionTarget.Label, Label.Length)
            : rest.StartsWith(Outline) ? Named(PageSelectionTarget.Outline, Outline.Length)
            : Pages();
        return item is { } read ? read with { Excluded = excluded } : null;
    }

    /// <summary>Reads a label, a run of labels or a bookmark's path, which goes to the next comma not escaped.</summary>
    private PdfPageSelectionItem? Named(PageSelectionTarget target, int prefix)
    {
        _at += prefix;
        var start = _at;

        while (_at < _text.Length && _text[_at] != ',')
        {
            if (_text[_at] == '\\' && ++_at == _text.Length)
            {
                return Fail(_at, "a backslash gives the character after it as it is, and none follows.");
            }

            _at++;
        }

        var name = _text[start.._at];
        var parity = Suffix(name);
        name = name[..^(parity switch { PageSelectionParity.Odd => Odd.Length, PageSelectionParity.Even => Even.Length, _ => 0 })];

        return target == PageSelectionTarget.Label ? Labels(start, name, parity) : Path(start, name, parity);
    }

    private PdfPageSelectionItem? Labels(int start, ReadOnlySpan<char> name, PageSelectionParity parity)
    {
        var dots = IndexOfUnescaped(name, "..");
        var last = dots < 0 ? default : name[(dots + 2)..];
        var label = dots < 0 ? name : name[..dots];

        return label.IsEmpty ? Fail(start, "a label is expected.")
            : dots >= 0 && last.IsEmpty ? Fail(start + name.Length, "the run's last label is expected.")
            : new PdfPageSelectionItem { Target = PageSelectionTarget.Label, Name = label.ToString(), LastName = dots < 0 ? null : last.ToString(), Parity = parity };
    }

    /// <summary>Checks each title of a bookmark's path where it stands, for the error to say where one is missing.</summary>
    private PdfPageSelectionItem? Path(int start, ReadOnlySpan<char> path, PageSelectionParity parity)
    {
        for (var at = 0; ;)
        {
            var slash = IndexOfUnescaped(path[at..], "/");

            if (slash == 0 || at == path.Length)
            {
                return Fail(start + at, "a bookmark's title is expected.");
            }

            if (slash < 0)
            {
                return new PdfPageSelectionItem { Target = PageSelectionTarget.Outline, Name = path.ToString(), Parity = parity };
            }

            at += slash + 1;
        }
    }

    /// <summary>Gives the parity <paramref name="name"/> ends with, its colon not escaped.</summary>
    private static PageSelectionParity Suffix(ReadOnlySpan<char> name)
    {
        var (parity, length) = name.EndsWith(Odd) ? (PageSelectionParity.Odd, Odd.Length)
            : name.EndsWith(Even) ? (PageSelectionParity.Even, Even.Length)
            : (PageSelectionParity.All, 0);
        var before = name[..^length];
        var backslashes = before.Length - before.TrimEnd('\\').Length;
        return backslashes % 2 == 0 ? parity : PageSelectionParity.All;
    }

    private PdfPageSelectionItem? Pages()
    {
        if (Page() is not { } first)
        {
            return null;
        }

        var last = first;

        if (_at < _text.Length && _text[_at] == '-')
        {
            _at++;

            if (Page() is not { } read)
            {
                return null;
            }

            last = read;
        }

        var end = _text[_at..].IndexOf(',') is var comma and >= 0 ? _at + comma : _text.Length;
        var suffix = _text[_at..end];
        PageSelectionParity? parity = suffix switch
        {
            "" => PageSelectionParity.All,
            Odd => PageSelectionParity.Odd,
            Even => PageSelectionParity.Even,
            _ => null,
        };

        if (parity is null)
        {
            return Fail(_at, "a comma, :odd, :even or the end is expected here.");
        }

        _at = end;
        return new PdfPageSelectionItem { First = first, Last = last, Parity = parity.Value };
    }

    /// <summary>Reads a page: a number from 1, <c>z</c>, or <c>r</c> and a number from 1.</summary>
    private Index? Page()
    {
        if (_at < _text.Length && _text[_at] == 'z')
        {
            _at++;
            return ^1;
        }

        var start = _at;
        var fromEnd = _at < _text.Length && _text[_at] == 'r';

        if (fromEnd)
        {
            _at++;
        }

        var number = 0L;

        for (; _at < _text.Length && char.IsAsciiDigit(_text[_at]); _at++)
        {
            // Held at the first value past an int, however many digits follow.
            number = Math.Min((number * 10) + (_text[_at] - '0'), int.MaxValue + 1L);
        }

        if (number is 0 or > int.MaxValue)
        {
            _ = Fail(start, number > int.MaxValue
                ? string.Create(CultureInfo.InvariantCulture, $"a page number is at most {int.MaxValue}.")
                : "a page is expected: a number from 1, z for the last page, r2 for the one before it, or label: or outline: and a name.");
            return null;
        }

        return fromEnd ? new Index((int)number, fromEnd: true) : new Index((int)number - 1);
    }

    private PdfPageSelectionItem? Fail(int position, string message)
    {
        _error = new PdfPageSelectionError(position, message);
        return null;
    }
}
