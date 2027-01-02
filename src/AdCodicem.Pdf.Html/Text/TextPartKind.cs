namespace AdCodicem.Pdf.Html.Text;

/// <summary>What a part of a text is to the one before it.</summary>
internal enum TextPartKind : byte
{
    /// <summary>Its letters may join those before it, or make a ligature with them.</summary>
    Joined,

    /// <summary>Something is between the two, such as the padding of a box: neither ligature nor kerning goes over it (CSS Text 3, section 7.3).</summary>
    Apart,

    /// <summary>An isolate starts or ends between the two: besides, no letter takes the form that joins one on the other side (UAX #9, section 2.4), as the controls that say so in a text join none.</summary>
    Isolated,

    /// <summary>It is a box among the words, which has no glyph.</summary>
    Object,
}
