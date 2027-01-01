namespace AdCodicem.Pdf.CssProperties;

/// <summary>What <c>index.json</c> holds: the names CSS has, for one that <c>properties.json</c> does not have to be a choice and no oversight.</summary>
/// <param name="Properties">Those of the W3C's index of properties.</param>
/// <param name="AtRules">Those of the CSS Working Group's index of at-rules.</param>
/// <param name="Selectors">Those of its index of selectors, what each takes left out.</param>
/// <param name="Functions">Those of its index of functions.</param>
/// <param name="Units">The units of CSS Values 4, CSS Grid 2 and CSS Conditional Rules 5.</param>
internal sealed record FeatureIndex(List<string> Properties, List<string> AtRules, List<string> Selectors, List<string> Functions, List<string> Units)
{
    /// <summary>Reads the file.</summary>
    /// <param name="repository">The folder of the repository.</param>
    /// <returns>What it holds.</returns>
    public static FeatureIndex Read(string repository) => PropertyFile.Read<FeatureIndex>(Path.Combine(repository, "tools", "AdCodicem.Pdf.CssProperties", "index.json"));
}
