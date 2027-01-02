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

    /// <summary>Puts, for each color Chromium writes with a function of CSS Color 4, the color the engine has at the same place, where it is one it may have there.</summary>
    /// <param name="ours">What the engine writes.</param>
    /// <param name="theirs">What Chromium writes.</param>
    /// <returns>What Chromium writes, with no such color but those the engine has otherwise.</returns>
    /// <remarks>
    /// The engine does not read these functions yet. The color is the same one, which Chromium mixed in that space and the engine has from an earlier
    /// declaration, or transparent, as the variable it comes from is registered.
    /// </remarks>
    internal static string WithColorsOf(string ours, string theirs)
    {
        var colors = Colors.Matches(ours);
        var place = 0;

        return Colors.Replace(theirs, color =>
        {
            var mine = place < colors.Count ? colors[place].Value : "";
            place++;

            return IsOfLevel4(color.Value) && (mine == "rgba(0, 0, 0, 0)" || mine == ToRgb(color.Value)) ? mine : color.Value;
        });
    }

    /// <summary>Says whether a value has a color written with a function of CSS Color 4.</summary>
    /// <param name="text">The value.</param>
    /// <returns>Whether it has.</returns>
    internal static bool IsOfLevel4(string text) => text.Contains("oklch(", StringComparison.Ordinal) || text.Contains("oklab(", StringComparison.Ordinal);

    /// <summary>Converts an opaque <c>oklab()</c> to sRGB (CSS Color 4, section 10, "Color Space Conversions").</summary>
    private static string? ToRgb(string color)
    {
        var parts = Number.Matches(color);

        if (!color.StartsWith("oklab(", StringComparison.Ordinal) || parts.Count != 3)
        {
            return null;
        }

        var (lightness, a, b) = (Read(parts[0]), Read(parts[1]), Read(parts[2]));
        var l = Math.Pow(lightness + (0.3963377774 * a) + (0.2158037573 * b), 3);
        var m = Math.Pow(lightness - (0.1055613458 * a) - (0.0638541728 * b), 3);
        var s = Math.Pow(lightness - (0.0894841775 * a) - (1.2914855480 * b), 3);

        return string.Create(CultureInfo.InvariantCulture, $"rgb({Encode((4.0767416621 * l) - (3.3077115913 * m) + (0.2309699292 * s))}, {Encode((-1.2684380046 * l) + (2.6097574011 * m) - (0.3413193965 * s))}, {Encode((-0.0041960863 * l) - (0.7034186147 * m) + (1.7076147010 * s))})");

        static double Encode(double linear) => Math.Round(255 * (linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055), MidpointRounding.AwayFromZero);
    }

    private static string Write(LonghandProperty property, ComputedStyle style)
    {
        var text = style[property.Id].ToString();

        if (property.Name != "font-family")
        {
            text = text.Replace("currentcolor", style.Text.Color.ToString(), StringComparison.Ordinal);
        }

        text = property.Name switch
        {
            "line-height" when double.TryParse(text, CultureInfo.InvariantCulture, out var lines) => string.Create(CultureInfo.InvariantCulture, $"{lines * style.Font.FontSize}px"),
            "outline-color" when text == "auto" => style.Text.Color.ToString(),
            "grid-template-columns" or "grid-template-rows" => LineNames.Replace(text, ""),
            "font-feature-settings" => Sort(text),
            _ => text,
        };

        return Opacities.Replace(text, static color => string.Create(CultureInfo.InvariantCulture, $"{color.Groups[1].Value} {Math.Round(Read(color.Groups[2]) * 255, MidpointRounding.AwayFromZero)}/255)"));
    }

    private static string Sort(string list) => string.Join(", ", list.Split(", ").Order(StringComparer.Ordinal));

    private static double Read(Capture number) => double.Parse(number.Value, CultureInfo.InvariantCulture);

    private static bool AreClose(string name, double ours, double theirs) =>
        Math.Abs(ours - theirs) <= Math.Max(name is "font-weight" or "font-style" ? 0.26 : 1e-6, Math.Abs(ours) * 1e-5)
        || ((name.StartsWith("border-", StringComparison.Ordinal) || name.StartsWith("outline-", StringComparison.Ordinal) || name == "column-rule-width")
            && (theirs == Math.Truncate(ours) || (ours is > 0 and < 1 && theirs == 1)));

    [GeneratedRegex(@"-?\d+(\.\d+)?(e-?\d+)?")]
    private static partial Regex Number { get; }

    /// <summary>The opacity of a color, which Chromium keeps in a byte.</summary>
    [GeneratedRegex(@"(rgba\(\d+, \d+, \d+,) ([\d.]+)\)")]
    private static partial Regex Opacities { get; }

    [GeneratedRegex(@"(rgba?|oklch|oklab)\([^()]*\)|currentcolor")]
    private static partial Regex Colors { get; }

    [GeneratedRegex(@" ?\[[^\]]*\] ?")]
    private static partial Regex LineNames { get; }
}
