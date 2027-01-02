namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// The selectors of a render, in a few arrays: a selector is a run of compounds, a compound a run of simple selectors, and a list a run of
/// indexes of selectors. <see cref="CssSelectorParser"/> fills it.
/// </summary>
internal sealed class CssSelectors
{
    private readonly ChunkedList<CssSimpleSelector> _simples = ChunkedList<CssSimpleSelector>.Owned();
    private readonly ChunkedList<CssCompoundSelector> _compounds = ChunkedList<CssCompoundSelector>.Owned();
    private readonly ChunkedList<CssSelector> _selectors = ChunkedList<CssSelector>.Owned();
    private readonly ChunkedList<int> _lists = ChunkedList<int>.Owned();
    private readonly List<string> _values = [];
    private readonly List<CssSource> _sources = [];

    /// <summary>Makes an empty set.</summary>
    /// <param name="names">The numbers of the names, the document's as well.</param>
    internal CssSelectors(CssNames names) => Names = names;

    /// <summary>Gets the numbers of the names.</summary>
    internal CssNames Names { get; }

    /// <summary>Gets how many selectors and places are remembered for elements (<see cref="CssSelector.Memory"/>).</summary>
    internal int MemoryCount { get; private set; }

    /// <summary>Gets how many lists are within each other, where they are the most.</summary>
    internal int Depth { get; private set; }

    /// <summary>Keeps how many lists are within each other in some of the selectors.</summary>
    /// <param name="depth">How many.</param>
    internal void Deepen(int depth) => Depth = Math.Max(Depth, depth);

    /// <summary>Gets a selector.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The selector.</returns>
    internal ref readonly CssSelector this[int index] => ref _selectors[index];

    /// <summary>Gives the compounds of a selector.</summary>
    /// <param name="selector">The selector.</param>
    /// <returns>Its compounds, from left to right.</returns>
    internal ReadOnlySpan<CssCompoundSelector> CompoundsOf(in CssSelector selector) =>
        _compounds.Slice(selector.Start, selector.Count);

    /// <summary>Gives the simple selectors of a compound.</summary>
    /// <param name="compound">The compound.</param>
    /// <returns>Its simple selectors, those that have selectors last.</returns>
    internal ReadOnlySpan<CssSimpleSelector> SimplesOf(in CssCompoundSelector compound) =>
        _simples.Slice(compound.Start, compound.Count);

    /// <summary>Gives the simple selector a selector is found by.</summary>
    /// <param name="selector">The selector.</param>
    /// <returns>The simple selector with a name that fewest elements have, of those an element must match; one without a name where there is none.</returns>
    internal CssSimpleSelector KeyOf(in CssSelector selector) => selector.Key < 0 ? CssSimpleSelector.Never : _simples[selector.Key];

    /// <summary>Gives where the text of a selector starts.</summary>
    /// <param name="selector">The selector.</param>
    /// <returns>What it was taken from, its line and its column.</returns>
    internal (CssSource Source, int Line, int Column) PositionOf(in CssSelector selector) => (_sources[selector.Source], selector.Line, selector.Column);

    /// <summary>Gives the list of a simple selector.</summary>
    /// <param name="simple">The simple selector.</param>
    /// <returns>The indexes of its selectors, or of its languages (<see cref="ValueOf"/>).</returns>
    internal ReadOnlySpan<int> ListOf(in CssSimpleSelector simple) =>
        _lists.Slice(simple.ListStart, simple.ListCount);

    /// <summary>Gives a list.</summary>
    /// <param name="list">Where it starts, and how much it has.</param>
    /// <returns>The indexes of its selectors.</returns>
    internal ReadOnlySpan<int> ListAt((int Start, int Count) list) =>
        _lists.Slice(list.Start, list.Count);

    /// <summary>Gives a value: an attribute's, or a language.</summary>
    /// <param name="index">Its index.</param>
    /// <returns>The value.</returns>
    internal string ValueOf(int index) => _values[index];

    /// <summary>Gives the index of a new memory.</summary>
    /// <returns>The index.</returns>
    internal int AddMemory() => MemoryCount++;

    /// <summary>Adds a value.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its index.</returns>
    internal int AddValue(string value)
    {
        _values.Add(value);

        return _values.Count - 1;
    }

    /// <summary>Gives the number of a source: that of the last selector's most often.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The number.</returns>
    internal int NumberOf(CssSource source)
    {
        if (_sources.Count == 0 || !ReferenceEquals(_sources[^1], source))
        {
            _sources.Add(source);
        }

        return _sources.Count - 1;
    }

    /// <summary>Adds simple selectors.</summary>
    /// <param name="simples">Those of one compound.</param>
    /// <returns>The index of the first.</returns>
    internal int Add(ReadOnlySpan<CssSimpleSelector> simples) => _simples.Add(simples);

    /// <summary>Adds a list.</summary>
    /// <param name="items">What it has.</param>
    /// <returns>Where it starts, and how much it has.</returns>
    internal (int Start, int Count) AddList(ReadOnlySpan<int> items) => (_lists.Add(items), items.Length);

    /// <summary>Adds compounds.</summary>
    /// <param name="compounds">The compounds of one selector.</param>
    /// <returns>The index of the first.</returns>
    internal int Add(ReadOnlySpan<CssCompoundSelector> compounds) => _compounds.Add(compounds);

    /// <summary>Adds a selector.</summary>
    /// <param name="selector">The selector.</param>
    /// <returns>Its index.</returns>
    internal int Add(in CssSelector selector) => _selectors.Add(selector);
}
