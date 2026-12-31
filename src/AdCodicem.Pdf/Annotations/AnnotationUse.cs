namespace AdCodicem.Pdf.Annotations;

/// <summary>What annotations are read for, which says how what they are is weighed.</summary>
internal enum AnnotationUse
{
    /// <summary>They are given to the caller: what several share is held once.</summary>
    Listed,

    /// <summary>They are written, each with all it names.</summary>
    Written,

    /// <summary>One is added: what it depends on is read whole, each object once.</summary>
    Edited,
}
