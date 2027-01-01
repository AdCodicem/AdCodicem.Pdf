namespace AdCodicem.Pdf.Annotations;

/// <summary>What a style of text says of it, the kinds together that one drawn does not honor.</summary>
[Flags]
internal enum TextLook
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>The family of its font.</summary>
    Font = 1,

    /// <summary>The size of its font.</summary>
    Size = 1 << 1,

    /// <summary>The weight of its letters.</summary>
    Weight = 1 << 2,

    /// <summary>Whether its letters lean.</summary>
    Slant = 1 << 3,

    /// <summary>Its color.</summary>
    Color = 1 << 4,

    /// <summary>The side its lines are aligned to.</summary>
    Alignment = 1 << 5,

    /// <summary>The height of its lines, which Acrobat writes in its rich texts unasked.</summary>
    Height = 1 << 6,

    /// <summary>What the library does not draw, an underline for example, or a value it does not read.</summary>
    Other = 1 << 7,
}
