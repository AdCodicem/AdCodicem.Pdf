namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>What draws a <see cref="FontCluster"/>.</summary>
internal enum FontClusterKind
{
    /// <summary>The face's glyphs for them.</summary>
    Glyphs,

    /// <summary>The face's space, for a tab or a line break.</summary>
    Space,

    /// <summary>The face's space, as wide as the white space it stands for, which the face lacks.</summary>
    WhiteSpace,

    /// <summary>Nothing: they show nothing.</summary>
    Nothing,

    /// <summary>The face's box for what no face has.</summary>
    Missing,
}
