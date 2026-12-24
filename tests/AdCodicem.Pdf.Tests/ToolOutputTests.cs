using AdCodicem.Pdf.Cli;

namespace AdCodicem.Pdf.Tests;

/// <summary>Where the tool writes: a file moved into its place once whole, and the standard output.</summary>
public class ToolOutputTests
{
    [Theory]
    [InlineData(typeof(IOException), typeof(ToolOutputException))]
    [InlineData(typeof(UnauthorizedAccessException), typeof(ToolOutputException))]
    [InlineData(typeof(NotSupportedException), typeof(ToolOutputException))]
    [InlineData(typeof(ArgumentOutOfRangeException), typeof(ToolOutputException))]
    [InlineData(typeof(Diagnostics.PdfWriteException), typeof(ToolOutputException))]
    [InlineData(typeof(OutOfMemoryException), typeof(OutOfMemoryException))]
    public void A_write_that_fails_halfway_leaves_the_output_as_it_was_and_no_file_beside_it(Type failure, Type thrown)
    {
        using var directory = new TempDirectory();
        var output = ToolRun.WriteFile(directory, [1, 2, 3], "out.bin");

        var write = () =>
        {
            using var file = new ReplacedOutput(output, overwrite: true);
            return file.Write<int>(stream =>
            {
                stream.WriteByte(9);
                throw Of(failure);
            });
        };

        var exception = write.Should().Throw<Exception>().Which;
        exception.Should().BeOfType(thrown);
        exception.Message.Should().Be(thrown == failure ? "It failed." : $"{output}: It failed.");
        Directory.GetFiles(directory.Path).Should().Equal(output);
        File.ReadAllBytes(output).Should().Equal(1, 2, 3);
    }

    [Theory]
    [InlineData(typeof(IOException), false)]
    [InlineData(typeof(IOException), true)]
    [InlineData(typeof(UnauthorizedAccessException), false)]
    [InlineData(typeof(UnauthorizedAccessException), true)]
    [InlineData(typeof(ArgumentOutOfRangeException), false)]
    [InlineData(typeof(ArgumentOutOfRangeException), true)]
    public void The_standard_output_fails_once_and_drops_what_follows(Type failure, bool flushing)
    {
        using var system = new Failing(Of(failure), flushing);
        using var output = new StandardOutput(system);

        var first = () =>
        {
            output.Write([1]);
            output.Flush();
        };

        first.Should().Throw<ToolOutputException>().WithMessage("The standard output cannot be written: It failed.");
        var calls = system.Calls;
        output.Write([2]);
        output.Flush();
        system.Calls.Should().Be(calls);
    }

    [Fact]
    public void The_standard_output_flushes_the_systems()
    {
        using var system = new Failing(null, false);
        using var output = new StandardOutput(system);

        output.Write([1, 2], 1, 1);
        output.Flush();

        system.Calls.Should().Be(2);
        system.ToArray().Should().Equal(2);
    }

    [Fact]
    public void The_standard_output_is_only_written_to()
    {
        using var system = new MemoryStream();
        using var output = new StandardOutput(system);

        (output.CanWrite, output.CanRead, output.CanSeek).Should().Be((true, false, false));

        foreach (var refused in (Action[])
            [
                () => _ = output.Length, () => _ = output.Position, () => output.Position = 0, () => output.SetLength(0),
                () => output.Seek(0, SeekOrigin.Begin), () => output.ReadAtLeast(new byte[1], 1),
            ])
        {
            refused.Should().Throw<NotSupportedException>();
        }
    }

    [Fact]
    public void A_name_as_long_as_a_file_system_takes_is_written()
    {
        using var directory = new TempDirectory();
        var output = Path.Combine(directory.Path, new string('n', 255));

        using (var file = new ReplacedOutput(output, overwrite: false))
        {
            file.Write(stream =>
            {
                stream.WriteByte(1);
                return true;
            });
            file.Commit();
        }

        Directory.GetFiles(directory.Path).Should().Equal(output);
    }

    /// <summary>Makes a failure as the runtime does: an argument's names a parameter, which no message of the tool shows.</summary>
    internal static Exception Of(Type failure) => (Exception)(failure == typeof(ArgumentOutOfRangeException)
        ? Activator.CreateInstance(failure, "value", "It failed.")
        : Activator.CreateInstance(failure, "It failed."))!;

    /// <summary>Counts the writes and the flushes, and fails at one of the two.</summary>
    private sealed class Failing(Exception? failure, bool flushing) : MemoryStream
    {
        public int Calls { get; private set; }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Calls++;

            if (failure is not null && !flushing)
            {
                throw failure;
            }

            base.Write(buffer);
        }

        public override void Flush()
        {
            Calls++;

            if (failure is not null && flushing)
            {
                throw failure;
            }
        }
    }
}
