namespace AdCodicem.Pdf.Html.Text;

/// <summary>A part of a text that has one style.</summary>
/// <param name="End">Past its last character; it starts where the run before it ends.</param>
/// <param name="Style">Its style.</param>
internal readonly record struct LineBreakRun(int End, LineBreakStyle Style);
