namespace AdCodicem.Pdf.Images;

/// <summary>
/// One image of a frame, as its page holds it: the whole of the frame for most files, a strip or a tile of it where the file
/// cuts its pictures.
/// </summary>
/// <param name="X">The frame's column its first one is.</param>
/// <param name="Y">The frame's row its first one is.</param>
/// <param name="Width">How many columns its data holds: a tile can go past the frame, whose page shows no more of it.</param>
/// <param name="Height">How many rows its data holds.</param>
/// <param name="Data">The data, as the stream holds it: the same object where two tiles have the same data, which is written once.</param>
/// <param name="DecodeParms">The parameters of the frame's filter, as the dictionary writes them; null for none.</param>
internal readonly record struct ImageTile(long X, long Y, int Width, int Height, ImageData Data, string? DecodeParms = null)
{
    /// <summary>Gives the one tile of a frame whose data is in one piece.</summary>
    public static ImageTile[] Whole(int width, int height, ImageData data, string? decodeParms = null) => [new(0, 0, width, height, data, decodeParms)];
}
