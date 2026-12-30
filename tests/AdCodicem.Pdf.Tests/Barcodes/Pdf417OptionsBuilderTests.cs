using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Tests.OptionsBuilders;
using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Testing;

namespace AdCodicem.Pdf.Tests.Barcodes;

public sealed class Pdf417OptionsBuilderTests() : OptionsBuilderTests<Pdf417Options, Pdf417OptionsBuilder>(
    new("CorrectAsNeeded", builder => builder.CorrectAsNeeded(), options => options with { Correction = new Pdf417CorrectionAsNeeded() }),
    new("CorrectAtLevel", builder => builder.CorrectAtLevel(6), options => options with { Correction = new Pdf417CorrectionAtLevel((Pdf417CorrectionLevel)6) }),
    new("InColumns", builder => builder.InColumns(4), options => options with { Columns = new Pdf417FixedColumns((Pdf417ColumnCount)4) }),
    new("ColumnsAsNeeded", builder => builder.ColumnsAsNeeded(), options => options with { Columns = new Pdf417ColumnsAsNeeded() }),
    new("Full", builder => builder.Full(), options => options with { IsCompact = false }),
    new("Compact", builder => builder.Compact(), options => options with { IsCompact = true }),
    new("DeclareEncoding", builder => builder.DeclareEncoding(), options => options with { DeclareEncoding = true }),
    new("LeaveEncodingUndeclared", builder => builder.LeaveEncodingUndeclared(), options => options with { DeclareEncoding = false }))
{
    protected override Pdf417OptionsBuilder Create() => Pdf417Options.CreateBuilder();

    protected override Pdf417Options Defaults => Pdf417Options.Default;

    protected override Pdf417OptionsBuilder ToBuilder(Pdf417Options options) => options.ToBuilder();

    protected override Pdf417Options Build(Pdf417OptionsBuilder builder) => builder.Build();

    [Fact]
    public void A_level_and_columns_no_code_has_are_refused_and_so_is_nothing_in_their_place()
    {
        FluentActions.Invoking(() => Create().CorrectAtLevel(9)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => Create().InColumns(0)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => new Pdf417FixedColumns((new Pdf417ColumnCount[1])[0])).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => Defaults with { Correction = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Correction");
        FluentActions.Invoking(() => Defaults with { Columns = null! }).Should().Throw<ArgumentNullException>().WithParameterName("Columns");
    }
}

/// <summary>What a level of correction owes as a value object.</summary>
public sealed class Pdf417CorrectionLevelContract : ValueObjectContract<Pdf417CorrectionLevel, int>
{
    /// <inheritdoc/>
    protected override IEnumerable<int> AcceptedValues => [0, 5, 8];

    /// <inheritdoc/>
    protected override IEnumerable<int> RejectedValues => [-1, 9, int.MaxValue];
}

/// <summary>What a number of columns owes as a value object.</summary>
public sealed class Pdf417ColumnCountContract : ValueObjectContract<Pdf417ColumnCount, int>
{
    /// <inheritdoc/>
    protected override IEnumerable<int> AcceptedValues => [1, 4, 30];

    /// <inheritdoc/>
    protected override IEnumerable<int> RejectedValues => [0, 31, -1, int.MinValue];
}
