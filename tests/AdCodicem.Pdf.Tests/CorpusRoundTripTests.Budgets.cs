using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

public sealed partial class CorpusRoundTripTests
{
    /// <summary>
    /// The full rewrite of the corpus's largest document held to M03's budgets: the retained heap flat through the save, under
    /// a ceiling, and the time under a coarse guard (M03 slice 10). A nested class, so that it runs alone, in the
    /// <see cref="TimingCollection"/>: the heap of the whole process is what it measures, which a test running beside it would
    /// move by more than the megabyte it allows.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class Budgets
    {
        /// <summary>
        /// How much the retained heap may grow between the checkpoint at 10 % of the output and those at 50 and 100 %: M03's
        /// budget. What the rewrite keeps per object — the map from the file's numbers to the written ones, the list of every
        /// object reserved, the writer's 8 bytes of offset — grows as numbers are reserved, which happens as references are
        /// met; the journal's pages and their content streams are met within the first 13 % of the output, and the heap grew
        /// by 80 bytes at most on 2026-12-07.
        /// </summary>
        private const long Flatness = 1024 * 1024;

        /// <summary>
        /// The most the retained heap may stand above what it was before the save, at any checkpoint: set from the first
        /// measurement, 181 KB on 2026-12-07. The 1 MB copy buffer counts on both sides: the save before returned it to the
        /// shared pool, which keeps it unless a collection under memory pressure trims it — then the save rents a new one,
        /// and this bound fails on a runner short of memory, not on a regression.
        /// </summary>
        private const long Ceiling = 512 * 1024;

        /// <summary>The saves the throughput guard is held to the fastest of.</summary>
        private const int Saves = 5;

        /// <summary>
        /// The coarse throughput guard: three times the processor time the fastest of five saves took on 2026-12-07, 20 ms
        /// rounded up from 10 to 17 ms, in the thread's own time (<see cref="ThreadCpuTime"/>), which waiting for a core does
        /// not add to. The fastest of five, so that a collection or a moment of contention in one does not fail the guard.
        /// The figure was measured without coverage instrumentation; CI runs the test under <c>--coverage</c>, which slows it.
        /// </summary>
        private static readonly TimeSpan Throughput = TimeSpan.FromMilliseconds(3 * 20);

        [Fact]
        public void Rewriting_the_largest_document_holds_memory_flat()
        {
            using var document = PdfDocument.Open(Corpus.Read(CorpusReadingTests.LargestDocument));

            // A first save reads every object, fills the reader's cache and the shared pools, and gives the output's length.
            var total = document.Save(Stream.Null).BytesWritten;
            var before = Retained();
            var output = new CheckpointStream(total);

            _ = document.Save(output);

            output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");
            var (tenth, half, whole) = (output.Checkpoints[0], output.Checkpoints[1], output.Checkpoints[2]);

            (whole - tenth).Should().BeLessThan(Flatness, $"the retained heap stays flat from 10 % ({tenth:N0} B) to 100 % ({whole:N0} B) of the output");
            (half - tenth).Should().BeLessThan(Flatness, $"the retained heap stays flat from 10 % ({tenth:N0} B) to 50 % ({half:N0} B) of the output");

            foreach (var checkpoint in output.Checkpoints)
            {
                (checkpoint - before).Should().BeLessThan(Ceiling, $"the save holds no more than its ceiling over the {before:N0} B retained before it");
            }

            var fastest = TimeSpan.MaxValue;

            for (var i = 0; i < Saves; i++)
            {
                var started = ThreadCpuTime.Used;
                _ = document.Save(Stream.Null);
                var used = ThreadCpuTime.Used - started;
                fastest = used < fastest ? used : fastest;
            }

            fastest.Should().BeLessThan(Throughput, "a full rewrite of the journal stays within its throughput guard");
        }

        [Fact]
        public void Updating_the_largest_document_holds_the_revision_and_one_buffer()
        {
            // An update holds the change set and the revision it appends, and copies the file through the 1 MB buffer: an /Info
            // edit of the journal holds what its revision needs: 2 KB on 2026-12-07, under the rewrite's ceiling. The file is
            // given a megabyte at a time, so the checkpoints at 10 and 50 % fall at the same write, within the copy; the one
            // at 100 % follows the revision.
            using var document = PdfDocument.Open(Corpus.Read(CorpusReadingTests.LargestDocument));
            var info = document.Info?.Clone() ?? new PdfDictionary();
            info.Set(PdfName.Get("Title"), PdfString.FromText("Updated"));
            document.SetInfo(info);
            var options = new PdfSaveOptions { Mode = PdfSaveMode.Incremental };

            var total = document.Save(Stream.Null, options).BytesWritten;
            var before = Retained();
            var output = new CheckpointStream(total);

            _ = document.Save(output, options);

            output.Checkpoints.Should().HaveCount(3, "the output passed 10, 50 and 100 % of its length");

            foreach (var checkpoint in output.Checkpoints)
            {
                (checkpoint - before).Should().BeLessThan(Ceiling, $"the update holds no more than its ceiling over the {before:N0} B retained before it");
            }
        }

        /// <summary>
        /// The remote documents whose streams are larger than the rewrite's copy buffer: the USGS map's 14.9 MB image, the
        /// 147 MB scan's JPEG 2000 plates. Absent unless the remote corpus is fetched (ADR 32).
        /// </summary>
        public static TheoryData<string> LargeStreams =>
            [.. Corpus.PathsWhere(document => document.Origin == "remote" && (document.Features.Contains("large-flate-image") || document.Features.Contains("large-jpx-plate")))];

        /// <summary>
        /// How much the retained heap may stand above what it was before the rewrite of a document whose streams pass the copy
        /// buffer: one buffer's worth, not a stream's — the copy goes through the 1 MB buffer a piece at a time, rented from
        /// the shared pool and returned to it by the save before. 31 KB for the map and 253 KB for the scan on 2026-12-07.
        /// </summary>
        private const long OneBuffer = 1024 * 1024;

        [Theory(SkipTestWithoutData = true)]
        [MemberData(nameof(LargeStreams))]
        public void Rewriting_a_stream_larger_than_the_copy_buffer_holds_one_buffer_s_memory(string file)
        {
            var entry = Corpus.Get(file);
            Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Rewriting_a_stream_larger_than_the_copy_buffer_holds_one_buffer_s_memory)), $"{entry.Name}: {entry.Expect.Unsupported}");
            using var document = PdfDocument.Open(Corpus.PathOf(file), CorpusReadingTests.OptionsFor(entry));
            var options = new PdfSaveOptions { AllowInvalidatingSignatures = true };

            var total = document.Save(Stream.Null, options).BytesWritten;
            var before = Retained();
            var output = new CheckpointStream(total);

            _ = document.Save(output, options);

            output.Checkpoints.Should().HaveCount(3);

            foreach (var checkpoint in output.Checkpoints)
            {
                (checkpoint - before).Should().BeLessThan(OneBuffer, $"{entry.Name}'s {total:N0} bytes are copied through one buffer, over the {before:N0} B retained before");
            }
        }

        private static long Retained()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            return GC.GetTotalMemory(forceFullCollection: true);
        }

        /// <summary>
        /// A stream that keeps nothing, and measures the retained heap at the first write that takes the output past 10 % and
        /// 50 % of <c>total</c>, and at the write that ends it: inside the save, whatever it holds still held.
        /// </summary>
        private sealed class CheckpointStream(long total) : Stream
        {
            private static readonly int[] Percents = [10, 50, 100];
            private long _written;

            public List<long> Checkpoints { get; } = [];

            public override bool CanRead => false;

            public override bool CanSeek => false;

            public override bool CanWrite => true;

            public override long Length => _written;

            public override long Position
            {
                get => _written;
                set => throw new NotSupportedException();
            }

            public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

            public override void Write(ReadOnlySpan<byte> buffer)
            {
                _written += buffer.Length;

                while (Checkpoints.Count < Percents.Length && _written * 100 >= total * Percents[Checkpoints.Count])
                {
                    Checkpoints.Add(Retained());
                }
            }

            public override void Flush()
            {
            }

            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();
        }
    }
}
