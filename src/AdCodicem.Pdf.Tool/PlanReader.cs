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
    /// <summary>The largest number <see cref="Measure"/> reads. A page has 14,400 units a side.</summary>
    public const int MaxMeasure = 1_000_000;

    /// <summary>How much of a text of the file an error quotes.</summary>
    public const int Shown = 200;

    // Decimal holds 28 digits exactly.
    private const int MaxMoneyLength = 28;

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

    /// <summary>Reads a sum of money, exactly as it is written: one longer than <see cref="decimal"/> holds, or with an exponent, is refused rather than rounded.</summary>
    public decimal Money(JsonElement value, string where) =>
        value.ValueKind == JsonValueKind.Number && value.GetRawText() is { Length: <= MaxMoneyLength } text && !text.AsSpan().ContainsAny('e', 'E')
            ? value.GetDecimal()
            : throw Invalid(where, $"is not a number of {MaxMoneyLength.ToString(CultureInfo.InvariantCulture)} characters at most, without an exponent.");

    /// <summary>
    /// Reads a length, a size or an angle, from -<see cref="MaxMeasure"/> to <see cref="MaxMeasure"/>: far past any page, and far under what
    /// a PDF reader's own arithmetic holds.
    /// </summary>
    public double Measure(JsonElement value, string where)
    {
        var number = Number(value, where);

        return Math.Abs(number) <= MaxMeasure
            ? number
            : throw Invalid(where, $"is past {MaxMeasure.ToString(CultureInfo.InvariantCulture)}, the largest number a mark is measured with.");
    }

    /// <summary>Reads a PDF name's text: 127 bytes at most, each a character from U+0001 to U+00FF.</summary>
    public PdfName PlainName(JsonElement value, string where)
    {
        var text = String(value, where);

        if (text.Length is 0 or > 127 || text.AsSpan().ContainsAnyExceptInRange('\u0001', '\u00FF'))
        {
            throw Invalid(where, $"is '{text.Shortened(Shown).Printable()}', which is no PDF name.");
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

        throw Invalid(where, $"is '{text.Shortened(Shown).Printable()}', none of {string.Join(", ", names)}.");
    }

    public T Name<T>(JsonElement value, string where, TryCreate<T> create)
    {
        var text = String(value, where);

        if (!create(text, out var name))
        {
            throw Invalid(where, $"is '{text.Shortened(Shown).Printable()}', which is no PDF name.");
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
            throw Invalid(where, $"is '{text.Shortened(Shown).Printable()}', which is no date and time with its offset as RFC 3339 writes one: 2026-12-18T10:30:00+01:00.");
        }

        if (!TryReadDate(text, out var date))
        {
            throw Invalid(where, $"is '{text.Shortened(Shown).Printable()}', which names no moment a date can hold: a month, day, hour, minute or second past its range — a leap second included —, an offset past ±14:00, or a moment outside years 1 to 9999 once the offset is applied.");
        }

        return date;
    }

    /// <summary>Reads <paramref name="text"/> as <see cref="Date"/> does; false where it is no moment written so.</summary>
    public static bool TryReadDate(string text, out DateTimeOffset date)
    {
        date = default;

        // RFC 3339 lets the T and the Z be written in lower case.
        return DateShape().IsMatch(text)
            && DateTimeOffset.TryParseExact(text.ToUpperInvariant(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out date);
    }

    /// <summary>Reads an array of one item at least, each named by its place in it.</summary>
    public List<T> Items<T>(JsonElement value, string where, Func<JsonElement, string, T> read)
    {
        Expect(value, JsonValueKind.Array, where);
        var items = new List<T>(value.GetArrayLength());

        foreach (var element in value.EnumerateArray())
        {
            items.Add(read(element, $"{where}[{items.Count.ToString(CultureInfo.InvariantCulture)}]"));
        }

        return items.Count > 0 ? items : throw Invalid(where, "is empty: give one at least.");
    }

    /// <summary>Reads the <c>kind</c> of an object that is one thing among several, wherever it stands among its members.</summary>
    public T Kind<T>(JsonElement value, string where, (string Name, T Value)[] kinds)
    {
        Expect(value, JsonValueKind.Object, where);
        return value.TryGetProperty("kind", out var kind)
            ? Choice(kind, $"{where}.kind", kinds)
            : throw Invalid(where, $"names no kind: give its kind, one of {string.Join(", ", Array.ConvertAll(kinds, static kind => kind.Name))}.");
    }

    /// <summary>Reads the path of a file, found from <paramref name="folder"/> where it is relative.</summary>
    public string File(JsonElement value, string where, string? folder)
    {
        var file = String(value, where);
        return file.Length == 0 ? throw Invalid(where, "is empty: it names a file.")
            // What no system lets a path hold, and .NET answers with an exception of its own wherever the path is looked at.
            : file.Contains('\0', StringComparison.Ordinal) ? throw Invalid(where, $"is '{file.Shortened(Shown).Printable()}', which names no file.")
            : folder is null ? file
            : Path.Combine(folder, file);
    }

    /// <summary>Gives what <paramref name="make"/> makes of <paramref name="value"/>, the library's refusal naming the member.</summary>
    public T Made<TValue, T>(string where, TValue value, Func<TValue, T> make)
    {
        try
        {
            return make(value);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw Rejected(where, exception.WithoutParameter());
        }
    }

    public ToolUsageException Invalid(string where, string problem) => new($"{path}: {where} {problem}");

    public ToolUsageException Rejected(string where, string message) => new($"{path}: {where}: {message}");

    public ToolUsageException Unknown(string member, string where) =>
        new($"{path}: {where} has a member '{member.Shortened(Shown).Printable()}' that {schema} does not name.");

    private static string Article(JsonValueKind kind) => kind switch
    {
        JsonValueKind.Object => "an object",
        JsonValueKind.Array => "an array",
        _ => "a string",
    };
}
