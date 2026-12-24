namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfUnpackOptions"/> a call at a time, from its defaults (<see cref="PdfUnpackOptions.CreateBuilder"/>)
/// or from an instance (<see cref="PdfUnpackOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfUnpackOptionsBuilder
{
    private PdfUnpackOptions _options;

    internal PdfUnpackOptionsBuilder(PdfUnpackOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfUnpackOptions.TitleField"/>.</summary>
    /// <param name="field">The field's key.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="field"/> is null or empty.</exception>
    public PdfUnpackOptionsBuilder TitleFrom(string field)
    {
        ArgumentException.ThrowIfNullOrEmpty(field);
        _options = _options with { TitleField = field };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.TitleField"/> to null: the members' descriptions.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder TitleFromDescription()
    {
        _options = _options with { TitleField = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.SignedMembers"/> to <see cref="PdfSignedMemberPolicy.AttachOriginal"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder AttachSignedOriginals()
    {
        _options = _options with { SignedMembers = PdfSignedMemberPolicy.AttachOriginal };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.SignedMembers"/> to <see cref="PdfSignedMemberPolicy.Refuse"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder RefuseSignedMembers()
    {
        _options = _options with { SignedMembers = PdfSignedMemberPolicy.Refuse };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.ImageMembers"/> to <see cref="PdfImageMemberPolicy.KeepAttached"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder KeepImagesAttached()
    {
        _options = _options with { ImageMembers = PdfImageMemberPolicy.KeepAttached };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.ImageMembers"/> to <see cref="PdfImageMemberPolicy.MakePages"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder MakeImagePages()
    {
        _options = _options with { ImageMembers = PdfImageMemberPolicy.MakePages };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.CoverPages"/> to <see cref="PdfCoverPagePolicy.Drop"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder DropCoverPages()
    {
        _options = _options with { CoverPages = PdfCoverPagePolicy.Drop };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.CoverPages"/> to <see cref="PdfCoverPagePolicy.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder KeepCoverPages()
    {
        _options = _options with { CoverPages = PdfCoverPagePolicy.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.MaxNestingDepth"/>.</summary>
    /// <param name="depth">The depth, 0 for none.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfUnpackOptions.MaxNestingDepth"/> refuses the value.</exception>
    public PdfUnpackOptionsBuilder CapNestingDepth(int depth)
    {
        _options = _options with { MaxNestingDepth = depth };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.MaxMembers"/>.</summary>
    /// <param name="count">The number of members, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfUnpackOptions.MaxMembers"/> refuses the value.</exception>
    public PdfUnpackOptionsBuilder CapMembers(int count)
    {
        _options = _options with { MaxMembers = count };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.MaxScratchLength"/>.</summary>
    /// <param name="bytes">The number of bytes, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfUnpackOptions.MaxScratchLength"/> refuses the value.</exception>
    public PdfUnpackOptionsBuilder CapScratchLength(long bytes)
    {
        _options = _options with { MaxScratchLength = bytes };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.ScratchStorage"/> to <see cref="PdfScratchStorage.TemporaryFiles"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfUnpackOptionsBuilder SpillIntoTemporaryFiles()
    {
        _options = _options with { ScratchStorage = PdfScratchStorage.TemporaryFiles };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.ScratchStorage"/> to files in <paramref name="directory"/>, as <see cref="PdfScratchStorage.In"/> does.</summary>
    /// <param name="directory">The directory, which exists.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is null or empty.</exception>
    public PdfUnpackOptionsBuilder SpillInto(string directory)
    {
        _options = _options with { ScratchStorage = PdfScratchStorage.In(directory) };
        return this;
    }

    /// <summary>Sets <see cref="PdfUnpackOptions.ScratchStorage"/> to streams the caller opens, as <see cref="PdfScratchStorage.From"/> does.</summary>
    /// <param name="openStream">Opens an empty stream that writes, reads and seeks, which the plan disposes.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="openStream"/> is null.</exception>
    public PdfUnpackOptionsBuilder SpillInto(Func<Stream> openStream)
    {
        _options = _options with { ScratchStorage = PdfScratchStorage.From(openStream) };
        return this;
    }

    /// <summary>Changes <see cref="PdfUnpackOptions.AssemblyOptions"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the assembly's options to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    public PdfUnpackOptionsBuilder AssembleWith(Action<PdfAssemblyOptionsBuilder> configure)
    {
        var assemblyOptions = PdfAssemblyOptionsBuilder.Apply(_options.AssemblyOptions, configure);
        _options = _options with { AssemblyOptions = assemblyOptions };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfUnpackOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfUnpackOptions Apply(PdfUnpackOptions options, Action<PdfUnpackOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfUnpackOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
