using AdCodicem.ValueObjects;
using AdCodicem.ValueObjects.Annotations;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A page's clockwise rotation, 0, 90, 180 or 270 degrees (ISO 32000-1, 7.7.3.3, <c>/Rotate</c>), or a turn by as much.
/// </summary>
/// <remarks>
/// <see cref="Create"/> takes any multiple of 90 and brings it into 0 to 270, so that -90 is 270, a quarter turn
/// counterclockwise, and 450 is 90; it refuses any other number. The default is <see cref="None"/>.
/// </remarks>
[ValueObject<int>(AllowDefault = true, Description = "A page's clockwise rotation, in degrees: 0, 90, 180 or 270.")]
public readonly partial struct PdfPageRotation : IValueObjectNormalizer<int>, IValueObjectValidator<int>
{
    /// <summary>Upright: no rotation.</summary>
    [KnownValue]
    public static readonly PdfPageRotation None = Known(0);

    /// <summary>A quarter turn clockwise.</summary>
    [KnownValue]
    public static readonly PdfPageRotation Clockwise90 = Known(90);

    /// <summary>A half turn.</summary>
    [KnownValue]
    public static readonly PdfPageRotation Clockwise180 = Known(180);

    /// <summary>Three quarter turns clockwise: a quarter turn counterclockwise.</summary>
    [KnownValue]
    public static readonly PdfPageRotation Clockwise270 = Known(270);

    /// <summary>Brings a number of degrees into 0 to 359, the same turn.</summary>
    /// <param name="value">The degrees, clockwise, negative counterclockwise.</param>
    /// <returns>The degrees modulo 360, never negative.</returns>
    public static int NormalizeValue(int value) => ((value % 360) + 360) % 360;

    /// <summary>Accepts a multiple of 90 degrees, as ISO 32000-1 requires of <c>/Rotate</c>.</summary>
    /// <param name="value">The degrees, once normalized.</param>
    /// <returns>Success, or an out-of-range failure.</returns>
    public static ValidationResult ValidateValue(in int value) =>
        value % 90 == 0 ? ValidationResult.Success : ValidationResult.OutOfRange("A page's rotation is a multiple of 90 degrees.");

    /// <summary>Gets the rotation once the page has turned by <paramref name="turn"/> more.</summary>
    /// <param name="turn">The turn, clockwise.</param>
    /// <returns>The sum of the two, modulo 360.</returns>
    internal PdfPageRotation Then(PdfPageRotation turn) => Create(Value + turn.Value);
}
