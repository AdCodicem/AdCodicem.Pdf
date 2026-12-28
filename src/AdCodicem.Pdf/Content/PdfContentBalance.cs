using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Content;

/// <summary>
/// What content leaves open, or takes from what comes before it: what whoever adds content after it, or around it, has to answer.
/// </summary>
/// <remarks>
/// A page restores nothing for what is added to it: Chromium and ReportLab open with a transformation outside any <c>q</c> that
/// holds to the end, PDFKit leaves a state saved, and content cut short ends in a text object.
/// </remarks>
/// <param name="UnansweredRestores">How many <c>Q</c> answer no <c>q</c> of the content: how far below where it began it takes the graphics states saved.</param>
/// <param name="OpenSaves">How many <c>q</c> nothing answers.</param>
/// <param name="EndsInText">Whether it ends in a text object.</param>
/// <param name="UnansweredMarkEnds">How many <c>EMC</c> answer no marked content of its own.</param>
/// <param name="OpenMarkedContent">How many sequences of marked content nothing ends.</param>
/// <param name="TransformsOutsideSaves">Whether a <c>cm</c> outside every <c>q</c> of its own transforms what comes after it.</param>
internal readonly record struct PdfContentBalance(
    int UnansweredRestores, int OpenSaves, bool EndsInText, int UnansweredMarkEnds, int OpenMarkedContent, bool TransformsOutsideSaves)
{
    /// <summary>Reads <paramref name="content"/>, decoded and joined, and says what it leaves open.</summary>
    public static PdfContentBalance Of(ReadOnlyMemory<byte> content, PdfDiagnostics diagnostics)
    {
        var (restores, saves, ends, marks) = (0, 0, 0, 0);
        var (inText, transforms) = (false, false);
        using var reader = new PdfContentReader(content, diagnostics);

        while (reader.Read())
        {
            switch (reader.Operator)
            {
                case [(byte)'q']:
                    saves++;
                    break;
                case [(byte)'Q'] when saves > 0:
                    saves--;
                    break;
                case [(byte)'Q']:
                    restores++;
                    break;
                case [(byte)'c', (byte)'m']:
                    transforms |= saves == 0;
                    break;
                case [(byte)'B', (byte)'T']:
                    inText = true;
                    break;
                case [(byte)'E', (byte)'T']:
                    inText = false;
                    break;
                case [(byte)'B', (byte)'M' or (byte)'D', (byte)'C']:
                    marks++;
                    break;
                case [(byte)'E', (byte)'M', (byte)'C'] when marks > 0:
                    marks--;
                    break;
                case [(byte)'E', (byte)'M', (byte)'C']:
                    ends++;
                    break;
                default:
                    break;
            }
        }

        return new PdfContentBalance(restores, saves, inText, ends, marks, transforms);
    }
}
