using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>What an assembly that unpacks a portfolio is written under beside its options (<see cref="PdfUnpacker"/>).</summary>
/// <param name="Groups">The group each part's outline goes under, by the part's index; null for the top level.</param>
/// <param name="Names">The name of each part's file, by the part's index, which the original of a signed one is attached under.</param>
/// <param name="Covers">The parts that are the pages of a portfolio itself: their members are unpacked, or attached, as parts and files of their own.</param>
/// <param name="Files">The files attached to the volume, in order.</param>
/// <param name="Left">The members no part is made of, each with its folder, which the links of the others may mean (<see cref="PieceNames.AddOutside"/>).</param>
internal sealed record UnpackSettings(
    IReadOnlyList<OutlineGroup?> Groups,
    IReadOnlyList<string> Names,
    IReadOnlySet<int> Covers,
    IReadOnlyList<UnpackSettings.File> Files,
    IReadOnlyList<(OutlineGroup? Group, PdfPortfolioMember Member)> Left)
{
    /// <summary>A file attached to the volume, copied from the portfolio that holds it.</summary>
    /// <param name="Document">The portfolio's document, held throughout.</param>
    /// <param name="Attachment">The file, as the document lists it.</param>
    /// <param name="Name">Its name, which its key is made of.</param>
    internal sealed record File(PdfDocument Document, PdfAttachment Attachment, string Name);

    /// <summary>
    /// Gives why the files break a claim of PDF/A part <paramref name="part"/>, level <paramref name="level"/>, a document that
    /// attaches them makes; null where they do not.
    /// </summary>
    public string? Breaks(int part, string? level)
    {
        foreach (var file in Files)
        {
            var reason = part switch
            {
                1 => "PDF/A-1 forbids embedded files",
                2 => "PDF/A-2 admits an embedded file only where it is itself PDF/A, which is not known of it",
                4 when level is not ("E" or "F") => "PDF/A-4 admits an embedded file only where it is itself PDF/A, which is not known of it",
                _ when file.Attachment.MimeType is null => "PDF/A asks an embedded file for its media type, which it lacks",
                _ when !(file.Attachment.FileSpecification.ContainsKey(PdfName.Get("F")) && file.Attachment.FileSpecification.ContainsKey(PdfName.Get("UF"))) =>
                    "PDF/A asks an embedded file for its name under /F and /UF, one of which it lacks",
                _ => null,
            };

            if (reason is not null)
            {
                return $"{file.Name} is attached to the volume, and {reason}";
            }
        }

        return null;
    }
}
