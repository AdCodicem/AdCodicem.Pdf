using System.Buffers;
using AdCodicem.Pdf.Html.Parsing;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// What CSS Syntax 3 makes of a text: its rules and declarations in the order they are written, each rule before what its block has, with
/// no meaning given to any. It holds no string, and is read without recursion: an item's <see cref="CssNode.End"/> passes over its block.
/// </summary>
/// <remarks>Its arrays are rented: dispose it once what it was read for is built.</remarks>
internal sealed class CssSyntaxTree : IDisposable
{
    private const int InitialCapacity = 64;

    private readonly SourceLines _lines;
    private CssNode[] _nodes;

    /// <summary>Reads the tokens of a text, and starts a tree without an item.</summary>
    /// <param name="text">The text.</param>
    /// <param name="source">What the text was taken from.</param>
    internal CssSyntaxTree(string text, CssSource source)
    {
        // A document may have a million stylesheets of a few characters.
        _nodes = ArrayPool<CssNode>.Shared.Rent(Math.Clamp(text.Length, 1, InitialCapacity));
        Tokens = CssTokenList.Read(text);
        Source = source;
        _lines = new SourceLines(() => Tokens.Text, SourceLines.CssEnds);
    }

    /// <summary>Gets the text's tokens.</summary>
    internal CssTokenList Tokens { get; }

    /// <summary>Gets what the text was taken from.</summary>
    internal CssSource Source { get; }

    /// <summary>Gets how many items there are, in blocks too.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets the items that are in no block.</summary>
    internal CssNodeRange Roots => new(this, 0, Count);

    /// <summary>Gets an item.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The item.</returns>
    internal ref readonly CssNode this[int index] => ref _nodes.AsSpan(0, Count)[index];

    /// <summary>Gives the items of a rule's block, none where it has no block.</summary>
    /// <param name="index">The rule's index.</param>
    /// <returns>The items.</returns>
    internal CssNodeRange ItemsOf(int index) => new(this, index + 1, this[index].End);

    /// <summary>Gives a rule's prelude, or a declaration's value.</summary>
    /// <param name="node">The item.</param>
    /// <returns>Its component values.</returns>
    internal CssComponentValues ValueOf(in CssNode node) => new(Tokens, node.ValueStart, node.ValueEnd);

    /// <summary>Gives the name of an at-rule, without its at sign, or of a declaration.</summary>
    /// <param name="node">The item.</param>
    /// <returns>The token that has it.</returns>
    internal ref readonly CssToken NameOf(in CssNode node) => ref Tokens[node.Start];

    /// <summary>Gives where an item starts in the source.</summary>
    /// <param name="node">The item.</param>
    /// <returns>Its line and its column, from 1.</returns>
    internal (int Line, int Column) PositionOf(in CssNode node) => PositionOf(Tokens[node.Start]);

    /// <summary>Gives where a token starts in the source.</summary>
    /// <param name="token">The token.</param>
    /// <returns>Its line and its column, from 1.</returns>
    internal (int Line, int Column) PositionOf(in CssToken token)
    {
        var (line, column) = _lines.PlaceOf(token.Start);

        return (Source.Line + line - 1, line == 1 ? Source.Column + column - 1 : column);
    }

    /// <summary>Adds an item after the last.</summary>
    /// <param name="node">The item.</param>
    /// <returns>Its index.</returns>
    internal int Add(in CssNode node)
    {
        if (Count == _nodes.Length)
        {
            var larger = ArrayPool<CssNode>.Shared.Rent((int)Math.Min(2L * _nodes.Length, Array.MaxLength));
            _nodes.AsSpan(0, Count).CopyTo(larger);
            ArrayPool<CssNode>.Shared.Return(_nodes);
            _nodes = larger;
        }

        _nodes[Count] = node;

        return Count++;
    }

    /// <summary>Sets where the items of a rule's block end.</summary>
    /// <param name="index">The rule's index.</param>
    /// <param name="end">The index past the last.</param>
    internal void SetEnd(int index, int end) => _nodes[index] = _nodes[index].EndingAt(end);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_nodes.Length > 0)
        {
            ArrayPool<CssNode>.Shared.Return(_nodes);
            _nodes = [];
            Count = 0;
        }

        Tokens.Dispose();
    }
}
