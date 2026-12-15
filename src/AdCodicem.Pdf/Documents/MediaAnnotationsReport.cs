using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reports the media a part carries into the output (M06, ADR 37): the multimedia annotations — <c>/Screen</c>,
/// <c>/Movie</c>, <c>/Sound</c>, <c>/RichMedia</c>, <c>/3D</c> — its copy wrote, on the pages copied or reached from them,
/// carried as written with what they play. It owns no catalog key, and reads nothing: the copier counts them as it writes
/// them (<see cref="PdfObjectCopier.MediaAnnotations"/>).
/// </summary>
internal sealed class MediaAnnotationsReport : CatalogMerge
{
    /// <inheritdoc/>
    public override bool Owns(PdfName key) => false;

    /// <inheritdoc/>
    /// <remarks>
    /// Once every merge collected the part, so that what their copies wrote is counted too. It writes nothing, so takes no
    /// step.
    /// </remarks>
    public override IEnumerable<bool> Complete(CatalogPart part, CatalogOutput output)
    {
        if (part.Copier.MediaAnnotations is var media and > 0)
        {
            output.Report(
                PdfOperationCode.ActiveContentCarried,
                string.Create(CultureInfo.InvariantCulture, $"The pages copied carry {media} multimedia annotations (/Screen, /Movie, /Sound, /RichMedia, /3D), with what they play, as written; the library never plays them."),
                part.Source.Reported);
        }

        return [];
    }
}
