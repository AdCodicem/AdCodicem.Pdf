using System.Buffers;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Html;

/// <summary>
/// The address of a resource a document asks for: absolute, such as <c>https://example.com/logo.svg</c>, or relative to a place that is allowed, such as
/// <c>images/logo.svg</c>.
/// </summary>
/// <remarks>
/// <para>
/// A relative one names a file under the folder it is joined to, whatever the folder and the system: names separated by <c>/</c>, then a query where there is
/// one (<c>logo.svg?v=3</c>). Each name, its <c>%xx</c> decoded, has no <c>/</c>, no <c>\</c>, no colon and no control character, is not made of periods
/// and spaces alone, and is no device of Windows, such as <c>con</c> or <c>aux.css</c>. So <c>/etc/passwd</c>, <c>\\server\share</c>, <c>C:\logo.svg</c>,
/// <c>../logo.svg</c> and <c>..%2Flogo.svg</c> are refused, and so is <c>images/</c>, which names a folder. The steps that stay inside are taken:
/// <c>images/../logo.svg</c> is <c>logo.svg</c>.
/// </para>
/// <para>
/// An absolute one has a scheme of two characters or more that <see cref="Uri"/> reads. That of a file is <c>file:///</c> and a full path, whose names have the same
/// rule, but for a drive at its start: it names no other machine. What the path of another scheme means is for its server to say.
/// </para>
/// <para>
/// None has a <c>\</c>, a control character or a fragment as it is written, and it stays encoded as it was: join to a folder what <see cref="Names"/> gives, and
/// never the text, whose query may have steps. A link in that folder may still lead out of it.
/// </para>
/// </remarks>
[ValueObject<string>(
    MaxLength = MaxCharacters,
    ImplicitConversionToValue = true,
    ExplicitConversionFromValue = true,
    Description = "The address of a resource: an absolute URL, or a path relative to a place, such as images/logo.svg.")]
public readonly partial struct HtmlResourceAddress : IValueObjectNormalizer<string>, IValueObjectValidator<string>
{
    /// <summary>The most characters an address has.</summary>
    /// <remarks>
    /// No guard (ADR 34): nothing answers for more. It is over the 8,000 octets a server should take (RFC 9110, section 4.1), and the 4,096 a path of Linux has.
    /// </remarks>
    internal const int MaxCharacters = 8192;

    /// <summary>The rule on the colon of a name.</summary>
    internal const string ColonRule = "A name of its path has a colon, which names a drive or another stream of a file.";

    private static readonly SearchValues<char> SuperscriptDigits = SearchValues.Create("\u00B9\u00B2\u00B3");

    private static readonly SearchValues<char> SchemeCharacters = SearchValues.Create("+-.0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

    /// <summary>Gets whether it is absolute; where it is not, it is relative to a place.</summary>
    public bool IsAbsolute => SchemeLengthOf(Value) > 0;

    /// <summary>Gets the names of a relative address, decoded and without its query, to join to a folder: those of the folders, then that of the file. An absolute one has none.</summary>
    /// <remarks>They are read from the address each time they are asked for.</remarks>
    public IReadOnlyList<string> Names => IsAbsolute || Value.Length == 0 ? [] : Array.ConvertAll(Split(Value).Path.Split('/'), Uri.UnescapeDataString);

    /// <summary>Takes the steps of a relative address that stay inside the folder it starts from.</summary>
    /// <param name="value">The address.</param>
    /// <returns>The address; as it was given where it is absolute, rooted, or has a name no address has.</returns>
    public static string NormalizeValue(string value)
    {
        var (path, query) = Split(value);

        if (path is "" or ['/', ..] || path.AsSpan().ContainsAny(':', '\\') || !path.Contains('.', StringComparison.Ordinal))
        {
            return value;
        }

        var names = new List<string>();
        var all = path.Split('/');

        for (var index = 0; index < all.Length; index++)
        {
            var isStep = all[index] is "." or "..";

            if (all[index] == ".." && names is [.., not ".."])
            {
                names.RemoveAt(names.Count - 1);
            }
            else if (all[index] != ".")
            {
                names.Add(all[index]);
                isStep = false;
            }

            if (isStep && index == all.Length - 1)
            {
                // A step at the end names the folder it leads to.
                names.Add(string.Empty);
            }
        }

        return string.Join('/', names) + query;
    }

    /// <summary>Accepts an absolute URL, or an address that stays under the place it is relative to.</summary>
    /// <param name="value">The address.</param>
    /// <returns>Success, or an invalid-format failure that says the rule broken.</returns>
    public static ValidationResult ValidateValue(in string value) => RuleBrokenByAddress(value) is { } rule ? ValidationResult.InvalidFormat(rule) : ValidationResult.Success;

    /// <summary>Gives the length of the scheme an address starts with; 0 where it is relative.</summary>
    /// <param name="address">The address.</param>
    internal static int SchemeLengthOf(string address)
    {
        if (address is not [var first, ..] || !char.IsAsciiLetter(first))
        {
            return 0;
        }

        var length = address.AsSpan().IndexOfAnyExcept(SchemeCharacters);
        return length > 0 && address[length] == ':' ? length : 0;
    }

    /// <summary>Gives the rule a name of a path breaks, in a sentence; null where it breaks none.</summary>
    /// <param name="name">The name, decoded.</param>
    private static string? RuleBrokenByName(ReadOnlySpan<char> name)
    {
        // Windows drops the periods and the spaces a name ends with: ". ." may step up as ".." does.
        if (name.TrimEnd(". ").IsEmpty)
        {
            return "A step of its path is empty, encoded, or made of periods and spaces alone.";
        }

        if (name.ContainsAny('/', '\\'))
        {
            return "A separator of its path is encoded.";
        }

        if (name.Contains(':'))
        {
            return ColonRule;
        }

        if (HasControl(name))
        {
            return "A name of its path has a control character.";
        }

        return IsDevice(name) ? "A name of its path is that of a device of Windows." : null;
    }

    private static string? RuleBrokenByAddress(string value)
    {
        if (HasControl(value) || value.AsSpan().ContainsAny('\\', '#'))
        {
            return "An address has no backslash, no control character and no fragment.";
        }

        var (path, _) = Split(value);

        return SchemeLengthOf(value) switch
        {
            0 when path is ['/', ..] => "It starts from the root, where an address is absolute or relative to a place.",
            0 => RuleBrokenByPath(path),
            1 => "It is a path of Windows, not an address.",
            var length when value.AsSpan(0, length).Equals("file", StringComparison.OrdinalIgnoreCase) => RuleBrokenByFile(path.AsSpan(length + 1)),
            var length => Uri.TryCreate(value, UriKind.Absolute, out var uri) && value.AsSpan(0, length).Equals(uri.Scheme, StringComparison.OrdinalIgnoreCase) ? null : "It is no address.",
        };
    }

    private static string? RuleBrokenByFile(ReadOnlySpan<char> path)
    {
        if (path is not ['/', '/', '/', .. var rest] || rest is ['/', ..])
        {
            return "The address of a file is file:/// and its full path, on this machine.";
        }

        return RuleBrokenByPath((rest is [var drive, ':', '/', ..] && char.IsAsciiLetter(drive) ? rest[3..] : rest).ToString());
    }

    private static string? RuleBrokenByPath(string path)
    {
        if (path is "" or [.., '/'])
        {
            return "It names a folder, not a file.";
        }

        foreach (var range in path.AsSpan().Split('/'))
        {
            var name = path.AsSpan(range);

            if (RuleBrokenByName(name.Contains('%') ? Uri.UnescapeDataString(name) : name) is { } rule)
            {
                return rule;
            }
        }

        return null;
    }

    private static bool HasControl(ReadOnlySpan<char> text)
    {
        foreach (var character in text)
        {
            if (char.IsControl(character))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives whether Windows takes a name for a device, in whatever folder it is and whatever extension it has (Naming Files, Paths, and Namespaces).</summary>
    private static bool IsDevice(ReadOnlySpan<char> name)
    {
        var period = name.IndexOf('.');
        var stem = (period < 0 ? name : name[..period]).TrimEnd(' ');

        return stem.Length switch
        {
            3 => stem.Equals("con", StringComparison.OrdinalIgnoreCase) || stem.Equals("prn", StringComparison.OrdinalIgnoreCase)
                || stem.Equals("aux", StringComparison.OrdinalIgnoreCase) || stem.Equals("nul", StringComparison.OrdinalIgnoreCase),
            4 => (stem.StartsWith("com", StringComparison.OrdinalIgnoreCase) || stem.StartsWith("lpt", StringComparison.OrdinalIgnoreCase))
                && (char.IsAsciiDigit(stem[3]) || SuperscriptDigits.Contains(stem[3])),
            6 => stem.Equals("conin$", StringComparison.OrdinalIgnoreCase),
            7 => stem.Equals("conout$", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }

    private static (string Path, string Query) Split(string value)
    {
        var mark = value.IndexOf('?', StringComparison.Ordinal);
        return mark < 0 ? (value, string.Empty) : (value[..mark], value[mark..]);
    }
}
