[assembly: AssemblyFixture(typeof(AdCodicem.Pdf.IntegrationTests.RefereeOutput))]

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The directory the tests write their outputs into — a rewritten document, an updated one — for the referee containers
/// to read, mounted in each of them at <see cref="MountPoint"/>.
/// </summary>
/// <remarks>
/// One directory for the whole run, removed with it. It is readable by every user, since the veraPDF image reads as its
/// own unprivileged user what the tests wrote as theirs: a temporary directory is created readable by its owner alone.
/// </remarks>
public sealed class RefereeOutput : IDisposable
{
    /// <summary>Where the directory is mounted inside every referee container.</summary>
    public const string MountPoint = "/output";

    /// <summary>Initializes a new instance of the <see cref="RefereeOutput"/> class, creating the directory.</summary>
    public RefereeOutput()
    {
        Root = Directory.CreateTempSubdirectory("adcodicem-referee-").FullName;

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                Root,
                UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
                UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
        }
    }

    /// <summary>Gets the directory's path on the machine running the tests.</summary>
    public string Root { get; }

    /// <summary>Returns the path of a file of the output directory, which the caller writes and a referee reads.</summary>
    /// <param name="name">A file name, without a directory: one test's outputs do not need a tree.</param>
    public string PathOf(string name)
    {
        if (name.Length == 0 || name != Path.GetFileName(name))
        {
            throw new ArgumentException($"'{name}' is not a plain file name.", nameof(name));
        }

        return Path.Combine(Root, name);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // A file a container still holds open: the directory is a temporary one, which the system clears.
        }
        catch (UnauthorizedAccessException)
        {
            // A file a container wrote as another user, on a system where that forbids its removal: as above.
        }
    }
}
