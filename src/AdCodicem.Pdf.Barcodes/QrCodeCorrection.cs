namespace AdCodicem.Pdf.Barcodes;

/// <summary>How much of what a <see cref="QrCode"/> says can be dirty, torn or covered and still be read: more correction makes a larger code.</summary>
/// <remarks>
/// The part is that of its codewords, the squares of eight modules its content is written in, where the damage is spread over the code. The three squares in its corners
/// are no part of it: a code whose corner is covered is rarely found. Nor is it a margin to hide a logo in, which leaves less for the damage to come.
/// </remarks>
public enum QrCodeCorrection
{
    /// <summary>Level L: some 7 % of its codewords.</summary>
    Low,

    /// <summary>Level M: some 15 % of its codewords.</summary>
    Medium,

    /// <summary>Level Q: some 25 % of its codewords.</summary>
    Quartile,

    /// <summary>Level H: some 30 % of its codewords.</summary>
    High,
}
