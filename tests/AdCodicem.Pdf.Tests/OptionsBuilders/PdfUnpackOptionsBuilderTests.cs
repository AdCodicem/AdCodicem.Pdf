using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

public sealed class PdfUnpackOptionsBuilderTests() : OptionsBuilderTests<PdfUnpackOptions, PdfUnpackOptionsBuilder>(
    new("TitleFrom", builder => builder.TitleFrom("Title"), options => options with { TitleField = "Title" }),
    new("TitleFromDescription", builder => builder.TitleFromDescription(), options => options with { TitleField = null }),
    new("AttachSignedOriginals", builder => builder.AttachSignedOriginals(), options => options with { SignedMembers = PdfSignedMemberPolicy.AttachOriginal }),
    new("RefuseSignedMembers", builder => builder.RefuseSignedMembers(), options => options with { SignedMembers = PdfSignedMemberPolicy.Refuse }),
    new("KeepImagesAttached", builder => builder.KeepImagesAttached(), options => options with { ImageMembers = PdfImageMemberPolicy.KeepAttached }),
    new("MakeImagePages", builder => builder.MakeImagePages(), options => options with { ImageMembers = PdfImageMemberPolicy.MakePages }),
    new("DropCoverPages", builder => builder.DropCoverPages(), options => options with { CoverPages = PdfCoverPagePolicy.Drop }),
    new("KeepCoverPages", builder => builder.KeepCoverPages(), options => options with { CoverPages = PdfCoverPagePolicy.Keep }),
    new("CapNestingDepth", builder => builder.CapNestingDepth(3), options => options with { MaxNestingDepth = 3 }),
    new("CapMembers", builder => builder.CapMembers(12), options => options with { MaxMembers = 12 }),
    new("CapScratchLength", builder => builder.CapScratchLength(5_000_000_000), options => options with { MaxScratchLength = 5_000_000_000 }),
    new("SpillIntoTemporaryFiles", builder => builder.SpillIntoTemporaryFiles(), options => options with { ScratchStorage = PdfScratchStorage.TemporaryFiles }),
    new("SpillInto", builder => builder.SpillInto("scratch"), options => options with { ScratchStorage = PdfScratchStorage.In("scratch") }),
    new("SpillInto", builder => builder.SpillInto(OpenStream), options => options with { ScratchStorage = PdfScratchStorage.From(OpenStream) }),
    new("AssembleWith", builder => builder.AssembleWith(assembly => assembly.KeepStructure()), options => options with { AssemblyOptions = new PdfAssemblyOptions { Structure = PdfStructurePolicy.Keep } }))
{
    private static readonly Func<Stream> OpenStream = () => new MemoryStream();

    protected override PdfUnpackOptionsBuilder Create() => PdfUnpackOptions.CreateBuilder();

    protected override PdfUnpackOptions Defaults => PdfUnpackOptions.Default;

    protected override PdfUnpackOptionsBuilder ToBuilder(PdfUnpackOptions options) => options.ToBuilder();

    protected override PdfUnpackOptions Build(PdfUnpackOptionsBuilder builder) => builder.Build();

    [Fact]
    public void A_value_an_option_cannot_take_is_refused_with_its_name()
    {
        Refused(() => new PdfUnpackOptions { TitleField = string.Empty }, nameof(PdfUnpackOptions.TitleField));
        Refused(() => new PdfUnpackOptions { SignedMembers = (PdfSignedMemberPolicy)9 }, nameof(PdfUnpackOptions.SignedMembers));
        Refused(() => new PdfUnpackOptions { ImageMembers = (PdfImageMemberPolicy)9 }, nameof(PdfUnpackOptions.ImageMembers));
        Refused(() => new PdfUnpackOptions { CoverPages = (PdfCoverPagePolicy)9 }, nameof(PdfUnpackOptions.CoverPages));
        Refused(() => new PdfUnpackOptions { MaxNestingDepth = -1 }, nameof(PdfUnpackOptions.MaxNestingDepth));
        Refused(() => new PdfUnpackOptions { MaxMembers = 0 }, nameof(PdfUnpackOptions.MaxMembers));
        Refused(() => new PdfUnpackOptions { MaxScratchLength = 0 }, nameof(PdfUnpackOptions.MaxScratchLength));
        Refused(() => new PdfUnpackOptions { ScratchStorage = null! }, nameof(PdfUnpackOptions.ScratchStorage));
        Refused(() => new PdfUnpackOptions { AssemblyOptions = null! }, nameof(PdfUnpackOptions.AssemblyOptions));
        Refused(() => PdfScratchStorage.In(string.Empty), "directory");
        Refused(() => PdfScratchStorage.From(null!), "openStream");

        static void Refused(Func<object> make, string name) =>
            make.Should().Throw<ArgumentException>().Which.ParamName.Should().Be(name);
    }

    [Fact]
    public void An_unpacker_takes_a_callback_over_its_options()
    {
        new PdfUnpacker(options => options.KeepCoverPages()).Options.Should().Be(new PdfUnpackOptions { CoverPages = PdfCoverPagePolicy.Keep });
        new PdfUnpacker(new() { MaxMembers = 3 }).Options.MaxMembers.Should().Be(3);
        new PdfUnpacker().Options.Should().BeSameAs(PdfUnpackOptions.Default);
        FluentActions.Invoking(() => new PdfUnpacker((Action<PdfUnpackOptionsBuilder>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("configure");
    }
}
