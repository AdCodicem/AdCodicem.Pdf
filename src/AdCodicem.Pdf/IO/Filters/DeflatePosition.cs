namespace AdCodicem.Pdf.IO.Filters;

/// <summary>
/// Where a <see cref="DeflateReader"/> stands in deflate data: all of its state but the codes of the block it is in, which
/// <see cref="DeflateReader.Resume"/> reads again from where the block starts, and what the data decoded to, which the
/// caller holds. Kept, it is what decoding resumes from.
/// </summary>
internal struct DeflatePosition
{
    /// <summary>The next bit to read, counted from the start of the data.</summary>
    public long Bit;

    /// <summary>Where the block the reader is in, or left last, starts.</summary>
    public long BlockBit;

    /// <summary>How many bytes of a stored block are left; -1 in a block of codes.</summary>
    public int StoredLeft;

    /// <summary>Whether the reader is inside a block, past its header.</summary>
    public bool InBlock;

    /// <summary>Whether the block is the data's last.</summary>
    public bool Final;

    /// <summary>Starts at <paramref name="bit"/>, where a block does.</summary>
    public DeflatePosition(long bit)
    {
        Bit = bit;
        BlockBit = bit;
        StoredLeft = -1;
    }

    /// <summary>Gets whether the last block was read to its end.</summary>
    public readonly bool Ended => Final && !InBlock;
}
