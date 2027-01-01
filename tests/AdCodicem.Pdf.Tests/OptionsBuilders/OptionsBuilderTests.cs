using System.Collections;
using System.Reflection;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Html;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Tests.OptionsBuilders;

/// <summary>
/// What every builder of an options record owes (ADR 69), held over the table of its verbs each derived class gives.
/// <see cref="OptionsBuilderCoverageTests"/> asks for a derived class for every options record.
/// </summary>
/// <typeparam name="TOptions">The options record.</typeparam>
/// <typeparam name="TBuilder">Its builder.</typeparam>
public abstract class OptionsBuilderTests<TOptions, TBuilder>
    where TOptions : class
    where TBuilder : class
{
    private static readonly PropertyInfo[] Properties =
        [.. typeof(TOptions).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetSetMethod() is not null)];

    /// <summary>What a builder must carry: the internal properties a repair sets too.</summary>
    private static readonly PropertyInfo[] Carried =
        [.. typeof(TOptions).GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Where(property => property.SetMethod is not null)];

    /// <summary>The verbs, one row a method of the builder.</summary>
    private readonly Verb[] _verbs;

    protected OptionsBuilderTests(params Verb[] verbs) => _verbs = verbs;

    /// <summary>The builder <c>CreateBuilder</c> gives.</summary>
    protected abstract TBuilder Create();

    /// <summary>The options a caller starts from without a builder.</summary>
    protected abstract TOptions Defaults { get; }

    /// <summary>The values of a policy left to the record, by property and name, where the standard or the record refuses them.</summary>
    protected virtual IReadOnlyCollection<(string Property, object Value)> LeftToTheRecord => [];

    /// <summary>The properties whose null no verb goes back to: it says that nothing was named, and another value says none is wanted.</summary>
    protected virtual IReadOnlyCollection<string> NullsLeftToTheRecord => [];

    protected abstract TBuilder ToBuilder(TOptions options);

    protected abstract TOptions Build(TBuilder builder);

    [Fact]
    public void A_builder_starts_from_the_defaults_or_from_the_options_it_is_made_of()
    {
        AssertSame(Build(Create()), Defaults, "CreateBuilder");

        foreach (var options in Starts())
        {
            AssertSame(Build(ToBuilder(options)), options, "ToBuilder");
        }
    }

    [Fact]
    public void Each_verb_changes_what_it_names_and_nothing_else_whatever_the_options_it_starts_from()
    {
        foreach (var verb in _verbs)
        {
            foreach (var start in Starts().Where(verb.IsTaken))
            {
                var builder = ToBuilder(start);

                verb.Call(builder).Should().BeSameAs(builder, $"{verb.Name} gives the builder back, to chain another call");
                AssertSame(Build(builder), verb.Expected(start), verb.Name);
            }
        }
    }

    [Fact]
    public void What_a_builder_built_stays_as_it_was_when_the_builder_goes_on()
    {
        var builder = Create();
        var built = Build(builder);

        foreach (var verb in _verbs)
        {
            verb.Call(builder);
        }

        AssertSame(built, Defaults, "Build");
    }

    [Fact]
    public void Every_method_of_the_builder_is_one_of_the_verbs_and_returns_the_builder()
    {
        var methods = Methods().Where(method => method.Name != "Build").ToArray();

        _verbs.Select(verb => verb.Name).Distinct().Should().BeEquivalentTo(methods.Select(method => method.Name).Distinct());

        // The builder of options with no setting yet has no verb.
        methods.CountBy(method => method.Name).Should().NotContain(
            overloads => _verbs.Count(verb => verb.Name == overloads.Key) < overloads.Value,
            "each overload is called once at least, and a verb that takes a named value once for each");
        methods.Should().NotContain(method => method.ReturnType != typeof(TBuilder));
    }

    [Fact]
    public void No_verb_takes_null_a_verb_of_its_own_goes_back_instead()
    {
        var nullability = new NullabilityInfoContext();

        foreach (var method in Methods())
        {
            foreach (var parameter in method.GetParameters())
            {
                nullability.Create(parameter).ReadState.Should().Be(NullabilityState.NotNull, $"{method.Name} takes no null {parameter.Name} (ADR 69)");
            }

            if (method.GetParameters() is [{ ParameterType.IsValueType: false } argument])
            {
                FluentActions.Invoking(() => method.Invoke(Create(), [null]))
                    .Should().Throw<TargetInvocationException>($"{method.Name} refuses null").WithInnerExceptionExactly<ArgumentNullException>()
                    .Which.ParamName.Should().BeOneOf([argument.Name, "value"], "the verb names its argument, or the record its value");
            }
        }
    }

    [Fact]
    public void Every_property_has_a_verb_that_changes_it_and_one_for_each_value_of_a_policy()
    {
        foreach (var property in Properties)
        {
            var given = Starts()
                .SelectMany(start => _verbs.Where(verb => verb.IsTaken(start)).Select(verb => (Before: property.GetValue(start), After: property.GetValue(Build(verb.Call(ToBuilder(start)))))))
                .Where(change => !Same(change.Before, change.After))
                .Select(change => change.After)
                .ToArray();

            given.Should().NotBeEmpty($"a verb of {typeof(TBuilder).Name} sets {property.Name} (ADR 69)");

            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            var left = LeftToTheRecord.Where(value => value.Property == property.Name).Select(value => value.Value).ToList();
            Values(type).Except(left).Except(given).Should().BeEmpty($"{typeof(TBuilder).Name} has a verb for each value of {property.Name} (ADR 69)");
            Cases(type).Except(given.Concat(left).OfType<object>().Select(value => value.GetType())).Should().BeEmpty($"{typeof(TBuilder).Name} has a verb for each case of {property.Name} (ADR 69)");
        }
    }

    [Fact]
    public void Every_property_that_may_be_null_has_a_verb_that_goes_back_to_it()
    {
        var nullability = new NullabilityInfoContext();

        foreach (var property in Properties.Where(property => nullability.Create(property).ReadState == NullabilityState.Nullable && !NullsLeftToTheRecord.Contains(property.Name)))
        {
            Starts().Where(start => property.GetValue(start) is not null)
                .SelectMany(start => _verbs.Where(verb => verb.IsTaken(start)).Select(verb => property.GetValue(Build(verb.Call(ToBuilder(start))))))
                .Should().Contain((object?)null, $"a verb of {typeof(TBuilder).Name} takes {property.Name} back (ADR 69)");
        }
    }

    /// <summary>The builder's own methods, and those it has of a base builder of ours, but for those that refuse a caller as it compiles.</summary>
    private static IEnumerable<MethodInfo> Methods() =>
        typeof(TBuilder).GetMethods(BindingFlags.Public | BindingFlags.Instance).Where(method => method.DeclaringType != typeof(object) && method.GetCustomAttribute<ObsoleteAttribute>() is null);

    /// <summary>The defaults, and what each verb makes of them: a verb that sets a default shows on the others.</summary>
    private IEnumerable<TOptions> Starts() => _verbs.Select(verb => verb.Expected(Defaults)).Prepend(Defaults);

    /// <summary>The values a policy has: an enumeration's, a boolean's, or the named ones of a value object.</summary>
    private static IEnumerable<object> Values(Type type) =>
        type.IsEnum ? Enum.GetValues(type).Cast<object>()
        : type == typeof(bool) ? [true, false]
        : type == typeof(PdfPageLabelPlan) ? [PdfPageLabelPlan.Keep, PdfPageLabelPlan.Continuous, PdfPageLabelPlan.PerPart]
        : type.Assembly != typeof(TOptions).Assembly ? []
        : type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.FieldType == type).Select(field => field.GetValue(null)!);

    /// <summary>The cases of a closed record.</summary>
    private static IEnumerable<Type> Cases(Type type) =>
        type.IsAbstract && !type.IsInterface && type.Assembly == typeof(TOptions).Assembly
            ? type.Assembly.GetTypes().Where(candidate => !candidate.IsAbstract && candidate.IsSubclassOf(type))
            : [];

    protected static void AssertSame(TOptions actual, TOptions expected, string verb)
    {
        foreach (var property in Carried)
        {
            Same(property.GetValue(actual), property.GetValue(expected))
                .Should().BeTrue($"{verb} leaves {property.Name} at {property.GetValue(expected) ?? "null"}, not {property.GetValue(actual) ?? "null"}");
        }
    }

    private static bool Same(object? left, object? right) => (left, right) switch
    {
        (ReadOnlyMemory<byte> first, ReadOnlyMemory<byte> second) => first.Span.SequenceEqual(second.Span),
        (IEnumerable first and not string, IEnumerable second) => Same(first.Cast<object>().ToArray(), second.Cast<object>().ToArray()),
        (KeyValuePair<PdfScript, IReadOnlyList<PdfFontFamily>> first, KeyValuePair<PdfScript, IReadOnlyList<PdfFontFamily>> second) =>
            first.Key == second.Key && Same(first.Value, second.Value),
        (HtmlResourceOptions first, HtmlResourceOptions second) => Same(first.Places, second.Places),
        (PdfHyphenationPatterns first, PdfHyphenationPatterns second) =>
            (first.Language, first.MinimumBefore, first.MinimumAfter, first.Trie.NodeCount) == (second.Language, second.MinimumBefore, second.MinimumAfter, second.Trie.NodeCount),
        (PdfFontData first, PdfFontData second) => Same(first.Bytes, second.Bytes) && first.Options == second.Options,
        _ => Equals(left, right),
    };

    private static bool Same(object[] left, object[] right) => left.Length == right.Length && left.Zip(right).All(pair => Same(pair.First, pair.Second));

    /// <summary>A method of the builder, called with a value other than the default, and what it makes of any options.</summary>
    protected sealed record Verb(string Name, Func<TBuilder, TBuilder> Call, Func<TOptions, TOptions> Expected)
    {
        /// <summary>Whether the options take it: false where the builder refuses it for what they hold, which a test of its own says.</summary>
        public Func<TOptions, bool> IsTaken { get; init; } = static _ => true;
    }
}
