using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Cli;

/// <summary>Reads the values of a plan (<see cref="PlanFile"/>), each error naming the plan and the member it is in.</summary>
/// <param name="path">The plan's file, as the command line names it.</param>
/// <param name="schema">The file name of the schema it follows.</param>
internal readonly partial struct PlanReader(string path, string schema)
{
    /// <summary>
    /// The forms of an RFC 3339 date and time, its T and Z in upper case: an offset, or Z — universal time —, never none, which
    /// would read as the machine's time zone.
    /// </summary>
    private static readonly string[] DateFormats =
    [
        "yyyy'-'MM'-'dd'T'HH':'mm':'sszzz", "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'FFFFFFFzzz",
        "yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'FFFFFFF'Z'",
    ];

    /// <summary>
    /// The shape RFC 3339 writes a date and time with its offset in, as the schema's pattern says it: what
    /// <see cref="DateFormats"/> would also read — an offset with no colon, a point with no digit after it — is refused.
    /// </summary>
    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}[Tt][0-9]{2}:[0-9]{2}:[0-9]{2}(\.[0-9]{1,7})?([Zz]|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex DateShape();

    public delegate bool TryCreate<T>(string value, out T result);

    public void Expect(JsonElement value, JsonValueKind kind, string where, string? what = null)
    {
        if (value.ValueKind != kind)
        {
            throw Invalid(where, $"is not {what ?? Article(kind)}.");
        }
    }

    public string String(JsonElement value, string where)
    {
        Expect(value, JsonValueKind.String, where);
        return value.GetString()!;
    }

    public bool Boolean(JsonElement value, string where) => value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw Invalid(where, "is not true or false."),
    };

    /// <summary>Reads a whole number, written as JSON Schema counts one: <c>2</c>, <c>2.0</c> or <c>2e0</c>.</summary>
    public long Integer(JsonElement value, string where, long least, long most)
    {
        if (value.ValueKind != JsonValueKind.Number || !Whole(value, out var number) || number < least || number > most)
        {
            throw Invalid(where, $"is not a whole number from {least.ToString(CultureInfo.InvariantCulture)} to {most.ToString(CultureInfo.InvariantCulture)}.");
        }

        return number;

        static bool Whole(JsonElement value, out long number)
        {
            if (value.TryGetInt64(out number))
            {
                return true;
            }

            if (value.TryGetDecimal(out var exact) && decimal.IsInteger(exact) && exact >= long.MinValue && exact <= long.MaxValue)
            {
                number = (long)exact;
                return true;
            }

            return false;
        }
    }

    /// <summary>Reads a number a PDF real can write: finite, as JSON gives one.</summary>
    public double Number(JsonElement value, string where)
    {
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out var number) || !double.IsFinite(number))
        {
            throw Invalid(where, "is not a finite number.");
        }

        return number;
    }

    /// <summary>Reads a PDF name's text: 127 bytes at most, each a character from U+0001 to U+00FF.</summary>
    public PdfName PlainName(JsonElement value, string where)
    {
        var text = String(value, where);

        if (text.Length is 0 or > 127 || text.AsSpan().ContainsAnyExceptInRange('\u0001', '\u00FF'))
        {
            throw Invalid(where, $"is '{text.Printable()}', which is no PDF name.");
        }

        return PdfName.Get(text);
    }

    public PdfPageSelection Pages(JsonElement value, string where)
    {
        var text = String(value, where);

        try
        {
            return PageSelections.Parse(text);
        }
        catch (ToolUsageException exception)
        {
            throw Rejected(where, exception.Message);
        }
    }

    public T Choice<T>(JsonElement value, string where, (string Name, T Value)[] choices)
    {
        var text = String(value, where);

        foreach (var (name, choice) in choices)
        {
            if (name == text)
            {
                return choice;
            }
        }

        var names = new string[choices.Length];

        for (var index = 0; index < choices.Length; index++)
        {
            names[index] = choices[index].Name;
        }

        throw Invalid(where, $"is '{text.Printable()}', none of {string.Join(", ", names)}.");
    }

    public T Name<T>(JsonElement value, string where, TryCreate<T> create)
    {
        var text = String(value, where);

        if (!create(text, out var name))
        {
            throw Invalid(where, $"is '{text.Printable()}', which is no PDF name.");
        }

        return name;
    }

    /// <summary>
    /// Reads a date and time as RFC 3339 writes one, as JSON Schema's <c>date-time</c> format names it: with its seconds and
    /// its offset, <c>Z</c> or <c>±hh:mm</c>, a fraction of a second to seven digits.
    /// </summary>
    public DateTimeOffset Date(JsonElement value, string where)
    {
        var text = String(value, where);

        if (!DateShape().IsMatch(text))
        {
            throw Invalid(where, $"is '{text.Printable()}', which is no date and time with its offset as RFC 3339 writes one: 2026-12-18T10:30:00+01:00.");
        }

        // RFC 3339 lets the T and the Z be written in lower case.
        if (!DateTimeOffset.TryParseExact(text.ToUpperInvariant(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var date))
        {
            throw Invalid(where, $"is '{text.Printable()}', which names no moment a date can hold: a month, day, hour, minute or second past its range — a leap second included —, an offset past ±14:00, or a moment outside years 1 to 9999 once the offset is applied.");
        }

        return date;
    }

    public ToolUsageException Invalid(string where, string problem) => new($"{path}: {where} {problem}");

    public ToolUsageException Rejected(string where, string message) => new($"{path}: {where}: {message}");

    public ToolUsageException Unknown(string member, string where) =>
        new($"{path}: {where} has a member '{member.Printable()}' that {schema} does not name.");

    private static string Article(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "an array",
        _ => "a string",
    };
}
