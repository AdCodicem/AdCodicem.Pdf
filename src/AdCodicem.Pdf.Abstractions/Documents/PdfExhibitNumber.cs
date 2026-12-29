using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The number of a piece in a case file: <c>2</c>, its sub-piece <c>2.1</c>, or <c>12 bis</c>, added between two others.
/// </summary>
/// <remarks>
/// <para>
/// A number is one or more levels separated by periods, each from 1 to 2,147,483,647 without a leading zero, then, where it has one, a
/// Latin ordinal from <c>bis</c> to <c>vicies</c>, the twentieth, in either case and with or without a space before it. It is written
/// with one space and in small letters. Its text is at most 100 characters.
/// </para>
/// <para>
/// Numbers are ordered as pieces are, not as text is: 2.9 comes before 2.10; a piece comes before its sub-pieces, and those before
/// the piece's own <c>bis</c>, so that 12, 12.1, 12 bis, 12 ter and 13 are in order.
/// </para>
/// <para>
/// The default is no number (<see cref="IsEmpty"/>): its text is empty, it comes before every number, and writing it as JSON is refused.
/// </para>
/// </remarks>
[JsonConverter(typeof(ValueJsonConverter))]
public readonly struct PdfExhibitNumber : IEquatable<PdfExhibitNumber>, IComparable<PdfExhibitNumber>, IComparable, ISpanParsable<PdfExhibitNumber>
{
    /// <summary>The longest text read.</summary>
    internal const int MaxTextLength = 100;

    /// <summary>The ordinals a number can end with, from the second to the twentieth.</summary>
    private static readonly string[] Ordinals =
    [
        "bis", "ter", "quater", "quinquies", "sexies", "septies", "octies", "nonies", "decies", "undecies", "duodecies", "terdecies",
        "quaterdecies", "quindecies", "sexdecies", "septdecies", "octodecies", "novodecies", "vicies",
    ];

    private static readonly SearchValues<char> LevelCharacters = SearchValues.Create("0123456789.");

    private readonly string? _value;
    private readonly int[]? _levels;

    /// <summary>The ordinal's place in <see cref="Ordinals"/>, from 1; 0 for a number without one.</summary>
    private readonly int _ordinal;

    private PdfExhibitNumber(int[] levels, int ordinal)
    {
        _levels = levels;
        _ordinal = ordinal;
        var number = string.Join('.', Array.ConvertAll(levels, level => level.ToString(CultureInfo.InvariantCulture)));
        _value = ordinal == 0 ? number : $"{number} {Ordinals[ordinal - 1]}";
    }

    /// <summary>Gets the number as text, <c>2.1</c> or <c>12 bis</c>; empty for the default.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Gets a value indicating whether this is the default, which is no number.</summary>
    public bool IsEmpty => _value is null;

    /// <summary>Compares two numbers for equality.</summary>
    public static bool operator ==(PdfExhibitNumber left, PdfExhibitNumber right) => left.Equals(right);

    /// <summary>Compares two numbers for inequality.</summary>
    public static bool operator !=(PdfExhibitNumber left, PdfExhibitNumber right) => !left.Equals(right);

    /// <summary>Tells whether <paramref name="left"/> comes before <paramref name="right"/>.</summary>
    public static bool operator <(PdfExhibitNumber left, PdfExhibitNumber right) => left.CompareTo(right) < 0;

    /// <summary>Tells whether <paramref name="left"/> comes before <paramref name="right"/> or is the same.</summary>
    public static bool operator <=(PdfExhibitNumber left, PdfExhibitNumber right) => left.CompareTo(right) <= 0;

    /// <summary>Tells whether <paramref name="left"/> comes after <paramref name="right"/>.</summary>
    public static bool operator >(PdfExhibitNumber left, PdfExhibitNumber right) => left.CompareTo(right) > 0;

    /// <summary>Tells whether <paramref name="left"/> comes after <paramref name="right"/> or is the same.</summary>
    public static bool operator >=(PdfExhibitNumber left, PdfExhibitNumber right) => left.CompareTo(right) >= 0;

    /// <summary>Gives the number <paramref name="value"/> writes.</summary>
    /// <param name="value">The number as text, such as <c>2.1</c>.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ValueObjectException">The text is no number, or is null.</exception>
    public static PdfExhibitNumber Create(string value) =>
        TryCreate(value, out var result, out var validation)
            ? result
            : throw new ValueObjectException($"'{nameof(PdfExhibitNumber)}' rejected the value: {validation.ErrorMessage}", typeof(PdfExhibitNumber), validation.ErrorCode, value);

    /// <summary>Gives the number <paramref name="value"/> writes, where it is one.</summary>
    /// <param name="value">The number as text, such as <c>2.1</c>.</param>
    /// <param name="result">The number; the default where the text is none.</param>
    /// <returns>Whether the text is a number.</returns>
    public static bool TryCreate([NotNullWhen(true)] string? value, out PdfExhibitNumber result) => TryCreate(value, out result, out _);

    /// <summary>Gives the number <paramref name="value"/> writes, where it is one, or says why it is not.</summary>
    /// <param name="value">The number as text, such as <c>2.1</c>.</param>
    /// <param name="result">The number; the default where the text is none.</param>
    /// <param name="validation">Success, or why the text is no number.</param>
    /// <returns>Whether the text is a number.</returns>
    public static bool TryCreate([NotNullWhen(true)] string? value, out PdfExhibitNumber result, out ValidationResult validation)
    {
        validation = Read(value, out result);
        return validation.IsValid;
    }

    /// <summary>Reads the number <paramref name="s"/> writes.</summary>
    /// <param name="s">The number as text, such as <c>2.1</c>.</param>
    /// <returns>The number.</returns>
    /// <exception cref="ValueObjectException">The text is no number, or is null.</exception>
    public static PdfExhibitNumber Parse(string s) => Create(s);

    /// <inheritdoc/>
    /// <remarks>The text is read the same in every culture.</remarks>
    public static PdfExhibitNumber Parse(string s, IFormatProvider? provider) => Create(s);

    /// <inheritdoc/>
    /// <remarks>The text is read the same in every culture.</remarks>
    public static PdfExhibitNumber Parse(ReadOnlySpan<char> s, IFormatProvider? provider) => Create(s.ToString());

    /// <summary>Reads the number <paramref name="s"/> writes, where it is one.</summary>
    /// <param name="s">The number as text, such as <c>2.1</c>.</param>
    /// <param name="result">The number; the default where the text is none.</param>
    /// <returns>Whether the text is a number.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, out PdfExhibitNumber result) => TryCreate(s, out result);

    /// <inheritdoc/>
    /// <remarks>The text is read the same in every culture.</remarks>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out PdfExhibitNumber result) => TryCreate(s, out result);

    /// <inheritdoc/>
    /// <remarks>The text is read the same in every culture.</remarks>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out PdfExhibitNumber result) => Read(s, out result).IsValid;

    /// <inheritdoc/>
    public int CompareTo(PdfExhibitNumber other)
    {
        ReadOnlySpan<int> levels = _levels;
        ReadOnlySpan<int> others = other._levels;
        var shared = levels.CommonPrefixLength(others);

        // A number that stops where the other goes on comes before it, its sub-piece, unless an ordinal puts it after them all.
        return shared < levels.Length && shared < others.Length ? levels[shared].CompareTo(others[shared])
            : shared < others.Length ? (_ordinal == 0 ? -1 : 1)
            : shared < levels.Length ? (other._ordinal == 0 ? 1 : -1)
            : _ordinal.CompareTo(other._ordinal);
    }

    /// <inheritdoc/>
    int IComparable.CompareTo(object? obj) => obj switch
    {
        null => 1,
        PdfExhibitNumber other => CompareTo(other),
        _ => throw new ArgumentException($"The object is no {nameof(PdfExhibitNumber)}.", nameof(obj)),
    };

    /// <inheritdoc/>
    public bool Equals(PdfExhibitNumber other) => _value == other._value;

    /// <inheritdoc/>
    public override bool Equals([NotNullWhen(true)] object? obj) => obj is PdfExhibitNumber other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Value.GetHashCode(StringComparison.Ordinal);

    /// <summary>Gives the number as text, as <see cref="Value"/> does.</summary>
    /// <returns>The text.</returns>
    public override string ToString() => Value;

    /// <summary>Reads a number. Total: any text gives a number or a reason, and its length is bounded.</summary>
    private static ValidationResult Read(ReadOnlySpan<char> text, out PdfExhibitNumber result)
    {
        result = default;
        text = text.Trim();

        if (text.IsEmpty)
        {
            return ValidationResult.Required("A piece's number is expected, such as 2.1.");
        }

        if (text.Length > MaxTextLength)
        {
            return TooLong();
        }

        var end = text.IndexOfAnyExcept(LevelCharacters) is var stop and >= 0 ? stop : text.Length;
        var levels = new List<int>();

        foreach (var range in text[..end].Split('.'))
        {
            var level = text[range];

            if (level.IsEmpty || level[0] == '0' || !int.TryParse(level, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                return ValidationResult.InvalidFormat(string.Create(
                    CultureInfo.InvariantCulture, $"Each level of a piece's number is from 1 to {int.MaxValue}, without a leading zero: 2, 2.1."));
            }

            levels.Add(number);
        }

        var ordinal = 0;

        if (end < text.Length)
        {
            var suffix = text[end..].TrimStart();

            while (ordinal < Ordinals.Length && !suffix.Equals(Ordinals[ordinal], StringComparison.OrdinalIgnoreCase))
            {
                ordinal++;
            }

            if (ordinal == Ordinals.Length)
            {
                return ValidationResult.InvalidFormat($"A piece's number ends with its last level or a Latin ordinal: {string.Join(", ", Ordinals)}.");
            }

            ordinal++;
        }

        var read = new PdfExhibitNumber([.. levels], ordinal);

        // The space an ordinal is written with may be one the text lacked: the number's own text must read back.
        if (read.Value.Length > MaxTextLength)
        {
            return TooLong();
        }

        result = read;
        return ValidationResult.Success;

        static ValidationResult TooLong() =>
            ValidationResult.InvalidFormat(string.Create(CultureInfo.InvariantCulture, $"A piece's number is at most {MaxTextLength} characters."));
    }

    /// <summary>Writes a <see cref="PdfExhibitNumber"/> as its text, and reads it back.</summary>
    public sealed class ValueJsonConverter : JsonConverter<PdfExhibitNumber>
    {
        /// <inheritdoc/>
        public override PdfExhibitNumber Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            reader.TokenType == JsonTokenType.String
                ? Checked(reader.GetString())
                : throw new ValueObjectJsonException(
                    $"Expected a JSON string for {nameof(PdfExhibitNumber)} but found {reader.TokenType}.",
                    typeof(PdfExhibitNumber),
                    reader.TokenType == JsonTokenType.Null ? ValueObjectErrorCodes.Required : ValueObjectErrorCodes.NotParsable);

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, PdfExhibitNumber value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            writer.WriteStringValue(Checked(value.Value).Value);
        }

        /// <inheritdoc/>
        public override PdfExhibitNumber ReadAsPropertyName(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Checked(reader.GetString());

        /// <inheritdoc/>
        public override void WriteAsPropertyName(Utf8JsonWriter writer, PdfExhibitNumber value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            writer.WritePropertyName(Checked(value.Value).Value);
        }

        /// <summary>Gives the number <paramref name="text"/> writes, or refuses it, as the default's empty text is.</summary>
        private static PdfExhibitNumber Checked(string? text) =>
            TryCreate(text, out var number, out var validation)
                ? number
                : throw new ValueObjectJsonException($"The value is not a valid {nameof(PdfExhibitNumber)}: {validation.ErrorMessage}", typeof(PdfExhibitNumber), validation.ErrorCode!);
    }
}
