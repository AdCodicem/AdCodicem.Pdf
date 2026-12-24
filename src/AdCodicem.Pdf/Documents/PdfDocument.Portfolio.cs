namespace AdCodicem.Pdf.Documents;

public sealed partial class PdfDocument
{
    /// <summary>The portfolio last read, null where the document is none, and the state of the change set it was read in.</summary>
    private (PdfPortfolio? Portfolio, long State)? _portfolio;

    /// <inheritdoc/>
    public PdfPortfolio? Portfolio
    {
        get
        {
            ThrowIfDisposed();
            ThrowIfSavePending();

            if (_portfolio is { } kept && kept.State == ChangeState)
            {
                return kept.Portfolio;
            }

            // Read within a walk of the library, a cut its guard makes is that walk's: the portfolio serves it, and is not kept.
            var (cuts, within) = (_reader.WalkCuts, _reader.WalkDepth > 0);
            _reader.BeginWalk("reading of the portfolio");

            try
            {
                var portfolio = PortfolioReader.Read(this);

                if (!within || _reader.WalkCuts == cuts)
                {
                    _portfolio = (portfolio, ChangeState);
                }

                return portfolio;
            }
            finally
            {
                _reader.EndWalk();
            }
        }
    }
}
