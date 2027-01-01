namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Answers conditions joined by <c>not</c>, <c>and</c> and <c>or</c>, which <c>@media</c> and <c>@supports</c> write alike (Media Queries 4, section 3; CSS
/// Conditional Rules 3, section 6): what each parenthesis asks is for the class that derives from it.
/// </summary>
/// <remarks>Parentheses within parentheses cost no stack: a stylesheet chooses how deep they are.</remarks>
internal abstract class CssConditionReader
{
    private enum Joint
    {
        None,
        Not,
        And,
        Or,
    }

    /// <summary>Gets the answer to what is in parentheses and is nothing this engine reads (<c>general-enclosed</c>).</summary>
    protected abstract CssTruth AnswerToUnreadable { get; }

    /// <summary>Answers what is asked in parentheses, or by a function.</summary>
    /// <param name="values">Values, the next of which opens with a parenthesis or is a function.</param>
    /// <returns>The answer.</returns>
    protected abstract CssTruth Answer(CssComponentValues values);

    /// <summary>Answers a condition.</summary>
    /// <param name="values">The condition.</param>
    /// <param name="allowsOr">Whether it may be joined by <c>or</c> outside every parenthesis.</param>
    /// <returns>The answer; null where it reads as no condition.</returns>
    internal CssTruth? Read(CssComponentValues values, bool allowsOr = true)
    {
        if (!IsReadable(values))
        {
            return null;
        }

        var outer = new Stack<Level>();
        var level = new Level(values.Position, values.End);

        while (true)
        {
            var rest = new CssComponentValues(values.Tokens, level.Position, level.End);
            rest.PassWhiteSpace();

            if (!level.IsAnswered && level.Joint == Joint.None && IsKeyword(rest, "not"))
            {
                rest.Pass();
                level = level with { Position = rest.Position, Joint = Joint.Not };
                continue;
            }

            if (!level.IsAnswered && rest.Kind is CssTokenKind.OpenParenthesis or CssTokenKind.Function)
            {
                var asked = rest;
                rest.Pass();
                level = level with { Position = rest.Position };

                if (asked.Kind == CssTokenKind.OpenParenthesis && StartsAsCondition(asked.Inside))
                {
                    outer.Push(level);
                    level = new Level(asked.Inside.Position, asked.Inside.End);
                }
                else
                {
                    level = level.With(Answer(asked));
                }

                continue;
            }

            if (level.IsAnswered && JointOf(rest) is var joint and not Joint.None && (level.Joint == Joint.None || level.Joint == joint) && (joint == Joint.And || allowsOr || outer.Count > 0))
            {
                rest.Pass();
                level = level with { Position = rest.Position, Joint = joint, IsAnswered = false };
                continue;
            }

            // The condition ends here, or stops reading as one.
            CssTruth? answer = rest.IsEmpty && level.IsAnswered ? level.Answer : null;

            if (!outer.TryPop(out var around))
            {
                return answer;
            }

            level = around.With(answer ?? AnswerToUnreadable);
        }
    }

    /// <summary>Gives whether a value is a keyword.</summary>
    /// <param name="values">Values.</param>
    /// <param name="keyword">The keyword, in lowercase.</param>
    /// <returns>Whether the next of them is.</returns>
    protected static bool IsKeyword(CssComponentValues values, ReadOnlySpan<char> keyword) =>
        values.Kind == CssTokenKind.Ident && values.Tokens.ValueIsKeyword(values.Current, keyword);

    /// <summary>Gives whether values have nothing no condition may: a text or an address cut short, a closing character that closes nothing (<c>any-value</c>).</summary>
    /// <param name="values">The values.</param>
    /// <returns>Whether they may be a condition.</returns>
    protected static bool IsReadable(CssComponentValues values)
    {
        for (var index = values.Position; index < values.End; index++)
        {
            ref readonly var token = ref values.Tokens[index];

            if (token.Kind is CssTokenKind.BadString or CssTokenKind.BadUrl || token.IsUnmatched)
            {
                return false;
            }
        }

        return true;
    }

    private static bool StartsAsCondition(CssComponentValues values)
    {
        values.PassWhiteSpace();

        if (IsKeyword(values, "not"))
        {
            values.Pass();
            values.PassWhiteSpace();
        }

        return values.Kind is CssTokenKind.OpenParenthesis or CssTokenKind.Function;
    }

    private static Joint JointOf(CssComponentValues values) => IsKeyword(values, "and") ? Joint.And : IsKeyword(values, "or") ? Joint.Or : Joint.None;

    /// <summary>A condition being read.</summary>
    /// <param name="Position">The next token.</param>
    /// <param name="End">Past its last token.</param>
    /// <param name="Joint">What joins what comes next to what was answered.</param>
    /// <param name="IsAnswered">Whether a joint is awaited, rather than what it joins.</param>
    /// <param name="Answer">The answer so far.</param>
    private readonly record struct Level(int Position, int End, Joint Joint = Joint.None, bool IsAnswered = false, CssTruth Answer = CssTruth.True)
    {
        public Level With(CssTruth answer) => this with
        {
            IsAnswered = true,
            Answer = Joint switch
            {
                Joint.Not => CssTruth.True - (int)answer,
                Joint.Or => Answer > answer ? Answer : answer,
                _ => Answer < answer ? Answer : answer,
            },
        };
    }
}
