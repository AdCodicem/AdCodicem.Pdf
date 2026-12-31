using System.Reflection;
using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

/// <summary>Every options record of the packages has its builder, and every builder its tests (ADR 69).</summary>
public class OptionsBuilderCoverageTests
{
    /// <summary>The records a caller sets a property of that are no options: add one here only where ADR 69 asks no builder.</summary>
    private static readonly Type[] NoOptions =
    [
        typeof(PdfDestination),
        typeof(PdfOpenParameters),
        typeof(PdfOutlineItem),

        // What one operator sets, said in an initializer: a value, as a color is.
        typeof(PdfGraphicsState),

        // Where a mark stands, which the verbs of its builder set.
        typeof(PdfMarkPlace),

        // Where a free text points, which the verbs of its builder set.
        typeof(PdfCalloutFreeText),

        // A piece of a case file, a value as an entry of an outline is: its number, its pages and its title.
        typeof(PdfPiece),

        // What a text style's font asks of its families, which the verbs of the style's builder set.
        typeof(PdfFamilyTextFont),

        // What a portfolio holds, which a file gives and no caller sets.
        typeof(PdfPortfolioField),
        typeof(PdfPortfolioValue),
        typeof(PdfPortfolioText),
        typeof(PdfPortfolioNumber),
        typeof(PdfPortfolioDate),

        // What a document says of a layer, which a file gives: only what stands in for a document sets it.
        typeof(PdfLayerUsage),

        // What an imposition's plan says of a sheet, which no caller sets.
        typeof(PdfImposedCell),
        typeof(PdfImposedPage),
        typeof(PdfBlankCell),
    ];

    public static TheoryData<Type> OptionsRecords() =>
        new(new[] { typeof(IPdfDocument).Assembly, typeof(PdfDocument).Assembly, typeof(Pdf.Barcodes.Barcode).Assembly }.SelectMany(assembly => assembly.GetExportedTypes())
            .Where(type => !(type.IsAbstract && !type.IsSealed)) // The base of a closed record is built as one of its cases.
            .Where(type => type.Name.EndsWith("Options", StringComparison.Ordinal) || type.Name.EndsWith("Limits", StringComparison.Ordinal)
                || (type.GetMethod("<Clone>$") is not null
                && type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Any(property => property.GetSetMethod() is not null && !IsPositional(property))))
            .Except(NoOptions));

    [Fact]
    public void The_options_records_are_found()
    {
        OptionsRecords().Select(row => row.Data).Should().HaveCountGreaterThanOrEqualTo(11).And.Contain(typeof(PdfReaderOptions));
    }

    [Theory]
    [MemberData(nameof(OptionsRecords))]
    public void Every_options_record_has_a_builder_and_the_tests_of_its_verbs(Type options)
    {
        var builder = options.Assembly.GetType(options.FullName + "Builder");

        builder.Should().NotBeNull($"{options.Name} ships with its builder, {options.Name}Builder (ADR 69)");
        builder!.IsSealed.Should().BeTrue();
        builder.GetConstructors().Should().BeEmpty("a builder comes from CreateBuilder or ToBuilder");
        builder.GetMethod("Build", []).Should().NotBeNull().And.Subject.ReturnType.Should().Be(options);
        options.GetMethod("ToBuilder", []).Should().NotBeNull().And.Subject.ReturnType.Should().Be(builder);
        options.GetMethods(BindingFlags.Public | BindingFlags.Static).Where(method => method.Name == "CreateBuilder")
            .Should().NotBeEmpty().And.OnlyContain(method => method.ReturnType == builder);

        var tests = typeof(OptionsBuilderTests<,>).MakeGenericType(options, builder);
        typeof(OptionsBuilderCoverageTests).Assembly.GetTypes()
            .Should().Contain(type => type.IsSubclassOf(tests), $"a class derived from OptionsBuilderTests holds the verbs of {builder.Name}");
    }

    /// <summary>Tells whether a constructor of the record takes the property: a finding or an entry gives what it holds so.</summary>
    private static bool IsPositional(PropertyInfo property) =>
        property.DeclaringType!.GetConstructors()
            .Any(constructor => constructor.GetParameters().Any(parameter => string.Equals(parameter.Name, property.Name, StringComparison.OrdinalIgnoreCase)));
}
