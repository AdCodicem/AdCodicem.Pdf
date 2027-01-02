namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// An <c>An+B</c> (CSS Syntax 3, section 6): the places <c>A × n + B</c> of a list counted from 1, for every n from 0, as
/// <c>:nth-child()</c> has.
/// </summary>
/// <param name="Step">A.</param>
/// <param name="Offset">B.</param>
internal readonly record struct CssNth(int Step, int Offset)
{
    /// <summary>Gives whether a place is one of them.</summary>
    /// <param name="place">The place, from 1.</param>
    /// <returns>Whether it is.</returns>
    internal bool Includes(int place)
    {
        // The offset is any integer of 32 bits, so their difference is not.
        var distance = (long)place - Offset;

        return Step == 0 ? distance == 0 : distance % Step == 0 && distance / Step >= 0;
    }

    /// <summary>Gives whether a place from one on is among them.</summary>
    /// <param name="place">The place.</param>
    /// <returns>Whether one is.</returns>
    internal bool HasSomeFrom(int place) => Step > 0 || Offset >= place;

    /// <summary>
    /// Reads one, white space before it included, and leaves what follows it, white space after it being part of it only before its B. An
    /// integer past 32 bits is the nearest one.
    /// </summary>
    /// <param name="values">What is read.</param>
    /// <param name="nth">What was read.</param>
    /// <returns>Whether there was one; where there was none, what remains is unsettled.</returns>
    internal static bool TryRead(ref CssComponentValues values, out CssNth nth)
    {
        nth = default;
        values.PassWhiteSpace();
        var hasPlus = values.Kind == CssTokenKind.Delim && values.Current.IsDelim('+');

        if (hasPlus)
        {
            values.Pass();
        }

        if (values.Kind is not (CssTokenKind.Ident or CssTokenKind.Number or CssTokenKind.Dimension) || (hasPlus && values.Kind != CssTokenKind.Ident))
        {
            return false;
        }

        ref readonly var token = ref values.Current;
        var tokens = values.Tokens;
        values.Pass();

        if (token.Kind == CssTokenKind.Ident)
        {
            if (!hasPlus && tokens.ValueIsKeyword(token, "even"))
            {
                nth = new CssNth(2, 0);
                return true;
            }

            if (!hasPlus && tokens.ValueIsKeyword(token, "odd"))
            {
                nth = new CssNth(2, 1);
                return true;
            }
        }
        else if (!token.IsInteger)
        {
            return false;
        }
        else if (token.Kind == CssTokenKind.Number)
        {
            nth = new CssNth(0, ToInteger(token.Number));
            return true;
        }

        var name = tokens.Decoder(token);
        var step = token.Kind == CssTokenKind.Dimension ? ToInteger(token.Number) : 1;

        // A name and a unit have a character at least.
        name.TryRead(out var letter);

        if (letter.Value == '-' && token.Kind == CssTokenKind.Ident && !hasPlus)
        {
            step = -1;

            if (!name.TryRead(out letter))
            {
                return false;
            }
        }

        if (letter.Value is not ('n' or 'N') || !TryReadOffset(ref name, ref values, out var offset))
        {
            return false;
        }

        nth = new CssNth(step, offset);
        return true;
    }

    /// <summary>Reads B after the n: in the same name, as <c>n-1</c> has it, or after it.</summary>
    private static bool TryReadOffset(ref CssTextDecoder name, ref CssComponentValues values, out int offset)
    {
        offset = 0;

        if (!name.TryRead(out var hyphen))
        {
            var rest = values;
            values.PassWhiteSpace();

            if (values.Kind == CssTokenKind.Number && values.Tokens.HasSign(values.Current))
            {
                return TryReadInteger(ref values, sign: 1, out offset);
            }

            if (values.Kind == CssTokenKind.Delim && values.Current.Delim is '+' or '-')
            {
                var sign = values.Current.Delim == '-' ? -1 : 1;
                values.Pass();
                return TryReadUnsigned(ref values, sign, out offset);
            }

            values = rest;
            return true;
        }

        if (hyphen.Value != '-')
        {
            return false;
        }

        if (!name.TryRead(out var digit))
        {
            return TryReadUnsigned(ref values, sign: -1, out offset);
        }

        var number = 0d;

        do
        {
            if (digit.Value is not (>= '0' and <= '9'))
            {
                return false;
            }

            number = (number * 10) + (digit.Value - '0');
        }
        while (name.TryRead(out digit));

        offset = ToInteger(-number);
        return true;
    }

    private static bool TryReadUnsigned(ref CssComponentValues values, int sign, out int offset)
    {
        offset = 0;
        values.PassWhiteSpace();

        return values.Kind == CssTokenKind.Number && !values.Tokens.HasSign(values.Current) && TryReadInteger(ref values, sign, out offset);
    }

    private static bool TryReadInteger(ref CssComponentValues values, int sign, out int offset)
    {
        var token = values.Current;
        offset = ToInteger(sign * token.Number);
        values.Pass();

        return token.IsInteger;
    }

    /// <summary>Gives a whole number, held to the nearest of 32 bits: the conversion saturates.</summary>
    private static int ToInteger(double number) => (int)number;
}
