using System.Buffers;
using System.Globalization;
using System.Text;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Reads the text of a <see cref="BarcodeSpecification"/>, which may be anything: it goes over it once, and refuses a content for its length before it decodes it.</summary>
internal static class BarcodeSpecificationReader
{
    /// <summary>The names of the options, in the order of <see cref="SpecificationOption"/>.</summary>
    private static readonly string[] Names = ["data", "width", "height", "correct", "gs1", "text"];

    private static readonly SearchValues<char> NumberCharacters = SearchValues.Create("0123456789.");

    /// <summary>Reads a text.</summary>
    /// <param name="text">The text.</param>
    public static BarcodeSpecificationCheck Read(string text)
    {
        var question = text.IndexOf('?', StringComparison.Ordinal);

        if (SpecificationSymbology.Find(text.AsSpan(0, question < 0 ? text.Length : question)) is not { } symbology)
        {
            return new BarcodeSpecificationFault(0, $"The symbology is one of {string.Join(", ", SpecificationSymbology.All.Select(static one => one.Name))}.");
        }

        // Where the value of each option is, once met.
        var values = new Range?[Names.Length];

        if (question >= 0 && Split(text, question + 1, symbology, values) is { } wrong)
        {
            return wrong;
        }

        if (values[(int)SpecificationOption.Data] is not { } data)
        {
            return new BarcodeSpecificationFault(text.Length, "A code needs its content: data=, then the content.");
        }

        var isGs1 = Value(SpecificationOption.Gs1);
        var shown = Value(SpecificationOption.Text);

        if (isGs1 is not (null or "yes"))
        {
            return At(new(SpecificationOption.Gs1, "The value of gs1 is yes; without gs1, the content is any text."));
        }

        if (shown is not (null or "hide"))
        {
            return At(new(SpecificationOption.Text, "The value of text is hide; without text, it is printed under the bars."));
        }

        // The parentheses of GS1 data, and the backslash before one of a value, double what the code holds at most.
        var longest = isGs1 is null ? symbology.MaximumLength : 2 * symbology.MaximumLength;
        var written = text.AsSpan(data);

        if (written.Length > longest * EscapedContent.Escape)
        {
            return At(new(SpecificationOption.Data, isGs1 is null
                ? FormattableString.Invariant($"No {symbology.Name} holds a content this long: {symbology.MaximumLength} characters at most.")
                : $"No {symbology.Name} holds GS1 data this long."));
        }

        var content = new EscapedContent(written);
        var decoded = new StringBuilder(written.Length);

        for (var place = 0; place < written.Length;)
        {
            if (content.Read(ref place, out var character) is { } message)
            {
                return new BarcodeSpecificationFault(data.Start.Value + place, message);
            }

            decoded.Append(character);
        }

        return Made(symbology, decoded.ToString(), Value(SpecificationOption.Correct), isGs1 is not null) switch
        {
            Barcode code => Sized(code, Value(SpecificationOption.Width), Value(SpecificationOption.Height), shown is null) switch
            {
                BarcodeSpecification specification => specification,
                SpecificationFlaw flaw => At(flaw),
                null => throw new InvalidOperationException("A size makes a specification or a flaw."),
            },
            SpecificationFlaw { Option: SpecificationOption.Data } flaw => new BarcodeSpecificationFault(data.Start.Value + content.PlaceOf(flaw.ContentPlace), flaw.Message),
            SpecificationFlaw flaw => At(flaw),
            null => throw new InvalidOperationException("A symbology gives a code or a flaw."),
        };

        string? Value(SpecificationOption option) => values[(int)option] is { } range ? text[range] : null;

        // A flaw is of an option that was given.
        BarcodeSpecificationFault At(SpecificationFlaw flaw) => new(values[(int)flaw.Option]!.Value.Start.Value, flaw.Message);
    }

    /// <summary>Finds the value of each option.</summary>
    /// <param name="text">The specification.</param>
    /// <param name="start">Where its options start.</param>
    /// <param name="symbology">Its symbology.</param>
    /// <param name="values">Where the value of each is, set here.</param>
    /// <returns>The first option that cannot be one, or null.</returns>
    private static BarcodeSpecificationFault? Split(string text, int start, SpecificationSymbology symbology, Range?[] values)
    {
        // An option is met once, so that the rounds are as many as there are options at most, whatever the ampersands.
        while (true)
        {
            var length = text.AsSpan(start).IndexOf('&') is var ampersand and >= 0 ? ampersand : text.Length - start;
            var equals = text.AsSpan(start, length).IndexOf('=');

            if (equals < 0)
            {
                return new(start, "An option is a name, an equals sign and a value. An ampersand that belongs to the content is written %26.");
            }

            var option = IndexOf(text.AsSpan(start, equals));

            if (option < 0)
            {
                return new(start, $"No option has this name: they are {string.Join(", ", Names)}. An ampersand that belongs to the content is written %26.");
            }

            if (!symbology.Accepts((SpecificationOption)option))
            {
                return new(start, $"The symbology {symbology.Name} does not take {Names[option]}.");
            }

            if (values[option] is not null)
            {
                return new(start, $"The option {Names[option]} is given twice.");
            }

            values[option] = (start + equals + 1)..(start + length);

            if (start + length == text.Length)
            {
                return null;
            }

            start += length + 1;
        }
    }

    private static int IndexOf(ReadOnlySpan<char> name)
    {
        for (var index = 0; index < Names.Length; index++)
        {
            if (name.SequenceEqual(Names[index]))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Makes the code, what it cannot hold a flaw of the content.</summary>
    private static SpecifiedCode Made(SpecificationSymbology symbology, string content, string? correct, bool isGs1)
    {
        try
        {
            return symbology.Make(content, correct, isGs1);
        }
        catch (ArgumentException exception)
        {
            return new SpecificationFlaw(SpecificationOption.Data, Reason(exception));
        }
    }

    /// <summary>Gives the code its size: the one asked, or the one <see cref="BarcodeSpecification"/> says it has without.</summary>
    private static SizedCode Sized(Barcode code, string? width, string? height, bool showsText)
    {
        if (Number(width, SpecificationOption.Width, out var across) is { } notWide)
        {
            return notWide;
        }

        if (Number(height, SpecificationOption.Height, out var upward) is { } notHigh)
        {
            return notHigh;
        }

        try
        {
            var size = code switch
            {
                LinearBarcode linear => SpecificationSize.Of(linear, across, upward, showsText),
                MatrixBarcode matrix => SpecificationSize.Of(matrix, across, upward),
            };
            return new BarcodeSpecification(code, size.Width, size.Height, showsText && code is LinearBarcode);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return new SpecificationFlaw(exception.ParamName == nameof(height) ? SpecificationOption.Height : SpecificationOption.Width, Reason(exception));
        }
    }

    private static SpecificationFlaw? Number(string? value, SpecificationOption option, out double? number)
    {
        // The parser would take NaN, Infinity and what follows a null character.
        number = value.AsSpan().IndexOfAnyExcept(NumberCharacters) < 0 && double.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var read) ? read : null;
        return value is null || number is not null ? null : new(option, $"A {Names[(int)option]} is a number of points, such as 80 or 56.7.");
    }

    /// <summary>Gives what an exception says, without the parameter a caller of the library would look for.</summary>
    private static string Reason(ArgumentException exception)
    {
        var parameter = exception.Message.LastIndexOf(" (Parameter '", StringComparison.Ordinal);
        return parameter < 0 ? exception.Message : exception.Message[..parameter];
    }
}
