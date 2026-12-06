using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The monitor every long operation checks and reports through (ADR 61): a stage reported at its start, at its end, and
/// between at most once a percent or once every 1,000 units; nothing allocated by a check or a report.
/// </summary>
public sealed class OperationMonitorTests
{
    [Fact]
    public void A_stage_with_a_total_reports_once_a_percent_between_its_start_and_its_end()
    {
        var reports = new ProgressRecorder();
        var monitor = new OperationMonitor(reports, CancellationToken.None);
        monitor.Start(PdfProgressStage.Writing, 1_000_000);

        for (var completed = 0L; completed < 1_000_000; completed++)
        {
            monitor.Advance(completed);
        }

        monitor.End(1_000_000);

        var all = reports.Reports;
        all.Should().HaveCount(101);
        all[0].Should().Be(new PdfProgress(PdfProgressStage.Writing, 0, 1_000_000));
        all[^1].Should().Be(new PdfProgress(PdfProgressStage.Writing, 1_000_000, 1_000_000));
        all[1..^1].Select(report => report.Completed).Should().Equal(Enumerable.Range(1, 99).Select(percent => percent * 10_000L));
    }

    [Fact]
    public void A_stage_shorter_than_a_hundred_units_reports_each_and_no_unit_twice()
    {
        var reports = new ProgressRecorder();
        var monitor = new OperationMonitor(reports, CancellationToken.None);
        monitor.Start(PdfProgressStage.Validating, 7);

        for (var completed = 0L; completed < 7; completed++)
        {
            monitor.Advance(completed);
            monitor.Advance(completed);
        }

        monitor.End(7);
        reports.Reports.Select(report => report.Completed).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7);
    }

    [Fact]
    public void A_stage_whose_total_is_unknown_reports_every_thousand_units_and_ends_with_its_count()
    {
        var reports = new ProgressRecorder();
        var monitor = new OperationMonitor(reports, CancellationToken.None);
        monitor.Start(PdfProgressStage.Indexing, -1);

        for (var completed = 0L; completed < 4_500; completed++)
        {
            monitor.Advance(completed);
        }

        monitor.End(4_500);
        reports.Reports.Should().Equal(
            new PdfProgress(PdfProgressStage.Indexing, 0, -1),
            new PdfProgress(PdfProgressStage.Indexing, 1_000, -1),
            new PdfProgress(PdfProgressStage.Indexing, 2_000, -1),
            new PdfProgress(PdfProgressStage.Indexing, 3_000, -1),
            new PdfProgress(PdfProgressStage.Indexing, 4_000, -1),
            new PdfProgress(PdfProgressStage.Indexing, 4_500, 4_500));
    }

    [Fact]
    public void A_total_as_long_as_the_largest_file_never_overflows_the_rate()
    {
        var reports = new ProgressRecorder();
        var monitor = new OperationMonitor(reports, CancellationToken.None);
        monitor.Start(PdfProgressStage.Rebuilding, long.MaxValue);
        var half = long.MaxValue / 2;

        // Half the odd total, rounded down, is the last unit of the 49th percent; the unit after it the first of the 50th.
        monitor.Advance(half);
        monitor.Advance(half + 1);
        monitor.Advance(half + 2);
        monitor.Advance(long.MaxValue - 1);

        reports.Reports.Select(report => report.Completed).Should().Equal(0, half, half + 1, long.MaxValue - 1);
    }

    [Fact]
    public void A_canceled_token_is_thrown_at_a_start_a_unit_and_a_check_but_not_at_an_end()
    {
        using var cancellation = new CancellationTokenSource();
        var reports = new ProgressRecorder();
        var monitor = new OperationMonitor(reports, cancellation.Token);
        monitor.Start(PdfProgressStage.Writing, 10);
        cancellation.Cancel();

        FluentActions.Invoking(() => monitor.Check()).Should().Throw<OperationCanceledException>();
        FluentActions.Invoking(() => monitor.Advance(5)).Should().Throw<OperationCanceledException>();
        FluentActions.Invoking(() => monitor.Start(PdfProgressStage.Copying, 10)).Should().Throw<OperationCanceledException>();
        monitor.End(10);

        reports.Reports.Should().Equal(new PdfProgress(PdfProgressStage.Writing, 0, 10), new PdfProgress(PdfProgressStage.Writing, 10, 10));
    }

    [Fact]
    public void The_default_monitor_checks_and_reports_nothing()
    {
        var monitor = default(OperationMonitor);
        monitor.Start(PdfProgressStage.Indexing, -1);
        monitor.Advance(1_000_000);
        monitor.Check();
        monitor.End(3);
    }

    [Fact]
    public void Neither_a_check_nor_a_report_allocates()
    {
        using var cancellation = new CancellationTokenSource();
        var reports = new ProgressRecorder(capacity: 1_000);
        var monitor = new OperationMonitor(reports, cancellation.Token);

        var allocated = Allocations.Least(
            () =>
            {
                reports.Clear();
                monitor.Start(PdfProgressStage.Rebuilding, 100_000);

                for (var completed = 0L; completed < 100_000; completed++)
                {
                    monitor.Advance(completed);
                    monitor.Check();
                }

                monitor.End(100_000);
                return reports.Count;
            },
            out var count);

        allocated.Should().Be(0);
        count.Should().Be(101);
    }
}
