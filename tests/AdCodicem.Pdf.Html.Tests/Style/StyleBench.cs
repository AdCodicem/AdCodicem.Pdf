using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.Html.Rendering;
using AdCodicem.Pdf.Html.Style;
using AdCodicem.Pdf.Html.Tests.Css;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>Computes styles from declarations written as in a <c>style</c> attribute, on a page of 800 by 1000 CSS pixels.</summary>
internal sealed class StyleBench
{
    private static readonly CascadeLevel Author = new(CascadeOrigin.Author, 1);

    private readonly RenderFindings _limits = new(100);
    private readonly DeclarationReader _reader;

    internal StyleBench(string registrations = "", PdfRenderOptions? options = null, IFontMeasures? fonts = null, bool isOfPage = false)
    {
        Environment = new StyleEnvironment(new LimitGuard(options ?? PdfRenderOptions.Default, _limits), Findings);
        _reader = new DeclarationReader(Findings, isOfPage: isOfPage);

        using var tree = CssParser.ParseStylesheet(registrations, new CssSource("registrations"), Findings);

        foreach (var index in tree.Roots)
        {
            if (CustomPropertyRegistration.Read(tree, index) is { } registration)
            {
                Environment.Register(registration);
            }
        }

        Resolver = new StyleResolver(Environment, fonts ?? new AssumedFontMeasures(), 800, 1000);
    }

    internal CssFindings Findings { get; } = new();

    internal IReadOnlyList<PdfRenderFinding> Limits => _limits.ToReport().Findings;

    internal StyleEnvironment Environment { get; }

    internal StyleResolver Resolver { get; }

    /// <summary>Gives what a property computes to, in the form CSS writes it, of an element with these declarations and no parent.</summary>
    internal static string Compute(string declarations, string property) => new StyleBench().Resolve(declarations).ValueOf(property);

    /// <summary>Computes the style of an element whose declarations are all of the document's, in one layer.</summary>
    internal ComputedStyle Resolve(string declarations, ComputedStyle? parent = null) => Resolve(parent, (Author, declarations));

    /// <summary>Computes the style of an element from declarations given from the weakest level to the strongest.</summary>
    internal ComputedStyle Resolve(ComputedStyle? parent, params (CascadeLevel Level, string Declarations)[] levels)
    {
        List<CascadedDeclaration> cascaded = [];

        foreach (var (level, text) in levels)
        {
            cascaded.AddRange(Read(text).Select(declaration => new CascadedDeclaration(declaration, level)));
        }

        // Importance turns the order of the levels round.
        var important = cascaded.Where(one => one.Declaration.IsImportant).GroupBy(one => one.Level).Reverse().SelectMany(group => group);

        return Resolver.Resolve([.. cascaded.Where(one => !one.Declaration.IsImportant), .. important], parent);
    }

    internal List<StyleDeclaration> Read(string declarations)
    {
        using var tree = CssParser.ParseDeclarations(declarations, new CssSource("style"), Findings);
        List<StyleDeclaration> read = [];
        _reader.Read(tree, tree.Roots, read);

        return read;
    }
}

/// <summary>Gives every font the measures assumed of one that is not there.</summary>
internal sealed class AssumedFontMeasures : IFontMeasures
{
    public FontRatios RatiosOf(FontGroup font, CssSteps steps) => FontRatios.Assumed;
}

/// <summary>Reads a style by the names of its properties.</summary>
internal static class ComputedStyles
{
    internal static string ValueOf(this ComputedStyle style, string property) => style[((LonghandProperty)PropertyTable.Find(property)!).Id].ToString();
}
