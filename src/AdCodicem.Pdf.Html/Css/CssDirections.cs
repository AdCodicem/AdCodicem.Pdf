using System.Collections;
using System.Globalization;
using System.Text;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>The direction the text of each element of a document runs in, as its <c>dir</c> attributes say, or its text (HTML, 3.2.6.4).</summary>
internal sealed class CssDirections
{
    private const int Nobody = -1;

    private readonly ElementTree _tree;
    private readonly BitArray _isRightToLeft;

    /// <summary>Finds the direction of every element of a document.</summary>
    /// <param name="tree">The document.</param>
    internal CssDirections(ElementTree tree)
    {
        _tree = tree;
        _isRightToLeft = new BitArray(tree.Count);
        var kinds = new DirectionKind[tree.Count];

        for (var i = 0; i < tree.Count; i++)
        {
            kinds[i] = KindOf(tree[i]);
        }

        if (tree.Count > 0)
        {
            ReadTexts(kinds);
        }

        for (var i = 0; i < tree.Count; i++)
        {
            _isRightToLeft[i] = kinds[i] switch
            {
                DirectionKind.RightToLeft => true,
                DirectionKind.LeftToRight or DirectionKind.FromText => false,
                _ => tree[i].Parent >= 0 && _isRightToLeft[tree[i].Parent],
            };
        }
    }

    /// <summary>Where the direction of an element is from.</summary>
    private enum DirectionKind : byte
    {
        /// <summary>From the element it is in, whose text its own is.</summary>
        FromParent,

        /// <summary>From the element it is in, whose text its own is not.</summary>
        FromParentAlone,

        /// <summary>From its text, which has not said one yet: from left to right if none does.</summary>
        FromText,

        /// <summary>From left to right.</summary>
        LeftToRight,

        /// <summary>From right to left.</summary>
        RightToLeft,
    }

    /// <summary>Gives whether the text of an element runs from right to left.</summary>
    /// <param name="index">The index of the element.</param>
    /// <returns>Whether it does.</returns>
    internal bool IsRightToLeft(int index) => _isRightToLeft[index];

    private static DirectionKind KindOf(in CssElement element)
    {
        if (!element.IsHtml)
        {
            return DirectionKind.FromParent;
        }

        var source = element.Source;
        var name = source.LocalName;
        var direction = source.GetAttribute("dir") ?? string.Empty;

        if (CssText.AreEqual(direction, "ltr", ignoresCase: true))
        {
            return DirectionKind.LeftToRight;
        }

        if (CssText.AreEqual(direction, "rtl", ignoresCase: true))
        {
            return DirectionKind.RightToLeft;
        }

        var isAuto = CssText.AreEqual(direction, "auto", ignoresCase: true);

        if (name == "input")
        {
            return KindOfInput(source, isAuto);
        }

        if (isAuto || name == "bdi")
        {
            // What one may write in is read as what was written in it, though none of it is the text around.
            return DirectionKind.FromText;
        }

        return name is "script" or "style" or "textarea" ? DirectionKind.FromParentAlone : DirectionKind.FromParent;
    }

    private static DirectionKind KindOfInput(IElement source, bool isAuto)
    {
        var type = CssNames.Lowercase(source.GetAttribute("type") ?? string.Empty);

        if (!isAuto)
        {
            return type == "tel" ? DirectionKind.LeftToRight : DirectionKind.FromParent;
        }

        return type is not ("checkbox" or "radio" or "file" or "image" or "range" or "color" or "number" or "date" or "month" or "week" or "time" or "datetime-local")
            && DirectionOf(source.GetAttribute("value")) == DirectionKind.RightToLeft
            ? DirectionKind.RightToLeft
            : DirectionKind.LeftToRight;
    }

    /// <summary>Gives each element whose direction its text says that of the first letter of the text that is its own.</summary>
    private void ReadTexts(DirectionKind[] kinds)
    {
        // The nearest element around each whose text its text is, where there is one that asks its text.
        var askers = new int[_tree.Count];
        var walk = new NodeWalk(_tree[0].Source);
        var index = 0;

        while (walk.TryRead(out var node, out var parent))
        {
            if (node is IElement)
            {
                askers[index] = kinds[index] switch
                {
                    DirectionKind.FromText => index,
                    DirectionKind.FromParent => parent < 0 ? Nobody : askers[parent],
                    _ => Nobody,
                };
                index++;
            }
            else if (askers[parent] is not Nobody and var asker
                && kinds[asker] == DirectionKind.FromText
                && node is ICharacterData { NodeType: NodeType.Text or NodeType.CharacterData } text)
            {
                kinds[asker] = DirectionOf(text.Data);
            }
        }
    }

    /// <summary>
    /// Gives the direction of the first letter of a text that has one. A letter of the blocks of scripts written from right to left is of
    /// that direction, and any other letter of the other (Unicode Bidirectional Algorithm, tables 4 and 5); digits and signs have none.
    /// </summary>
    private static DirectionKind DirectionOf(ReadOnlySpan<char> text)
    {
        foreach (var character in text.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(character) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.LetterNumber)
            {
                return character.Value is (>= 0x0590 and <= 0x08FF) or (>= 0xFB1D and <= 0xFDFF) or (>= 0xFE70 and <= 0xFEFF)
                    or (>= 0x10800 and <= 0x10FFF) or (>= 0x1E800 and <= 0x1EFFF)
                    ? DirectionKind.RightToLeft
                    : DirectionKind.LeftToRight;
            }
        }

        return DirectionKind.FromText;
    }
}
