namespace AdCodicem.Pdf.IO;

/// <summary>Makes the files the library holds a caller's bytes in for the time of an operation.</summary>
internal static class SpoolFile
{
    /// <summary>
    /// Makes a file in <paramref name="directory"/>: on Windows, shared with no one and deleted by the system once its
    /// handle closes; elsewhere, where a share mode binds no other process and deletion on close is the runtime's — which a
    /// crash skips, and which would unlink whatever file holds the name by then —, made readable by its owner alone and
    /// unlinked at once, the handle holding its bytes until it closes.
    /// </summary>
    /// <exception cref="IOException">The file cannot be made, or its name removed: it is closed then.</exception>
    public static FileStream Open(string directory)
    {
        var path = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            Options = OperatingSystem.IsWindows() ? FileOptions.DeleteOnClose : FileOptions.None,
            BufferSize = 0,
        };

        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var file = new FileStream(path, options);

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.Delete(path);
            }
            catch
            {
                // A directory that let the file be made and refuses its removal: the operation fails, the file closed.
                file.Dispose();
                throw;
            }
        }

        return file;
    }
}
