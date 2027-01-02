using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// The rules of the cascade: the engine's own, those of the options, and those of the document or of the head of its sections. They are read once, and each
/// section finds its styles in them.
/// </summary>
internal sealed class DocumentRules
{
    private const string UnreadableProperty = "An @property was dropped: its name, its syntax, whether it inherits or its initial value is missing or not valid.";

    private readonly ICssReport _report;
    private readonly StyleRuleTable[] _own;
    private readonly (int Styles, int Descriptors) _read;
    private readonly int _nameCount;
    private readonly int _maxSelectorDepth;

    /// <summary>Reads the rules.</summary>
    /// <param name="names">Receives the names of the selectors, and those of the elements that are matched with them then.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode, and each of its sections.</param>
    /// <param name="sheets">The stylesheets of the options, then the document's; they may be disposed of then.</param>
    /// <param name="maxSelectorDepth">How many lists of selectors, and rules, may be within each other.</param>
    /// <param name="report">Receives what is not supported.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    internal DocumentRules(CssNames names, bool isQuirky, CssRuleSet sheets, int maxSelectorDepth, ICssReport report, CancellationToken cancellationToken)
        : this(
            names,
            isQuirky,
            [
                StyleRuleTable.ReadOwn(OwnStylesheets.UserAgent, names, isQuirky, CascadeLevels.UserAgent),
                .. isQuirky ? (StyleRuleTable[])[StyleRuleTable.ReadOwn(OwnStylesheets.Quirks, names, isQuirky, CascadeLevels.UserAgent)] : [],
                StyleRuleTable.ReadOwn(OwnStylesheets.Hints, names, isQuirky, CascadeLevels.Hints),
            ],
            sheets,
            maxSelectorDepth,
            report,
            known: default,
            nameCount: null,
            cancellationToken)
    {
    }

    private DocumentRules(
        CssNames names,
        bool isQuirky,
        StyleRuleTable[] own,
        CssRuleSet sheets,
        int maxSelectorDepth,
        ICssReport report,
        (int Styles, int Descriptors) known,
        int? nameCount,
        CancellationToken cancellationToken)
    {
        (Names, IsQuirky, _own, _maxSelectorDepth, _report) = (names, isQuirky, own, maxSelectorDepth, report);
        sheets.Layers.Rank();
        Origins = [.. own, StyleRuleTable.Read(sheets, names, isQuirky, maxSelectorDepth, report, known.Styles, cancellationToken)];
        Registrations = Register(sheets, known.Descriptors);
        Pages = PageRuleTable.Read(sheets, isQuirky, report, known.Descriptors, cancellationToken);
        CounterStyles = Style.CounterStyles.Read(sheets, known.Descriptors, report, cancellationToken);
        _read = (sheets.Styles.Count, sheets.Descriptors.Count);
        _nameCount = nameCount ?? names.Count;
    }

    /// <summary>Gets the numbers of the names.</summary>
    internal CssNames Names { get; }

    /// <summary>Gets whether the document is in quirks mode.</summary>
    internal bool IsQuirky { get; }

    /// <summary>Gets the rules from the weakest to the strongest of normal declarations: the engine's, those for attributes, the document's.</summary>
    internal IReadOnlyList<StyleRuleTable> Origins { get; }

    /// <summary>Gets the custom properties registered, of two of a name the later one saying.</summary>
    internal IReadOnlyList<CustomPropertyRegistration> Registrations { get; }

    /// <summary>Gets the rules of pages.</summary>
    internal PageRuleTable Pages { get; }

    /// <summary>Gets the counter styles the stylesheets define, from the weakest, which <see cref="Style.CounterStyles"/> is made of for a document, or for each section.</summary>
    internal IReadOnlyList<CounterStyleRule> CounterStyles { get; }

    /// <summary>Gives whether a rule may have a part of an element say how many pages there are, whatever elements there are.</summary>
    /// <returns>Whether one may: one that reads a variable might.</returns>
    internal bool MayAskForTotal() => Origins.Any(static table => table.Declares(static declaration =>
        declaration is PropertyDeclaration { Property: PropertyId.Content, Value: var value } && value switch
        {
            StyleValue content => content is FunctionValue one ? IsTotal(one) : content is ListValue list && HasTotal(list),
            WideValue => false,
            VariableValue => true,
            null => false,
        }));

    private static bool HasTotal(ListValue list)
    {
        foreach (var item in list.Items)
        {
            if (item is FunctionValue one ? IsTotal(one) : item is ListValue inner && HasTotal(inner))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsTotal(FunctionValue function) => function.Name is Keyword.Counter or Keyword.Counters && GeneratedContent.NameIn(function.Arguments) == GeneratedContent.Pages;

    /// <summary>Gives these rules with those of a section after them, what was reported of these not being so again.</summary>
    /// <param name="sheets">A copy of the stylesheets these were read from, with the section's added.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rules of the section.</returns>
    internal DocumentRules With(CssRuleSet sheets, CancellationToken cancellationToken) => new(Names, IsQuirky, _own, sheets, _maxSelectorDepth, _report, _read, _nameCount, cancellationToken);

    /// <summary>Forgets the names that came after the rules every section has, once the one they are of is let go, with the rules it has of its own.</summary>
    internal void EndPart() => Names.Forget(_nameCount);

    /// <summary>Reads the <c>@property</c> rules in the order the cascade has them (CSS Cascade 5, section 6.4).</summary>
    private List<CustomPropertyRegistration> Register(CssRuleSet sheets, int known)
    {
        List<(CustomPropertyRegistration Registration, int Rank)> read = [];

        for (var index = 0; index < sheets.Descriptors.Count; index++)
        {
            var (sheet, node, layer) = sheets.Descriptors[index];

            if (!sheet.Tokens.ValueIsKeyword(sheet.NameOf(sheet[node]), "property"))
            {
                continue;
            }

            if (CustomPropertyRegistration.Read(sheet, node) is { } registration)
            {
                read.Add((registration, layer.Rank));
            }
            else if (index >= known)
            {
                var (line, column) = sheet.PositionOf(sheet[node]);
                _report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssAtRuleUnsupported, UnreadableProperty, sheet.Source, line, column);
            }
        }

        return [.. read.OrderBy(rule => rule.Rank).Select(rule => rule.Registration)];
    }
}
