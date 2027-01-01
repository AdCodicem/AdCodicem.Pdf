using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Works out the custom properties an element declares (CSS Custom Properties 1, section 3): each after those it needs, and none of those that
/// need each other. It keeps its own stack, for a chain of variables may be as long as a stylesheet.
/// </summary>
/// <remarks>
/// What is registered as a length may be in a unit of the element's font, and the font be given by another variable: those wait, in steps, for what
/// they need of the font to be known (<see cref="FontStep"/>), and have no value for what the font itself asks of them.
/// </remarks>
internal sealed class CustomPropertyScope : ICustomProperties
{
    private const string Cycle = "A custom property has no value, or its initial or inherited one where it is registered: it depends on itself.";
    private const string TooLong = "A custom property has no value: its variables make it longer than the limit.";

    /// <summary>How many properties looked for count as one that is kept.</summary>
    private const int LookupsForToken = 16;

    /// <summary>What a map may hold, at the most, to be made before what it holds is known to be had: a name that several levels have is counted for each.</summary>
    private const int ShortMap = 8 * StyleEnvironment.ShortWeight;

    /// <summary>What looking for a property in one map costs, in the units of <see cref="CssSteps"/>.</summary>
    private const int LookedFor = 2 * CssSteps.Trial;

    private const string Invalid = "A custom property has its initial or inherited value: its registered syntax does not take the one declared.";
    private const string TooMany = "Custom properties have no value: a document has more of them, element after element, than the limit.";

    private readonly Dictionary<CustomPropertyName, Node> _nodes = [];
    private readonly List<Node> _order = [];
    private readonly Stack<Node> _path = [];
    private readonly Stack<Node> _component = [];
    private readonly Stack<TokenTemplate> _asking = [];
    private readonly StyleEnvironment _environment;
    private readonly ValueReader _reader = new();
    private CustomPropertyMap _parent = CustomPropertyMap.Empty;
    private FontStep _step;
    private int _index;

    /// <summary>Makes the scope, used for one element after the other.</summary>
    /// <param name="environment">What is the same for every element.</param>
    internal CustomPropertyScope(StyleEnvironment environment) => _environment = environment;

    /// <summary>Gets whether some wait for the font.</summary>
    internal bool IsWaiting { get; private set; }

    /// <summary>Gets whether a value depends on the font or on the page, so that the same declarations give another elsewhere.</summary>
    internal bool DependsOnElement { get; private set; }

    /// <inheritdoc/>
    public CustomPropertyValue? Find(CustomPropertyName name) => _nodes.TryGetValue(name, out var node) ? node.Value : _parent.Find(name);

    /// <summary>Gives whether the value of a property is known, or known to be none.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>Whether it is.</returns>
    internal bool IsKnown(CustomPropertyName name) => !_nodes.TryGetValue(name, out var node) || node.State == NodeState.Known;

    /// <summary>Starts with an element.</summary>
    /// <param name="parent">The custom properties of its parent.</param>
    internal void Start(CustomPropertyMap parent)
    {
        _nodes.Empty();
        _order.Clear();
        _parent = parent;
        _index = 0;
        IsWaiting = false;
        DependsOnElement = false;
    }

    /// <summary>Adds a declaration that won.</summary>
    /// <param name="declaration">The declaration.</param>
    /// <param name="wide">What it says where it is one of the keywords every property takes, those that go back in the cascade aside; null for its text.</param>
    internal void Add(CustomDeclaration declaration, WideKeyword? wide)
    {
        var registration = _environment.FindRegistration(declaration.Name);
        var node = new Node(declaration, registration);

        if (wide is { } keyword)
        {
            node.Value = ValueOf(keyword, node);
            node.State = NodeState.Known;
        }

        _nodes.Add(declaration.Name, node);
        _order.Add(node);
    }

    /// <summary>Works out what can be.</summary>
    /// <param name="step">What is known of the element's font.</param>
    /// <param name="lengths">The font, as far as it is known, and the page.</param>
    internal void Evaluate(FontStep step, LengthContext lengths)
    {
        _step = step;
        IsWaiting = false;

        foreach (var node in _order)
        {
            if (node.State == NodeState.Waiting && node.Needs <= step)
            {
                node.State = NodeState.New;
                node.Part = 0;
                node.Needs = FontStep.Nothing;
            }
        }

        foreach (var node in _order)
        {
            if (node.State == NodeState.New)
            {
                Visit(node, lengths);
            }

            IsWaiting |= node.State == NodeState.Waiting;
        }
    }

    /// <summary>
    /// Finds whether what the font is given by waits for that font, and so has no value (CSS Properties and Values 1, section 2.4): then each custom
    /// property between the two has none either.
    /// </summary>
    /// <param name="template">What gives a part of the font, before that part is known.</param>
    /// <returns>Whether it is so.</returns>
    internal bool DropCycle(TokenTemplate template)
    {
        var isCycle = false;
        _asking.Push(template);

        while (_asking.TryPop(out var asking))
        {
            var part = 0;
            _environment.SpendVisit(asking);

            // What the document has no more to spend on has no value, whatever it waits for.
            while (_environment.CanSpend(asking.PartCount) && asking.NextUnknown(this, ref part) is { } name)
            {
                var node = _nodes[name];
                isCycle = true;
                part++;
                Drop(node);
                _asking.Push(node.Template!);
            }
        }

        return isCycle;
    }

    /// <summary>Gives the custom properties of the element, those that wait having no value.</summary>
    /// <returns>The map.</returns>
    internal CustomPropertyMap ToMap()
    {
        Dictionary<CustomPropertyName, CustomPropertyValue?> own = [];

        foreach (var node in _order)
        {
            // A rule for every element says the same to all those within each other: each keeps what it changes alone.
            if (node.Value != _parent.Find(node.Declaration.Name))
            {
                own.Add(node.Declaration.Name, node.Value);
            }
        }

        var notInherited = _environment.NotInherited;
        var place = _order is [.., var last] ? last.Declaration.Place : (CssPlace?)null;

        // Each is looked for in the maps one after the other.
        _environment.Steps.TrySpendOwn(((long)_order.Count + notInherited.Length) * (1 + _parent.Levels) * LookedFor);

        // To look for one that is registered is less than to keep a token.
        var lookups = notInherited.Length / LookupsForToken;

        if (!_environment.CanSpend(lookups))
        {
            return Refuse(lookups, place);
        }

        foreach (var registration in notInherited)
        {
            if (!_nodes.ContainsKey(registration.Name) && _parent.Find(registration.Name) != registration.Initial)
            {
                own.Add(registration.Name, registration.Initial);
            }
        }

        var most = lookups + _parent.CountWith(own.Count);

        if (most > ShortMap && !_environment.CanSpend(most))
        {
            return Refuse(most, place);
        }

        var map = _parent.With(own);

        return _environment.TrySpend(lookups + (own.Count == 0 ? 0 : map.Count), TooMany, place) ? map : _parent;
    }

    /// <summary>Says that the document has no more to spend on the properties of the element, which then has its parent's.</summary>
    private CustomPropertyMap Refuse(int weight, CssPlace? place)
    {
        _environment.TrySpend(weight, TooMany, place);

        return _parent;
    }

    /// <summary>
    /// Finds the properties that need each other, as strongly connected components (Tarjan's algorithm), and works out each other once those it needs
    /// are.
    /// </summary>
    private void Visit(Node root, LengthContext lengths)
    {
        Open(root);

        while (_path.TryPeek(out var node))
        {
            if (node.Template!.NextUnknown(this, ref node.Part) is { } name)
            {
                var needed = _nodes[name];

                if (needed.State == NodeState.New)
                {
                    Open(needed);
                    continue;
                }

                if (needed.State == NodeState.Open)
                {
                    node.Lowest = Math.Min(node.Lowest, needed.Index);
                    node.IsCyclic |= needed == node;
                }
                else
                {
                    node.Needs = (FontStep)Math.Max((int)node.Needs, (int)needed.Needs);
                }

                // It has no value for this one: what its fallback needs is looked at too.
                node.Part++;
                continue;
            }

            _path.Pop();

            if (_path.TryPeek(out var outer))
            {
                outer.Lowest = Math.Min(outer.Lowest, node.Lowest);
            }

            if (node.Lowest == node.Index)
            {
                CloseComponent(node, lengths);
            }
        }
    }

    private void Open(Node node)
    {
        node.State = NodeState.Open;
        _environment.SpendVisit(node.Template!);
        node.Index = node.Lowest = _index++;

        // What the document has no more to spend on will have no value: what it needs is not looked for.
        node.Part = _environment.CanSpend(node.Template!.PartCount) ? 0 : node.Template.PartCount;
        _path.Push(node);
        _component.Push(node);
    }

    private void CloseComponent(Node first, LengthContext lengths)
    {
        if (_component.Peek() == first && !first.IsCyclic)
        {
            _component.Pop();
            Settle(first, lengths);
            return;
        }

        Node member;

        do
        {
            member = _component.Pop();
            Drop(member);
        }
        while (member != first);
    }

    private void Drop(Node node)
    {
        node.State = NodeState.Known;
        node.Value = node.Registration is { Syntax: not null } ? ValueOf(WideKeyword.Unset, node) : null;
        _environment.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssCustomPropertyCycle, Cycle, node.Declaration.Place);
    }

    private void Settle(Node node, LengthContext lengths)
    {
        if (node.Needs > _step)
        {
            node.State = NodeState.Waiting;
            return;
        }

        node.State = NodeState.Known;
        node.Value = _environment.Expand(node.Template!, this, TooLong, node.Declaration.Place);

        var syntax = node.Registration?.Syntax;

        if (node.Value is not { } value)
        {
            if (syntax is not null)
            {
                Refuse(node);
            }

            return;
        }

        // What a variable alone stands for was looked at where it is declared.
        if (syntax is null && (!node.Template!.HasReference || node.Template.IsReference))
        {
            return;
        }

        if (syntax is not null && !_environment.TrySpend(value.Weight, StyleEnvironment.TooManyValues, node.Declaration.Place))
        {
            node.Value = ValueOf(WideKeyword.Unset, node);
            return;
        }

        var source = value.Base ?? node.Declaration.Place.Source.Name;

        // Read by its syntax, computed, and written again for what it is used in.
        _environment.Steps.TrySpendOwn((long)(StyleEnvironment.ReadTokens + value.Weight) * StyleEnvironment.ReadSteps * CssSteps.Step);

        using var tokens = CssTokenList.Read(value.Text);
        _reader.Start(new CssComponentValues(tokens, 0, tokens.Count), source);

        if (WideValue.Of(_reader.Keyword) is { } wide)
        {
            node.Value = ValueOf(wide.Keyword, node);
            return;
        }

        if (syntax is null)
        {
            return;
        }

        if (_reader.ReadWhole(syntax) is not { } read)
        {
            Refuse(node);
            return;
        }

        if (!read.IsComputed)
        {
            DependsOnElement = true;
            node.Needs = FontSteps.Of(read, isRoot: lengths.Root is null);

            if (node.Needs > _step)
            {
                node.State = NodeState.Waiting;
                node.Value = null;
                return;
            }

            read = read.Compute(lengths);
        }

        node.Value = CustomPropertySyntax.ToText(read, value.Weight, source);
    }

    private void Refuse(Node node)
    {
        node.Value = ValueOf(WideKeyword.Unset, node);
        _environment.Report(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssInvalidAtComputedValueTime, Invalid, node.Declaration.Place);
    }

    /// <summary>Gives what a keyword every property takes is, for a property. Those that go back in the cascade have nothing to go back to.</summary>
    private CustomPropertyValue? ValueOf(WideKeyword keyword, Node node) =>
        keyword == WideKeyword.Inherit || (keyword != WideKeyword.Initial && node.Registration is not { IsInherited: false })
            ? _parent.Find(node.Declaration.Name)
            : node.Registration?.Initial;

    /// <summary>How far a property is.</summary>
    private enum NodeState
    {
        /// <summary>Not looked at.</summary>
        New,

        /// <summary>What it needs is looked at.</summary>
        Open,

        /// <summary>Waiting for the font.</summary>
        Waiting,

        /// <summary>Worked out.</summary>
        Known,
    }

    /// <summary>A custom property the element declares.</summary>
    private sealed class Node(CustomDeclaration declaration, CustomPropertyRegistration? registration)
    {
        internal readonly CustomDeclaration Declaration = declaration;
        internal readonly CustomPropertyRegistration? Registration = registration;
        internal readonly TokenTemplate? Template = declaration.Value is TokenTemplate template ? template : null;
        internal CustomPropertyValue? Value;
        internal NodeState State;
        internal FontStep Needs;
        internal int Part;
        internal int Index;
        internal int Lowest;
        internal bool IsCyclic;
    }
}
