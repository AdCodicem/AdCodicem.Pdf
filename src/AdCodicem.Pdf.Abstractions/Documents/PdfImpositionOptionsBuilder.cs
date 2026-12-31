namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfImpositionOptions"/> a call at a time, from its defaults (<see cref="PdfImpositionOptions.CreateBuilder"/>)
/// or from an instance (<see cref="PdfImpositionOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfImpositionOptionsBuilder
{
    private PdfImpositionOptions _options;

    internal PdfImpositionOptionsBuilder(PdfImpositionOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfImpositionOptions.Layout"/> to a <see cref="PdfGridLayout"/> the pages fill row by row.</summary>
    /// <param name="columns">How many columns the grid has, from 1 to 100.</param>
    /// <param name="rows">How many rows it has, from 1 to 100.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="columns"/> or <paramref name="rows"/> is not from 1 to 100.</exception>
    public PdfImpositionOptionsBuilder AsGrid(int columns, int rows)
    {
        _options = _options with { Layout = PdfImpositionLayout.Grid(columns, rows) };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.Layout"/> to a <see cref="PdfGridLayout"/> the pages fill column by column.</summary>
    /// <param name="columns">How many columns the grid has, from 1 to 100.</param>
    /// <param name="rows">How many rows it has, from 1 to 100.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="columns"/> or <paramref name="rows"/> is not from 1 to 100.</exception>
    public PdfImpositionOptionsBuilder AsGridReadDown(int columns, int rows)
    {
        _options = _options with { Layout = PdfImpositionLayout.Grid(columns, rows, PdfGridOrder.Down) };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.Layout"/> to a <see cref="PdfBookletLayout"/>: sheets to print on both sides and fold.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder AsBooklet()
    {
        _options = _options with { Layout = PdfImpositionLayout.Booklet };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.Sheet"/> to a <see cref="PdfSheetFromPages"/>: the pages keep their size.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder OnSheetsFromPages()
    {
        _options = _options with { Sheet = PdfImpositionSheet.FromPages };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.Sheet"/> to a <see cref="PdfFixedSheet"/>: the pages are scaled to its cells.</summary>
    /// <param name="size">The size of the sheets, as it is: <see cref="PdfPageSize.Landscape"/> gives it lying.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="size"/> is null.</exception>
    public PdfImpositionOptionsBuilder OnSheets(PdfPageSize size)
    {
        _options = _options with { Sheet = PdfImpositionSheet.Of(size) };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.Margin"/>.</summary>
    /// <param name="points">The margin kept on each side of a sheet, in points, from 0 to 14,400.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is not from 0 to 14,400.</exception>
    public PdfImpositionOptionsBuilder KeepMargins(double points)
    {
        _options = _options with { Margin = points };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.CellSpacing"/>.</summary>
    /// <param name="points">The space between two cells, in points, from 0 to 14,400.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is not from 0 to 14,400.</exception>
    public PdfImpositionOptionsBuilder SpaceCells(double points)
    {
        _options = _options with { CellSpacing = points };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.Borders"/> to false: nothing is drawn around the pages.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder WithoutBorders()
    {
        _options = _options with { Borders = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.Borders"/> to true: a thin line is drawn around each page.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder DrawBorders()
    {
        _options = _options with { Borders = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.TurnPages"/> to true: a page is turned where it fills its cell better so.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder TurnPagesToFit()
    {
        _options = _options with { TurnPages = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.TurnPages"/> to false: no page is turned.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder KeepPagesUpright()
    {
        _options = _options with { TurnPages = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.FlattenAnnotations"/> to false: the sheets hold the links of the pages, and no other annotation.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder DropAnnotations()
    {
        _options = _options with { FlattenAnnotations = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfImpositionOptions.FlattenAnnotations"/> to true: the comments and stamps a printer shows are drawn on the sheets.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImpositionOptionsBuilder FlattenAnnotations()
    {
        _options = _options with { FlattenAnnotations = true };
        return this;
    }

    /// <summary>Changes <see cref="PdfImpositionOptions.SaveOptions"/>, from those this builder holds.</summary>
    /// <param name="configure">Sets the save options to change.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is null.</exception>
    /// <exception cref="ArgumentException"><see cref="PdfImpositionOptions.SaveOptions"/> refuses the options set.</exception>
    public PdfImpositionOptionsBuilder SaveWith(Action<PdfSaveOptionsBuilder> configure)
    {
        var saveOptions = PdfSaveOptionsBuilder.Apply(_options.SaveOptions, configure);
        _options = _options with { SaveOptions = saveOptions };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfImpositionOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfImpositionOptions Apply(PdfImpositionOptions options, Action<PdfImpositionOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfImpositionOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
