using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Html;

/// <summary>Checks a path an application gives, where it gives it.</summary>
internal static class HtmlPath
{
    /// <summary>Refuses a path that no file system takes.</summary>
    /// <param name="path">The path.</param>
    /// <param name="parameter">What the caller calls it.</param>
    /// <returns>The path.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or has the character U+0000.</exception>
    internal static string Checked(string path, [CallerArgumentExpression(nameof(path))] string parameter = "")
    {
        ArgumentException.ThrowIfNullOrEmpty(path, parameter);

        return path.Contains('\0', StringComparison.Ordinal) ? throw new ArgumentException("The path has the character U+0000, which no file system takes.", parameter) : path;
    }
}
