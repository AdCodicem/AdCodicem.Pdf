namespace AdCodicem.Pdf.Html.Text.Lines;

/// <summary>What a line keeps of the boxes that go over the whole of it: enough to find where each is.</summary>
/// <param name="Innermost">The innermost of them.</param>
/// <param name="Ascent">How far up that one goes, with all the line has.</param>
/// <param name="Descent">How far down.</param>
/// <param name="LineAscent">How far up the line goes.</param>
/// <param name="LineDescent">How far down.</param>
internal sealed record OpenHeights(OpenBox Innermost, double Ascent, double Descent, double LineAscent, double LineDescent)
{
    /// <summary>Finds where each of them is.</summary>
    /// <returns>Them.</returns>
    public OpenLevels Find()
    {
        var levels = new OpenLevels();
        levels.Align(Innermost, Ascent, Descent);
        levels.Settle(Innermost.Depth, LineAscent, LineDescent);

        return levels;
    }
}
