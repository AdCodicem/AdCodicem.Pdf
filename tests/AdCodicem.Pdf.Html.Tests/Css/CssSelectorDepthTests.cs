using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>How deep selectors may be within each other, and that no depth takes the stack.</summary>
public sealed class CssSelectorDepthTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(32)]
    [InlineData(40)]
    public void Selectors_within_each_other_are_read_to_the_limit_and_warned_of_past_it(int limit)
    {
        var bed = new SelectorBed(string.Empty, maxDepth: limit);

        bed.Parse(Nest(":not(", limit)).Should().NotBeNull();
        bed.Findings.All.Should().BeEmpty();
        bed.Parse("p," + Nest(":not(", limit + 1)).Should().BeNull();
        bed.Parse(Nest(":nth-child(1 of ", 100_000)).Should().BeNull();

        bed.Findings.All.Should().HaveCount(2).And.OnlyContain(finding =>
            finding.Code == PdfDiagnosticCode.LimitSelectorDepth && finding.Severity == PdfDiagnosticSeverity.Warning && finding.Message.Contains("PdfRenderLimits.MaxSelectorDepth "));
        bed.Parse(Nest(":not(", limit)).Should().NotBeNull("what was read before counts no more");
    }

    [Fact]
    public void What_is_too_deep_is_dropped_alone_where_a_list_forgives_and_never_makes_a_selector_match_more()
    {
        var bed = new SelectorBed("<p><b></b>", maxDepth: 3);

        bed.Ids(":is(b, :is(:is(:is(p))))").Should().Be("b");
        bed.Ids(":is(b, p:not(:is(:is(p))))").Should().Be("b", "a negation of nothing would match");
        bed.Ids(":is(p, :nth-child(1 of :is(b, :is(:is(p)))))").Should().Be("p", "an element would have another place");
        bed.Findings.All.Select(finding => finding.Code).Should().HaveCount(3).And.AllBeEquivalentTo(PdfDiagnosticCode.LimitSelectorDepth);
    }

    [Theory]
    [InlineData(":not(", "p")]
    [InlineData(":is(", "p")]
    [InlineData(":nth-last-child(1 of ", "p")]
    public void A_limit_lifted_takes_no_stack_and_reads_as_deep_as_any_browser(string function, string ids)
    {
        var bed = new SelectorBed("<p id=p>", int.MaxValue, int.MaxValue);
        var found = string.Empty;
        var thread = new Thread(
            () =>
            {
                found = bed.Ids("p" + Nest(function, CssSelectorParser.MostNested));
                bed.Parse(Nest(function, CssSelectorParser.MostNested + 1));
            },
            256 * 1024);

        thread.Start();
        thread.Join();

        found.Should().Be(ids);
        bed.Findings.All.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.CssSelectorUnsupported);
    }

    [Fact]
    public void Selectors_as_deep_as_those_written_are_read_by_the_thread_of_the_caller()
    {
        var bed = new SelectorBed(string.Empty);

        bed.Parse(":is(:is(:unknown))").Should().NotBeNull();
        bed.Parse(string.Join(',', Enumerable.Repeat(":is(:unknown)", OwnStack.MostShared))).Should().NotBeNull("it is long, and may not be deep");

        bed.Findings.Threads.Distinct().Should().Equal(Environment.CurrentManagedThreadId);
    }

    [Fact]
    public void A_caller_with_no_stack_left_is_given_another()
    {
        var bed = new SelectorBed("<p>", maxSteps: 1);
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        bed.Parse("p")!.ForEach(selector => index.Add(selector, rule: 0));
        var caller = 0;
        var thread = new Thread(
            () => AtTheEnd(() =>
            {
                caller = Environment.CurrentManagedThreadId;
                bed.Parse(":is(:unknown)");
                var matcher = bed.Matcher();

                for (var asked = 0; asked < 10; asked++)
                {
                    index.Match(matcher, bed.Tree.Count - 1, []);
                }
            }),
            256 * 1024);

        thread.Start();
        thread.Join();

        bed.Findings.All.Select(finding => finding.Code).Should().Equal(PdfDiagnosticCode.CssSelectorUnsupported, PdfDiagnosticCode.LimitSelectorCost);
        bed.Findings.Threads.Should().NotContain(caller);

        // The stack asked for is no more than the least a thread has: it is taken, whatever it is.
        static void AtTheEnd(Action call)
        {
            if (OwnStack.IsNeeded)
            {
                call();
            }
            else
            {
                AtTheEnd(call);
                GC.KeepAlive(call);
            }
        }
    }

    [Theory]
    [InlineData(OwnStack.MostShared - 1, false)]
    [InlineData(OwnStack.MostShared, true)]
    public void A_selector_that_may_take_the_stack_is_read_whole_by_one_thread(int depth, bool hasItsOwn)
    {
        var bed = new SelectorBed(string.Empty, maxDepth: int.MaxValue);

        // As many lists side by side, at the bottom, each of which says something.
        bed.Parse(string.Concat(Enumerable.Repeat(":is(", depth - 1)) + (hasItsOwn ? string.Join(',', Enumerable.Repeat(":is(:unknown)", 100)) : ":is(:unknown)") + new string(')', depth - 1)).Should().NotBeNull();

        bed.Findings.Threads.Distinct().Should().ContainSingle().Which.Equals(Environment.CurrentManagedThreadId).Should().Be(!hasItsOwn);
    }

    [Theory]
    [InlineData(OwnStack.MostShared, false)]
    [InlineData(OwnStack.MostShared + 1, true)]
    public void An_element_is_asked_of_all_its_selectors_by_one_thread_where_one_may_take_the_stack(int depth, bool hasItsOwn)
    {
        var bed = new SelectorBed("<p>", maxSteps: 1, maxDepth: int.MaxValue);
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        bed.Parse(Nest(":is(", depth))!.ForEach(selector => index.Add(selector, rule: 0));
        bed.Parse("b").Should().NotBeNull("one after it that is not deep");

        index.Match(bed.Matcher(), bed.Tree.Count - 1, []);

        bed.Findings.Threads.Should().ContainSingle("the steps are spent").Which.Equals(Environment.CurrentManagedThreadId).Should().Be(!hasItsOwn);
    }

    [Fact]
    public void No_thread_is_started_once_the_steps_are_spent()
    {
        var bed = new SelectorBed("<p>", maxSteps: 1, maxDepth: int.MaxValue);
        var index = new CssRuleIndex(bed.Selectors, bed.Tree.IsQuirky);
        bed.Parse(Nest(":is(", OwnStack.MostShared + 1))!.ForEach(selector => index.Add(selector, rule: 0));
        var matcher = bed.Matcher();

        for (var asked = 0; asked < 100 && !matcher.IsSpent; asked++)
        {
            index.Match(matcher, bed.Tree.Count - 1, []);
        }

        matcher.IsSpent.Should().BeTrue();
        var before = GC.GetAllocatedBytesForCurrentThread();
        index.Match(matcher, bed.Tree.Count - 1, []);
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(200, "a thread takes more");
    }

    [Fact]
    public void What_is_thrown_on_a_stack_of_its_own_is_thrown_to_the_caller() =>
        FluentActions.Invoking(() => OwnStack.Call<int>(() => throw new InvalidOperationException("Stopped."))).Should().ThrowExactly<InvalidOperationException>().WithMessage("Stopped.");

    private static string Nest(string function, int count) => string.Concat(Enumerable.Repeat(function, count)) + "p" + new string(')', count);
}
