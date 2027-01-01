using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Style;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Compares a computed value of the engine with what Chromium writes of it.</summary>
/// <remarks>
/// Chromium's text is read and computed by the engine, so that both have one form. What is left is how <c>getComputedStyle()</c> writes them: numbers
/// rounded, widths of borders in whole pixels of its screen, the lines of a grid named otherwise, a line height in pixels.
/// </remarks>
internal static partial class ComputedValues
{
    /// <summary>Says whether both are the same value.</summary>
    /// <param name="bench">What computes Chromium's text.</param>
    /// <param name="property">The property.</param>
    /// <param name="ours">The style of the engine.</param>
    /// <param name="parent">The style of the element's parent.</param>
    /// <param name="text">What Chromium writes.</param>
    /// <returns>Whether they are.</returns>
    internal static bool AreSame(StyleBench bench, LonghandProperty property, ComputedStyle ours, ComputedStyle parent, string text)
    {
        var name = property.Name;
        var style = name.EndsWith("-width", StringComparison.Ordinal) && name.StartsWith("border-", StringComparison.Ordinal) ? $"{name[..^5]}style: solid; " : "";
        bench.Findings.All.Clear();
        var theirs = bench.Resolve($"{style}{name}: {text}", parent);

        return bench.Findings.All.Count == 0 && AreClose(name, Write(property, ours), Write(property, theirs));
    }

    /// <summary>Says whether a property has the same value in two styles of the engine, as <c>getComputedStyle()</c> writes them.</summary>
    /// <param name="property">The property.</param>
    /// <param name="one">The one.</param>
    /// <param name="other">The other.</param>
    /// <returns>Whether it has.</returns>
    internal static bool AreSame(LonghandProperty property, ComputedStyle one, ComputedStyle other) => AreClose(property.Name, Write(property, one), Write(property, other));

    private static bool AreClose(string name, string mine, string other) =>
        Number.Replace(mine, "#") == Number.Replace(other, "#")
        && Number.Matches(mine).Zip(Number.Matches(other)).All(pair => AreClose(name, Read(pair.First), Read(pair.Second)));

    private static string Write(LonghandProperty property, ComputedStyle style)
    {
        var text = style[property.Id].ToString();

        if (property.Name != "font-family")
        {
            text = text.Replace("currentcolor", style.Text.Color.ToString(), StringComparison.Ordinal);
        }

        return property.Name switch
        {
            "line-height" when double.TryParse(text, CultureInfo.InvariantCulture, out var lines) => string.Create(CultureInfo.InvariantCulture, $"{lines * style.Font.FontSize}px"),
            "outline-color" when text == "auto" => style.Text.Color.ToString(),
            "grid-template-columns" or "grid-template-rows" => LineNames.Replace(text, ""),
            "font-feature-settings" => Sort(text),
            _ => text,
        };
    }

    private static string Sort(string list) => string.Join(", ", list.Split(", ").Order(StringComparer.Ordinal));

    private static double Read(Match number) => double.Parse(number.Value, CultureInfo.InvariantCulture);

    private static bool AreClose(string name, double ours, double theirs) =>
        Math.Abs(ours - theirs) <= Math.Max(name is "font-weight" or "font-style" ? 0.26 : 0.017, Math.Abs(ours) * 1e-5)
        || ((name.StartsWith("border-", StringComparison.Ordinal) || name.StartsWith("outline-", StringComparison.Ordinal) || name == "column-rule-width")
            && (theirs == Math.Truncate(ours) || (ours is > 0 and < 1 && theirs == 1)));

    [GeneratedRegex(@"-?\d+(\.\d+)?(e-?\d+)?")]
    private static partial Regex Number { get; }

    [GeneratedRegex(@" ?\[[^\]]*\] ?")]
    private static partial Regex LineNames { get; }
}
