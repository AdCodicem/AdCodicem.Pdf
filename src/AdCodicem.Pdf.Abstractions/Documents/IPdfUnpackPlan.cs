namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The volume a portfolio is to become, found before a byte is written: made by <see cref="IPdfUnpacker.Analyze"/>, written by
/// <see cref="IPdfUnpacker.Write"/>, any number of times.
/// </summary>
/// <remarks>
/// The plan owns the scratch files its compressed members were decoded to, and the nested portfolios it opened: its caller
/// disposes it once the volume is written. It reads the portfolio's document, which stays the caller's, open and unedited until
/// then; as that document, it belongs to one thread at a time.
/// </remarks>
public interface IPdfUnpackPlan : IDisposable
{
    /// <summary>Gets what becomes of each member, in the volume's order (<see cref="PdfPortfolio.Members"/>).</summary>
    IReadOnlyList<PdfUnpackedMember> Members { get; }

    /// <summary>Gets how many pages the volume will have.</summary>
    int PageCount { get; }
}
