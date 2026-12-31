using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <summary>What becomes of a content that waits on layers, once some of them are shown or hidden for good.</summary>
internal closed record LayerVerdict
{
    /// <summary>It waits on what it did: on none of those layers, or on none at all.</summary>
    public sealed record Kept : LayerVerdict
    {
        /// <summary>The one there is.</summary>
        public static readonly Kept Instance = new();
    }

    /// <summary>It is shown, whatever the other layers are.</summary>
    public sealed record Shown : LayerVerdict
    {
        /// <summary>The one there is.</summary>
        public static readonly Shown Instance = new();
    }

    /// <summary>It is hidden, whatever the other layers are.</summary>
    public sealed record Hidden : LayerVerdict
    {
        /// <summary>The one there is.</summary>
        public static readonly Hidden Instance = new();
    }

    /// <summary>It waits on the other layers.</summary>
    /// <param name="Condition">The layer, or the membership of several, it waits on.</param>
    public sealed record Reduced(PdfReference Condition) : LayerVerdict;
}
