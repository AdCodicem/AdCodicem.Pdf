namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What FreeType and fontTools read of a face (<c>Referees/font_referee.py</c>, which says what each member is).</summary>
public sealed record RefereeFace(
    int?[] Advances, int[]?[] Boxes, int[][] Components, int[]?[] Drawn, string? Refused, int[]? Unicode, RefereeCharacterMap[]? Maps, string? Problem, int[] Variations, RefereeFaceNumbers? Face);
