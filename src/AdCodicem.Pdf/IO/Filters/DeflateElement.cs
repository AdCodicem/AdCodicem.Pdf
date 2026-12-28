namespace AdCodicem.Pdf.IO.Filters;

/// <summary>What a <see cref="DeflateReader"/> read last.</summary>
internal enum DeflateElement : byte
{
    /// <summary>A block's header, its codes included.</summary>
    BlockStart,

    /// <summary>The code that ends a block of codes.</summary>
    BlockEnd,

    /// <summary>One byte, given by its code.</summary>
    Literal,

    /// <summary>Bytes of a stored block.</summary>
    Stored,

    /// <summary>Bytes copied from those decoded before.</summary>
    Copy,

    /// <summary>Data that is no deflate, or that ended before its last block did.</summary>
    Fault,
}
