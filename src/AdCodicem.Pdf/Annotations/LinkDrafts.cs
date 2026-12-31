using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Drafts links (ISO 32000-1, 12.5.6.5), which lead where the items of an outline do, and say it as they do (<see cref="OutlineLayout"/>).</summary>
internal static class LinkDrafts
{
    private static readonly PdfName Border = PdfName.Get("Border");

    /// <summary>Drafts a link: no appearance, its frame being what viewers draw of it.</summary>
    /// <exception cref="ArgumentException">It leads to a page the document lacks, or runs an action the document does not hold.</exception>
    public static AnnotationDraft Of(PdfLink link, ClaimJudge judge, PdfDocument document)
    {
        if (link.Target is PdfPageTarget { Destination.Page: var page } && page.Value >= document.Pages.Count)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The link leads to page {page}, counted from 0, and the document has {CountText.Of(document.Pages.Count, "page", "pages")}."));
        }

        if (link.Target is PdfOtherTarget other && !new HeldActions(document).IsHeld(other))
        {
            throw new ArgumentException("The link runs an action this document does not hold, read from another one or taken out since.");
        }

        var (key, value) = OutlineLayout.Written(link.Target, PageAt, name => document.Annotations.Targets().KeyFor(name));
        judge.Link(link, value, document);
        var entries = link.Quads.Count == 0 ? new PdfDictionary(3) : TextMarkupDrafts.EntriesOf(TextMarkupDrafts.Named(link.Quads));
        entries.Set(key, value);
        entries.Set(Border, new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), PdfPageCollection.Number(link.Frame?.Width.Value ?? 0)]));

        if (link.Frame is { } frame)
        {
            entries.Set(AnnotationKeys.C, AnnotationWriter.ComponentsOf(frame.Color));
        }

        return new AnnotationDraft(PdfAnnotationSubtype.Link, link.Quads.Count == 0 ? link.Area : TextMarkupDrafts.Around(link.Area), new AnnotationAppearance.None())
        {
            Entries = entries,
            Description = DescriptionOf(link.Target),
            Need = link.Quads.Count > 0 ? (16, "a link over pieces of lines")
                : link.Target is PdfEmbeddedTarget ? (16, "a link that opens an attachment")
                : (10, "a link"),
        };

        PdfObject PageAt(PdfPageIndex index) => document.Pages[index].Id is { } id ? document.ReferenceTo(id) : PdfInteger.Create(index.Value);
    }

    /// <summary>Says where a link leads, as text a caller who gives none is written with.</summary>
    private static string DescriptionOf(PdfLinkTarget target) => target switch
    {
        PdfPageTarget held => string.Create(CultureInfo.InvariantCulture, $"Page {held.Destination.Page.Value + 1L}"),
        PdfNamedDestinationTarget held => held.Name,
        PdfRemoteTarget held => held.File,
        PdfEmbeddedTarget held => held.Attachment,
        PdfUriTarget held => held.Uri,
        PdfOtherTarget => PdfAnnotationSubtype.Link.Value,
    };
}
