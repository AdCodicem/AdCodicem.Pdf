using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfViewerPreferencesBuilderTests() : OptionsBuilderTests<PdfViewerPreferences, PdfViewerPreferencesBuilder>(
    new("HideToolbar", builder => builder.HideToolbar(), options => options with { HideToolbar = true }),
    new("ShowToolbar", builder => builder.ShowToolbar(), options => options with { HideToolbar = false }),
    new("HideMenubar", builder => builder.HideMenubar(), options => options with { HideMenubar = true }),
    new("ShowMenubar", builder => builder.ShowMenubar(), options => options with { HideMenubar = false }),
    new("HideWindowUI", builder => builder.HideWindowUI(), options => options with { HideWindowUI = true }),
    new("ShowWindowUI", builder => builder.ShowWindowUI(), options => options with { HideWindowUI = false }),
    new("FitWindow", builder => builder.FitWindow(), options => options with { FitWindow = true }),
    new("KeepWindowSize", builder => builder.KeepWindowSize(), options => options with { FitWindow = false }),
    new("CenterWindow", builder => builder.CenterWindow(), options => options with { CenterWindow = true }),
    new("KeepWindowPlace", builder => builder.KeepWindowPlace(), options => options with { CenterWindow = false }),
    new("ShowDocumentTitle", builder => builder.ShowDocumentTitle(), options => options with { DisplayDocTitle = true }),
    new("ShowFileName", builder => builder.ShowFileName(), options => options with { DisplayDocTitle = false }),
    new("PickTrayByPdfSize", builder => builder.PickTrayByPdfSize(), options => options with { PickTrayByPdfSize = true }),
    new("KeepTray", builder => builder.KeepTray(), options => options with { PickTrayByPdfSize = false }),
    new("LeaveFullScreenWithOutlines", builder => builder.LeaveFullScreenWithOutlines(), options => options with { NonFullScreenPageMode = PdfPageMode.UseOutlines }),
    new("LeaveFullScreenWithThumbnails", builder => builder.LeaveFullScreenWithThumbnails(), options => options with { NonFullScreenPageMode = PdfPageMode.UseThumbs }),
    new("LeaveFullScreenWithLayers", builder => builder.LeaveFullScreenWithLayers(), options => options with { NonFullScreenPageMode = PdfPageMode.UseOC }),
    new("LeaveFullScreenWithoutPanel", builder => builder.LeaveFullScreenWithoutPanel(), options => options with { NonFullScreenPageMode = PdfPageMode.UseNone }),
    new("ReadLeftToRight", builder => builder.ReadLeftToRight(), options => options with { Direction = PdfReadingDirection.LeftToRight }),
    new("ReadRightToLeft", builder => builder.ReadRightToLeft(), options => options with { Direction = PdfReadingDirection.RightToLeft }),
    new("PrintUnscaled", builder => builder.PrintUnscaled(), options => options with { PrintScaling = PdfPrintScaling.None }),
    new("PrintScaled", builder => builder.PrintScaled(), options => options with { PrintScaling = PdfPrintScaling.AppDefault }),
    new("PrintSimplex", builder => builder.PrintSimplex(), options => options with { Duplex = PdfDuplex.Simplex }),
    new("PrintDuplexLongEdge", builder => builder.PrintDuplexLongEdge(), options => options with { Duplex = PdfDuplex.DuplexFlipLongEdge }),
    new("PrintDuplexShortEdge", builder => builder.PrintDuplexShortEdge(), options => options with { Duplex = PdfDuplex.DuplexFlipShortEdge }),
    new("PrintPages", builder => builder.PrintPages(PdfPageRange.Of((PdfPageIndex)3)), options => options with { PrintPageRange = [PdfPageRange.Of((PdfPageIndex)3)] }),
    new("PrintCopies", builder => builder.PrintCopies(2), options => options with { NumCopies = 2 }),
    new("Enforce", builder => builder.Enforce(PdfName.Get("PrintScaling")), options => options with { Enforce = [PdfName.Get("PrintScaling")] }),
    new("WithoutPreferences", builder => builder.WithoutPreferences(), _ => PdfViewerPreferences.None))
{
    /// <summary>ISO 32000 allows neither on leaving full screen.</summary>
    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord =>
    [
        (nameof(PdfViewerPreferences.NonFullScreenPageMode), PdfPageMode.FullScreen),
        (nameof(PdfViewerPreferences.NonFullScreenPageMode), PdfPageMode.UseAttachments),
    ];

    protected override PdfViewerPreferencesBuilder Create() => PdfViewerPreferences.CreateBuilder();

    protected override PdfViewerPreferences Defaults => PdfViewerPreferences.None;

    protected override PdfViewerPreferencesBuilder ToBuilder(PdfViewerPreferences options) => options.ToBuilder();

    protected override PdfViewerPreferences Build(PdfViewerPreferencesBuilder builder) => builder.Build();
}
