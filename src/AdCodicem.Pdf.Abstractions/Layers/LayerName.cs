using System.Text.Unicode;

namespace AdCodicem.Pdf.Layers;

/// <summary>What the name of a layer we write is asked.</summary>
internal static class LayerName
{
    /// <summary>Gives <paramref name="name"/> back, which is not empty and has no lone surrogate.</summary>
    /// <param name="name">The name.</param>
    /// <param name="parameter">What the caller names it.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty, or has a lone surrogate.</exception>
    public static string Checked(string name, string parameter) =>
        name.Length == 0 ? throw new ArgumentException("A layer's name is not empty.", parameter)
        : Utf16.IsValid(name) ? name
        : throw new ArgumentException("The layer's name has a lone surrogate, which no text of a file writes.", parameter);
}
