namespace AdCodicem.Pdf.Layers;

/// <summary>What a node of <see cref="LayerExpressions"/> says of its operands.</summary>
internal enum LayerOperator : byte
{
    /// <summary>The node is a layer, and true where it is shown.</summary>
    Layer,

    /// <summary>True where all its operands are.</summary>
    All,

    /// <summary>True where one of its operands is.</summary>
    Any,

    /// <summary>True where its one operand is not.</summary>
    Not,
}
