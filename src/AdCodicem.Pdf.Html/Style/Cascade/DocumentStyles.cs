using System.Numerics;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Gives the style of the elements of a document (CSS Cascade 5): the engine's own stylesheet, what attributes say, the stylesheets of the options and of the
/// document, and <c>style</c> attributes, each over the one before.
/// </summary>
/// <remarks>The layout asks for an element's style when it comes to it, its parent's being known, and once: nothing of the element is kept here.</remarks>
internal sealed class DocumentStyles
{
    /// <summary>What a rule gathered costs in the units of <see cref="CssSteps"/>, beside what it is compared with to be put in order.</summary>
    private const int Gathered = CssSteps.Step / 4;

    private readonly ElementTree _tree;
    private readonly CssSteps _steps;
    private readonly StyleResolver _resolver;
    private readonly PresentationalHints _hints;
    private readonly StyleAttributes _attributes;
    private readonly Func<int, CssSource> _locate;
    private readonly SharedStyles _shared = new();

    private static readonly DeclarationBlock Started = BlockOf(PropertyId.TextAlign, Keywords.ValueOf(Keyword.Start));
    private static readonly DeclarationBlock Blocked = BlockOf(PropertyId.Display, Keywords.ValueOf(Keyword.Block));
    private static readonly DeclarationBlock Centered = BlockOf(PropertyId.TextAlign, Keywords.ValueOf(Keyword.Center));

    /// <summary>The stylesheets, from the weakest to the strongest of normal declarations: the engine's, that of hints, the document's.</summary>
    private readonly StyleRules[] _origins;

    private readonly int _authors;
    private readonly List<CssMatch>[] _matches;
    private readonly List<MatchedRule>[] _rules;
    private readonly List<int> _numbers = [];
    private readonly List<int> _keys = [];
    private readonly List<CascadedDeclaration> _declarations = [];
    private readonly Comparison<MatchedRule>[] _orders;

    /// <summary>The color of the body once that is known, which its tables have in quirks mode.</summary>
    private DeclarationBlock _bodyColor = DeclarationBlock.Empty;

    /// <summary>Gets ready to style the elements of a document, or of a section of it.</summary>
    /// <param name="tree">The elements, whose names are numbered as those of the rules.</param>
    /// <param name="rules">The rules.</param>
    /// <param name="attributes">What reads the <c>style</c> attributes.</param>
    /// <param name="locate">Gives where the <c>style</c> attribute of an element is.</param>
    /// <param name="source">The document's name, which the addresses in its attributes are relative to.</param>
    /// <param name="environment">What the styles are computed with.</param>
    /// <param name="page">The fonts, and the first page's area.</param>
    internal DocumentStyles(
        ElementTree tree, DocumentRules rules, StyleAttributes attributes, Func<int, CssSource> locate, string source, StyleEnvironment environment, StylePage page)
    {
        _tree = tree;
        _steps = environment.Steps;
        _attributes = attributes;
        _locate = locate;
        _hints = new PresentationalHints(tree, source);

        foreach (var registration in rules.Registrations)
        {
            environment.Register(registration);
        }

        // What the engine's own rules take is not counted.
        _authors = rules.Origins.Count - 1;
        _origins = [.. rules.Origins.Select((table, origin) => origin < _authors
            ? new StyleRules(table, tree, new CssSteps(int.MaxValue, SilentCssReport.Instance))
            : new StyleRules(table, tree, environment.Steps))];
        _matches = Array.ConvertAll(_origins, _ => new List<CssMatch>());
        _rules = Array.ConvertAll(_origins, _ => new List<MatchedRule>());
        _orders = [.. _origins.Select((origin, index) => index == _authors - 1 ? (Comparison<MatchedRule>)CompareHints : (left, right) => Compare(origin, left, right))];
        _resolver = new StyleResolver(environment, page.Fonts, page.Width, page.Height, tree.IsQuirky);
    }

    /// <summary>Computes the style of an element.</summary>
    /// <param name="element">Its index.</param>
    /// <param name="parent">The style of its parent; null for the root.</param>
    /// <returns>Its style, and those of its parts.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal ElementStyle Of(int element, ComputedStyle? parent)
    {
        var parts = 0;

        for (var origin = 0; origin < _origins.Length; origin++)
        {
            var matches = _matches[origin];
            _origins[origin].Match(element, matches);

            // In one order whatever the element, for a style is found again by them.
            Order(matches);

            foreach (ref readonly var match in CollectionsMarshal.AsSpan(matches))
            {
                parts |= 1 << (int)match.PseudoElement;
            }
        }

        var style = StyleOf(CssPseudoElement.None, parent, _hints.Of(element), _attributes.Of(_tree, element, _locate), DefaultOf(element, parent));

        if (element > 0 && _tree[element] is { IsHtml: true, Source.LocalName: "body" })
        {
            _bodyColor = BlockOf(PropertyId.Color, style.Text.Color);
        }

        List<PartStyle> found = [];

        for (var part = CssPseudoElement.Before; part <= CssPseudoElement.FootnoteMarker; part++)
        {
            if ((parts & (1 << (int)part)) == 0)
            {
                continue;
            }

            // The marker of ::before inherits from it, which is found first. What is no list item has none, though the engine's own rule is of every element's.
            var origin = part switch
            {
                CssPseudoElement.BeforeMarker => StyleOfPart(found, CssPseudoElement.Before),
                CssPseudoElement.AfterMarker => StyleOfPart(found, CssPseudoElement.After),
                _ => style,
            };

            if (origin is null || (IsMarker(part) && origin.Box.Display != Keyword.ListItem))
            {
                continue;
            }

            var computed = StyleOf(part, origin, DeclarationBlock.Empty, DeclarationBlock.Empty, byDefault: DeclarationBlock.Empty);

            // ::before and ::after are there where they have a content (CSS Content 3, section 1.2).
            if (part is not (CssPseudoElement.Before or CssPseudoElement.After) || computed.Content.Content is not KeywordValue { Keyword: Keyword.Normal or Keyword.None })
            {
                found.Add(new PartStyle(part, computed));
            }
        }

        if (!_origins[_authors].TryReport())
        {
            var place = _locate(element);
            _steps.Report(place, place.Line, place.Column);
        }

        return new ElementStyle(style, found);
    }

    /// <summary>Computes the style of a block of no element: what is inherited, and <c>display: block</c>.</summary>
    /// <param name="parent">The style of the box it is in.</param>
    /// <returns>Its style.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal ComputedStyle AnonymousIn(ComputedStyle parent)
    {
        // No element has an origin less.
        _numbers.Clear();

        if (_shared.Find(parent, Blocked, DeclarationBlock.Empty, DeclarationBlock.Empty, _numbers) is { } shared)
        {
            return shared;
        }

        _declarations.Clear();
        Add(Blocked.Normal, CascadeLevels.UserAgent);

        return Compute(parent, isMarker: false);
    }

    private static bool IsMarker(CssPseudoElement part) => part is CssPseudoElement.Marker or CssPseudoElement.BeforeMarker or CssPseudoElement.AfterMarker;

    private static ComputedStyle? StyleOfPart(List<PartStyle> parts, CssPseudoElement part)
    {
        foreach (var found in parts)
        {
            if (found.Part == part)
            {
                return found.Style;
            }
        }

        return null;
    }

    /// <summary>Gives what an element has where nothing else says, which no selector can tell.</summary>
    private DeclarationBlock DefaultOf(int element, ComputedStyle? parent) => _tree[element] is { IsHtml: true, Source.LocalName: var name }
        ? name switch
        {
            // The header of a table is centered where its text goes where nothing says (HTML, section 15.3.8).
            "th" when parent?.Text.TextAlign == Keyword.Start => Centered,

            // In quirks mode, a table has the color of the body, and not that of what it is in (Quirks Mode, section 3.12).
            "table" when _tree.IsQuirky => _bodyColor,

            // What aligns the blocks in an element aligns a table, and not what the table holds: the text of a mail centered as a whole starts where it does.
            "table" when parent?.Text.TextAlign is Keyword.WebkitLeft or Keyword.WebkitRight or Keyword.WebkitCenter => Started,
            _ => DeclarationBlock.Empty,
        }
        : DeclarationBlock.Empty;

    private static DeclarationBlock BlockOf(PropertyId property, StyleValue value) =>
        DeclarationBlock.Of([new PropertyDeclaration(property, value, IsImportant: false)]);

    /// <summary>Puts matches in the order of their rules, by numbers alone: a stylesheet may have half a million that match.</summary>
    private void Order(List<CssMatch> matches)
    {
        var found = CollectionsMarshal.AsSpan(matches);
        var isOrdered = true;
        _keys.Clear();

        foreach (ref readonly var match in found)
        {
            isOrdered &= _keys.Count == 0 || _keys[^1] <= match.Rule;
            _keys.Add(match.Rule);
        }

        if (!isOrdered)
        {
            CollectionsMarshal.AsSpan(_keys).Sort(found);
        }
    }

    private static int CompareHints(MatchedRule left, MatchedRule right) => left.Rule.CompareTo(right.Rule);

    private static int Compare(StyleRules rules, MatchedRule left, MatchedRule right)
    {
        var order = rules[left.Rule].Level.Layer.CompareTo(rules[right.Rule].Level.Layer);
        order = order == 0 ? left.Specificity.CompareTo(right.Specificity) : order;

        return order == 0 ? left.Rule.CompareTo(right.Rule) : order;
    }

    /// <summary>Gives the style of the element just matched, or of a part of it.</summary>
    /// <param name="part">Which.</param>
    /// <param name="parent">What it inherits from.</param>
    /// <param name="hints">What its attributes say.</param>
    /// <param name="attribute">What its <c>style</c> attribute declares.</param>
    /// <param name="byDefault">What it has where nothing else says, as the standard says of an element of its name in its parent.</param>
    private ComputedStyle StyleOf(CssPseudoElement part, ComputedStyle? parent, DeclarationBlock hints, DeclarationBlock attribute, DeclarationBlock byDefault)
    {
        _numbers.Clear();

        for (var origin = 0; origin < _origins.Length; origin++)
        {
            foreach (ref readonly var match in CollectionsMarshal.AsSpan(_matches[origin]))
            {
                if (match.PseudoElement == part)
                {
                    _numbers.Add(match.Rule);
                    _numbers.Add((int)(match.Specificity.Value >> 32));
                    _numbers.Add((int)match.Specificity.Value);
                }
            }

            // What separates two origins is no group's number.
            _numbers.Add(-1);
        }

        if (IsMarker(part))
        {
            // The same rule may be of another part, which has all it says.
            _numbers.Add(-1);
        }

        if (_shared.Find(parent, byDefault, hints, attribute, _numbers) is { } shared)
        {
            return shared;
        }

        for (var origin = 0; origin < _origins.Length; origin++)
        {
            Gather(origin, part);
        }

        _declarations.Clear();

        Add(byDefault.Normal, CascadeLevels.UserAgent);

        // Importance turns the order of the origins and of the layers round, and not that of rules, nor the place of the style attribute above them.
        for (var origin = 0; origin < _authors - 1; origin++)
        {
            Add(origin, 0, _rules[origin].Count, isImportant: false);
        }

        Add(hints.Normal, CascadeLevels.Hints);
        Add(_authors - 1, 0, _rules[_authors - 1].Count, isImportant: false);
        Add(_authors, 0, _rules[_authors].Count, isImportant: false);
        Add(attribute.Normal, CascadeLevels.Attribute);
        AddImportantAuthors();
        Add(attribute.Important, CascadeLevels.Attribute);

        for (var origin = 0; origin < _authors - 1; origin++)
        {
            Add(origin, 0, _rules[origin].Count, isImportant: true);
        }

        return Compute(parent, IsMarker(part));
    }

    /// <summary>Computes the style of the declarations gathered, which was looked for and is kept.</summary>
    private ComputedStyle Compute(ComputedStyle? parent, bool isMarker)
    {
        var style = _resolver.Resolve(CollectionsMarshal.AsSpan(_declarations), parent, isMarker);
        _shared.Add(style);

        return style;
    }

    /// <summary>Gathers the rules of an origin that match a part, each with its most specific selector that does, from the weakest to the strongest.</summary>
    private void Gather(int origin, CssPseudoElement part)
    {
        var rules = _rules[origin];
        rules.Clear();

        foreach (ref readonly var match in CollectionsMarshal.AsSpan(_matches[origin]))
        {
            if (match.PseudoElement == part)
            {
                _origins[origin].AddTo(match, rules);
            }
        }

        var gathered = CollectionsMarshal.AsSpan(rules);
        var order = _orders[origin];
        var isOrdered = true;

        // Most often they are, the stylesheets being written from what is general to what is not.
        for (var index = 1; index < gathered.Length && isOrdered; index++)
        {
            isOrdered = order(gathered[index - 1], gathered[index]) <= 0;
        }

        if (origin == _authors)
        {
            // Each is compared with as many as the number of them has bits.
            var compared = isOrdered ? 1 : BitOperations.Log2((uint)gathered.Length) + 1;
            _steps.TrySpendOwn((long)gathered.Length * (Gathered + (compared * CssSteps.Trial)));
        }

        if (!isOrdered)
        {
            gathered.Sort(order);
        }
    }

    /// <summary>Adds the important declarations of the document's rules, those of the first layer last.</summary>
    private void AddImportantAuthors()
    {
        var rules = _rules[_authors];
        var end = rules.Count;

        while (end > 0)
        {
            var start = end - 1;
            var layer = _origins[_authors][rules[start].Rule].Level.Layer;

            while (start > 0 && _origins[_authors][rules[start - 1].Rule].Level.Layer == layer)
            {
                start--;
            }

            Add(_authors, start, end, isImportant: true);
            end = start;
        }
    }

    private void Add(int origin, int start, int end, bool isImportant)
    {
        for (var index = start; index < end; index++)
        {
            var (block, level, _) = _origins[origin][_rules[origin][index].Rule];
            Add(isImportant ? block.Important : block.Normal, level);
        }
    }

    private void Add(StyleDeclaration[] declarations, CascadeLevel level)
    {
        foreach (var declaration in declarations)
        {
            _declarations.Add(new CascadedDeclaration(declaration, level));
        }
    }
}
