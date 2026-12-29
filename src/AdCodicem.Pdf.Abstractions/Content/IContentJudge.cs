using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Content;

/// <summary>What is told what a content is about to say that a conformance has a rule for, and may refuse it: nothing of it is written then.</summary>
internal interface IContentJudge
{
    /// <summary>Judges a color of the device's.</summary>
    void Color(PdfColor color);

    /// <summary>Judges parameters set together.</summary>
    void State(PdfGraphicsState state);

    /// <summary>Judges an image written in the content.</summary>
    void InlineImage(PdfDictionary parameters);
}
