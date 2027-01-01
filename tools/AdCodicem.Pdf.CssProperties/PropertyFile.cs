using System.Text.Json;
using System.Text.Json.Serialization;

namespace AdCodicem.Pdf.CssProperties;

/// <summary>What <c>properties.json</c> holds: the one place a CSS property is described.</summary>
/// <param name="Types">The grammar of each type the properties' own name, in the value definition syntax of CSS Values 4 (section 2).</param>
/// <param name="Longhands">The properties an element has a computed value of.</param>
/// <param name="Logical">The properties that stand for a longhand by the direction of the text.</param>
/// <param name="Shorthands">The properties that set several.</param>
/// <param name="Parsed">The properties that are accepted and do nothing in print.</param>
/// <param name="Aliases">The other names of properties.</param>
/// <param name="Unsupported">The properties outside the declared level: those of the W3C's index, those of the specifications that it does not have, and those of WebKit templates still have.</param>
/// <param name="Prefix">What the names of our own properties and functions start with (ADR 77).</param>
/// <param name="AtRules">The at-rules; what each is tried with is a stylesheet.</param>
/// <param name="Selectors">The selectors; what each is tried with is a selector, or a stylesheet where it has a block.</param>
/// <param name="PageSelectors">The selectors of <c>@page</c>.</param>
/// <param name="Functions">The functions; what each is tried with is a declaration, or a stylesheet where it starts with an at-rule.</param>
/// <param name="Units">The units, tried as the functions are.</param>
/// <param name="LeftOut">The names of the indexes that are in none of these, each with the reason.</param>
internal sealed record PropertyFile(
    Dictionary<string, string> Types,
    List<Longhand> Longhands,
    List<Logical> Logical,
    List<Shorthand> Shorthands,
    List<Parsed> Parsed,
    List<Alias> Aliases,
    List<string> Unsupported,
    string Prefix,
    List<Feature> AtRules,
    List<Feature> Selectors,
    List<Feature> PageSelectors,
    List<Feature> Functions,
    List<Feature> Units,
    LeftOut LeftOut)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    /// <summary>Reads the file.</summary>
    /// <param name="path">Its path.</param>
    /// <returns>What it holds.</returns>
    public static PropertyFile Read(string path) => Read<PropertyFile>(path);

    /// <summary>Reads a file of this tool.</summary>
    /// <param name="path">Its path.</param>
    /// <returns>What it holds.</returns>
    internal static T Read<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options) ?? throw new InvalidOperationException($"{path} holds nothing.");
}

/// <summary>A property an element has a computed value of.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Grammar">What it takes, as far as the declared level goes.</param>
/// <param name="Initial">Its initial value.</param>
/// <param name="Inherited">Whether an element takes its parent's value where nothing says otherwise.</param>
/// <param name="Group">The group of the computed style it is in, whose properties are all inherited, or none.</param>
/// <param name="Type">What its computed value is read as: <c>keyword</c>, <c>length</c>, <c>number</c>, <c>integer</c>, <c>color</c> or <c>value</c>.</param>
/// <param name="Status"><c>supported</c>, <c>partial</c> or <c>parsed</c>.</param>
/// <param name="Milestone">The part of M12 that brings its effect.</param>
/// <param name="AppliesTo">What it applies to, as its specification says.</param>
/// <param name="Spec">Where it is defined; null for one of ours, or of a browser's.</param>
/// <param name="Note">What of it is left out, where it is partial.</param>
/// <param name="Applied">What a render does with it, in the words of the page, <c>Yes</c> where that is all of it; null where it does nothing with it yet.</param>
/// <param name="Refused">Values it does not take, where it is partial: a test has the engine refuse each.</param>
internal sealed record Longhand(
    string Name, string Grammar, string Initial, bool Inherited, string Group, string Type, string Status, string Milestone, string AppliesTo, string? Spec, string? Note = null,
    string? Applied = null, List<string>? Refused = null);

/// <summary>A property that stands for a longhand by the direction of the text.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Ltr">The longhand where the text goes from left to right.</param>
/// <param name="Rtl">The longhand where the text goes from right to left.</param>
/// <param name="Spec">Where it is defined.</param>
internal sealed record Logical(string Name, string Ltr, string Rtl, string? Spec);

/// <summary>A property that sets several.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Grammar">What it takes, for a reader: its expansion is what reads it.</param>
/// <param name="Expansion">How its value is shared out.</param>
/// <param name="Longhands">What it sets, in the order its value names them.</param>
/// <param name="Spec">Where it is defined.</param>
/// <param name="Resets">What it sets to the initial value besides.</param>
/// <param name="Note">What it leaves out besides what its longhands do.</param>
/// <param name="Refused">Values it does not take, where it has a note: a test has the engine refuse each.</param>
/// <param name="Status"><c>supported</c> where it reads all it may take and its longhands do not; otherwise null, and it is as they are.</param>
internal sealed record Shorthand(string Name, string Grammar, string Expansion, List<string> Longhands, string? Spec, List<string>? Resets = null, string? Note = null,
    List<string>? Refused = null, string? Status = null);

/// <summary>A property that is accepted and does nothing in print.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Grammar">What it takes.</param>
/// <param name="Spec">Where it is defined.</param>
internal sealed record Parsed(string Name, string Grammar, string? Spec);

/// <summary>Another name of a property.</summary>
/// <param name="Name">The name.</param>
/// <param name="Of">The property.</param>
/// <param name="Spec">Where it is defined.</param>
internal sealed record Alias(string Name, string Of, string? Spec);

/// <summary>What CSS has besides properties: an at-rule, a selector, a function or a unit.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Status"><c>supported</c>, <c>partial</c>, <c>parsed</c> or <c>unsupported</c>.</param>
/// <param name="Sample">A use of it, which a test reads to hold the status to what the engine does.</param>
/// <param name="Spec">Where it is defined.</param>
/// <param name="Note">What a reader should know of it.</param>
/// <param name="Applied">As <see cref="Longhand.Applied"/>, for an at-rule or a selector: a function or a unit has the effect of the property it is in.</param>
/// <param name="Refused">Declarations that have a form of it it does not take, where it is partial: a test has the engine refuse each.</param>
internal sealed record Feature(string Name, string Status, string Sample, string Spec, string? Note = null, string? Applied = null, List<string>? Refused = null);

/// <summary>The names of the indexes that the file has nowhere else, each with the reason.</summary>
/// <param name="Properties">Of the index of properties.</param>
/// <param name="AtRules">Of the at-rules.</param>
/// <param name="Selectors">Of the selectors.</param>
/// <param name="Functions">Of the functions.</param>
internal sealed record LeftOut(
    Dictionary<string, string> Properties, Dictionary<string, string> AtRules, Dictionary<string, string> Selectors, Dictionary<string, string> Functions);
