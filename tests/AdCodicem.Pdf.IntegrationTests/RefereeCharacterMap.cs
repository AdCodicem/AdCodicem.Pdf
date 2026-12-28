namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A subtable of a face's <c>cmap</c>: its codes and their glyphs, one after the other.</summary>
public sealed record RefereeCharacterMap(int Platform, int Encoding, int Format, int[] Mapping);
