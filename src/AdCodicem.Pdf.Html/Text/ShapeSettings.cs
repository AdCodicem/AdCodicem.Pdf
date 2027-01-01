using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>The face that draws a text, and how it is asked to.</summary>
/// <param name="Face">The face.</param>
/// <param name="Features">The features.</param>
/// <param name="Script">The script, by its number.</param>
/// <param name="Language">The language, as <see cref="ShapingLanguage"/> gives it.</param>
/// <param name="IsRightToLeft">Whether it is read from right to left.</param>
/// <param name="IsCapitalized">Whether capitals are drawn for its lowercase letters, which the run still says.</param>
internal readonly record struct ShapeSettings(PdfFontFace Face, FontFeatures Features, byte Script, string Language, bool IsRightToLeft, bool IsCapitalized = false)
{
    /// <summary>Compares two settings, a face being itself alone: another that says the same of itself may be of another file.</summary>
    /// <param name="other">The other settings.</param>
    /// <returns>Whether they are the same.</returns>
    public bool Equals(ShapeSettings other) => ReferenceEquals(Face, other.Face)
        && (Script, IsRightToLeft, IsCapitalized) == (other.Script, other.IsRightToLeft, other.IsCapitalized)
        && Language == other.Language
        && Features.Equals(other.Features);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Face), Features, Script, Language, IsRightToLeft, IsCapitalized);
}
