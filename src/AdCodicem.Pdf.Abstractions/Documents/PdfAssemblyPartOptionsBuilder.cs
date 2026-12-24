using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfAssemblyPartOptions"/> a call at a time, from its defaults
/// (<see cref="PdfAssemblyPartOptions.CreateBuilder"/>) or from an instance
/// (<see cref="PdfAssemblyPartOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfAssemblyPartOptionsBuilder
{
    private PdfAssemblyPartOptions _options;

    internal PdfAssemblyPartOptionsBuilder(PdfAssemblyPartOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Pages"/>.</summary>
    /// <param name="pages">
    /// The pages, in the order the selection names them: <c>Take(0..3, 5, ^1)</c>, or
    /// <c>Take(PdfPageSelection.Parse("1-3,6,z"))</c>.
    /// </param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfAssemblyPartOptions.Pages"/> refuses the value.</exception>
    public PdfAssemblyPartOptionsBuilder Take(params PdfPageSelection pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _options = _options with { Pages = pages };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Pages"/> to null: every page.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder TakeEveryPage()
    {
        _options = _options with { Pages = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Title"/>.</summary>
    /// <param name="title">The title.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="title"/> is null.</exception>
    public PdfAssemblyPartOptionsBuilder Titled(string title)
    {
        ArgumentNullException.ThrowIfNull(title);
        _options = _options with { Title = title };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Title"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder WithoutTitle()
    {
        _options = _options with { Title = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Names"/>, in place of any given before.</summary>
    /// <param name="names">The names the part was known by, beside its own file name: file names, or relative paths.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfAssemblyPartOptions.Names"/> refuses a name.</exception>
    public PdfAssemblyPartOptionsBuilder KnownAs(params IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        _options = _options with { Names = names };
        return this;
    }

    /// <summary>Empties <see cref="PdfAssemblyPartOptions.Names"/>: the part answers to its own file name alone.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder WithoutOtherNames()
    {
        _options = _options with { Names = [] };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Outline"/> to <see cref="PdfOutlinePlacement.Nest"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder NestOutline()
    {
        _options = _options with { Outline = PdfOutlinePlacement.Nest };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Outline"/> to <see cref="PdfOutlinePlacement.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder KeepOutline()
    {
        _options = _options with { Outline = PdfOutlinePlacement.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.Outline"/> to <see cref="PdfOutlinePlacement.Drop"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder DropOutline()
    {
        _options = _options with { Outline = PdfOutlinePlacement.Drop };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.LabelPrefix"/>.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is null.</exception>
    public PdfAssemblyPartOptionsBuilder PrefixLabels(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        _options = _options with { LabelPrefix = prefix };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.LabelPrefix"/> to null.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder WithoutLabelPrefix()
    {
        _options = _options with { LabelPrefix = null };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.FieldGroupName"/>.</summary>
    /// <param name="name">The name.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <see cref="PdfAssemblyPartOptions.FieldGroupName"/> refuses the value.
    /// </exception>
    public PdfAssemblyPartOptionsBuilder GroupFieldsUnder(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        _options = _options with { FieldGroupName = name };
        return this;
    }

    /// <summary>Sets <see cref="PdfAssemblyPartOptions.FieldGroupName"/> to null: the default name.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAssemblyPartOptionsBuilder WithoutFieldGroupName()
    {
        _options = _options with { FieldGroupName = null };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfAssemblyPartOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfAssemblyPartOptions Apply(
        PdfAssemblyPartOptions options, Action<PdfAssemblyPartOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfAssemblyPartOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
