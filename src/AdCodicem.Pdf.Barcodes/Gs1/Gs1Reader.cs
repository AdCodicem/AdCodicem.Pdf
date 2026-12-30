namespace AdCodicem.Pdf.Barcodes;

/// <summary>Reads the elements of GS1 data, and checks each by itself. It goes over the text once.</summary>
internal static class Gs1Reader
{
    /// <summary>The longest text read: twice what the largest code holds, 7,089 digits, for the parentheses and what they add.</summary>
    public const int MaximumLength = 2 * 7089;

    /// <summary>Reads a text in either form.</summary>
    /// <param name="text">The text.</param>
    /// <param name="textIndex">Its place among those read together, from 0.</param>
    public static Gs1Reading Read(string text, int textIndex) =>
        text.Length switch
        {
            0 => new Gs1Fault(textIndex, 0, "GS1 data starts with an Application Identifier, and the text is empty."),
            > MaximumLength => new Gs1Fault(textIndex, MaximumLength, FormattableString.Invariant($"No code holds GS1 data of {text.Length} characters.")),
            _ => text[0] == '(' ? Bracketed(text, textIndex) : Joined(text, textIndex),
        };

    /// <summary>Reads the form that has each AI in parentheses.</summary>
    private static Gs1Reading Bracketed(string text, int textIndex)
    {
        var elements = new List<Gs1Element>();

        // Each round starts at the parenthesis the one before stopped at.
        for (var place = 0; place < text.Length;)
        {
            var end = text.AsSpan(place + 1, int.Min(Gs1Dictionary.LongestCode + 1, text.Length - place - 1)).IndexOf(')');

            if (end < 0 || Gs1Dictionary.Find(text.AsSpan(place + 1, end)) is not { } identifier || identifier.First.Length != end)
            {
                return new Gs1Fault(textIndex, place, @"No Application Identifier of GS1 is in this parenthesis. One that belongs to a value is written \(.");
            }

            var start = place + end + 2;
            var stop = ValueEnd(text, start);
            var element = new Gs1Element(
                identifier, text.Substring(place + 1, end), text[start..stop].Replace(@"\(", "(", StringComparison.Ordinal), textIndex, place);

            if (Flaw(element) is { } flaw)
            {
                return new Gs1Fault(textIndex, Written(text, start, flaw.Place), $"{element.Name}: {flaw.Message}");
            }

            elements.Add(element);
            place = stop;
        }

        return elements;
    }

    /// <summary>Finds where a value of the bracketed form ends: at the next parenthesis that has no backslash before it.</summary>
    private static int ValueEnd(string text, int start)
    {
        var place = start;

        while (place < text.Length && text[place] != '(')
        {
            place += IsEscaped(text, place) ? 2 : 1;
        }

        return place;
    }

    /// <summary>Gives where a character of a value is in the text, which has a backslash more for each parenthesis before it.</summary>
    private static int Written(string text, int start, int place)
    {
        for (; place > 0; place--)
        {
            start += IsEscaped(text, start) ? 2 : 1;
        }

        return start;
    }

    private static bool IsEscaped(string text, int place) => text[place] == '\\' && place + 1 < text.Length && text[place + 1] == '(';

    /// <summary>Reads the form a scanner gives.</summary>
    private static Gs1Reading Joined(string text, int textIndex)
    {
        var elements = new List<Gs1Element>();

        for (var place = 0; place < text.Length;)
        {
            if (Gs1Dictionary.Find(text.AsSpan(place)) is not { } identifier)
            {
                return new Gs1Fault(textIndex, place, "No Application Identifier of GS1 starts here.");
            }

            var start = place + identifier.First.Length;
            // Where the length is known, no farther than it: the same characters are not gone over for each element.
            var longest = identifier.IsPredefined ? int.Min(text.Length - start, identifier.Maximum) : text.Length - start;
            var separator = text.AsSpan(start, longest).IndexOf(Gs1Data.Separator);
            var stop = start + (separator < 0 ? longest : separator);
            var element = new Gs1Element(identifier, text[place..start], text[start..stop], textIndex, place);

            if (Flaw(element) is { } flaw)
            {
                return new Gs1Fault(textIndex, start + flaw.Place, $"{element.Name}: {flaw.Message}");
            }

            elements.Add(element);
            place = stop < text.Length && text[stop] == Gs1Data.Separator ? stop + 1 : stop;
        }

        return elements;
    }

    /// <summary>Checks a value against its AI's components, each taking the characters it can; null where nothing is wrong.</summary>
    private static Gs1Flaw? Flaw(Gs1Element element)
    {
        var (identifier, value) = (element.Identifier, element.Value);

        if (value.Length < identifier.Minimum || value.Length > identifier.Maximum)
        {
            return new(int.Min(value.Length, identifier.Maximum), identifier.Minimum == identifier.Maximum
                ? FormattableString.Invariant($"the value has {identifier.Maximum} characters, and {value.Length} were given.")
                : FormattableString.Invariant($"the value has {identifier.Minimum} to {identifier.Maximum} characters, and {value.Length} were given."));
        }

        var place = 0;

        foreach (var component in identifier.Components)
        {
            // Only optional ones are left, the value having its least length.
            if (place == value.Length)
            {
                break;
            }

            var part = value.AsSpan(place, int.Min(component.Maximum, value.Length - place));

            if (part.IndexOfAnyExcept(component.Characters.Characters) is >= 0 and var wrong)
            {
                return new(place + wrong, FormattableString.Invariant($"U+{(int)part[wrong]:X4} is not among {component.Characters.Name}."));
            }

            if (part.Length < component.Minimum)
            {
                return new(value.Length, FormattableString.Invariant($"its last part has {component.Minimum} characters, and {part.Length} were given."));
            }

            foreach (var linter in component.Linters)
            {
                if (linter(part) is { } flaw)
                {
                    return flaw with { Place = place + flaw.Place };
                }
            }

            place += part.Length;
        }

        return null;
    }
}
