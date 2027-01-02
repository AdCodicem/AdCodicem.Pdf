using System.Buffers;
using System.Globalization;
using System.Text;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>Keeps the text of the elements under way that <c>string-set</c> asks the text of, once for all of them: one in another has a part of its text.</summary>
internal sealed class ElementText
{
    private static readonly SearchValues<char> Spaces = SearchValues.Create(" \t\n\r\f");

    private readonly StringBuilder _text = new();
    private int _underWay;

    /// <summary>Starts an element.</summary>
    /// <returns>Where its text starts.</returns>
    internal int Start()
    {
        _underWay++;

        return _text.Length;
    }

    /// <summary>Adds a text.</summary>
    /// <param name="text">The text, as it is in the document.</param>
    internal void Add(ReadOnlySpan<char> text)
    {
        if (_underWay > 0)
        {
            _text.Append(text);
        }
    }

    /// <summary>Gives how long the text of an element under way is.</summary>
    /// <param name="start">Where it starts.</param>
    /// <returns>Its length.</returns>
    internal int LengthFrom(int start) => _text.Length - start;

    /// <summary>Gives the text of an element under way.</summary>
    /// <param name="start">Where it starts.</param>
    /// <returns>The text.</returns>
    internal string From(int start) => _text.ToString(start, _text.Length - start);

    /// <summary>Ends the innermost element under way.</summary>
    internal void End()
    {
        if (--_underWay == 0)
        {
            _text.Clear();
        }
    }

    /// <summary>Ends the innermost element under way, where it is not displayed: those around it have nothing of it.</summary>
    /// <param name="start">Where its text starts.</param>
    internal void EndHidden(int start)
    {
        _text.Length = start;
        End();
    }

    /// <summary>Gives a text with its white space as <c>white-space: normal</c> has it: any of it is one space (CSS GCPM 3, section 1.1.1.1).</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text.</returns>
    internal static string Collapse(string text)
    {
        if (!text.AsSpan().ContainsAny(Spaces))
        {
            return text;
        }

        var collapsed = new StringBuilder(text.Length);
        var left = text.AsSpan();

        while (!left.IsEmpty)
        {
            var length = left.IndexOfAny(Spaces);

            if (length != 0)
            {
                length = length < 0 ? left.Length : length;
                collapsed.Append(left[..length]);
            }
            else
            {
                length = left.IndexOfAnyExcept(Spaces);
                length = length < 0 ? left.Length : length;
                collapsed.Append(' ');
            }

            left = left[length..];
        }

        return collapsed.ToString();
    }

    /// <summary>Gives the first letter of a text, with the punctuation that goes with it (CSS Pseudo-Elements 4, section 2.2).</summary>
    /// <param name="text">The text, without white space before it.</param>
    /// <returns>The letter; empty where the text starts with none.</returns>
    internal static ReadOnlySpan<char> FirstLetterOf(ReadOnlySpan<char> text)
    {
        var start = 0;

        while (start < text.Length && IsPunctuation(text[start..], isAfter: false, out var length))
        {
            start += length;
        }

        if (start == text.Length || char.IsWhiteSpace(text[start]))
        {
            return [];
        }

        var end = start + StringInfo.GetNextTextElementLength(text[start..]);

        while (end < text.Length && IsPunctuation(text[end..], isAfter: true, out var length))
        {
            end += length;
        }

        return text[..end];
    }

    /// <summary>Adds the text of an element that is not displayed, whose nodes nothing else walks.</summary>
    /// <param name="element">The element.</param>
    internal void AddAll(IElement element)
    {
        // On a stack of its own: elements may be as deep as the limit has it.
        var levels = new Stack<(INodeList Nodes, int Next)>();
        levels.Push((element.ChildNodes, 0));

        while (levels.TryPop(out var level))
        {
            if (level.Next == level.Nodes.Length)
            {
                continue;
            }

            levels.Push(level with { Next = level.Next + 1 });

            switch (level.Nodes[level.Next])
            {
                case IText text:
                    Add(text.Data);
                    break;
                case IElement inside:
                    levels.Push((inside.ChildNodes, 0));
                    break;
            }
        }
    }

    private static bool IsPunctuation(ReadOnlySpan<char> text, bool isAfter, out int length)
    {
        Rune.DecodeFromUtf16(text, out var rune, out length);

        // What opens, and a dash, belong to what comes after them.
        return Rune.GetUnicodeCategory(rune) switch
        {
            UnicodeCategory.OpenPunctuation or UnicodeCategory.DashPunctuation => !isAfter,
            UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation or UnicodeCategory.FinalQuotePunctuation
                or UnicodeCategory.OtherPunctuation or UnicodeCategory.ConnectorPunctuation => true,
            _ => false,
        };
    }
}
