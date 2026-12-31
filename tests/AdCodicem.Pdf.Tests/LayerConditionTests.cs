using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Layers;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;
using static AdCodicem.Pdf.Tests.LayeredDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a content waits on: one layer, several under a policy, or a visibility expression, on every state of the layers.</summary>
public sealed class LayerConditionTests
{
    /// <summary>The layers' names, by the bit that shows each in a state.</summary>
    private static readonly string[] Letters = ["A", "B", "C", "D"];

    [Fact]
    public void What_names_a_layer_waits_on_it()
    {
        using var document = Open(Declared);

        var condition = document.Condition(11)!;

        condition.Rule.Should().Be(PdfLayerRule.AnyShown);
        condition.Layers.Names().Should().Be("B");
        States(document, condition).Should().Equal(Expected(static state => state(1)));
        document.Condition(11).Should().BeSameAs(condition, "what many contents name is read once");
    }

    [Theory]
    [InlineData("<< /Type /XObject >>")]
    [InlineData("[10 0 R]")]
    [InlineData("null")]
    public void What_is_neither_a_layer_nor_a_membership_makes_no_optional_content(string value)
    {
        using var document = Open(Declared, (20, value));

        document.Condition(20).Should().BeNull();
        document.Condition(99).Should().BeNull();
    }

    [Fact]
    public void A_membership_written_in_place_is_one_all_the_same()
    {
        using var document = Open(Declared, (20, "[<< /Type /OCMD /OCGs 10 0 R >>]"));

        document.Layers.ConditionOf(document.GetObject(new PdfObjectId(20, 0)).AsArray()![0])!.Layers.Names().Should().Be("A");
    }

    [Theory]
    [InlineData("<< /Type /OCG /Name (Gone) >>")]
    [InlineData("<< /Type /OCMD >>")]
    [InlineData("<< /Type /OCMD /OCGs null >>")]
    [InlineData("<< /Type /OCMD /OCGs [] /P /AllOff >>")]
    [InlineData("<< /Type /OCMD /OCGs [null 99 0 R 30 0 R] /P /AnyOff >>")]
    [InlineData("<< /Type /OCMD /OCGs 31 0 R >>")]
    [InlineData("<< /Type /OCMD /VE [/Not 30 0 R] /OCGs 10 0 R >>")]
    [InlineData("<< /Type /OCMD /VE [/And [/Or null] 99 0 R] /OCGs 10 0 R >>")]
    public void What_waits_on_no_layer_of_the_document_is_shown(string value)
    {
        using var document = Open(Declared, (20, value), (30, "<< /Type /OCG /Name (Undeclared) >>"), (31, "31 0 R"));

        var condition = document.Condition(20)!;

        condition.Layers.Should().BeEmpty();
        States(document, condition).Should().OnlyContain(static shown => shown);
        document.Diagnostics.Where(static each => each.Code == PdfDiagnosticCode.LayerExpressionIgnored).Should().BeEmpty();
    }

    [Theory]
    [InlineData("", PdfLayerRule.AnyShown)]
    [InlineData("/P /AnyOn", PdfLayerRule.AnyShown)]
    [InlineData("/P /AllOn", PdfLayerRule.AllShown)]
    [InlineData("/P /AnyOff", PdfLayerRule.AnyHidden)]
    [InlineData("/P /AllOff", PdfLayerRule.AllHidden)]
    [InlineData("/P /Other", PdfLayerRule.AnyShown)]
    public void A_policy_holds_on_every_state_of_its_layers(string policy, PdfLayerRule rule)
    {
        using var document = Open(
            Declared,
            (20, $"<< /Type /OCMD /OCGs [10 0 R 12 0 R 13 0 R 10 0 R 99 0 R] {policy} >>"), (21, $"<< /Type /OCMD /OCGs 22 0 R {policy} >>"), (22, "[10 0 R 12 0 R 13 0 R]"),
            (23, $"<< /Type /OCMD /OCGs 11 0 R {policy} >>"), (24, $"<< /Type /OCMD /OCGs 22 0 R {policy} >>"));
        var expected = Expected(state =>
        {
            bool[] shown = [state(0), state(2), state(3)];
            return rule switch
            {
                PdfLayerRule.AllShown => shown.All(static each => each),
                PdfLayerRule.AnyHidden => shown.Any(static each => !each),
                PdfLayerRule.AllHidden => shown.All(static each => !each),
                _ => shown.Any(static each => each),
            };
        });

        foreach (var number in new[] { 20, 21, 24 })
        {
            var condition = document.Condition(number)!;
            condition.Rule.Should().Be(rule);
            condition.Layers.Names().Should().Be("ACD");
            States(document, condition).Should().Equal(expected);
        }

        States(document, document.Condition(23)!).Should().Equal(Expected(state => state(1) == rule is PdfLayerRule.AnyShown or PdfLayerRule.AllShown));
    }

    [Fact]
    public void An_expression_wins_over_the_policy_beside_it()
    {
        using var document = Open(Declared, (20, "<< /Type /OCMD /OCGs 13 0 R /VE [/Or 10 0 R [/And 11 0 R [/Not 12 0 R]] null] >>"));

        var condition = document.Condition(20)!;

        condition.Rule.Should().Be(PdfLayerRule.Expression);
        condition.Layers.Names().Should().Be("ABC");
        States(document, condition).Should().Equal(Expected(static state => state(0) || (state(1) && !state(2))));
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("[/And]")]
    [InlineData("[/Not]")]
    [InlineData("[/Not 11 0 R 12 0 R]")]
    [InlineData("[/Nor 11 0 R]")]
    [InlineData("[11 0 R /And]")]
    [InlineData("[/And 11 0 R 3]")]
    [InlineData("[/And 11 0 R [/Not 11 0 R 12 0 R]]")]
    [InlineData("[/Or 11 0 R 40 0 R]")]
    [InlineData("41 0 R")]
    [InlineData("42 0 R")]
    [InlineData("7")]
    public void What_is_no_expression_leaves_the_policy_and_is_reported_once(string expression)
    {
        using var document = Open(
            Declared, (20, $"<< /Type /OCMD /OCGs 10 0 R /VE {expression} >>"), (40, "[/And 12 0 R 40 0 R]"), (41, "[/Or 42 0 R]"), (42, "[/And [/Not 41 0 R] 12 0 R]"));

        var condition = document.Condition(20)!;
        _ = document.Condition(20);

        condition.Rule.Should().Be(PdfLayerRule.AnyShown);
        condition.Layers.Names().Should().Be("A");
        States(document, condition).Should().Equal(Expected(static state => state(0)));
        document.Diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.LayerExpressionIgnored);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("11 0 R")]
    [InlineData("50 0 R")]
    public void An_expression_that_is_absent_leaves_the_policy_unreported(string expression)
    {
        using var document = Open(Declared, (20, $"<< /Type /OCMD /OCGs 10 0 R /VE {expression} >>"), (50, "null"));

        document.Condition(20)!.Layers.Names().Should().Be("A");
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void An_expression_is_what_a_recursion_over_it_gives() =>
        Check.One(
            Config.QuickThrowOnFailure.WithMaxTest(300).WithReplay(0x5EED_1441UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true),
            Prop.ForAll<int, bool>(IsWhatARecursionGives));

    private static void IsWhatARecursionGives(int seed, bool mayLoop)
    {
        var script = new Expressions(new Random(seed), mayLoop);
        using var document = Open(Declared, script.Objects());

        // Asked in any order, each is the same: what one read of a shared part serves the others.
        foreach (var number in Enumerable.Range(0, Expressions.Count).OrderBy(number => (number * 7919) ^ seed))
        {
            var condition = document.Condition(Expressions.Membership + number)!;

            if (script.IsFaulty(number))
            {
                condition.Rule.Should().Be(PdfLayerRule.AnyShown, script.ToString());
                continue;
            }

            condition.Rule.Should().Be(PdfLayerRule.Expression, script.ToString());
            States(document, condition).Should().Equal(Expected(state => script.Evaluate(number, state) ?? true), script.ToString());
        }
    }

    /// <summary>Gives what each state of the four layers, a bit for each shown, says of <paramref name="condition"/>.</summary>
    private static List<bool> States(PdfDocument document, PdfLayerCondition condition) =>
    [
        .. Enumerable.Range(0, 16).Select(state =>
            new PdfLayerVisibility(document.Layers.Where(layer => (state >> Array.IndexOf(Letters, layer.Name) & 1) == 0)).Shows(condition)),
    ];

    private static List<bool> Expected(Func<Func<int, bool>, bool> says) =>
        [.. Enumerable.Range(0, 16).Select(state => says(layer => (state >> layer & 1) == 1))];

    /// <summary>Expressions that share parts, each an object of its own, and what a plain recursion says of them.</summary>
    private sealed class Expressions
    {
        public const int Count = 7;
        public const int Membership = 100;
        private const int First = 200;
        private readonly Part[] _parts;

        public Expressions(Random random, bool mayLoop)
        {
            _parts = new Part[Count];

            for (var i = 0; i < Count; i++)
            {
                _parts[i] = Make(random, mayLoop ? Count : i, 3);
            }
        }

        /// <summary>One element: a layer (0 to 3), a shared part (10 and up), nothing (-1), a layer not declared (-2), or an expression written in place.</summary>
        private sealed record Part(string Operator, List<Part> Operands, int Leaf);

        public (int, string)[] Objects() =>
        [
            (50, "<< /Type /OCG /Name (Undeclared) >>"),
            .. Enumerable.Range(0, Count).Select(static i => (Membership + i, $"<< /Type /OCMD /OCGs 10 0 R /VE {First + i} 0 R >>")),
            .. Enumerable.Range(0, Count).Select(i => (First + i, Written(_parts[i]))),
        ];

        public override string ToString() => string.Join('\n', Objects());

        public bool IsFaulty(int number) => IsFaulty(_parts[number], [number]);

        public bool? Evaluate(int number, Func<int, bool> shows) => Evaluate(_parts[number], shows);

        private static Part Make(Random random, int shared, int depth)
        {
            var name = random.Next(3) switch { 0 => "And", 1 => "Or", _ => "Not" };
            var operands = new List<Part>();

            for (var left = name == "Not" ? 1 : random.Next(1, 4); left > 0; left--)
            {
                operands.Add(random.Next(10) switch
                {
                    0 => new Part("", [], -1),
                    1 => new Part("", [], -2),
                    2 or 3 when shared > 0 => new Part("", [], 10 + random.Next(shared)),
                    4 or 5 when depth > 0 => Make(random, shared, depth - 1),
                    _ => new Part("", [], random.Next(4)),
                });
            }

            return new Part(name, operands, 0);
        }

        private static string Written(Part part)
        {
            if (part.Operator.Length == 0)
            {
                return part.Leaf switch { -1 => "null", -2 => "50 0 R", >= 10 => $"{First + part.Leaf - 10} 0 R", _ => $"{10 + part.Leaf} 0 R" };
            }

            var text = new StringBuilder("[/").Append(part.Operator);
            part.Operands.ForEach(operand => text.Append(' ').Append(Written(operand)));
            return text.Append(']').ToString();
        }

        /// <summary>Tells whether an expression reaches one that holds itself.</summary>
        private bool IsFaulty(Part part, int[] path) => part.Operator.Length > 0
            ? part.Operands.Exists(operand => IsFaulty(operand, path))
            : part.Leaf >= 10 && (path.Contains(part.Leaf - 10) || IsFaulty(_parts[part.Leaf - 10], [.. path, part.Leaf - 10]));

        private bool? Evaluate(Part part, Func<int, bool> shows)
        {
            if (part.Operator.Length == 0)
            {
                return part.Leaf switch { < 0 => null, >= 10 => Evaluate(_parts[part.Leaf - 10], shows), _ => shows(part.Leaf) };
            }

            var operands = part.Operands.Select(operand => Evaluate(operand, shows)).OfType<bool>().ToList();
            return operands.Count == 0 ? null : part.Operator switch
            {
                "And" => operands.All(static each => each),
                "Or" => operands.Any(static each => each),
                _ => !operands[0],
            };
        }
    }

    [Theory]
    [InlineData(PdfLayerRule.AnyShown, true, false)]
    [InlineData(PdfLayerRule.AllShown, false, false)]
    [InlineData(PdfLayerRule.AnyHidden, true, true)]
    [InlineData(PdfLayerRule.AllHidden, false, true)]
    public void A_condition_a_caller_makes_joins_its_layers_by_its_rule(PdfLayerRule rule, bool shownWhereOneIs, bool shownWhereNoneIs)
    {
        var (one, other) = (new PdfLayer(new PdfObjectId(1, 0), "One"), new PdfLayer(new PdfObjectId(2, 0), "Two"));
        var condition = new PdfLayerCondition(rule, one, other);

        condition.Rule.Should().Be(rule);
        condition.Layers.Should().Equal(one, other);
        new PdfLayerVisibility(one).Shows(condition).Should().Be(shownWhereOneIs);
        new PdfLayerVisibility(one, other).Shows(condition).Should().Be(shownWhereNoneIs);
        new PdfLayerVisibility(one, other).Shows(new PdfLayerCondition(rule)).Should().BeTrue("it waits on nothing");
    }

    [Fact]
    public void A_condition_read_before_a_change_still_says_what_it_said()
    {
        using var document = Open($"{Declared} /D << /OFF [10 0 R] >>", (20, "<< /Type /OCMD /OCGs [10 0 R 11 0 R] /P /AllOn >>"), (21, "<< /Type /OCMD /OCGs 11 0 R >>"),
            (22, "<< /Type /OCMD /OCGs [] >>"), (23, "<< /Type /OCMD /OCGs 25 0 R >>"), (24, "<< /Type /OCMD /OCGs 25 0 R >>"), (25, "[12 0 R 13 0 R]"));
        var before = document.Condition(20)!;

        document.SetObject(new PdfObjectId(20, 0), document.GetObject(new PdfObjectId(21, 0)));
        var after = document.Condition(20)!;
        var visibility = document.Layers.VisibilityFor(PdfLayerEvent.View);

        after.Layers.Names().Should().Be("B");
        before.Layers.Names().Should().Be("AB");
        before.Layers.Should().BeSameAs(before.Layers);
        new PdfLayerCondition(PdfLayerRule.AnyShown).Layers.Should().BeEmpty();
        document.Condition(22)!.Layers.Should().BeEmpty();
        document.Condition(23)!.Should().NotBeSameAs(document.Condition(24));
        document.Condition(23)!.Layers.Should().BeSameAs(document.Condition(24)!.Layers, "both name one list");
        visibility.Shows(after).Should().BeTrue();
        visibility.Shows(before).Should().BeFalse();
        visibility.Shows(after).Should().BeTrue("each is judged by its own table");
    }
}
