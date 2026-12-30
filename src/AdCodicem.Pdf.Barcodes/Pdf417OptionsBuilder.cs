using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Builds <see cref="Pdf417Options"/> a call at a time, from their defaults (<see cref="Pdf417Options.CreateBuilder"/>) or from an instance
/// (<see cref="Pdf417Options.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class Pdf417OptionsBuilder
{
    private Pdf417Options _options;

    internal Pdf417OptionsBuilder(Pdf417Options options) => _options = options;

    /// <summary>Corrects at the level the standard recommends for the length of the content, where there is room: a <see cref="Pdf417CorrectionAsNeeded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public Pdf417OptionsBuilder CorrectAsNeeded()
    {
        _options = _options with { Correction = new Pdf417CorrectionAsNeeded() };
        return this;
    }

    /// <summary>Corrects at a level: a <see cref="Pdf417CorrectionAtLevel"/>.</summary>
    /// <param name="level">The level, 0 to 8; one higher than recommended, for a code that may be damaged.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjects.ValueObjectException"><paramref name="level"/> is not from 0 to 8.</exception>
    public Pdf417OptionsBuilder CorrectAtLevel(int level)
    {
        _options = _options with { Correction = new Pdf417CorrectionAtLevel(Pdf417CorrectionLevel.Create(level)) };
        return this;
    }

    /// <summary>Makes the code about twice as wide as it is high: a <see cref="Pdf417ColumnsAsNeeded"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public Pdf417OptionsBuilder ColumnsAsNeeded()
    {
        _options = _options with { Columns = new Pdf417ColumnsAsNeeded() };
        return this;
    }

    /// <summary>Sets how many columns of codewords the code has: a <see cref="Pdf417FixedColumns"/>.</summary>
    /// <param name="columns">How many columns of codewords, 1 to 30: few for a tall code, many for a wide one.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ValueObjects.ValueObjectException"><paramref name="columns"/> is not from 1 to 30.</exception>
    public Pdf417OptionsBuilder InColumns(int columns)
    {
        _options = _options with { Columns = new Pdf417FixedColumns(Pdf417ColumnCount.Create(columns)) };
        return this;
    }

    /// <summary>Writes the rows whole: <see cref="Pdf417Options.IsCompact"/> is false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public Pdf417OptionsBuilder Full()
    {
        _options = _options with { IsCompact = false };
        return this;
    }

    /// <summary>Leaves the end of the rows out: <see cref="Pdf417Options.IsCompact"/> is true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public Pdf417OptionsBuilder Compact()
    {
        _options = _options with { IsCompact = true };
        return this;
    }

    /// <summary>Has a text that is not all ASCII say that it is in UTF-8: <see cref="Pdf417Options.DeclareEncoding"/> is true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public Pdf417OptionsBuilder DeclareEncoding()
    {
        _options = _options with { DeclareEncoding = true };
        return this;
    }

    /// <summary>Leaves readers to guess the encoding of a text: <see cref="Pdf417Options.DeclareEncoding"/> is false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public Pdf417OptionsBuilder LeaveEncodingUndeclared()
    {
        _options = _options with { DeclareEncoding = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public Pdf417Options Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of the defaults.</summary>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static Pdf417Options Apply(Action<Pdf417OptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = Pdf417Options.CreateBuilder();
        configure(builder);
        return builder.Build();
    }
}
