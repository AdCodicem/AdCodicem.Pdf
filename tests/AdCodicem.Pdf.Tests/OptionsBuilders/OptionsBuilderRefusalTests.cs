using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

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
        Refuses<ArgumentOutOfRangeException>(() => PdfImagePageOptions.CreateBuilder().AssumeResolution(9), "FallbackResolution");
        Refuses<ArgumentOutOfRangeException>(() => PdfImagePageOptions.CreateBuilder().FitTo(PdfRectangle.A4, -1), "margin");
        Refuses<ArgumentException>(() => PdfImagePageOptions.CreateBuilder().FitTo(new PdfRectangle(0, 0, 2, 2)), "box");
        Refuses<ArgumentException>(() => PdfViewerPreferences.CreateBuilder().PrintPages(), "PrintPageRange");
        Refuses<ArgumentOutOfRangeException>(() => PdfViewerPreferences.CreateBuilder().PrintCopies(0), "NumCopies");
        Refuses<ArgumentException>(() => PdfViewerPreferences.CreateBuilder().Enforce([null!]), "Enforce");
        Refuses<ArgumentException>(() => PdfDocumentInformation.CreateBuilder().Titled("\0"), "Title");
        Refuses<ArgumentException>(() => PdfAttachmentSpec.CreateBuilder("a.txt", Stream.Null).OfType("text"), "value");
        Refuses<ArgumentException>(() => PdfAttachmentSpec.CreateBuilder(string.Empty, Stream.Null), "fileName");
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
