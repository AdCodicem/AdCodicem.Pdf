namespace AdCodicem.Pdf.Annotations;

// What ISO 32000 calls them, as the property that holds them does.
#pragma warning disable CA1711
/// <summary>What a file asks of viewers for an annotation, its <c>/F</c> (ISO 32000-2, 12.5.3, table 167).</summary>
[Flags]
public enum PdfAnnotationFlags
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>An annotation of a kind the viewer does not know is not shown.</summary>
    Invisible = 1 << 0,

    /// <summary>It is neither shown nor printed.</summary>
    Hidden = 1 << 1,

    /// <summary>It is printed.</summary>
    Print = 1 << 2,

    /// <summary>It keeps its size whatever the page's scale.</summary>
    NoZoom = 1 << 3,

    /// <summary>It stays upright whatever the page's rotation.</summary>
    NoRotate = 1 << 4,

    /// <summary>It is not shown on the screen, but may be printed.</summary>
    NoView = 1 << 5,

    /// <summary>It does not answer to the pointer.</summary>
    ReadOnly = 1 << 6,

    /// <summary>It is not moved, changed or deleted, but for its text.</summary>
    Locked = 1 << 7,

    /// <summary><see cref="NoView"/> is the other way round under the pointer.</summary>
    ToggleNoView = 1 << 8,

    /// <summary>Its text is not changed.</summary>
    LockedContents = 1 << 9,
}
