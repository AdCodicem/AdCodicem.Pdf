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
        Refuses<ArgumentNullException>(() => PdfAssemblyOptions.CreateBuilder().LabelPages(null!), "labels");
        Refuses<ArgumentException>(() => PdfAssemblyOptions.CreateBuilder().CarryXmp(default), "packet");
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
