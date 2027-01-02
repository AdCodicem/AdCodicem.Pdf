namespace AdCodicem.Pdf.Html;

/// <summary>The files under a folder: a case of <see cref="HtmlResourcePlace"/>.</summary>
/// <remarks>What is in the folder is trusted to be read: a named pipe put there is waited for, and a cancellation does not end that wait.</remarks>
public sealed record HtmlFolderPlace : HtmlResourcePlace
{
    /// <summary>Allows the files under <paramref name="path"/>.</summary>
    /// <param name="path">The folder.</param>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    public HtmlFolderPlace(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        Path = path;
    }

    /// <summary>Gets the folder's path, as it was given.</summary>
    public string Path { get; }
}
