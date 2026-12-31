using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfNoteBuilderTests() : OptionsBuilderTests<PdfNote, PdfNoteBuilder>(
    new("KnownAs", builder => builder.KnownAs("a"), note => note with { Name = PdfAnnotationName.Create("a") }),
    new("WithoutName", builder => builder.WithoutName(), note => note with { Name = null }),
    new("Saying", builder => builder.Saying("To check"), note => note with { Contents = "To check" }),
    new("WithoutContents", builder => builder.WithoutContents(), note => note with { Contents = null }),
    new("At", builder => builder.At(Noon), note => note with { Date = Noon }),
    new("WithoutDate", builder => builder.WithoutDate(), note => note with { Date = null }),
    new("Unlocked", builder => builder.Unlocked(), note => note with { IsLocked = false }),
    new("Locked", builder => builder.Locked(), note => note with { IsLocked = true }),
    new("InLayer", builder => builder.InLayer("Review"), note => note with { Layer = (PdfLayerName)"Review" }),
    new("WithoutLayer", builder => builder.WithoutLayer(), note => note with { Layer = null }),
    new("EverywhereAlike", builder => builder.EverywhereAlike(), note => note with { Visibility = PdfVisibility.EverywhereAlike }),
    new("OnlyWhenPrinted", builder => builder.OnlyWhenPrinted(), note => note with { Visibility = PdfVisibility.OnlyWhenPrinted }),
    new("OnlyOnScreen", builder => builder.OnlyOnScreen(), note => note with { Visibility = PdfVisibility.OnlyOnScreen }),
    new("Colored", builder => builder.Colored(new PdfGrayColor(0.5)), note => note with { Color = new PdfGrayColor(0.5) }),
    new("Colored", builder => builder.Colored(new PdfRgbColor(1, 0, 0)), note => note with { Color = new PdfRgbColor(1, 0, 0) }),
    new("Colored", builder => builder.Colored(new PdfCmykColor(1, 0, 0, 0)), note => note with { Color = new PdfCmykColor(1, 0, 0, 0) }),
    new("By", builder => builder.By("Me Martin"), note => note with { Author = "Me Martin" }),
    new("WithoutAuthor", builder => builder.WithoutAuthor(), note => note with { Author = null }),
    new("About", builder => builder.About("Clause 4"), note => note with { Subject = "Clause 4" }),
    new("WithoutSubject", builder => builder.WithoutSubject(), note => note with { Subject = null }),
    new("Faded", builder => builder.Faded(0.5), note => note with { Opacity = PdfOpacity.Create(0.5) }),
    new("Showing", builder => builder.Showing(PdfNoteIcon.Note), note => note with { Icon = PdfNoteIcon.Note }),
    new("Showing", builder => builder.Showing(PdfNoteIcon.Comment), note => note with { Icon = PdfNoteIcon.Comment }),
    new("Showing", builder => builder.Showing(PdfNoteIcon.Key), note => note with { Icon = PdfNoteIcon.Key }),
    new("Showing", builder => builder.Showing(PdfNoteIcon.Help), note => note with { Icon = PdfNoteIcon.Help }),
    new("Showing", builder => builder.Showing(PdfNoteIcon.NewParagraph), note => note with { Icon = PdfNoteIcon.NewParagraph }),
    new("Showing", builder => builder.Showing(PdfNoteIcon.Paragraph), note => note with { Icon = PdfNoteIcon.Paragraph }),
    new("Showing", builder => builder.Showing(PdfNoteIcon.Insert), note => note with { Icon = PdfNoteIcon.Insert }),
    new("Closed", builder => builder.Closed(), note => note with { IsOpen = false }),
    new("Open", builder => builder.Open(), note => note with { IsOpen = true }))
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 31, 12, 0, 0, TimeSpan.FromHours(1));

    protected override PdfNoteBuilder Create() => PdfNote.CreateBuilder(10, 20);

    protected override PdfNote Defaults => PdfNote.At(10, 20);

    protected override PdfNoteBuilder ToBuilder(PdfNote options) => options.ToBuilder();

    protected override PdfNote Build(PdfNoteBuilder builder) => builder.Build();

    protected override IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [(nameof(PdfNote.Opacity), PdfOpacity.Opaque)];
}
