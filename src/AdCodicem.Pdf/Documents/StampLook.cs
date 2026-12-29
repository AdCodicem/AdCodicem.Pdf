using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>What a <see cref="StampLayout"/> draws: a stamp, or what an exhibit stamp puts on some pages.</summary>
/// <param name="Elements">What it is made of, from its top.</param>
/// <param name="Style">How the lines that have no style of their own look.</param>
/// <param name="Frame">What is around it.</param>
/// <param name="Place">Where it stands.</param>
/// <param name="Angle">How far it is turned.</param>
/// <param name="Opacity">How much it hides.</param>
/// <param name="IsExhibit">Whether an exhibit stamp puts it: a separator's text, in the middle of its page, is no watermark.</param>
internal sealed record StampLook(
    IReadOnlyList<PdfStampElement> Elements, PdfTextStyle Style, PdfStampFrame Frame, PdfMarkPlace Place, PdfMarkAngle Angle, PdfOpacity Opacity, bool IsExhibit)
{
    /// <summary>Gives the look of <paramref name="stamp"/>.</summary>
    public static StampLook Of(PdfStamp stamp) => new(stamp.Elements, stamp.Style, stamp.Frame, stamp.Place, stamp.Angle, stamp.Opacity, IsExhibit: false);
}
