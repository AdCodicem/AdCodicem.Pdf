using System.Buffers;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The characters a part of a value is made of.</summary>
/// <param name="Name">What they are, as a message says it.</param>
/// <param name="Characters">The characters.</param>
internal sealed record Gs1CharacterSet(string Name, SearchValues<char> Characters)
{
    /// <summary>The characters of the set 82 in the order of their values, which its check characters weigh.</summary>
    public const string Characters82 = "!\"%&'()*+,-./0123456789:;<=>?ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz";

    /// <summary>The characters of the set 64 in the order of their values, those of base64url (RFC 4648, section 5).</summary>
    public const string Characters64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

    public static Gs1CharacterSet Digits { get; } = new("digits", SearchValues.Create("0123456789"));

    public static Gs1CharacterSet Set82 { get; } = new("the 82 characters GS1 allows, letters, digits and some punctuation", SearchValues.Create(Characters82));

    public static Gs1CharacterSet Set39 { get; } = new("capitals, digits, and the signs #, - and /", SearchValues.Create("#-/0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ"));

    public static Gs1CharacterSet Set64 { get; } = new("the characters of base64url", SearchValues.Create(Characters64 + "="));
}
