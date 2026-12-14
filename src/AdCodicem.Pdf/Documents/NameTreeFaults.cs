namespace AdCodicem.Pdf.Documents;

/// <summary>What a name tree's walk left out (<see cref="NameTreeReader"/>).</summary>
/// <param name="Nodes">
/// The nodes met again — a kid naming an ancestor, a node listed twice —, the arrays of kids or names met again, and the nodes
/// that are no dictionary.
/// </param>
/// <param name="Pairs">The pairs whose key is no string, and the key an array of odd length ends with.</param>
/// <param name="Keys">The keys met again, whose later values are left out.</param>
internal readonly record struct NameTreeFaults(int Nodes, int Pairs, int Keys)
{
    /// <summary>Gets a value indicating whether the walk left nothing out.</summary>
    public bool IsClean => Nodes == 0 && Pairs == 0 && Keys == 0;
}
