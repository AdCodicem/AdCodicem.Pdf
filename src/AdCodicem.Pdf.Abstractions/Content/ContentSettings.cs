namespace AdCodicem.Pdf.Content;

/// <summary>What a graphics state holds that an operator needs to have been set, which a state restored takes back.</summary>
[Flags]
internal enum ContentSettings
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>A font.</summary>
    Font = 1,

    /// <summary>A color space to fill in, given by a resource.</summary>
    FillSpace = 2,

    /// <summary>A color space to stroke in, given by a resource.</summary>
    StrokeSpace = 4,

    /// <summary>A text rendering mode that clips.</summary>
    TextClips = 8,
}
