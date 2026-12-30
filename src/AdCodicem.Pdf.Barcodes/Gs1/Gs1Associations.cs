namespace AdCodicem.Pdf.Barcodes;

/// <summary>Checks the Application Identifiers of one thing against each other: those that need another, and those that cannot be with one.</summary>
internal static class Gs1Associations
{
    /// <summary>The digital signature of the message, which signs the number of one thing.</summary>
    private const string Signature = "8030";

    /// <summary>The numbers of documents, coupons and returnable assets, which are those of one thing where they have their serial part alone.</summary>
    private static readonly string[] Serialized = ["253", "255", "8003"];

    /// <summary>Checks elements that were each checked by themselves, of one code or of all those that mark a thing; null where nothing is wrong.</summary>
    /// <remarks>Each AI is compared once with each other, whatever how many times it is repeated: there are a few hundred.</remarks>
    public static Gs1Fault? Check(List<Gs1Element> elements)
    {
        var first = new Dictionary<string, Gs1Element>(StringComparer.Ordinal);

        foreach (var element in elements)
        {
            // GS1 lets an AI be repeated with the same value.
            if (!first.TryAdd(element.Code, element) && first[element.Code].Value != element.Value)
            {
                return new(element.TextIndex, element.Position, $"{element.Name} is given twice, with two values.");
            }
        }

        foreach (var element in elements)
        {
            if (first[element.Code].Place == element.Place && (Excluded(element, first) ?? Missing(element, first)) is { } fault)
            {
                return fault;
            }
        }

        return first.ContainsKey(Signature) ? Unserialized(first) : null;
    }

    private static Gs1Fault? Excluded(Gs1Element element, Dictionary<string, Gs1Element> first)
    {
        foreach (var pattern in element.Identifier.Excluded)
        {
            foreach (var other in first.Values)
            {
                // An AI does not exclude itself, though its pattern may cover it.
                if (other.Code != element.Code && Covers(pattern, other.Code))
                {
                    var later = element.Place.CompareTo(other.Place) > 0 ? element : other;
                    return new(later.TextIndex, later.Position, $"{element.Name} and {other.Name} cannot be together.");
                }
            }
        }

        return null;
    }

    private static Gs1Fault? Missing(Gs1Element element, Dictionary<string, Gs1Element> first)
    {
        foreach (var choices in element.Identifier.Required)
        {
            if (!Array.Exists(choices, choice => Array.TrueForAll(choice.Split('+'), pattern => first.Keys.Any(code => Covers(pattern, code)))))
            {
                var named = choices.Select(choice => $"({choice.Replace("+", ") with (", StringComparison.Ordinal)})");
                return new(element.TextIndex, element.Position, $"{element.Name} needs beside it {string.Join(", or ", named)}.");
            }
        }

        return null;
    }

    /// <summary>Finds a number that says no single thing. The dictionary has not this rule, which GS1's Syntax Engine and its General Specifications do.</summary>
    private static Gs1Fault? Unserialized(Dictionary<string, Gs1Element> first)
    {
        foreach (var code in Serialized)
        {
            if (first.TryGetValue(code, out var element) && element.Value.Length == element.Identifier.Minimum)
            {
                return new(element.TextIndex, element.Position, $"{element.Name} needs its serial part beside a digital signature, ({Signature}).");
            }
        }

        return null;
    }

    private static bool Covers(string pattern, string code)
    {
        if (pattern.Length != code.Length)
        {
            return false;
        }

        for (var index = 0; index < code.Length; index++)
        {
            if (pattern[index] != 'n' && pattern[index] != code[index])
            {
                return false;
            }
        }

        return true;
    }
}
