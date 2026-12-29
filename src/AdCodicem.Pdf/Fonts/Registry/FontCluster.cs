namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>Characters of a text a reader sees as one, and the face that draws them.</summary>
/// <param name="Start">Where they start.</param>
/// <param name="Length">How many they are, those before them that show nothing among them where they open the text.</param>
/// <param name="Font">The face.</param>
/// <param name="Kind">What draws them.</param>
/// <param name="Script">Their script; -1 for what several share.</param>
/// <param name="IsFallback">Whether the face is none the style asks for, and they are why.</param>
internal readonly record struct FontCluster(int Start, int Length, RegisteredFont Font, FontClusterKind Kind, int Script = -1, bool IsFallback = false);
