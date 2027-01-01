using AdCodicem.Pdf.Fonts;
using static AdCodicem.Pdf.Content.PdfContentTextState;

namespace AdCodicem.Pdf.Content;

/// <summary>Follows the text state of a content stream through its operators, and the states it saves.</summary>
/// <remarks>An operator with fewer operands than it takes, or of another kind, sets nothing, as viewers have it; of one with more, the last count.</remarks>
/// <param name="resources">What gives the fonts the content names.</param>
/// <param name="start">What the content starts with.</param>
internal sealed class PdfContentStates(IPdfContentFonts resources, PdfContentTextState start)
{
    /// <summary>The states saved, each with how many times in a row it was: content may save one a hundred million times.</summary>
    private readonly Stack<(PdfContentTextState State, int Times)> _saved = new();

    /// <summary>Gets the state in force.</summary>
    public PdfContentTextState Current { get; private set; } = start;

    /// <summary>Gives the state in force once the operation <paramref name="reader"/> read is done, without doing it.</summary>
    /// <param name="kind">What its operator does.</param>
    /// <param name="reader">What read it.</param>
    public PdfContentTextState After(PdfContentOperatorKind kind, in PdfContentReader reader)
    {
        var state = Current;
        var operands = reader.Operands;

        switch (kind)
        {
            case PdfContentOperatorKind.Restore:
                return _saved.TryPeek(out var saved) ? saved.State : state;
            case PdfContentOperatorKind.TextFont when operands is [.., { Kind: PdfContentOperandKind.Name } name, var size] && IsNumber(size):
                return state with { Font = resources.Font(reader.ToName(name)), Size = size.Number };
            case PdfContentOperatorKind.ExtendedState when operands is [.., { Kind: PdfContentOperandKind.Name } name]:
                return resources.StateFont(reader.ToName(name)) is { } set ? state with { Font = set.Font, Size = set.Size } : state;
            case PdfContentOperatorKind.CharacterSpacing when TryGetNumber(operands, out var value):
                return state with { CharacterSpacing = value, Inherited = state.Inherited & ~Parameters.CharacterSpacing };
            case PdfContentOperatorKind.WordSpacing when TryGetNumber(operands, out var value):
                return state with { WordSpacing = value, Inherited = state.Inherited & ~Parameters.WordSpacing };
            case PdfContentOperatorKind.HorizontalScaling when TryGetNumber(operands, out var value):
                return state with { Scale = value / 100, Inherited = state.Inherited & ~Parameters.Scale };
            case PdfContentOperatorKind.TextRendering when TryGetNumber(operands, out var value):
                return state with { Rendering = (int)value };
            case PdfContentOperatorKind.TextSpacedNextLineShow when operands is [.., var word, var character, { Kind: PdfContentOperandKind.String }] && IsNumber(word) && IsNumber(character):
                return state with { WordSpacing = word.Number, CharacterSpacing = character.Number, Inherited = state.Inherited & Parameters.Scale };
            default:
                return state;
        }
    }

    /// <summary>Does it: puts <paramref name="after"/>, what <see cref="After"/> gave, in force.</summary>
    public void Apply(PdfContentOperatorKind kind, PdfContentTextState after)
    {
        if (kind == PdfContentOperatorKind.Save)
        {
            var times = _saved.TryPeek(out var last) && last.State == Current ? _saved.Pop().Times : 0;
            _saved.Push((Current, times + 1));
        }
        else if (kind == PdfContentOperatorKind.Restore && _saved.TryPop(out var saved) && saved.Times > 1)
        {
            _saved.Push(saved with { Times = saved.Times - 1 });
        }

        Current = after;
    }

    /// <summary>Tells whether <paramref name="operand"/> is a number.</summary>
    public static bool IsNumber(PdfContentOperand operand) => operand.Kind is PdfContentOperandKind.Integer or PdfContentOperandKind.Real;

    private static bool TryGetNumber(ReadOnlySpan<PdfContentOperand> operands, out double value)
    {
        value = operands.IsEmpty ? 0 : operands[^1].Number;
        return !operands.IsEmpty && IsNumber(operands[^1]);
    }
}
