namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an unpacking makes of a member of a portfolio (<see cref="PdfUnpackedMember.Outcome"/>): one of
/// <see cref="PdfUnpackedPages"/>, <see cref="PdfUnpackedPortfolio"/> and <see cref="PdfKeptAttachment"/>.
/// </summary>
public closed record PdfUnpackOutcome
{
    private protected PdfUnpackOutcome()
    {
    }
}
