using System.Collections;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What the reader notices while parsing through a window is held back until that window is known to have
/// been large enough; these are the rules of that holding back.
/// </summary>
public class DiagnosticsTests
{
    [Fact]
    public void Rolling_back_drops_what_was_recorded_since_the_mark_suppressed_entries_included()
    {
        var diagnostics = new PdfDiagnostics { Capacity = 2 };
        diagnostics.Warn(PdfDiagnosticCode.Create("kept"), "Recorded before the mark.");
        var mark = diagnostics.GetMark();

        diagnostics.Warn(PdfDiagnosticCode.Create("dropped"), "Recorded after the mark.");
        diagnostics.Warn(PdfDiagnosticCode.Create("suppressed"), "Past the capacity.");
        diagnostics.RollBack(mark);

        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.Create("kept"));
        diagnostics.SuppressedCount.Should().Be(0);
    }

    [Fact]
    public void Moving_hands_over_entries_and_suppressed_counts_under_the_target_s_capacity()
    {
        var pending = new PdfDiagnostics { Capacity = 3 };
        var target = new PdfDiagnostics { Capacity = 2 };
        target.Warn(PdfDiagnosticCode.Create("earlier"), "Already in the report.");
        var mark = pending.GetMark();

        pending.Warn(PdfDiagnosticCode.Create("first"), "Moved.");
        pending.Repair(PdfDiagnosticCode.Create("second"), "Past the target's capacity.");
        pending.Warn(PdfDiagnosticCode.Create("third"), "Past the target's capacity.");
        pending.Warn(PdfDiagnosticCode.Create("fourth"), "Past the pending capacity.");
        pending.MoveTo(target, mark);

        target.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.Create("earlier"), PdfDiagnosticCode.Create("first"));
        target.SuppressedCount.Should().Be(3);
        pending.Count.Should().Be(0);
        pending.SuppressedCount.Should().Be(0);
    }

    [Fact]
    public void A_guard_reached_is_counted_though_the_capacity_drops_its_report_and_follows_it_when_moved_or_rolled_back()
    {
        // The reader tells a guard's cut from the file's damage by the guard's report: once the capacity was reached, the
        // report was dropped and the cut taken for damage.
        var pending = new PdfDiagnostics { Capacity = 0 };
        var target = new PdfDiagnostics { Capacity = 0 };
        var mark = pending.GetMark();

        pending.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "Cut.", 7);
        pending.Warn(PdfDiagnosticCode.Create("other"), "No guard.");

        pending.Count.Should().Be(0);
        pending.SuppressedCount.Should().Be(2);
        pending.LimitsReached.Should().Be(1);

        var kept = pending.GetMark();
        pending.ReachLimit(PdfDiagnosticCode.LimitObject, "Dropped with its parse.", 9);
        pending.RollBack(kept);
        pending.LimitsReached.Should().Be(1);

        pending.MoveTo(target, mark, 0, static (_, _) => false, static (_, _) => false);
        pending.LimitsReached.Should().Be(0);
        target.LimitsReached.Should().Be(1);
        target.SuppressedCount.Should().Be(2);
    }

    [Fact]
    public void A_decoding_moves_in_only_what_no_decoding_moved_in_before_two_alike_of_its_own_included()
    {
        // The whole report is the key: another message under the same code and position is another report, and two filters
        // of one decoding that report alike are each held (#144).
        var target = new PdfDiagnostics();
        var decodings = target.Decodings;

        var first = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.Create("filter.failed"), "one", 5);
        decodings.Repair(PdfDiagnosticCode.Create("filter.failed"), "two", 5);
        decodings.Repair(PdfDiagnosticCode.Create("filter.failed"), "two", 5);
        decodings.MoveDecodingReportsTo(target, first);

        var second = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.Create("filter.failed"), "one", 5);
        decodings.Warn(PdfDiagnosticCode.Create("filter.failed"), "three", 5);
        decodings.Repair(PdfDiagnosticCode.Create("filter.failed"), "two", 5);
        decodings.MoveDecodingReportsTo(target, second);

        target.Select(d => $"{d.Severity} {d.Message}").Should().Equal("Warning one", "Repair two", "Repair two", "Warning three");
        decodings.Should().BeEmpty();
    }

    [Fact]
    public void Withdrawing_a_decoding_s_reports_takes_out_one_copy_of_each_a_decoding_moved_in_that_the_diagnostics_still_hold()
    {
        // A decoding moved in "one" and two copies of "two"; another, "gone", which a rollback to a mark that records no
        // decoding reports dropped and holds as moved in still; "outside" was reported apart from any decoding. Withdrawn:
        // one copy of "one" and of "two", which a decoding that meets them again moves in again; "gone" and "outside" stay as
        // they were, and "never", which nothing holds, changes nothing (#288).
        var target = new PdfDiagnostics();
        var decodings = target.Decodings;
        var first = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "one", 5);
        decodings.Repair(PdfDiagnosticCode.FilterFailed, "two", 5);
        decodings.Repair(PdfDiagnosticCode.FilterFailed, "two", 5);
        decodings.MoveDecodingReportsTo(target, first);
        var mark = target.GetMark();
        var dropped = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "gone", 5);
        decodings.MoveDecodingReportsTo(target, dropped);
        target.RollBack(mark);
        target.Warn(PdfDiagnosticCode.FilterFailed, "outside", 5);
        var reports = new PdfDiagnostics();
        reports.Warn(PdfDiagnosticCode.FilterFailed, "one", 5);
        reports.Repair(PdfDiagnosticCode.FilterFailed, "two", 5);
        reports.Warn(PdfDiagnosticCode.FilterFailed, "gone", 5);
        reports.Warn(PdfDiagnosticCode.FilterFailed, "outside", 5);
        reports.Warn(PdfDiagnosticCode.FilterFailed, "never", 5);

        target.WithdrawDecodingReports(reports);

        target.Select(d => d.Message).Should().Equal("two", "outside");
        var again = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "one", 5);
        decodings.Repair(PdfDiagnosticCode.FilterFailed, "two", 5);
        decodings.Repair(PdfDiagnosticCode.FilterFailed, "two", 5);
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "gone", 5);
        decodings.MoveDecodingReportsTo(target, again);
        target.Select(d => d.Message).Should().Equal("two", "outside", "one", "two");

        // Diagnostics no decoding moved anything into have nothing to withdraw.
        var apart = new PdfDiagnostics();
        apart.Warn(PdfDiagnosticCode.FilterFailed, "one", 5);
        apart.WithdrawDecodingReports(reports);
        apart.Select(d => d.Message).Should().Equal("one");
    }

    [Fact]
    public void A_report_a_decoding_moved_in_before_takes_no_room_once_the_diagnostics_are_full_and_a_guard_stays_counted()
    {
        var target = new PdfDiagnostics { Capacity = 1 };
        var decodings = target.Decodings;

        var first = decodings.GetMark();
        decodings.ReachLimit(PdfDiagnosticCode.Create("limit.decoded-stream"), "bound", 5);
        decodings.MoveDecodingReportsTo(target, first);

        var second = decodings.GetMark();
        decodings.ReachLimit(PdfDiagnosticCode.Create("limit.decoded-stream"), "bound", 5);
        decodings.MoveDecodingReportsTo(target, second);

        target.Select(d => d.Message).Should().Equal("bound");
        target.SuppressedCount.Should().Be(0);
        target.LimitsReached.Should().Be(2);

        var third = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.Create("filter.failed"), "new", 5);
        decodings.MoveDecodingReportsTo(target, third);

        target.SuppressedCount.Should().Be(1);
    }

    [Fact]
    public void A_copy_of_a_report_the_capacity_left_out_is_counted_again_each_time_a_decoding_meets_it()
    {
        // The target holds as many copies of a report as it had room for: a copy past them is new to it, whichever decoding
        // meets it, and counted again among those it leaves out, as a repeat of any report it had no room for is.
        var target = new PdfDiagnostics { Capacity = 2 };
        var decodings = target.Decodings;

        for (var decoding = 0; decoding < 2; decoding++)
        {
            var mark = decodings.GetMark();
            decodings.Repair(PdfDiagnosticCode.Create("filter.failed"), "alike", 5);
            decodings.Repair(PdfDiagnosticCode.Create("filter.failed"), "alike", 5);
            decodings.Repair(PdfDiagnosticCode.Create("filter.failed"), "alike", 5);
            decodings.MoveDecodingReportsTo(target, mark);
        }

        target.Select(d => d.Message).Should().Equal("alike", "alike");
        target.SuppressedCount.Should().Be(2);

        var last = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.Create("filter.failed"), "other", 9);
        decodings.MoveDecodingReportsTo(target, last);

        target.SuppressedCount.Should().Be(3);
    }

    [Fact]
    public void Rolling_back_beside_the_guards_keeps_their_reports_and_counts_those_the_capacity_left_out()
    {
        // A reading met two guards beside faults it is to make again, past a capacity of three: the guards stand, the one
        // the capacity left no room for counted as left out still, and the faults are dropped, the one the capacity left
        // out no longer counted. A mark that records no decoding reports, which the reader never rolls back to beside its
        // guards, leaves which reports decodings moved in as it stands: a fault a decoding moved in before the mark is not
        // moved in again.
        var target = new PdfDiagnostics { Capacity = 3 };
        var decodings = target.Decodings;
        var before = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "Moved in before the mark.", 3);
        decodings.MoveDecodingReportsTo(target, before);

        var mark = target.GetMark();
        target.Warn(PdfDiagnosticCode.Create("dropped"), "Met beside the guards.");
        target.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "Kept.", 7);
        target.Warn(PdfDiagnosticCode.Create("left.out"), "Past the capacity.");
        target.ReachLimit(PdfDiagnosticCode.LimitObject, "Past the capacity.", 9);
        target.RollBackBesideLimits(mark);

        target.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.FilterFailed, PdfDiagnosticCode.LimitDecodedStream);
        target.LimitsReached.Should().Be(2);
        target.SuppressedCount.Should().Be(1);

        var again = decodings.GetMark();
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "Moved in before the mark.", 3);
        decodings.MoveDecodingReportsTo(target, again);

        target.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.FilterFailed, PdfDiagnosticCode.LimitDecodedStream);
        target.SuppressedCount.Should().Be(1);
    }

    [Fact]
    public void Rolling_back_beside_the_guards_holds_again_as_moved_in_only_the_guard_reports_a_decoding_moved_in()
    {
        // A guard reported outside any decoding before any decoding has reported — which the reader never rolls back beside
        // to such a mark, a decoding having reported by then —, then a guard a decoding reached beside a fault, are each
        // rolled back beside to a mark that records which reports decodings moved in. Every guard's report stands. The
        // decoding's is held again as moved in, so that a decoding that meets it again does not report it twice; the fault
        // dropped with the rollback is forgotten, so that a decoding that meets it again moves it in again (#144, #220).
        var target = new PdfDiagnostics();
        var decodings = target.Decodings;

        var reading = target.GetMarkWithDecodingReports();
        target.ReachLimit(PdfDiagnosticCode.LimitObject, "The reader's guard.", 9);
        target.Warn(PdfDiagnosticCode.Create("dropped"), "Met beside the reader's guard.");
        target.RollBackBesideLimits(reading);

        target.Select(d => d.Message).Should().Equal("The reader's guard.");

        var decoded = target.GetMarkWithDecodingReports();
        var first = decodings.GetMark();
        decodings.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "The decoding's guard.", 7);
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "Met beside the decoding's guard.", 7);
        decodings.MoveDecodingReportsTo(target, first);
        target.RollBackBesideLimits(decoded);

        target.Select(d => d.Message).Should().Equal("The reader's guard.", "The decoding's guard.");

        var again = decodings.GetMark();
        decodings.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "The decoding's guard.", 7);
        decodings.Warn(PdfDiagnosticCode.FilterFailed, "Met beside the decoding's guard.", 7);
        decodings.MoveDecodingReportsTo(target, again);

        target.Select(d => d.Message).Should().Equal("The reader's guard.", "The decoding's guard.", "Met beside the decoding's guard.");
        target.LimitsReached.Should().Be(3);
        target.SuppressedCount.Should().Be(0);
    }

    [Fact]
    public void Rolling_back_beside_the_guards_counts_nothing_left_out_for_a_guard_a_decoding_met_again_whose_report_is_held()
    {
        // A decoding reached a guard beside a fault, and was rolled back beside the guards: the guard's report stands, held
        // as moved in. A second decoding met both again, and was rolled back beside the guards in its turn: the guard met
        // again is counted reached, its report not made again, and the diagnostics, with room to spare, left nothing out.
        // It was counted left out, a guard reached with no report taken for one the capacity dropped (#144).
        var target = new PdfDiagnostics();
        var decodings = target.Decodings;

        for (var decoding = 0; decoding < 2; decoding++)
        {
            var mark = target.GetMarkWithDecodingReports();
            var decoded = decodings.GetMark();
            decodings.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "The decoding's guard.", 7);
            decodings.Warn(PdfDiagnosticCode.FilterUnsupported, "Met beside the decoding's guard.", 7);
            decodings.MoveDecodingReportsTo(target, decoded);
            target.RollBackBesideLimits(mark);
        }

        target.Select(d => d.Message).Should().Equal("The decoding's guard.");
        target.LimitsReached.Should().Be(2);
        target.SuppressedCount.Should().Be(0);
    }

    [Fact]
    public void Rolling_back_beside_the_guards_of_full_diagnostics_counts_left_out_only_the_guards_reports_the_capacity_dropped()
    {
        // As above, but the diagnostics, which hold three entries, are filled once the first decoding's guard is kept: two
        // entries take the room it leaves. The second decoding meets that guard again, its report held and not made, a
        // fault beside it and a guard of its own, whose reports the capacity drops. Rolled back beside the guards, the
        // fault is no longer counted, the new guard's report is, left out still, and the guard met again is counted reached
        // alone: the capacity left out no report of it.
        var target = new PdfDiagnostics { Capacity = 3 };
        var decodings = target.Decodings;
        var first = target.GetMarkWithDecodingReports();
        var decoded = decodings.GetMark();
        decodings.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "The decoding's guard.", 7);
        decodings.MoveDecodingReportsTo(target, decoded);
        target.RollBackBesideLimits(first);
        target.Warn(PdfDiagnosticCode.Create("kept"), "Fills the diagnostics.");
        target.Warn(PdfDiagnosticCode.Create("kept"), "Fills the diagnostics.");

        var again = target.GetMarkWithDecodingReports();
        decoded = decodings.GetMark();
        decodings.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "The decoding's guard.", 7);
        decodings.Warn(PdfDiagnosticCode.FilterUnsupported, "Met beside the decoding's guard.", 7);
        decodings.ReachLimit(PdfDiagnosticCode.LimitFilterChain, "Another guard.", 7);
        decodings.MoveDecodingReportsTo(target, decoded);
        target.SuppressedCount.Should().Be(2);
        target.RollBackBesideLimits(again);

        target.Select(d => d.Message).Should().Equal("The decoding's guard.", "Fills the diagnostics.", "Fills the diagnostics.");
        target.LimitsReached.Should().Be(3);
        target.SuppressedCount.Should().Be(1);
    }

    [Theory]
    [InlineData("reached here")]
    [InlineData("moved in")]
    [InlineData("moved in through what a filter keeps")]
    [InlineData("moved in by a decoding")]
    public void A_guard_s_report_the_capacity_left_out_stays_counted_left_out_through_a_rollback_beside_the_guards_however_it_came(string came)
    {
        // Diagnostics that keep nothing leave the guard's report out where it is made: here, or where it is moved from, which
        // left out another guard's report before what it moves, and keeps that one. Two faults are left out beside it. Rolled
        // back beside the guards, the faults are no longer counted, and the guard's report is, once, whichever way it came in.
        var target = new PdfDiagnostics { Capacity = 0 };
        var mark = target.GetMark();

        if (came == "reached here")
        {
            target.ReachLimit(PdfDiagnosticCode.LimitObject, "Left out.", 9);
        }
        else
        {
            var from = came == "moved in by a decoding" ? target.Decodings : new PdfDiagnostics { Capacity = 0 };
            from.ReachLimit(PdfDiagnosticCode.LimitObject, "Left out before what is moved.", 3);
            var moved = from.GetMark();
            from.ReachLimit(PdfDiagnosticCode.LimitObject, "Left out.", 9);

            switch (came)
            {
                case "moved in":
                    from.MoveTo(target, moved);
                    break;
                case "moved in through what a filter keeps":
                    from.MoveTo(target, moved, 0, static (_, _) => true, static (_, _) => true);
                    break;
                default:
                    from.MoveDecodingReportsTo(target, moved);
                    break;
            }
        }

        target.Warn(PdfDiagnosticCode.Create("dropped"), "Left out beside the guard.");
        target.Warn(PdfDiagnosticCode.Create("dropped"), "Left out beside the guard too.");
        target.SuppressedCount.Should().Be(3);
        target.RollBackBesideLimits(mark);

        target.LimitsReached.Should().Be(1);
        target.SuppressedCount.Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_guard_s_report_the_capacity_left_out_before_a_mark_stays_counted_once_through_a_rollback_beside_the_guards_to_it(bool decodingReports)
    {
        // The guard's report was left out before the mark, a fault after it: rolled back to the mark, beside the guards, the
        // diagnostics count the guard's report alone, and once.
        var target = new PdfDiagnostics { Capacity = 0 };
        target.ReachLimit(PdfDiagnosticCode.LimitObject, "Left out before the mark.", 9);
        var mark = decodingReports ? target.GetMarkWithDecodingReports() : target.GetMark();
        target.Warn(PdfDiagnosticCode.Create("dropped"), "Left out after the mark.");
        target.RollBackBesideLimits(mark);

        target.LimitsReached.Should().Be(1);
        target.SuppressedCount.Should().Be(1);
    }

    [Fact]
    public void A_guard_s_report_a_rollback_dropped_is_counted_left_out_by_no_rollback_beside_the_guards_after_it()
    {
        // A parse reached a guard whose report the capacity left out, and was dropped whole: the guard is no longer counted,
        // reached or left out, when what came after an earlier mark is rolled back beside the guards.
        var target = new PdfDiagnostics { Capacity = 0 };
        var outer = target.GetMark();
        var parse = target.GetMark();
        target.ReachLimit(PdfDiagnosticCode.LimitObject, "Dropped with its parse.", 9);
        target.RollBack(parse);
        target.RollBackBesideLimits(outer);

        target.LimitsReached.Should().Be(0);
        target.SuppressedCount.Should().Be(0);
    }

    [Fact]
    public void A_nested_mark_keeps_or_drops_only_what_came_after_it()
    {
        // A nested load parses while an outer parse holds entries of its own: it moves or drops its own,
        // and leaves the outer ones to their fate.
        var pending = new PdfDiagnostics();
        var report = new PdfDiagnostics();

        var outer = pending.GetMark();
        pending.Warn(PdfDiagnosticCode.Create("outer"), "The outer parse noticed this.");

        var nested = pending.GetMark();
        pending.Warn(PdfDiagnosticCode.Create("nested"), "The nested parse noticed this.");
        pending.MoveTo(report, nested);

        var dropped = pending.GetMark();
        pending.Warn(PdfDiagnosticCode.Create("discarded"), "A nested attempt that was not kept.");
        pending.RollBack(dropped);

        pending.RollBack(outer);

        report.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.Create("nested"));
        pending.Count.Should().Be(0);
    }

    [Theory]
    [InlineData(5000, 1500, 0)]
    [InlineData(100, 100, 1400)]
    public void The_reader_holds_back_as_many_diagnostics_as_the_document_keeps(int capacity, int kept, int suppressed)
    {
        // An object of 1,500 keys that are not names, longer than the first window, so the first attempt
        // is dropped: what the kept one reports is bounded by the document's capacity, not by the buffer's.
        var body = new StringBuilder("<<");
        for (var i = 0; i < 1500; i++)
        {
            body.Append(" 1");
        }

        body.Append(" /Pad (").Append('x', 9 * 1024).Append(") >>");
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .WithObject(5, body.ToString())
            .BuildClassic(rootNumber: 1);

        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = capacity }).Open(bytes);
        document.GetObject(new PdfObjectId(5)).AsDictionary().Required();

        document.Diagnostics.Count.Should().Be(kept);
        document.Diagnostics.SuppressedCount.Should().Be(suppressed);
    }

    [Fact]
    public void Says_which_severities_it_holds()
    {
        var diagnostics = new PdfDiagnostics();
        diagnostics.HasWarnings.Should().BeFalse();
        diagnostics.HasRepairs.Should().BeFalse();
        diagnostics.HasConformanceLoss.Should().BeFalse();

        diagnostics.Warn(PdfDiagnosticCode.Create("a.warning"), "Worrying.");
        diagnostics.Add(PdfDiagnosticSeverity.ConformanceLoss, PdfDiagnosticCode.Create("a.loss"), "Lost.");

        diagnostics.HasWarnings.Should().BeTrue();
        diagnostics.HasConformanceLoss.Should().BeTrue();
        diagnostics.HasRepairs.Should().BeFalse();
    }

    [Theory]
    [InlineData(PdfDiagnosticSeverity.Information)]
    [InlineData(PdfDiagnosticSeverity.Repair)]
    [InlineData(PdfDiagnosticSeverity.Warning)]
    [InlineData(PdfDiagnosticSeverity.ConformanceLoss)]
    public void Answers_for_an_entry_the_capacity_dropped_as_for_one_it_kept(PdfDiagnosticSeverity severity)
    {
        var diagnostics = new PdfDiagnostics { Capacity = 0 };

        diagnostics.Add(severity, PdfDiagnosticCode.Create("a.code"), "Dropped.");

        diagnostics.Count.Should().Be(0);
        diagnostics.SuppressedCount.Should().Be(1);
        diagnostics.Contains(PdfDiagnosticCode.Create("a.code")).Should().BeTrue();
        diagnostics.Contains(PdfDiagnosticCode.Create("another.code")).Should().BeFalse();
        diagnostics.HasRepairs.Should().Be(severity == PdfDiagnosticSeverity.Repair);
        diagnostics.HasWarnings.Should().Be(severity == PdfDiagnosticSeverity.Warning);
        diagnostics.HasConformanceLoss.Should().Be(severity == PdfDiagnosticSeverity.ConformanceLoss);
    }

    [Fact]
    public void A_code_dropped_under_two_severities_answers_for_both()
    {
        var diagnostics = new PdfDiagnostics { Capacity = 0 };

        diagnostics.Warn(PdfDiagnosticCode.Create("a.code"), "Dropped as a warning.");
        diagnostics.Repair(PdfDiagnosticCode.Create("a.code"), "Dropped as a repair.");

        diagnostics.HasWarnings.Should().BeTrue();
        diagnostics.HasRepairs.Should().BeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void A_fault_met_again_past_the_capacity_costs_nothing_more(int capacity)
    {
        // An object whose dictionary gives a key that is not a name 50,000 or 200,000 times: past the capacity each report is
        // counted, and its severity and code noted once, so that both objects allocate alike (#169).
        Allocated(200_000).Should().Be(Allocated(50_000));

        long Allocated(int faults)
        {
            var body = new StringBuilder("<<");
            for (var i = 0; i < faults; i++)
            {
                body.Append(" 1");
            }

            var file = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
                .WithObject(5, body.Append(" >>").ToString())
                .BuildClassic(rootNumber: 1);

            return Allocations.Least(
                () => new PdfReader(new PdfReaderOptions { DiagnosticCapacity = capacity }).Open(file),
                static document =>
                {
                    using (document)
                    {
                        return document!.GetObject(new PdfObjectId(5));
                    }
                },
                out _,
                out _);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_document_s_record_notes_a_code_dropped_again_once_whatever_marks_it_takes(bool rolledBack)
    {
        // The library leaves some of its marks on a document's record open, and rolls back to others: a code dropped again
        // after either is noted once all the same, so that ten thousand of them allocate nothing (#169).
        var allocated = Allocations.Least(
            static () =>
            {
                var diagnostics = new PdfDiagnostics { Capacity = 0 };
                diagnostics.Warn(PdfDiagnosticCode.Create("a.code"), "Dropped before any mark.");
                return diagnostics;
            },
            (PdfDiagnostics diagnostics) =>
            {
                for (var i = 0; i < 10_000; i++)
                {
                    var mark = diagnostics.GetMark();

                    if (rolledBack)
                    {
                        diagnostics.RollBack(mark);
                    }

                    diagnostics.Warn(PdfDiagnosticCode.Create("a.code"), "Dropped again.");
                }

                return diagnostics.SuppressedCount;
            },
            out _,
            out var suppressed);

        suppressed.Should().Be(10_001);
        allocated.Should().BeLessThan(1_000);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void Faults_an_object_meets_between_its_nested_loads_past_the_capacity_cost_no_more_than_before_them(int capacity)
    {
        // Ten thousand streams in one array, each /Length naming an object loaded in its turn, three faults after each or all
        // before them. The reader holds back what the array's reading meets, and noted again each pair the capacity dropped
        // after each nested load, its note growing to 32,768 pairs, kept as long as the document (#385).
        const int Streams = 10_000;

        Allocated(between: true).Should().BeLessThan(Allocated(between: false) + (64 * 1024), "the pairs are noted once for the reading");

        long Allocated(bool between)
        {
            var array = new StringBuilder("[");
            var builder = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>");

            for (var k = 0; !between && k < Streams; k++)
            {
                array.Append(" x/a#zz<zz>");
            }

            for (var k = 0; k < Streams; k++)
            {
                array.Append(System.Globalization.CultureInfo.InvariantCulture, $"<</Length {10 + k} 0 R>>stream\nendstream{(between ? " x/a#zz<zz>" : string.Empty)}");
                builder.WithObject(10 + k, "0");
            }

            var file = builder.WithObject(3, array.Append(']').ToString()).BuildClassic(rootNumber: 1);

            return Allocations.Least(
                () => new PdfReader(new PdfReaderOptions { DiagnosticCapacity = capacity }).Open(file),
                static document =>
                {
                    using (document)
                    {
                        return document!.GetObject(new PdfObjectId(3));
                    }
                },
                out _,
                out _);
        }
    }

    [Fact]
    public void A_retry_notes_past_its_mark_a_code_the_attempt_around_it_dropped_before_it()
    {
        // A reading made again in a larger window rolls back to its mark and goes on using it: a code the attempt around it
        // dropped before the mark, and the retry drops again, is noted past the mark. The reader sees a fault of the syntax
        // since the mark, and the document holds the code once the retry is kept, though the attempt around it is not.
        var document = new PdfDiagnostics();
        var pending = new PdfDiagnostics { Capacity = 0, KeptIn = document };
        var outer = pending.GetMark();
        pending.Warn(PdfDiagnosticCode.Create("syntax.met"), "Dropped by the attempt around the retry.");
        var retried = pending.GetMark();
        pending.Warn(PdfDiagnosticCode.Create("syntax.met"), "Dropped by the first try.");

        pending.RollBackToRetry(retried);
        pending.Warn(PdfDiagnosticCode.Create("syntax.met"), "Dropped by the retry.");

        pending.DroppedSince(retried, "syntax.").Should().BeTrue();
        pending.MoveTo(document, retried);
        pending.RollBack(outer);
        document.Contains(PdfDiagnosticCode.Create("syntax.met")).Should().BeTrue();
        pending.Contains(PdfDiagnosticCode.Create("syntax.met")).Should().BeFalse();
    }

    [Theory]
    [InlineData("a value past the first window")]
    [InlineData("a header whose comment runs past the first window")]
    public void A_nested_load_read_again_in_a_larger_window_keeps_a_code_the_capacity_dropped_though_the_reading_around_it_is_dropped(string shape)
    {
        // Object 5's row places object 6, whose dictionary holds a name escape the capacity drops, and whose /Length names
        // object 7, read again in a larger window, its own name escape dropped too: the reading at the row loads 7 and keeps
        // it, then finds 6, not 5, and keeps nothing of its own; 5 is found nearby. The document holds the code 7's reading
        // dropped, though the reading around it, which dropped it before 7's reading began, is not kept (#385).
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>"),
            [2] = file.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>"),
            [5] = file.Object(6, "<< /A#zz 1 /Length 7 0 R >>\nstream\nabc\nendstream"),
        };
        file.Object(5, "(five)");
        rows[7] = file.Position;
        file.Raw(shape == "a value past the first window"
            ? "7 0 obj\n[/A#zz (" + new string('x', 9000) + ")]\nendobj\n"
            : "7 0 %" + new string('c', 9000) + "\nobj\n[/A#zz]\nendobj\n");
        file.Table(8, rows, "/Size 8 /Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { DiagnosticCapacity = 0 }).Open(file.Bytes);

        document.GetObject(new PdfObjectId(5)).Should().BeOfType<PdfString>();

        document.Diagnostics.Contains(PdfDiagnosticCode.SyntaxNameEscapeInvalid).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Closing_a_mark_looks_in_the_note_again_where_the_mark_around_it_looks(bool withDecodingReports)
    {
        // A code dropped before the mark around, closed for good, an inner mark — taken with the decodings' reports or not —
        // and dropped again after it, is noted again past the mark around, which the attempt it stands for sees (#385).
        var pending = new PdfDiagnostics { Capacity = 0, KeptIn = new PdfDiagnostics() };
        pending.Warn(PdfDiagnosticCode.Create("syntax.met"), "Dropped before any mark.");
        var outer = pending.GetMark();
        var inner = withDecodingReports ? pending.GetMarkWithDecodingReports() : pending.GetMark();

        pending.RollBack(inner);
        pending.Warn(PdfDiagnosticCode.Create("syntax.met"), "Dropped after the inner mark closed.");

        pending.DroppedSince(outer, "syntax.").Should().BeTrue();
    }

    [Fact]
    public void Refuses_a_negative_capacity()
    {
        var negative = () => new PdfDiagnostics { Capacity = -1 };

        negative.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(nameof(PdfDiagnostics.Capacity));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void Rolling_back_forgets_only_what_the_capacity_dropped_since_the_mark(bool keptInAnother, bool toRetry)
    {
        var diagnostics = keptInAnother ? new PdfDiagnostics { Capacity = 0, KeptIn = new PdfDiagnostics() } : new PdfDiagnostics { Capacity = 0 };
        diagnostics.Warn(PdfDiagnosticCode.Create("before"), "Dropped before the mark.");
        var mark = diagnostics.GetMark();

        diagnostics.Warn(PdfDiagnosticCode.Create("before"), "Dropped again after it.");
        diagnostics.Repair(PdfDiagnosticCode.Create("after"), "Dropped after it.");

        if (toRetry)
        {
            diagnostics.RollBackToRetry(mark);
        }
        else
        {
            diagnostics.RollBack(mark);
        }

        diagnostics.Contains(PdfDiagnosticCode.Create("before")).Should().BeTrue();
        diagnostics.Contains(PdfDiagnosticCode.Create("after")).Should().BeFalse();
        diagnostics.HasWarnings.Should().BeTrue();
        diagnostics.HasRepairs.Should().BeFalse();
    }

    [Fact]
    public void Rolling_back_beside_the_guards_keeps_the_guards_the_capacity_dropped_and_forgets_the_rest()
    {
        var diagnostics = new PdfDiagnostics { Capacity = 0 };
        var mark = diagnostics.GetMark();

        diagnostics.Repair(PdfDiagnosticCode.Create("first"), "Dropped.");
        diagnostics.ReachLimit(PdfDiagnosticCode.LimitDecodedStream, "Cut.", 3);
        diagnostics.Add(PdfDiagnosticSeverity.ConformanceLoss, PdfDiagnosticCode.Create("second"), "Dropped.");
        diagnostics.RollBackBesideLimits(mark);

        diagnostics.Contains(PdfDiagnosticCode.LimitDecodedStream).Should().BeTrue();
        diagnostics.Contains(PdfDiagnosticCode.Create("first")).Should().BeFalse();
        diagnostics.Contains(PdfDiagnosticCode.Create("second")).Should().BeFalse();
        diagnostics.HasWarnings.Should().BeTrue();
        diagnostics.HasRepairs.Should().BeFalse();
        diagnostics.HasConformanceLoss.Should().BeFalse();
    }

    [Theory]
    [InlineData("moved in")]
    [InlineData("moved in through what a filter keeps")]
    [InlineData("moved in by a decoding")]
    public void Moving_answers_in_the_target_for_what_the_capacity_dropped_since_the_mark(string came)
    {
        var target = new PdfDiagnostics();
        var from = new PdfDiagnostics { Capacity = 0, KeptIn = target };
        from.Warn(PdfDiagnosticCode.Create("before"), "Dropped before the mark.");
        var mark = from.GetMark();
        from.Repair(PdfDiagnosticCode.Create("after"), "Dropped after it.");

        switch (came)
        {
            case "moved in":
                from.MoveTo(target, mark);
                break;
            case "moved in through what a filter keeps":
                from.MoveTo(target, mark, 0, static (_, _) => true, static (_, _) => true);
                break;
            default:
                from.MoveDecodingReportsTo(target, mark);
                break;
        }

        target.Count.Should().Be(0);
        target.Contains(PdfDiagnosticCode.Create("after")).Should().BeTrue();
        target.Contains(PdfDiagnosticCode.Create("before")).Should().BeFalse();
        target.HasRepairs.Should().BeTrue();
        target.HasWarnings.Should().BeFalse();
        from.Contains(PdfDiagnosticCode.Create("after")).Should().BeFalse();
        from.Contains(PdfDiagnosticCode.Create("before")).Should().BeTrue();
    }

    [Fact]
    public void Moving_through_a_filter_answers_in_the_target_only_for_the_dropped_codes_it_keeps()
    {
        var target = new PdfDiagnostics();
        var from = new PdfDiagnostics { Capacity = 0, KeptIn = target };
        var mark = from.GetMark();
        from.Warn(PdfDiagnosticCode.Create("syntax.kept"), "Dropped.");
        from.Repair(PdfDiagnosticCode.Create("stream.left"), "Dropped.");

        from.MoveTo(target, mark, 0, static (_, _) => true, static (code, _) => code.Value.StartsWith("syntax.", StringComparison.Ordinal));

        target.Contains(PdfDiagnosticCode.Create("syntax.kept")).Should().BeTrue();
        target.Contains(PdfDiagnosticCode.Create("stream.left")).Should().BeFalse();
        target.HasRepairs.Should().BeFalse();
        target.SuppressedCount.Should().Be(2);
    }

    [Fact]
    public void A_nested_move_answers_in_the_target_for_a_code_the_outer_attempt_dropped_too()
    {
        // The outer attempt is dropped after the nested one was moved: what the nested one met is the target's, though the
        // outer attempt had dropped the same code before it.
        var target = new PdfDiagnostics();
        var pending = new PdfDiagnostics { Capacity = 0, KeptIn = target };
        var outer = pending.GetMark();
        pending.Warn(PdfDiagnosticCode.Create("met"), "Dropped by the outer attempt.");
        var nested = pending.GetMark();
        pending.Warn(PdfDiagnosticCode.Create("met"), "Dropped by the nested one.");

        pending.MoveTo(target, nested);
        pending.RollBack(outer);

        target.Contains(PdfDiagnosticCode.Create("met")).Should().BeTrue();
        pending.Contains(PdfDiagnosticCode.Create("met")).Should().BeFalse();
    }

    [Fact]
    public void Enumerates_its_entries_through_every_interface_it_implements()
    {
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.Create("first"), "One.");
        diagnostics.Repair(PdfDiagnosticCode.Create("second"), "Two.");

        ((IEnumerable<PdfDiagnostic>)diagnostics).Select(d => d.Code).Should().Equal(PdfDiagnosticCode.Create("first"), PdfDiagnosticCode.Create("second"));
        ((System.Collections.IEnumerable)diagnostics).Cast<PdfDiagnostic>().Select(d => d.Code).Should().Equal(PdfDiagnosticCode.Create("first"), PdfDiagnosticCode.Create("second"));
    }

    [Fact]
    public void An_enumeration_gives_the_entries_recorded_when_it_began_and_the_next_one_those_recorded_since()
    {
        // A read the enumeration goes on through records into the document's diagnostics (#167): what it records is counted
        // at once, and given by the next enumeration, through every interface, and the enumeration never throws for it.
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.Create("first"), "One.");
        diagnostics.Repair(PdfDiagnosticCode.Create("second"), "Two.");
        var enumerated = new List<string>();

        foreach (var entry in diagnostics)
        {
            enumerated.Add(entry.Code.Value);
            diagnostics.Warn(PdfDiagnosticCode.Create("during"), "Recorded while it is enumerated.");
        }

        var generic = ((IEnumerable<PdfDiagnostic>)diagnostics).GetEnumerator();
        var nonGeneric = ((System.Collections.IEnumerable)diagnostics).GetEnumerator();
        diagnostics.Warn(PdfDiagnosticCode.Create("after"), "Recorded once both began.");

        enumerated.Should().Equal("first", "second");
        diagnostics.Count.Should().Be(5);
        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.Create("first"), PdfDiagnosticCode.Create("second"), PdfDiagnosticCode.Create("during"), PdfDiagnosticCode.Create("during"), PdfDiagnosticCode.Create("after"));
        Drain(generic).Should().Equal("first", "second", "during", "during");
        Drain(nonGeneric).Should().Equal("first", "second", "during", "during");

        static List<string> Drain(System.Collections.IEnumerator enumerator)
        {
            var codes = new List<string>();

            while (enumerator.MoveNext())
            {
                codes.Add(((PdfDiagnostic)enumerator.Current).Code.Value);
            }

            return codes;
        }
    }

    [Fact]
    public void An_enumeration_reset_starts_again_over_the_entries_it_began_with()
    {
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.Create("first"), "One.");
        using var enumerator = diagnostics.GetEnumerator();

        enumerator.MoveNext().Should().BeTrue();
        diagnostics.Warn(PdfDiagnosticCode.Create("second"), "Recorded once it began.");
        enumerator.MoveNext().Should().BeFalse();
        enumerator.Reset();

        enumerator.MoveNext().Should().BeTrue();
        enumerator.Current.Code.Should().Be(PdfDiagnosticCode.Create("first"));
        enumerator.MoveNext().Should().BeFalse();
        enumerator.MoveNext().Should().BeFalse();
    }

    [Fact]
    public void An_enumeration_ends_with_the_entries_a_roll_back_left_when_fewer_than_it_began_with()
    {
        // Within one call, a reading may withdraw what it recorded and record again (a rebuild finished again from its scan
        // does), which only a caller's own source, enumerating from inside a read, can see: the enumeration ends with the
        // entries left, reads none past them, and stays ended once the record grows back to the count it began with.
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.Create("kept"), "Recorded before the mark.");
        var mark = diagnostics.GetMark();
        diagnostics.Warn(PdfDiagnosticCode.Create("withdrawn"), "Recorded after the mark.");
        diagnostics.Warn(PdfDiagnosticCode.Create("withdrawn-too"), "Recorded after the mark.");
        var enumerator = diagnostics.GetEnumerator();

        enumerator.MoveNext().Should().BeTrue();
        diagnostics.RollBack(mark);

        enumerator.Current.Code.Should().Be(PdfDiagnosticCode.Create("kept"));
        enumerator.MoveNext().Should().BeFalse();
        diagnostics.Warn(PdfDiagnosticCode.Create("recorded-again"), "Recorded after the roll back.");
        diagnostics.Warn(PdfDiagnosticCode.Create("recorded-again-too"), "Recorded after the roll back.");
        enumerator.MoveNext().Should().BeFalse();
        enumerator.MoveNext().Should().BeFalse();
    }

    [Fact]
    public void An_enumeration_stepped_across_a_roll_back_keeps_the_entry_it_stands_on_and_reads_up_to_its_count_those_recorded_again()
    {
        // An enumeration not yet past the entries a roll back withdraws reads, up to the count it began with, what is held at
        // those places once the record grows again: entries recorded after it began, as the remark of MoveNext says. One
        // standing on an entry the roll back withdraws still gives it, whatever is recorded at its place after (#167).
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.Create("kept"), "Recorded before the mark.");
        var mark = diagnostics.GetMark();
        diagnostics.Warn(PdfDiagnosticCode.Create("withdrawn"), "Recorded after the mark.");
        var enumerator = diagnostics.GetEnumerator();
        var standing = diagnostics.GetEnumerator();

        enumerator.MoveNext().Should().BeTrue();
        standing.MoveNext().Should().BeTrue();
        standing.MoveNext().Should().BeTrue();
        diagnostics.RollBack(mark);
        var withdrawn = standing.Current;
        diagnostics.Warn(PdfDiagnosticCode.Create("recorded-again"), "Recorded after the roll back.");
        diagnostics.Warn(PdfDiagnosticCode.Create("recorded-again-too"), "Recorded after the roll back.");

        withdrawn.Code.Should().Be(PdfDiagnosticCode.Create("withdrawn"));
        standing.Current.Code.Should().Be(PdfDiagnosticCode.Create("withdrawn"));
        ((IEnumerator)standing).Current.Should().Be(withdrawn);
        enumerator.Current.Code.Should().Be(PdfDiagnosticCode.Create("kept"));
        enumerator.MoveNext().Should().BeTrue();
        enumerator.Current.Code.Should().Be(PdfDiagnosticCode.Create("recorded-again"));
        enumerator.MoveNext().Should().BeFalse();
        enumerator.Reset();
        enumerator.MoveNext().Should().BeTrue();
        enumerator.Current.Code.Should().Be(PdfDiagnosticCode.Create("kept"));
    }

    [Fact]
    public void An_enumeration_gives_the_default_entry_before_its_first_step_once_reset_and_once_it_ended()
    {
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.Create("only"), "The only entry.");
        var enumerator = diagnostics.GetEnumerator();

        var before = enumerator.Current;
        enumerator.MoveNext().Should().BeTrue();
        var on = enumerator.Current;
        enumerator.Reset();
        var reset = enumerator.Current;
        enumerator.MoveNext().Should().BeTrue();
        enumerator.MoveNext().Should().BeFalse();

        before.Should().Be(default(PdfDiagnostic));
        on.Code.Should().Be(PdfDiagnosticCode.Create("only"));
        reset.Should().Be(default(PdfDiagnostic));
        enumerator.Current.Should().Be(default(PdfDiagnostic));
    }

    [Fact]
    public void Reports_of_one_text_placed_a_table_s_size_apart_spread_over_its_buckets()
    {
        // A record struct's hash adds the position last: reports alike but for where they lie, a multiple of the table's
        // size apart, would fall in one bucket, or two where the sum wraps. Hashed through the process's seed, they spread
        // as random keys do: about 650 of the 1,103 buckets.
        var size = new HashSet<PdfDiagnostic>(1_000).EnsureCapacity(0);
        var buckets = new HashSet<uint>();

        for (var k = 1; k <= 1_000; k++)
        {
            var diagnostic = new PdfDiagnostic(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.Create("syntax.unexpected"), "Alike.", (long)k * size);
            buckets.Add((uint)diagnostic.GetHashCode() % (uint)size);
        }

        buckets.Count.Should().BeGreaterThan(500, "{0} reports in {1} buckets spread as random keys do", 1_000, size);
    }

    [Fact]
    public void Reports_whose_positions_fold_alike_do_not_share_a_hash()
    {
        // A long hashes as its halves exclusive-ored: a record struct's own hash would give reports at 0 and at 2^32 + 1 one
        // hash. Their positions' halves are mixed in apart.
        var near = new PdfDiagnostic(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.Create("syntax.unexpected"), "Alike.", 0);
        var far = near with { Position = (1L << 32) + 1 };

        far.Should().NotBe(near);
        far.GetHashCode().Should().NotBe(near.GetHashCode());
        (far with { }).GetHashCode().Should().Be(far.GetHashCode());
    }

    [Fact]
    public void Rolling_back_to_the_current_position_changes_nothing()
    {
        var diagnostics = new PdfDiagnostics();
        diagnostics.Warn(PdfDiagnosticCode.Create("kept"), "Recorded.");

        diagnostics.RollBack(diagnostics.GetMark());

        diagnostics.Select(d => d.Code).Should().Equal(PdfDiagnosticCode.Create("kept"));
    }
}
