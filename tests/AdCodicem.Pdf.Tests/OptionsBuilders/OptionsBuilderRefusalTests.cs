using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using AdCodicem.ValueObjects;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

/// <summary>A builder holds no rule of its own: the call at fault throws what the record throws (ADR 69).</summary>
public class OptionsBuilderRefusalTests
{
    [Fact]
    public void A_value_the_record_refuses_is_refused_by_the_call_that_gives_it()
    {
        Refuses<ArgumentOutOfRangeException>(() => PdfReaderLimits.CreateBuilder().CapNestingDepth(0), "MaxNestingDepth");
        Refuses<ArgumentOutOfRangeException>(() => PdfReaderLimits.CreateBuilder().CapStreamLength(0), "MaxStreamLength");
        Refuses<ArgumentOutOfRangeException>(() => PdfReaderOptions.CreateBuilder().CacheObjects(-1), "ObjectCacheCapacity");
        Refuses<ArgumentOutOfRangeException>(() => PdfSaveOptions.CreateBuilder().SpillToDiskAfter(-1), "IncrementalMemoryLimit");
        Refuses<ArgumentException>(() => PdfSaveOptions.CreateBuilder().SpillInto(" "), "TemporaryDirectory");
        Refuses<ArgumentNullException>(() => PdfValidatorOptions.CreateBuilder().ValidateAgainst(null!), "value");
        Refuses<ArgumentOutOfRangeException>(() => PdfAssemblyOptions.CreateBuilder().BaseOn(-1), "BasePart");
        Refuses<ArgumentException>(() => PdfAssemblyOptions.CreateBuilder().SaveWith(save => save.WriteIncrementally()), "SaveOptions");
        Refuses<ArgumentException>(() => PdfAssemblyOptions.CreateBuilder().OpenAt(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.FitR }), "OpenAction");
        Refuses<ArgumentOutOfRangeException>(() => PdfAssemblyOptions.CreateBuilder().CollateParts(0), "groupSize");
        Refuses<ArgumentOutOfRangeException>(() => PdfAssemblyOptions.CreateBuilder().LinkPieces((PdfPieceLinkMatching)9), "matching");
        Refuses<ArgumentOutOfRangeException>(() => PdfAssemblyOptions.CreateBuilder().LinkPieces(unresolved: (PdfUnresolvedPieceLinks)9), "unresolved");
        Refuses<ArgumentNullException>(() => _ = new PdfAssemblyOptions { PieceLinks = null! }, "PieceLinks");
        Refuses<ArgumentNullException>(() => PdfAssemblyPartOptions.CreateBuilder().KnownAs(null!), "names");
        Refuses<ArgumentNullException>(() => _ = new PdfAssemblyPartOptions { Names = null! }, "Names");
        Refuses<ArgumentException>(() => PdfAssemblyPartOptions.CreateBuilder().KnownAs("a.pdf", " "), "Names");
        Refuses<ArgumentNullException>(() => PdfAssemblyOptions.CreateBuilder().LabelPages(null!), "labels");
        Refuses<ArgumentException>(() => PdfAssemblyOptions.CreateBuilder().CarryXmp(default), "packet");
        Refuses<ArgumentOutOfRangeException>(() => PdfImpositionOptions.CreateBuilder().AsGrid(0, 1), "columns");
        Refuses<ArgumentOutOfRangeException>(() => PdfImpositionOptions.CreateBuilder().AsGrid(1, 101), "rows");
        Refuses<ArgumentOutOfRangeException>(() => PdfImpositionOptions.CreateBuilder().AsGridReadDown(101, 1), "columns");
        Refuses<ArgumentOutOfRangeException>(() => PdfImpositionLayout.Grid(1, 1, (PdfGridOrder)2), "order");
        Refuses<ArgumentNullException>(() => PdfImpositionOptions.CreateBuilder().OnSheets(null!), "size");
        Refuses<ArgumentOutOfRangeException>(() => PdfImpositionOptions.CreateBuilder().KeepMargins(-0.1), "Margin");
        Refuses<ArgumentOutOfRangeException>(() => PdfImpositionOptions.CreateBuilder().KeepMargins(double.NaN), "Margin");
        Refuses<ArgumentOutOfRangeException>(() => PdfImpositionOptions.CreateBuilder().SpaceCells(14_401), "CellSpacing");
        Refuses<ArgumentException>(() => PdfImpositionOptions.CreateBuilder().SaveWith(save => save.WriteIncrementally()), "SaveOptions");
        Refuses<ArgumentNullException>(() => _ = new PdfImpositionOptions { Layout = null! }, "Layout");
        Refuses<ArgumentNullException>(() => _ = new PdfImpositionOptions { Sheet = null! }, "Sheet");
        Refuses<ArgumentException>(() => PdfSplitOptions.CreateBuilder().SplitByRanges(ReadOnlySpan<string>.Empty), "selections");
        Refuses<ArgumentException>(() => PdfSplitOptions.CreateBuilder().SplitByRanges(ReadOnlySpan<PdfPageSelection>.Empty), "selections");
        Refuses<ArgumentNullException>(() => PdfSplitOptions.CreateBuilder().SplitByRanges("1", null!), "selections");
        Refuses<ArgumentNullException>(() => PdfSplitOptions.CreateBuilder().SplitByRanges(PdfPageSelection.Parse("1"), null!), "selections");
        Refuses<ArgumentOutOfRangeException>(() => PdfSplitOptions.CreateBuilder().SplitByPageCount(0), "pagesPerPart");
        Refuses<ArgumentOutOfRangeException>(() => PdfSplitOptions.CreateBuilder().SplitBySize(0), "maxPartLength");
        Refuses<ArgumentNullException>(() => PdfSplitOptions.CreateBuilder().SplitBySeparator(null!), "isSeparator");
        Refuses<ArgumentException>(() => PdfSplitOptions.CreateBuilder().NameFiles("{name}"), "FileNames");
        Refuses<ArgumentException>(() => PdfSplitOptions.CreateBuilder().SaveWith(save => save.WriteIncrementally()), "SaveOptions");
        Refuses<ArgumentException>(() => PdfAssemblyPartOptions.CreateBuilder().Take(), "Pages");
        Refuses<ArgumentException>(() => PdfAssemblyPartOptions.CreateBuilder().GroupFieldsUnder("a.b"), "FieldGroupName");
        Refuses<ArgumentOutOfRangeException>(() => PdfReaderLimits.CreateBuilder().CapImagePieces(0), "MaxImagePieces");
        Refuses<ArgumentOutOfRangeException>(() => PdfImagePageOptions.CreateBuilder().AssumeResolution((PdfResolution)9), "FallbackResolution");
        Refuses<ArgumentOutOfRangeException>(() => PdfImagePageOptions.CreateBuilder().FitTo(PdfRectangle.A4, -1), "margin");
        Refuses<ArgumentException>(() => PdfImagePageOptions.CreateBuilder().FitTo(new PdfRectangle(0, 0, 2, 2)), "box");
        Refuses<ArgumentException>(() => PdfViewerPreferences.CreateBuilder().PrintPages(), "PrintPageRange");
        Refuses<ArgumentOutOfRangeException>(() => PdfViewerPreferences.CreateBuilder().PrintCopies(0), "NumCopies");
        Refuses<ArgumentException>(() => PdfViewerPreferences.CreateBuilder().Enforce([null!]), "Enforce");
        Refuses<ArgumentException>(() => PdfDocumentInformation.CreateBuilder().Titled("\0"), "Title");
        Refuses<ArgumentException>(() => PdfAttachmentSpec.CreateBuilder("a.txt", Stream.Null).OfType(default), "MimeType");
        Refuses<ArgumentException>(() => PdfAttachmentSpec.CreateBuilder(string.Empty, Stream.Null), "fileName");
        Refuses<ArgumentException>(() => PdfTextStyle.CreateBuilder().InFamily(), "families");
        Refuses<ArgumentException>(() => PdfTextStyle.CreateBuilder().InFamily(PdfFontFamily.Serif, default), "families");
        Refuses<ArgumentException>(() => PdfTextStyle.CreateBuilder().UseStandardFont(default), "font");
        Refuses<ArgumentException>(() => PdfTextStyle.CreateBuilder().OfWeight(default), "Weight");
        Refuses<ArgumentException>(() => PdfTextStyle.CreateBuilder().OfWidth(default), "Width");
        FluentActions.Invoking(() => PdfTextStyle.CreateBuilder().OfSize(0)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfTextStyle.CreateBuilder().OfSize(0.00004)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfTextStyle.CreateBuilder().OfSize(double.NaN)).Should().Throw<ValueObjectException>();
        Refuses<ArgumentOutOfRangeException>(() => PdfTextStyle.CreateBuilder().SpaceCharactersBy(double.PositiveInfinity), "CharacterSpacing");
        Refuses<ArgumentOutOfRangeException>(() => PdfTextStyle.CreateBuilder().SpaceWordsBy(double.NaN), "WordSpacing");
        Refuses<ArgumentOutOfRangeException>(() => PdfTextStyle.CreateBuilder().ScaleHorizontallyTo(-1), "HorizontalScale");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfFamilyTextFont(PdfFontFamily.Serif) { Slope = (PdfFontSlope)9 }, "Slope");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfTextStyle { Painting = (PdfTextPainting)9 }, "Painting");
        Refuses<ArgumentNullException>(() => _ = new PdfTextStyle { Font = null! }, "Font");
        Refuses<ArgumentNullException>(() => _ = new PdfTextStyle { Color = null! }, "value");
        Refuses<ArgumentException>(() => PdfTextStyle.CreateBuilder().InLanguage(default(PdfLanguage)), "Language");
        Refuses<ArgumentException>(() => PdfGenerationOptions.CreateBuilder().InLanguage(default(PdfLanguage)), "Language");
        Refuses<ArgumentOutOfRangeException>(() => PdfTextBlockOptions.CreateBuilder().SpaceLinesBy(0), "LineSpacing");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfTextBlockOptions { Alignment = (PdfTextAlignment)9 }, "Alignment");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfGenerationOptions { Version = (PdfOutputVersion)99 }, "Version");
        Refuses<ArgumentOutOfRangeException>(() => _ = new PdfGenerationOptions { MissingCharacters = (PdfMissingCharacterPolicy)9 }, "MissingCharacters");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapDocumentLength(0), "MaxDocumentLength");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapNodes(0), "MaxNodes");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapBoxDepth(0), "MaxBoxDepth");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapPages(0), "MaxPages");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapLayoutPasses(0), "MaxLayoutPasses");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapTableColumns(0), "MaxTableColumns");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapSelectorMatchingSteps(0), "MaxSelectorMatchingSteps");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapSelectorDepth(0), "MaxSelectorDepth");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapShapingStepsPerCharacter(0), "MaxShapingStepsPerCharacter");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapCustomPropertyExpansion(0), "MaxCustomPropertyExpansion");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapResourceCount(0), "MaxResourceCount");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapResourceLength(0), "MaxResourceLength");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapTotalResourceLength(0), "MaxTotalResourceLength");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapTotalStylesheetLength(0), "MaxTotalStylesheetLength");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderLimits.CreateBuilder().CapImportDepth(0), "MaxImportDepth");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderOptions.CreateBuilder().KeepMargins(-1), "margin");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderOptions.CreateBuilder().KeepMargins(0, 0, double.NaN, 0), "bottom");
        Refuses<ArgumentException>(() => PdfRenderOptions.CreateBuilder().AssumeResolution(default), "Resolution");
        Refuses<ArgumentNullException>(() => PdfRenderOptions.CreateBuilder().HyphenateWith(null!), "hyphenator");
        Refuses<ArgumentOutOfRangeException>(() => PdfRenderOptions.CreateBuilder().KeepFindings(-1), "FindingCapacity");
        Refuses<ArgumentException>(() => PdfRenderOptions.CreateBuilder().AddStylesheetFile(string.Empty), "path");
        Refuses<ArgumentException>(() => _ = new PdfRenderOptions { Stylesheets = [null!] }, "Stylesheets");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderOptions { Stylesheets = null! }, "Stylesheets");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderOptions { Resources = null! }, "Resources");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderOptions { PageSize = null! }, "PageSize");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderOptions { Margins = null! }, "Margins");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderOptions { Generation = null! }, "Generation");
        Refuses<ArgumentNullException>(() => _ = new PdfRenderOptions { Limits = null! }, "Limits");
        Refuses<ArgumentException>(() => HtmlResourceOptions.CreateBuilder().AllowFolder(string.Empty), "path");
        Refuses<ArgumentException>(() => HtmlResourceOptions.CreateBuilder().AllowEmbedded(typeof(OptionsBuilderRefusalTests).Assembly, string.Empty), "prefix");
        Refuses<ArgumentException>(() => _ = new HtmlResourceOptions { Places = [null!] }, "Places");
        Refuses<ArgumentNullException>(() => _ = new HtmlResourceOptions { Places = null! }, "Places");
    }

    [Fact]
    public void The_parts_of_a_split_are_given_as_text_or_as_selections()
    {
        var expected = PdfSplitStrategy.ByRanges(PdfPageSelection.Parse("1-3"), PdfPageSelection.Parse("4-z"));

        PdfSplitOptions.CreateBuilder().SplitByRanges("1-3", "4-z").Build().Strategy.Should().Be(expected);
        PdfSplitOptions.CreateBuilder().SplitByRanges(PdfPageSelection.Parse("1-3"), PdfPageSelection.Parse("4-z")).Build().Strategy.Should().Be(expected);
        FluentActions.Invoking(() => PdfSplitOptions.CreateBuilder().SplitByRanges("1-3", "4-")).Should().Throw<PdfPageSelectionException>();
    }

    [Fact]
    public void A_value_refused_leaves_the_builder_as_it_was()
    {
        var builder = PdfReaderOptions.CreateBuilder().CacheObjects(100);

        FluentActions.Invoking(() => builder.CacheObjects(-1)).Should().Throw<ArgumentOutOfRangeException>();

        builder.Build().ObjectCacheCapacity.Should().Be(100);
    }

    private static void Refuses<TException>(Action call, string parameter)
        where TException : ArgumentException =>
        call.Should().ThrowExactly<TException>().WithParameterName(parameter);
}
