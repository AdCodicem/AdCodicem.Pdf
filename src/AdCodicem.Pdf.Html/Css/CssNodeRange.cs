namespace AdCodicem.Pdf.Html.Css;

/// <summary>The items side by side in a stylesheet or a block, read as their indexes in the tree, in the order they are written.</summary>
/// <param name="tree">The tree.</param>
/// <param name="first">The index of the first.</param>
/// <param name="end">The index past the last, and all it has.</param>
internal readonly struct CssNodeRange(CssSyntaxTree tree, int first, int end)
{
    /// <summary>Starts to read them.</summary>
    /// <returns>The reader.</returns>
    public Enumerator GetEnumerator() => new(tree, first, end);

    /// <summary>Reads the indexes of the items.</summary>
    /// <param name="tree">The tree.</param>
    /// <param name="first">The index of the first.</param>
    /// <param name="end">The index past the last.</param>
    internal struct Enumerator(CssSyntaxTree tree, int first, int end)
    {
        private int _next = first;

        /// <summary>Gets the index of the item.</summary>
        public int Current { get; private set; }

        /// <summary>Goes to the next item.</summary>
        /// <returns>Whether there is one.</returns>
        public bool MoveNext()
        {
            if (_next >= end)
            {
                return false;
            }

            Current = _next;
            _next = tree[_next].End;
            return true;
        }
    }
}
