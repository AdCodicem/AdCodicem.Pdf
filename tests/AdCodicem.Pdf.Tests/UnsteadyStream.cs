namespace AdCodicem.Pdf.Tests;

/// <summary>A file that gives <paramref name="most"/> bytes a read at most, and fails at one read where it is told to.</summary>
internal sealed class UnsteadyStream(byte[] bytes, int most) : MemoryStream(bytes)
{
    private int _left = -1;
    private int _ends = -1;

    /// <summary>Gets whether the read told to fail did.</summary>
    public bool Failed { get; private set; }

    /// <summary>Makes the read after the next <paramref name="reads"/> fail, and that one alone.</summary>
    public void FailAfter(int reads) => _left = reads;

    /// <summary>Makes the file end after the next <paramref name="reads"/>, as one another process cuts.</summary>
    public void EndAfter(int reads) => _ends = reads;

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_left-- == 0)
        {
            Failed = true;
            throw new IOException("The disk is gone, for now.");
        }

        if (_ends == 0)
        {
            return 0;
        }

        _ends--;
        return base.Read(buffer, offset, Math.Min(count, most));
    }
}
