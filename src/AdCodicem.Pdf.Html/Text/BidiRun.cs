namespace AdCodicem.Pdf.Html.Text;

/// <summary>A part of a line whose characters are at one level, and are drawn one after the other.</summary>
/// <param name="Start">Its first character, in the line.</param>
/// <param name="Length">How many UTF-16 units it has.</param>
/// <param name="Level">Its level: odd where it is read from right to left.</param>
internal readonly record struct BidiRun(int Start, int Length, byte Level)
{
    /// <summary>Gets whether it is read from right to left: its last character is then the leftmost, and the marks on a letter are still after it in the text (UAX #9, L3).</summary>
    public bool IsRightToLeft => (Level & 1) != 0;
}
