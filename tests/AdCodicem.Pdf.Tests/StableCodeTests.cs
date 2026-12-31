using System.Reflection;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;
using AdCodicem.ValueObjects;
using AwesomeAssertions;
using Xunit;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The diagnostic codes, operation codes and validation rule identifiers as value objects (ADR 65): the shape a code takes,
/// the named values the library reports, and the internal constants a switch and a test attribute take in their place.
/// </summary>
public sealed class StableCodeTests
{
    public static TheoryData<string> WellFormed => ["mine", "caller.code", "xref.offset-adjusted", "a1.b-2.c3", "object-stream.member-moved"];

    public static TheoryData<string> Malformed =>
    [
        "Xref.rebuilt", "xref..rebuilt", ".xref", "xref.", "-xref", "xref-", "xref.-a", "xref.a-", "xref.a--b", "xref rebuilt",
        "xref_rebuilt", "xref.é", "xref.rebuilt\n", new string('a', 65),
    ];

    [Theory]
    [MemberData(nameof(WellFormed))]
    public void A_code_is_lowercase_segments_separated_by_periods(string value)
    {
        PdfDiagnosticCode.Create(value).Value.Should().Be(value);
        PdfOperationCode.Create(value).Value.Should().Be(value);
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void A_code_of_another_shape_is_refused(string value)
    {
        FluentActions.Invoking(() => PdfDiagnosticCode.Create(value)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfOperationCode.Create(value)).Should().Throw<ValueObjectException>();
        PdfDiagnosticCode.TryCreate(value, out _).Should().BeFalse();
    }

    [Fact]
    public void An_empty_code_is_refused()
    {
        FluentActions.Invoking(() => PdfDiagnosticCode.Create(string.Empty)).Should().Throw<ValueObjectException>();
        FluentActions.Invoking(() => PdfOperationCode.Create(string.Empty)).Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void Every_code_the_library_reports_is_a_family_and_a_name()
    {
        string[] codes =
        [
            .. PdfDiagnosticCode.KnownValues.Select(code => code.Value),
            .. PdfOperationCode.KnownValues.Select(code => code.Value),
            .. PdfValidationRuleId.KnownValues.Select(id => id.Value),
        ];

        codes.Should().OnlyContain(code => code.Contains('.') && StableCode.IsWellFormed(code));
        codes.Should().OnlyHaveUniqueItems("a code names one thing: an operation's codes and a rule's identifiers are disjoint from the reader's codes");
        string[] families = ["assembly.", "outline.", "image.", "split.", "link.", "annotate.", "flatten.", "stamp.", "geometry.", "portfolio.", "limit.portfolio-", "signature.", "usage-rights.", "xfa.", "optional-content."];
        PdfOperationCode.KnownValues.Should().OnlyContain(code => families.Any(family => code.Value.StartsWith(family, StringComparison.Ordinal)));
    }

    [Fact]
    public void The_named_diagnostic_codes_are_the_internal_constants()
    {
        Named(typeof(PdfDiagnosticCode)).Should().Equal(Constants(typeof(PdfDiagnosticCodes)));
        PdfDiagnosticCode.KnownValues.Should().HaveCount(Constants(typeof(PdfDiagnosticCodes)).Count);
    }

    [Fact]
    public void The_named_operation_codes_are_the_internal_constants()
    {
        Named(typeof(PdfOperationCode)).Should().Equal(Constants(typeof(PdfOperationCodes)));
        PdfOperationCode.KnownValues.Should().HaveCount(Constants(typeof(PdfOperationCodes)).Count);
    }

    [Fact]
    public void The_named_rule_identifiers_are_the_internal_constants()
    {
        Named(typeof(PdfValidationRuleId)).Should().Equal(Constants(typeof(PdfValidationRuleIds)));
        PdfValidationRuleId.KnownValues.Should().HaveCount(Constants(typeof(PdfValidationRuleIds)).Count);
    }

    [Theory]
    [MemberData(nameof(WellFormed))]
    public void A_rule_identifier_takes_the_shape_of_a_code(string value)
    {
        PdfValidationRuleId.Create(value).Value.Should().Be(value);
    }

    [Theory]
    [MemberData(nameof(Malformed))]
    public void A_rule_identifier_of_another_shape_is_refused(string value)
    {
        FluentActions.Invoking(() => PdfValidationRuleId.Create(value)).Should().Throw<ValueObjectException>();
        PdfValidationRuleId.TryCreate(value, out _).Should().BeFalse();
    }

    [Fact]
    public void An_empty_rule_identifier_is_refused()
    {
        FluentActions.Invoking(() => PdfValidationRuleId.Create(string.Empty)).Should().Throw<ValueObjectException>();
    }

    [Fact]
    public void Rule_identifiers_compare_ordinally_by_their_value()
    {
        PdfValidationRuleId.Create("file.eof-missing").Should().Be(PdfValidationRuleId.FileEofMissing);
        PdfValidationRuleId.FileEofMissing.ToString().Should().Be("file.eof-missing");
    }

    [Fact]
    public void A_limit_code_is_one_under_which_a_guard_reached_is_reported()
    {
        PdfDiagnosticCode.LimitObject.IsLimit.Should().BeTrue();
        PdfDiagnosticCode.LimitTrailer.IsLimit.Should().BeTrue();
        PdfDiagnosticCode.XRefRebuilt.IsLimit.Should().BeFalse();
        PdfDiagnosticCode.Create("limit").IsLimit.Should().BeFalse();
    }

    [Fact]
    public void Codes_compare_ordinally_by_their_value()
    {
        PdfDiagnosticCode.Create("xref.rebuilt").Should().Be(PdfDiagnosticCode.XRefRebuilt);
        PdfDiagnosticCode.XRefRebuilt.ToString().Should().Be("xref.rebuilt");
        PdfOperationCode.Create("assembly.link-removed").Should().Be(PdfOperationCode.LinkRemoved);
    }

    /// <summary>The named values of a value object, by name, each with its value.</summary>
    private static List<(string Name, string Value)> Named(Type type) =>
        [.. type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.FieldType == type && field.IsInitOnly)
            .Select(field => (field.Name, field.GetValue(null)!.ToString()!))
            .OrderBy(pair => pair.Name, StringComparer.Ordinal)];

    /// <summary>The constants of an internal catalog, by name, each with its value.</summary>
    private static List<(string Name, string Value)> Constants(Type type) =>
        [.. type.GetFields(BindingFlags.NonPublic | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (field.Name, (string)field.GetRawConstantValue()!))
            .OrderBy(pair => pair.Name, StringComparer.Ordinal)];
}
